#!/usr/bin/env python3
"""Fail packaging if source, player, or archived native audio is stale or differs."""

import argparse
import json
from pathlib import Path, PurePosixPath
import sys
import zipfile

from windows_audio_exports import inspect_audio_dll


DLL_PATH = Path("YARG_Data/Plugins/x86_64/yarg_audio.dll")
MAX_DLL_BYTES = 32 * 1024 * 1024


def verify(source, player=None, archive=None):
    report = inspect_audio_dll(source.read_bytes())

    def compare(data, label):
        actual = inspect_audio_dll(data)
        if actual["sha256"] != report["sha256"]:
            raise ValueError(f"{label} audio DLL does not match source")

    if player is not None:
        compare((player / DLL_PATH).read_bytes(), "player")
        report["player_verified"] = True
    if archive is not None:
        with zipfile.ZipFile(archive) as contents:
            matches = [entry for entry in contents.infolist()
                       if PurePosixPath(entry.filename).name.casefold() == "yarg_audio.dll"]
            if len(matches) != 1:
                raise ValueError("archive must contain exactly one yarg_audio.dll")
            entry = matches[0]
            if tuple(part.casefold() for part in PurePosixPath(entry.filename).parts[-4:]) != (
                    "yarg_data", "plugins", "x86_64", "yarg_audio.dll"):
                raise ValueError("archive audio DLL is outside the Windows plugin directory")
            if entry.file_size > MAX_DLL_BYTES:
                raise ValueError("archive audio DLL exceeds size limit")
            compare(contents.read(entry), "archive")
        report["archive_verified"] = True
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--player", type=Path)
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    try:
        report = verify(args.source, args.player, args.archive)
        text = json.dumps(report, indent=2) + "\n"
        if args.report is not None:
            args.report.write_text(text)
        print(text, end="")
    except (OSError, ValueError, zipfile.BadZipFile) as error:
        parser.exit(1, f"Windows audio validation failed: {error}\n")


if __name__ == "__main__":
    main()
