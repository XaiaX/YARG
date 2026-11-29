"""Check the runtime export tables in every Unix audio architecture and package."""

import io
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch
import zipfile


SCRIPTS = Path(__file__).resolve().parents[1]
CHECKER = SCRIPTS / "verify_unix_audio.py"
SYMBOL = "yarg_read_ahead_stream_try_get_position_snapshot"
X64 = 0x01000007
ARM64 = 0x0100000c
PLUGIN_PATHS = {"macos": "YARG.app/Contents/PlugIns/libyarg_audio.dylib",
                "linux": "YARG_Data/Plugins/libyarg_audio.so"}


def macho_slice(cpu, symbol=SYMBOL, flags=0):
    name = ("_" + symbol).encode() + b"\0"
    node = bytes([3, flags, 0x80, 2, 0])
    trie = bytes([0, 1]) + name + bytes([len(name) + 3]) + node
    header = struct.pack("<8I", 0xfeedfacf, cpu, 0, 6, 1, 48, 0, 0)
    command = struct.pack("<12I", 0x80000022, 48, 0, 0, 0, 0, 0, 0, 0, 0, 80, len(trie))
    return header + command + trie


def universal(intel=SYMBOL, arm=SYMBOL, cpus=(X64, ARM64), flags=0):
    slices = [macho_slice(cpu, symbol, flags) for cpu, symbol in zip(cpus, [intel, arm])]
    result = bytearray(0x2000 + len(slices[1]))
    result[:8] = struct.pack(">II", 0xcafebabe, 2)
    for index, (cpu, data) in enumerate(zip(cpus, slices)):
        offset = (index + 1) * 0x1000
        struct.pack_into(">5I", result, 8 + index * 20, cpu, 0, offset, len(data), 12)
        result[offset:offset + len(data)] = data
    return bytes(result)


def elf_dll(symbol=SYMBOL, machine=62, section=1, visibility=0):
    result = bytearray(1024)
    ident = b"\x7fELF\x02\x01\x01" + bytes(9)
    struct.pack_into("<16sHHIQQQIHHHHHH", result, 0, ident, 3, machine, 1, 0, 0,
                     0x100, 0, 64, 0, 0, 64, 3, 0)
    names = b"\0" + symbol.encode() + b"\0"
    struct.pack_into("<IIQQQQIIQQ", result, 0x140, 0, 3, 0, 0, 0x200, len(names), 0, 0, 1, 0)
    struct.pack_into("<IIQQQQIIQQ", result, 0x180, 0, 11, 0, 0, 0x300, 48, 1, 0, 8, 24)
    result[0x200:0x200 + len(names)] = names
    struct.pack_into("<IBBHQQ", result, 0x318, 1, 0x12, visibility, section, 0x500, 1)
    return bytes(result)


class UnixAudioPackagingTests(unittest.TestCase):
    def setUp(self):
        self.assertTrue(CHECKER.is_file(), "Unix packaging needs an audio ABI guard")
        temp = tempfile.TemporaryDirectory(prefix="Unix audio check ")
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.source = self.root / "native-library"
        self.report = self.root / "native-audio.json"

    def check(self, platform, data, *args):
        self.source.write_bytes(data)
        return subprocess.run([sys.executable, str(CHECKER), "--platform", platform,
                               "--source", str(self.source), "--report", str(self.report),
                               *map(str, args)], capture_output=True, text=True, timeout=10)

    def rejected(self, result, message):
        self.assertNotEqual(result.returncode, 0)
        self.assertIn(message, result.stderr)
        self.assertFalse(self.report.exists())

    def test_macos_requires_both_architectures(self):
        result = self.check("macos", universal())
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(set(json.loads(self.report.read_text())["architectures"]), {"x86_64", "arm64"})

    def test_macos_rejects_missing_intel_export(self):
        self.rejected(self.check("macos", universal(intel="old_snapshot")), "x86_64")

    def test_macos_rejects_missing_arm_export(self):
        self.rejected(self.check("macos", universal(arm="old_snapshot")), "arm64")

    def test_macos_rejects_decoy_symbol_text(self):
        self.rejected(self.check("macos", universal("old", "old") + SYMBOL.encode()), "missing required export")

    def test_macos_rejects_thin_library(self):
        self.rejected(self.check("macos", macho_slice(X64)), "universal")

    def test_macos_rejects_duplicate_architecture(self):
        self.rejected(self.check("macos", universal(cpus=(X64, X64))), "architecture")

    def test_macos_rejects_reexported_function(self):
        self.rejected(self.check("macos", universal(flags=8)), "reexport")

    def test_macos_rejects_truncated_slice(self):
        self.rejected(self.check("macos", universal()[:-1]), "invalid")

    def test_linux_accepts_defined_dynamic_function(self):
        result = self.check("linux", elf_dll())
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(self.report.read_text())["architectures"], ["x86_64"])

    def test_linux_rejects_undefined_symbol(self):
        self.rejected(self.check("linux", elf_dll(section=0)), "missing required export")

    def test_linux_rejects_hidden_symbol(self):
        self.rejected(self.check("linux", elf_dll(visibility=2)), "missing required export")

    def test_linux_rejects_decoy_symbol_text(self):
        self.rejected(self.check("linux", elf_dll("old_snapshot") + SYMBOL.encode()), "missing required export")

    def test_linux_rejects_wrong_architecture(self):
        self.rejected(self.check("linux", elf_dll(machine=183)), "x86_64")

    def test_linux_rejects_truncated_section(self):
        self.rejected(self.check("linux", elf_dll()[:0x320]), "invalid")

    def test_zip_and_tar_verify_against_source_for_both_platforms(self):
        for platform, data in [("macos", universal()), ("linux", elf_dll())]:
            with self.subTest(platform=platform):
                player = self.root / platform
                library = player / PLUGIN_PATHS[platform]
                library.parent.mkdir(parents=True)
                library.write_bytes(data)
                for kind in ["zip", "tar"]:
                    archive = self.root / kind
                    self.make_archive(archive, kind, PLUGIN_PATHS[platform], data)
                    result = self.check(platform, data, "--player", player, "--archive", archive)
                    self.assertEqual(result.returncode, 0, result.stderr)
                    report = json.loads(self.report.read_text())
                    self.assertTrue(report["player_verified"])
                    self.assertTrue(report["archive_verified"])

    def make_archive(self, path, kind, member, data):
        if kind == "zip":
            with zipfile.ZipFile(path, "w") as archive:
                archive.writestr("current/" + member, data)
        else:
            with tarfile.open(path, "w:gz") as archive:
                info = tarfile.TarInfo("current/" + member)
                info.size = len(data)
                archive.addfile(info, io.BytesIO(data))

    def test_stale_library_in_tar_is_rejected(self):
        archive = self.root / "temporary-package"
        self.make_archive(archive, "tar", PLUGIN_PATHS["linux"], elf_dll("old_snapshot"))
        self.rejected(self.check("linux", elf_dll(), "--archive", archive), "missing required export")

    def test_different_valid_library_in_zip_is_rejected(self):
        archive = self.root / "temporary-package"
        self.make_archive(archive, "zip", PLUGIN_PATHS["macos"], universal() + b"different build")
        self.rejected(self.check("macos", universal(), "--archive", archive), "does not match source")

    def test_missing_and_duplicate_libraries_are_rejected(self):
        archive = self.root / "temporary-package"
        with zipfile.ZipFile(archive, "w") as contents:
            contents.writestr("YARG.exe", b"player")
        self.rejected(self.check("linux", elf_dll(), "--archive", archive), "exactly one")
        with zipfile.ZipFile(archive, "a") as contents:
            for prefix in ["first", "second"]:
                contents.writestr(prefix + "/" + PLUGIN_PATHS["linux"], elf_dll())
        self.rejected(self.check("linux", elf_dll(), "--archive", archive), "exactly one")


