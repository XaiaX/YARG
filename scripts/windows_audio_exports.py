"""Validate the Windows native audio ABI without loading a foreign library."""

import hashlib
import struct


REQUIRED_EXPORTS = ("yarg_read_ahead_stream_try_get_position_snapshot",)


def inspect_audio_dll(data):
    try:
        exports = _read_exports(data)
    except (IndexError, struct.error, UnicodeError, ValueError) as error:
        raise ValueError(f"invalid PE audio DLL: {error}") from error
    missing = sorted(set(REQUIRED_EXPORTS) - exports.keys())
    if missing:
        raise ValueError("missing required export: " + ", ".join(missing))
    for name in REQUIRED_EXPORTS:
        if exports[name]:
            raise ValueError(f"required audio export is forwarded: {name}")
    return {"sha256": hashlib.sha256(data).hexdigest(), "machine": "AMD64",
            "required_exports": list(REQUIRED_EXPORTS)}


def _read_exports(data):
    def u16(offset):
        return struct.unpack_from("<H", data, offset)[0]

    def u32(offset):
        return struct.unpack_from("<I", data, offset)[0]

    if data[:2] != b"MZ":
        raise ValueError("missing DOS signature")
    pe = u32(0x3c)
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("missing PE signature")
    if u16(pe + 4) != 0x8664:
        raise ValueError("expected AMD64 machine")
    if not u16(pe + 22) & 0x2000:
        raise ValueError("expected a DLL")
    optional = pe + 24
    optional_size = u16(pe + 20)
    if optional_size < 120 or u16(optional) != 0x20b or u32(optional + 108) < 1:
        raise ValueError("expected PE32+ with an export directory")
    export_rva, export_size = struct.unpack_from("<II", data, optional + 112)
    if export_size < 40:
        raise ValueError("missing export directory")
    sections = []
    for index in range(u16(pe + 6)):
        header = optional + optional_size + index * 40
        _, address, size, start = struct.unpack_from("<IIII", data, header + 8)
        if start + size > len(data):
            raise ValueError("truncated section")
        sections.append((address, size, start))

    def offset(rva, size):
        for address, length, start in sections:
            if address <= rva and rva + size <= address + length:
                return start + rva - address
        raise ValueError("unmapped export address")

    directory = offset(export_rva, export_size)
    function_count = u32(directory + 20)
    name_count = u32(directory + 24)
    functions = offset(u32(directory + 28), function_count * 4)
    names = offset(u32(directory + 32), name_count * 4)
    ordinals = offset(u32(directory + 36), name_count * 2)
    exports = {}
    for index in range(name_count):
        name_rva = u32(names + index * 4)
        name_start = offset(name_rva, 1)
        name_end = data.index(b"\0", name_start)
        offset(name_rva, name_end - name_start + 1)
        name = data[name_start:name_end].decode("ascii")
        ordinal = u16(ordinals + index * 2)
        if ordinal >= function_count:
            raise ValueError("invalid export ordinal")
        function_rva = u32(functions + ordinal * 4)
        if not function_rva:
            continue
        offset(function_rva, 1)
        exports[name] = export_rva <= function_rva < export_rva + export_size
    return exports
