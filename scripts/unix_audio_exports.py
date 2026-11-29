"""Inspect the loader-visible audio ABI in ELF and universal Mach-O bytes."""

import hashlib
import struct


REQUIRED_EXPORTS = ("yarg_read_ahead_stream_try_get_position_snapshot",)
MAC_ARCHITECTURES = {0x01000007: "x86_64", 0x0100000c: "arm64"}


def inspect_unix_audio(data, platform):
    try:
        if platform == "macos":
            architectures = _macho_exports(data)
        elif platform == "linux":
            architectures = {"x86_64": _elf_exports(data)}
        else:
            raise ValueError(f"unsupported platform: {platform}")
    except (IndexError, struct.error, UnicodeError, ValueError) as error:
        raise ValueError(f"invalid {platform} audio library: {error}") from error
    for architecture, exports in architectures.items():
        missing = sorted(set(REQUIRED_EXPORTS) - exports)
        if missing:
            raise ValueError(f"{platform} {architecture}: missing required export: {', '.join(missing)}")
    return {"sha256": hashlib.sha256(data).hexdigest(),
            "architectures": list(architectures), "required_exports": list(REQUIRED_EXPORTS)}


def _bounded(data, offset, length):
    if offset < 0 or length < 0 or offset + length > len(data):
        raise ValueError("truncated or unmapped binary data")
    return data[offset:offset + length]


def _macho_exports(data):
    magic, count = struct.unpack_from(">II", data)
    if magic not in (0xcafebabe, 0xcafebabf) or count != 2:
        raise ValueError("expected a universal library with x86_64 and arm64 architectures")
    entry_size = 20 if magic == 0xcafebabe else 32
    _bounded(data, 8, count * entry_size)
    architectures = {}
    ranges = []
    for index in range(count):
        entry = 8 + index * entry_size
        if entry_size == 20:
            cpu, _, offset, size, _ = struct.unpack_from(">5I", data, entry)
        else:
            cpu, _, offset, size, _, _ = struct.unpack_from(">IIQQII", data, entry)
        if cpu not in MAC_ARCHITECTURES or MAC_ARCHITECTURES[cpu] in architectures:
            raise ValueError("unexpected or duplicate Mach-O architecture")
        if offset < 8 + count * entry_size or any(offset < end and start < offset + size for start, end in ranges):
            raise ValueError("overlapping Mach-O slices")
        ranges.append((offset, offset + size))
        architecture = MAC_ARCHITECTURES[cpu]
        architectures[architecture] = _macho_slice_exports(_bounded(data, offset, size), cpu)
    return architectures


def _macho_slice_exports(data, expected_cpu):
    magic, cpu, _, filetype, commands, command_bytes, _, _ = struct.unpack_from("<8I", data)
    if magic != 0xfeedfacf or cpu != expected_cpu or filetype != 6:
        raise ValueError("invalid 64-bit Mach-O dylib architecture")
    _bounded(data, 32, command_bytes)
    cursor = 32
    tries = []
    for _ in range(commands):
        command, size = struct.unpack_from("<II", data, cursor)
        if size < 8 or cursor + size > 32 + command_bytes:
            raise ValueError("invalid Mach-O load command")
        if command in (0x22, 0x80000022):
            if size < 48:
                raise ValueError("truncated dyld info command")
            offset, length = struct.unpack_from("<II", data, cursor + 40)
            if length:
                tries.append(_bounded(data, offset, length))
        elif command == 0x80000033:
            if size < 16:
                raise ValueError("truncated exports trie command")
            offset, length = struct.unpack_from("<II", data, cursor + 8)
            tries.append(_bounded(data, offset, length))
        cursor += size
    if cursor != 32 + command_bytes or len(tries) != 1:
        raise ValueError("expected one dyld export trie")
    return _dyld_exports(tries[0])


def _dyld_exports(data):
    def uleb(cursor):
        value = 0
        for shift in range(0, 70, 7):
            byte = _bounded(data, cursor, 1)[0]
            cursor += 1
            value |= (byte & 0x7f) << shift
            if not byte & 0x80:
                return value, cursor
        raise ValueError("invalid dyld integer")

    exports = set()
    pending = [(0, "", frozenset())]
    visited = 0
    while pending:
        offset, prefix, ancestors = pending.pop()
        if offset in ancestors or visited > len(data) * 4:
            raise ValueError("cyclic dyld export trie")
        visited += 1
        terminal_size, cursor = uleb(offset)
        terminal_end = cursor + terminal_size
        _bounded(data, cursor, terminal_size + 1)
        if terminal_size and prefix.startswith("_") and prefix[1:] in REQUIRED_EXPORTS:
            flags, address_cursor = uleb(cursor)
            if flags & 8:
                raise ValueError("required function is a dyld reexport")
            address, address_cursor = uleb(address_cursor)
            if address_cursor > terminal_end or flags & 3 or address == 0:
                raise ValueError("required function has an invalid dyld export")
            exports.add(prefix[1:])
        children = data[terminal_end]
        cursor = terminal_end + 1
        for _ in range(children):
            end = data.index(b"\0", cursor)
            edge = data[cursor:end].decode("ascii")
            child_offset, cursor = uleb(end + 1)
            pending.append((child_offset, prefix + edge, ancestors | {offset}))
    return exports


def _elf_exports(data):
    if data[:7] != b"\x7fELF\x02\x01\x01":
        raise ValueError("expected a little-endian ELF64 library")
    header = struct.unpack_from("<16sHHIQQQIHHHHHH", data)
    if header[1] != 3 or header[2] != 62:
        raise ValueError("expected an x86_64 shared library")
    section_offset, entry_size, section_count = header[6], header[11], header[12]
    if entry_size != 64 or section_count == 0:
        raise ValueError("expected ELF section headers")
    _bounded(data, section_offset, section_count * entry_size)
    sections = [struct.unpack_from("<IIQQQQIIQQ", data, section_offset + index * entry_size)
                for index in range(section_count)]
    exports = set()
    for section in sections:
        if section[1] != 11:
            continue
        offset, size, string_index, symbol_size = section[4], section[5], section[6], section[9]
        if symbol_size != 24 or size % symbol_size or string_index >= len(sections):
            raise ValueError("invalid ELF dynamic symbol table")
        strings = sections[string_index]
        if strings[1] != 3:
            raise ValueError("invalid ELF dynamic string table")
        names = _bounded(data, strings[4], strings[5])
        _bounded(data, offset, size)
        for cursor in range(offset, offset + size, symbol_size):
            name, info, visibility, defined_section, _, _ = struct.unpack_from("<IBBHQQ", data, cursor)
            if defined_section and info >> 4 in (1, 2) and info & 15 == 2 and visibility & 3 in (0, 3):
                _bounded(names, name, 1)
                end = names.index(b"\0", name)
                exports.add(names[name:end].decode("ascii"))
    return exports
