"""Asset-free integration tests for splash install, rejection and rollback.

Usage: python test_splash_archive.py <built-AsgardClientPatches.dll>
Run with the game closed. Temporary archives are removed after the test.
"""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def run(tool, *args, failure=None):
    result = subprocess.run(["dotnet", str(tool), *map(str, args)], capture_output=True, text=True)
    if failure:
        assert result.returncode != 0 and failure in result.stderr, result.stderr
    else:
        assert result.returncode == 0, result.stderr


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def test(tool):
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        fixture = root / "fixture"
        run(tool, "--selftest-splash", fixture)
        archive = fixture / "game_pak"
        reverse = json.loads((fixture / "backup/restore.json").read_text())
        original_digest = reverse[0]["PatchedSha256"].lower()
        current_digest = reverse[0]["OriginalSha256"].lower()
        archive_digest = digest(archive)
        bad = bytearray((fixture / "backup/0.original.alb").read_bytes())
        bad[12] ^= 1  # Incorrect height but same payload length.
        (root / "invalid.dds").write_bytes(bad)
        record = dict(reverse[0], File="invalid.dds", PatchedSha256=hashlib.sha256(bad).hexdigest())
        manifest = root / "manifest.json"
        manifest.write_text(json.dumps([record]))
        run(tool, "--splash", archive, manifest, root / "bad-format-backup", failure="Unsupported splash texture format")
        assert digest(archive) == archive_digest
        assert not (root / "bad-format-backup").exists()
        record["Entry"] = "game/unrelated.dds"
        manifest.write_text(json.dumps([record]))
        run(tool, "--splash", archive, manifest, root / "bad-path-backup", failure="Entry not allowed")
        assert digest(archive) == archive_digest
        assert not (root / "bad-path-backup").exists()
        run(tool, "--splash", archive, fixture / "backup/restore.json", root / "reverse-backup")
        requests = root / "export.json"
        entry = reverse[0]["Entry"]
        requests.write_text(json.dumps([entry, "game/unchanged"]))
        run(tool, "--export", archive, requests, root / "readback")
        assert digest(root / "readback" / entry) == original_digest
        assert original_digest != current_digest
        assert (root / "readback/game/unchanged").read_bytes() == bytes([9, 8, 7])
    print("Splash install/readback, invalid-format rejection, path restriction and rollback passed")


if __name__ == "__main__":
    test(Path(sys.argv[1]).resolve())
