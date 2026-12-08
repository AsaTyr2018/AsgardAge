"""Convert approved artwork to the matching client's legacy BC1 splash texture.

Requires Microsoft's portable DirectXTex texconv (not distributed here).
"""
import argparse
import hashlib
import json
from pathlib import Path
import struct
import subprocess

ENTRY = "game/ui/login_stage/background/game_grade.dds"


def validate(data):
    if (len(data) != 1536576 or data[:4] != b"DDS " or data[84:88] != b"DXT1"
            or struct.unpack_from("<I", data, 4)[0] != 124
            or struct.unpack_from("<I", data, 12)[0] != 1200
            or struct.unpack_from("<I", data, 16)[0] != 1920
            or struct.unpack_from("<I", data, 28)[0] != 11):
        raise ValueError("Expected legacy 1920x1200 DXT1 with eleven mip levels")


def prepare(original, artwork, texconv, output):
    source = original.read_bytes()
    validate(source)
    if artwork.suffix.lower() != ".png":
        raise ValueError("Provide the approved PNG artwork")
    output.mkdir(exist_ok=False)
    subprocess.run([str(texconv.resolve()), "-nologo", "-f", "BC1_UNORM", "-dx9",
                    "-w", "1920", "-h", "1200", "-m", "11", "-ft", "dds",
                    "-o", str(output.resolve()), str(artwork.resolve())], check=True)
    converted = output / (artwork.stem + ".dds")
    changed = converted.read_bytes()
    validate(changed)
    digest = lambda data: hashlib.sha256(data).hexdigest()
    manifest = [{"Entry": ENTRY, "OriginalSha256": digest(source),
                 "PatchedSha256": digest(changed), "File": converted.name}]
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    report = {"artworkSha256": digest(artwork.read_bytes()), "texconvSha256": digest(texconv.read_bytes()),
              "entry": ENTRY, "width": 1920, "height": 1200, "format": "DXT1", "mipLevels": 11,
              "originalSha256": digest(source), "patchedSha256": digest(changed)}
    (output / "report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original_dds", type=Path)
    parser.add_argument("approved_png", type=Path)
    parser.add_argument("texconv", type=Path)
    parser.add_argument("new_output", type=Path)
    args = parser.parse_args()
    print(json.dumps(prepare(args.original_dds, args.approved_png, args.texconv, args.new_output), indent=2))
