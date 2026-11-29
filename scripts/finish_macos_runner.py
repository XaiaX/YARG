#!/usr/bin/env python3
"""Finish a local container-exported Mac app and verify its native audio ZIP."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import zipfile

from build_linux import normalize_macos_burst_path
from verify_unix_audio import verify


def finish(build, source, output):
    # Reject either stale slice before signing or creating any output artifacts.
    verify("macos", source)
    report = verify("macos", source, player=build)
    receipt_path = build / "build-info.json"
    raw_receipt = build / "raw-build-info.json"
    original_receipt = (raw_receipt if raw_receipt.exists() else receipt_path).read_bytes()
    receipt = json.loads(original_receipt)
    if receipt.get("target") != "StandaloneOSX" or not receipt.get("build_succeeded"):
        raise ValueError("macOS export did not report a successful build")
    run_id = receipt["run_id"]
    if Path(run_id).name != run_id or not run_id.startswith("macos-"):
        raise ValueError("invalid macOS run ID")
    output.mkdir(parents=True, exist_ok=True)
    destination = output / f"{run_id}.zip"
    if destination.exists():
        raise FileExistsError(f"archive already exists: {destination}")
    app = build / "YARG.app"
    normalize_macos_burst_path(app)
    subprocess.run(["/usr/bin/codesign", "--verify", "--deep", "--strict", str(app)], check=True)
    verify("macos", source, player=build)
    descriptor, name = tempfile.mkstemp(prefix=".package-macos-", suffix=".zip", dir=output)
    os.close(descriptor)
    temporary = Path(name)
    temporary.unlink()
    try:
        subprocess.run(["/usr/bin/zip", "-q", "-r", "-X", "-y", str(temporary.resolve()),
                        app.name, "-x", "*/.DS_Store", "*/._*", "*/__MACOSX/*"],
                       cwd=build, check=True)
        with zipfile.ZipFile(temporary) as archive:
            if archive.testzip() is not None:
                raise ValueError("macOS ZIP integrity check failed")
        report = verify("macos", source, player=build, archive=temporary)
        with temporary.open("rb") as stream:
            checksum = hashlib.file_digest(stream, "sha256").hexdigest()
        receipt.update(raw_artifact=receipt["artifact"],
                       raw_archive_sha256=receipt.get("archive_sha256"),
                       artifact=destination.name, archive_sha256=checksum,
                       native_audio=report, codesign_verified=True)
        if not raw_receipt.exists():
            raw_receipt.write_bytes(original_receipt)
        sidecar = output / (destination.name + ".sha256")
        sidecar.write_text(f"{checksum}  {destination.name}\n")
        temporary.replace(destination)
        final_receipt = receipt_path.with_suffix(".json.tmp")
        final_receipt.write_text(json.dumps(receipt, indent=2) + "\n")
        final_receipt.replace(receipt_path)
        return receipt
    finally:
        temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", required=True, type=Path)
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        print(json.dumps(finish(args.build.resolve(), args.source, args.output), indent=2))
    except (OSError, ValueError, subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        parser.exit(1, f"macOS finishing failed: {error}\n")


if __name__ == "__main__":
    main()
