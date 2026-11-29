#!/usr/bin/env python3
"""Validate native audio in a source tree, built player, and actual archive."""

import argparse
import json
from pathlib import Path, PurePosixPath
import sys
import tarfile
import zipfile

from unix_audio_exports import inspect_unix_audio


PLUGIN_PATHS = {"macos": "YARG.app/Contents/PlugIns/libyarg_audio.dylib",
                "linux": "YARG_Data/Plugins/libyarg_audio.so"}
MAX_LIBRARY_BYTES = 32 * 1024 * 1024


def archive_library(path, platform):
    expected = PurePosixPath(PLUGIN_PATHS[platform])
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            matches = [entry for entry in archive.infolist()
                       if PurePosixPath(entry.filename).name == expected.name]
            if len(matches) != 1:
                raise ValueError("archive must contain exactly one native audio library")
            entry = matches[0]
            validate_member(entry.filename, entry.file_size, expected)
            if (entry.external_attr >> 16) & 0o170000 == 0o120000:
                raise ValueError("archived audio library must not be a symlink")
            return archive.read(entry)
    matches = []
    with tarfile.open(path, "r|*") as archive:
        for entry in archive:
            if PurePosixPath(entry.name).name == expected.name:
                validate_member(entry.name, entry.size, expected)
                if not entry.isfile():
                    raise ValueError("archived audio library must be a regular file")
                matches.append(archive.extractfile(entry).read())
    if len(matches) != 1:
        raise ValueError("archive must contain exactly one native audio library")
    return matches[0]


def validate_member(name, size, expected):
    parts = PurePosixPath(name).parts
    if (PurePosixPath(name).is_absolute() or ".." in parts
            or parts[-len(expected.parts):] != expected.parts):
        raise ValueError("archive audio library is outside the expected plugin directory")
    if size > MAX_LIBRARY_BYTES:
        raise ValueError("archive audio library exceeds size limit")


def verify(platform, source, player=None, archive=None):
    report = inspect_unix_audio(source.read_bytes(), platform)

    def compare(data, label):
        actual = inspect_unix_audio(data, platform)
        if actual["sha256"] != report["sha256"]:
            raise ValueError(f"{label} audio library does not match source")

    if player is not None:
        compare((player / PLUGIN_PATHS[platform]).read_bytes(), "player")
        report["player_verified"] = True
    if archive is not None:
        compare(archive_library(archive, platform), "archive")
        report["archive_verified"] = True
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--platform", choices=PLUGIN_PATHS, required=True)
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--player", type=Path)
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    try:
        report = verify(args.platform, args.source, args.player, args.archive)
        text = json.dumps(report, indent=2) + "\n"
        if args.report is not None:
            args.report.write_text(text)
        print(text, end="")
    except (OSError, ValueError, tarfile.TarError, zipfile.BadZipFile) as error:
        parser.exit(1, f"Unix audio validation failed: {error}\n")


if __name__ == "__main__":
    main()
