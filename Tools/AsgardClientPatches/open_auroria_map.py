"""Remove the matching CN 10.0.2.13 Auroria map-navigation gate.

No game assets are distributed. A tiny hash-locked rollback journal records the
original byte; every other byte of the user's existing DLL remains unchanged.
"""
import argparse
import ctypes
import hashlib
import json
import os
from pathlib import Path
import struct

SITES = {"x2game.dll": 0x5960D4, "x2game-dev.dll": 0x694DA4}
NOTICE = "\u672a\u5f00\u653e\uff0c\u656c\u8bf7\u671f\u5f85!".encode("utf-8") + b"\0"


def sha(data):
    return hashlib.sha256(data).hexdigest()


class Image:
    def __init__(self, data):
        self.data = data
        if data[:2] != b"MZ":
            raise ValueError("Not a PE image")
        pe = struct.unpack_from("<I", data, 0x3C)[0]
        if data[pe:pe + 4] != b"PE\0\0":
            raise ValueError("Invalid PE signature")
        machine, count = struct.unpack_from("<HH", data, pe + 4)
        optional_size = struct.unpack_from("<H", data, pe + 20)[0]
        optional = pe + 24
        if machine != 0x8664 or struct.unpack_from("<H", data, optional)[0] != 0x20B:
            raise ValueError("Expected an AMD64 PE32+ client")
        self.base = struct.unpack_from("<Q", data, optional + 24)[0]
        self.sections = []
        for i in range(count):
            entry = optional + optional_size + i * 40
            _, rva, size, offset = struct.unpack_from("<IIII", data, entry + 8)
            self.sections.append((rva, size, offset))

    def offset(self, rva):
        for start, size, offset in self.sections:
            if start <= rva < start + size:
                result = offset + rva - start
                if result < len(self.data):
                    return result
        raise ValueError("RVA outside image data")


def plan(name, data):
    if name not in SITES:
        raise ValueError("Unsupported client library")
    image = Image(data)
    site = SITES[name]
    offset = image.offset(site)
    # WorldGroup type 1, selected target ID, RIP-relative compare, short JNE.
    if (data[offset - 15:offset - 4] != bytes.fromhex("83f8017535418b53043b15")
            or data[offset:offset + 2] != b"\x75\x29"
            or data[offset + 2:offset + 13] != bytes.fromhex("c744242806000000488b05")
            or data[offset + 17:offset + 22] != bytes.fromhex("4889442430")
            or data[offset + 43:offset + 46] != bytes.fromhex("83f803")):
        raise ValueError("Unknown map-navigation instructions; no changes made")
    global_rva = site + struct.unpack_from("<i", data, offset - 4)[0]
    if struct.unpack_from("<I", data, image.offset(global_rva))[0] != 5:
        raise ValueError("Map gate does not reference Auroria (ID 5)")
    pointer_rva = site + 17 + struct.unpack_from("<i", data, offset + 13)[0]
    pointer = struct.unpack_from("<Q", data, image.offset(pointer_rva))[0]
    notice_offset = image.offset(pointer - image.base)
    if data[notice_offset:notice_offset + len(NOTICE)] != NOTICE:
        raise ValueError("Map gate notice does not match the supported CN client")
    patched = data[:offset] + b"\xeb" + data[offset + 1:]
    return patched, {"file": name, "offset": offset, "rva": site,
                     "before": "75", "after": "eb", "size": len(data),
                     "originalSha256": sha(data), "patchedSha256": sha(patched)}


