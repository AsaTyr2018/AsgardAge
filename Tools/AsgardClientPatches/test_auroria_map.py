"""Asset-free tests for PE guards, one-byte navigation fix and recovery."""
import json
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import patch

import open_auroria_map as gate


def fixture(name):
    site = gate.SITES[name]
    section = site - 0x1000
    data = bytearray(0x4400)
    data[:2] = b"MZ"
    struct.pack_into("<I", data, 0x3C, 0x80)
    data[0x80:0x84] = b"PE\0\0"
    struct.pack_into("<HH", data, 0x84, 0x8664, 1)
    struct.pack_into("<H", data, 0x94, 0xF0)
    struct.pack_into("<H", data, 0x98, 0x20B)
    struct.pack_into("<Q", data, 0xB0, 0x39000000)
    struct.pack_into("<IIII", data, 0x190, 0x4000, section, 0x4000, 0x400)
    offset = 0x1400
    data[offset - 15:offset - 4] = bytes.fromhex("83f8017535418b53043b15")
    struct.pack_into("<i", data, offset - 4, 0x1100)
    data[offset:offset + 2] = b"\x75\x29"
    data[offset + 2:offset + 13] = bytes.fromhex("c744242806000000488b05")
    struct.pack_into("<i", data, offset + 13, 0x1000 - 17)
    data[offset + 17:offset + 22] = bytes.fromhex("4889442430")
    data[offset + 43:offset + 46] = bytes.fromhex("83f803")
    struct.pack_into("<I", data, 0x2500, 5)
    struct.pack_into("<Q", data, 0x2400, 0x39000000 + section + 0x2200)
    data[0x2600:0x2600 + len(gate.NOTICE)] = gate.NOTICE
    return bytes(data)


class AuroriaTests(unittest.TestCase):
    def test_only_one_byte_and_same_branch_target(self):
        for name in gate.SITES:
            original = fixture(name)
            changed, record = gate.plan(name, original)
            offset = record["offset"]
            self.assertEqual(len(original), len(changed))
            self.assertEqual([i for i, (a, b) in enumerate(zip(original, changed)) if a != b], [offset])
            self.assertEqual(changed[offset:offset + 2], b"\xeb\x29")
            self.assertEqual(offset + 2 + changed[offset + 1], offset + 43)

    def test_unknown_version_wrong_continent_and_wrong_notice_rejected(self):
        original = fixture("x2game.dll")
        for offset in (0x84, 0x1400 - 15, 0x1400, 0x1401, 0x2500, 0x2600):
            data = bytearray(original)
            data[offset] ^= 1
            with self.assertRaises(ValueError):
                gate.plan("x2game.dll", bytes(data))

    @patch.object(gate, "require_closed")
    def test_apply_and_partial_recovery(self, closed):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            originals = {name: fixture(name) for name in gate.SITES}
            for name, data in originals.items():
                (root / name).write_bytes(data)
            journal = root / "rollback.json"
            gate.apply(root, journal, dry_run=True)
            self.assertFalse(journal.exists())
            gate.apply(root, journal)
            self.assertEqual(len(json.loads(journal.read_text())["libraries"]), 2)
            with self.assertRaises(ValueError):
                gate.apply(root, journal)
            # One file already restored, as after interrupted recovery.
            (root / "x2game.dll").write_bytes(originals["x2game.dll"])
            gate.restore(root, journal)
            gate.restore(root, journal)
            for name, data in originals.items():
                self.assertEqual((root / name).read_bytes(), data)

    @patch.object(gate, "require_closed")
    def test_all_files_preflight_before_any_write(self, closed):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            original = fixture("x2game.dll")
            (root / "x2game.dll").write_bytes(original)
            (root / "x2game-dev.dll").write_bytes(b"unknown")
            with self.assertRaises(ValueError):
                gate.apply(root, root / "rollback.json")
            self.assertEqual((root / "x2game.dll").read_bytes(), original)
            self.assertFalse((root / "rollback.json").exists())

    @patch.object(gate, "require_closed")
    def test_failed_second_write_rolls_back_first(self, closed):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            originals = {name: fixture(name) for name in gate.SITES}
            for name, data in originals.items():
                (root / name).write_bytes(data)
            write = gate.write_byte
            calls = 0
            def failing_write(*args):
                nonlocal calls
                calls += 1
                if calls == 2:
                    raise OSError("simulated write failure")
                write(*args)
            with patch.object(gate, "write_byte", side_effect=failing_write):
                with self.assertRaises(OSError):
                    gate.apply(root, root / "rollback.json")
            for name, data in originals.items():
                self.assertEqual((root / name).read_bytes(), data)

    @patch.object(gate, "require_closed")
    def test_rollback_refuses_unrelated_changes(self, closed):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for name in gate.SITES:
                (root / name).write_bytes(fixture(name))
            journal = root / "rollback.json"
            gate.apply(root, journal)
            path = root / "x2game-dev.dll"
            data = bytearray(path.read_bytes())
            data[-1] ^= 1
            path.write_bytes(data)
            with self.assertRaises(ValueError):
                gate.restore(root, journal)
            # Preflight refuses before restoring the other file.
            self.assertEqual((root / "x2game.dll").read_bytes()[0x1400], 0xEB)


if __name__ == "__main__":
    unittest.main()
