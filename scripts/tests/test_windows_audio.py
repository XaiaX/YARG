"""Reject stale native audio at the source, player, and ZIP boundaries."""

import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
import zipfile


SCRIPTS = Path(__file__).resolve().parents[1]
CHECKER = SCRIPTS / "verify_windows_audio.py"
SYMBOL = "yarg_read_ahead_stream_try_get_position_snapshot"
DLL_PATH = Path("YARG_Data/Plugins/x86_64/yarg_audio.dll")


def pe_dll(symbol=SYMBOL, machine=0x8664, forwarded=False):
    """A small PE32+ DLL with a real export table, independent of production parsing."""
    data = bytearray(2048)
    data[:2] = b"MZ"
    struct.pack_into("<I", data, 0x3c, 0x80)
    data[0x80:0x84] = b"PE\0\0"
    struct.pack_into("<HHIIIHH", data, 0x84, machine, 1, 0, 0, 0, 240, 0x2022)
    optional = 0x98
    struct.pack_into("<H", data, optional, 0x20b)
    struct.pack_into("<I", data, optional + 108, 16)
    struct.pack_into("<II", data, optional + 112, 0x1000, 0x100)
    section = optional + 240
    data[section:section + 8] = b".rdata\0\0"
    struct.pack_into("<IIII", data, section + 8, 1024, 0x1000, 1024, 0x200)
    struct.pack_into("<IIIIII", data, 0x200 + 16, 1, 1, 1, 0x1040, 0x1044, 0x1048)
    struct.pack_into("<I", data, 0x240, 0x10c0 if forwarded else 0x1200)
    struct.pack_into("<I", data, 0x244, 0x1050)
    struct.pack_into("<H", data, 0x248, 0)
    encoded = symbol.encode("ascii") + b"\0"
    data[0x250:0x250 + len(encoded)] = encoded
    if forwarded:
        data[0x2c0:0x2cc] = b"other.func\0\0"
    return bytes(data)


class WindowsAudioPackagingTests(unittest.TestCase):
    def setUp(self):
        self.assertTrue(CHECKER.is_file(), "Windows packaging has no native audio guard")
        temp = tempfile.TemporaryDirectory(prefix="Windows audio check ")
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.source = self.root / "source.dll"
        self.source.write_bytes(pe_dll())
        self.player = self.root / "windows-current"
        self.dll = self.player / DLL_PATH
        self.dll.parent.mkdir(parents=True)
        self.dll.write_bytes(self.source.read_bytes())
        self.archive = self.root / "windows-current.zip"
        self.report = self.root / "native-audio.json"

    def check(self, *args):
        return subprocess.run([sys.executable, str(CHECKER), "--source", str(self.source),
                               "--report", str(self.report), *map(str, args)],
                              capture_output=True, text=True, timeout=10)

    def zip_dll(self, data, name=None):
        with zipfile.ZipFile(self.archive, "w") as archive:
            archive.writestr(name or f"{self.player.name}/{DLL_PATH.as_posix()}", data)

    def assert_rejected(self, result, message):
        self.assertNotEqual(result.returncode, 0, result.stdout)
        self.assertIn(message, result.stderr)
        self.assertFalse(self.report.exists(), "invalid audio must not get a success receipt")

    def test_valid_source_records_required_export_and_hash(self):
        result = self.check()
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(self.report.read_text())
        self.assertIn(SYMBOL, report["required_exports"])
        self.assertEqual(len(report["sha256"]), 64)

    def test_old_dll_is_rejected_even_with_symbol_text_elsewhere(self):
        self.source.write_bytes(pe_dll("old_snapshot") + SYMBOL.encode())
        self.assert_rejected(self.check(), "missing required export")

    def test_wrong_architecture_is_rejected(self):
        self.source.write_bytes(pe_dll(machine=0x14c))
        self.assert_rejected(self.check(), "AMD64")

    def test_forwarded_required_export_is_rejected(self):
        self.source.write_bytes(pe_dll(forwarded=True))
        self.assert_rejected(self.check(), "forwarded")

    def test_truncated_dll_is_rejected(self):
        self.source.write_bytes(pe_dll()[:0x245])
        self.assert_rejected(self.check(), "invalid PE")

    def test_unmapped_export_name_is_rejected(self):
        data = bytearray(pe_dll())
        struct.pack_into("<I", data, 0x244, 0x9000)
        self.source.write_bytes(data)
        self.assert_rejected(self.check(), "invalid PE")

    def test_old_player_dll_is_rejected(self):
        self.dll.write_bytes(pe_dll("old_snapshot"))
        self.assert_rejected(self.check("--player", self.player), "missing required export")

    def test_different_valid_player_dll_is_rejected(self):
        self.dll.write_bytes(pe_dll() + b"different build")
        self.assert_rejected(self.check("--player", self.player), "does not match source")

    def test_valid_player_and_archive_are_both_verified(self):
        self.zip_dll(self.source.read_bytes())
        result = self.check("--player", self.player, "--archive", self.archive)
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(self.report.read_text())
        self.assertTrue(report["player_verified"])
        self.assertTrue(report["archive_verified"])

    def test_old_dll_in_archive_is_rejected(self):
        self.zip_dll(pe_dll("old_snapshot"))
        self.assert_rejected(self.check("--archive", self.archive), "missing required export")

    def test_missing_dll_in_archive_is_rejected(self):
        with zipfile.ZipFile(self.archive, "w") as archive:
            archive.writestr("YARG.exe", b"player")
        self.assert_rejected(self.check("--archive", self.archive), "exactly one")

    def test_duplicate_dll_in_archive_is_rejected(self):
        self.zip_dll(self.source.read_bytes())
        with zipfile.ZipFile(self.archive, "a") as archive:
            archive.writestr(f"other/{DLL_PATH.as_posix()}", self.source.read_bytes())
        self.assert_rejected(self.check("--archive", self.archive), "exactly one")