def require_closed():
    if os.name == "nt":
        from ctypes import wintypes
        class ProcessEntry(ctypes.Structure):
            _fields_ = [("size", wintypes.DWORD), ("usage", wintypes.DWORD),
                        ("pid", wintypes.DWORD), ("heap", ctypes.c_size_t),
                        ("module", wintypes.DWORD), ("threads", wintypes.DWORD),
                        ("parent", wintypes.DWORD), ("priority", wintypes.LONG),
                        ("flags", wintypes.DWORD), ("exe", wintypes.WCHAR * 260)]
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.CreateToolhelp32Snapshot.argtypes = [wintypes.DWORD, wintypes.DWORD]
        kernel.CreateToolhelp32Snapshot.restype = wintypes.HANDLE
        for name in ("Process32FirstW", "Process32NextW"):
            method = getattr(kernel, name)
            method.argtypes = [wintypes.HANDLE, ctypes.POINTER(ProcessEntry)]
            method.restype = wintypes.BOOL
        kernel.CloseHandle.argtypes = [wintypes.HANDLE]
        handle = kernel.CreateToolhelp32Snapshot(2, 0)
        if handle == ctypes.c_void_p(-1).value:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            entry = ProcessEntry()
            entry.size = ctypes.sizeof(entry)
            found = kernel.Process32FirstW(handle, ctypes.byref(entry))
            if not found:
                raise ctypes.WinError(ctypes.get_last_error())
            while found:
                if entry.exe.lower() in ("archeage.exe", "archeage-dev.exe"):
                    raise RuntimeError("Close the game client before changing its DLLs")
                found = kernel.Process32NextW(handle, ctypes.byref(entry))
            if ctypes.get_last_error() != 18:  # ERROR_NO_MORE_FILES
                raise ctypes.WinError(ctypes.get_last_error())
        finally:
            kernel.CloseHandle(handle)


def write_byte(path, offset, expected, replacement):
    with path.open("r+b") as stream:
        stream.seek(offset)
        if stream.read(1) != expected:
            raise RuntimeError("Library changed after preflight")
        stream.seek(offset)
        stream.write(replacement)
        stream.flush()
        os.fsync(stream.fileno())


def apply(directory, journal, dry_run=False):
    require_closed()
    if journal.exists():
        raise ValueError("Rollback journal already exists; refusing to overwrite it")
    prepared = [plan(name, (directory / name).read_bytes())[1] for name in SITES]
    if dry_run:
        return prepared
    # Persist recovery information before touching either library.
    with journal.open("x", encoding="utf-8") as stream:
        json.dump({"format": 1, "libraries": prepared}, stream, indent=2)
        stream.flush()
        os.fsync(stream.fileno())
    changed = []
    try:
        require_closed()
        for entry in prepared:
            path = directory / entry["file"]
            if sha(path.read_bytes()) != entry["originalSha256"]:
                raise RuntimeError("Library changed after preflight")
            changed.append(entry)
            write_byte(path, entry["offset"], b"\x75", b"\xeb")
            if sha(path.read_bytes()) != entry["patchedSha256"]:
                raise RuntimeError("Patched library readback failed")
    except Exception:
        for entry in reversed(changed):
            path = directory / entry["file"]
            digest = sha(path.read_bytes())
            if digest == entry["patchedSha256"]:
                write_byte(path, entry["offset"], b"\xeb", b"\x75")
            elif digest != entry["originalSha256"]:
                raise RuntimeError("Library changed unexpectedly; use rollback journal for recovery")
        raise
    return prepared


def restore(directory, journal):
    require_closed()
    document = json.loads(journal.read_text(encoding="utf-8"))
    entries = document["libraries"]
    if document["format"] != 1 or {x["file"] for x in entries} != set(SITES) or len(entries) != 2:
        raise ValueError("Invalid rollback journal")
    pending = []
    for entry in entries:
        data = (directory / entry["file"]).read_bytes()
        if sha(data) == entry["originalSha256"]:
            # Validate an already restored original as well.
            if plan(entry["file"], data)[1] != entry:
                raise ValueError("Invalid original-library record")
            continue
        if sha(data) != entry["patchedSha256"]:
            raise ValueError("Library changed since installation; refusing rollback")
        offset = entry["offset"]
        original = data[:offset] + b"\x75" + data[offset + 1:]
        if plan(entry["file"], original)[1] != entry:
            raise ValueError("Invalid rollback record")
        pending.append(entry)
    require_closed()
    for entry in pending:
        path = directory / entry["file"]
        if sha(path.read_bytes()) != entry["patchedSha256"]:
            raise RuntimeError("Library changed after rollback preflight")
        write_byte(path, entry["offset"], b"\xeb", b"\x75")
        if sha(path.read_bytes()) != entry["originalSha256"]:
            raise RuntimeError("Restored library readback failed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bin64", type=Path)
    parser.add_argument("journal", type=Path)
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--restore", action="store_true")
    args = parser.parse_args()
    if args.restore:
        if args.dry_run:
            parser.error("--restore and --dry-run cannot be combined")
        restore(args.bin64, args.journal)
        print("Original client libraries verified and restored")
    else:
        print(json.dumps(apply(args.bin64, args.journal, args.dry_run), indent=2))