class UnixRunnerGuardTests(unittest.TestCase):
    def test_failed_zip_publication_preserves_raw_mac_receipt(self):
        sys.path.insert(0, str(SCRIPTS))
        self.addCleanup(sys.path.remove, str(SCRIPTS))
        import finish_macos_runner

        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            source = root / "library.dylib"
            source.write_bytes(universal())
            build = root / "player"
            library = build / PLUGIN_PATHS["macos"]
            library.parent.mkdir(parents=True)
            library.write_bytes(source.read_bytes())
            original = {"run_id": "macos-test", "target": "StandaloneOSX", "build_succeeded": True,
                        "artifact": "macos-test.tar.gz", "archive_sha256": "raw-checksum"}
            receipt = build / "build-info.json"
            receipt.write_text(json.dumps(original))
            output = root / "output"

            def external_tool(command, **kwargs):
                if command[0] == "/usr/bin/zip":
                    with zipfile.ZipFile(command[5], "w") as archive:
                        archive.writestr(PLUGIN_PATHS["macos"], source.read_bytes())
                    # A publication collision after the destination preflight.
                    (output / "macos-test.zip").mkdir()
                return subprocess.CompletedProcess(command, 0)

            with patch.object(finish_macos_runner, "normalize_macos_burst_path"), \
                    patch.object(finish_macos_runner.subprocess, "run", side_effect=external_tool):
                with self.assertRaises(OSError):
                    finish_macos_runner.finish(build, source, output)
            self.assertEqual(json.loads(receipt.read_text()), original)

    def test_runners_reject_stale_source_before_unity(self):
        cases = [("linux", "Linux/x86_64/libyarg_audio.so", elf_dll("old_snapshot")),
                 ("macos", "Mac/libyarg_audio.dylib", universal(arm="old_snapshot"))]
        for platform, relative, data in cases:
            with self.subTest(platform=platform), tempfile.TemporaryDirectory() as directory:
                runner = SCRIPTS / f"build_{platform}_runner.sh"
                self.assertTrue(runner.is_file(), "Unix runner needs the audio guard")
                root = Path(directory)
                library = root / "project/Assets/Plugins/YargAudio" / relative
                library.parent.mkdir(parents=True)
                library.write_bytes(data)
                result = subprocess.run(["bash", str(runner)], capture_output=True, text=True,
                                        timeout=10, env={**os.environ, "REPO": str(root / "project"),
                                                        "RUNNER_ROOT": str(root / "runner"),
                                                        "OUT_ROOT": str(root / "output")})
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("missing required export", result.stderr)

    def test_mac_finisher_rejects_a_stale_slice_before_signing(self):
        finisher = SCRIPTS / "finish_macos_runner.py"
        self.assertTrue(finisher.is_file(), "Mac finishing needs the audio guard")
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            source = root / "library.dylib"
            source.write_bytes(universal(intel="old_snapshot"))
            result = subprocess.run([sys.executable, str(finisher), "--source", str(source),
                                     "--build", str(root / "player"), "--output", str(root / "output")],
                                    capture_output=True, text=True, timeout=10)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("missing required export", result.stderr)
            self.assertFalse((root / "output").exists())


if __name__ == "__main__":
    unittest.main()