class WindowsRunnerGuardTests(unittest.TestCase):
    def test_existing_compiler_response_does_not_leave_a_build_entrypoint(self):
        with tempfile.TemporaryDirectory(prefix="Windows runner cleanup ") as directory:
            root = Path(directory)
            project = root / "project"
            dll = project / "Assets/Plugins/YargAudio/Windows/x86_64/yarg_audio.dll"
            dll.parent.mkdir(parents=True)
            dll.write_bytes(pe_dll())
            (project / "Assets/Editor").mkdir()
            response = project / "Assets/csc.rsp"
            response.write_text("preserve existing response")
            (project / "Packages").mkdir()
            (project / "Packages/manifest.json").write_text(json.dumps({
                "dependencies": {"com.thenathannator.hidrogen": "patched-revision"}}))
            runner_root = root / "runner"
            license_file = runner_root / "home/.local/share/unity3d/Unity/Unity_lic.ulf"
            license_file.parent.mkdir(parents=True)
            license_file.touch()
            share = runner_root / "share"
            share.mkdir()
            (share / "YoloWindowsNightly.cs").write_text("build entrypoint")
            commands = root / "bin"
            commands.mkdir()
            flock = commands / "flock"
            flock.write_text(f"#!{sys.executable}\nimport fcntl,sys\n"
                             "fcntl.flock(int(sys.argv[-1]), fcntl.LOCK_EX | fcntl.LOCK_NB)\n")
            flock.chmod(0o755)
            result = subprocess.run(["bash", str(SCRIPTS / "build_windows_runner.sh")],
                                    capture_output=True, text=True, timeout=10,
                                    env={**os.environ, "PATH": str(commands) + os.pathsep + os.environ["PATH"],
                                         "REPO": str(project), "RUNNER_ROOT": str(runner_root),
                                         "OUT_ROOT": str(root / "output")})
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("existing csc.rsp", result.stderr)
            self.assertEqual(response.read_text(), "preserve existing response")
            self.assertFalse((project / "Assets/Editor/YoloWindowsNightly.cs").exists())

    def test_runner_rejects_stale_source_before_launching_unity(self):
        runner = SCRIPTS / "build_windows_runner.sh"
        self.assertTrue(runner.is_file(), "runner needs a repository-owned packaging guard")
        with tempfile.TemporaryDirectory(prefix="Windows runner guard ") as directory:
            root = Path(directory)
            dll = root / "project/Assets/Plugins/YargAudio/Windows/x86_64/yarg_audio.dll"
            dll.parent.mkdir(parents=True)
            dll.write_bytes(pe_dll("old_snapshot"))
            result = subprocess.run(["bash", str(runner)], capture_output=True, text=True,
                                    timeout=10, env={**os.environ, "REPO": str(root / "project"),
                                                    "RUNNER_ROOT": str(root / "runner"),
                                                    "OUT_ROOT": str(root / "output")})
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("missing required export", result.stderr)
            self.assertFalse(list((root / "output").glob("*.zip")))


if __name__ == "__main__":
    unittest.main()
