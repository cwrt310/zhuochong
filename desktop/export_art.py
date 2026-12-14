"""Export the approved smooth preview to WPF-readable transparent animation strips."""
import argparse
import base64
import io
import json
import math
import re
from pathlib import Path

from PIL import Image


def body_motion(frame, motion, data, time):
    width, height = frame.size
    result = frame.copy()
    if motion.get("bodyLean"):
        lean = data["lean"]
        phase = max(0, min(1, (time - lean["start"]) / lean["ease"],
                           (lean["end"] - time) / lean["ease"]))
        angle = -math.degrees(lean["angle"]) * phase**2 * (3 - 2 * phase)
        if not angle:
            return frame
        stops = lean["stops"]
        for (top, a), (bottom, b) in zip(stops, stops[1:]):
            box = (0, top, width, bottom)
            rotated = frame.rotate(angle * (a + b) / 2, Image.Resampling.BICUBIC,
                                   center=tuple(lean["pivot"]))
            result.paste(rotated.crop(box), box)
    elif motion.get("bodyBob"):
        bob = data["bob"]
        shift = bob["amplitude"] * math.sin(2 * math.pi * time / bob["period"])
        for (top, a), (bottom, b) in zip(bob["stops"], bob["stops"][1:]):
            band = frame.transform((width, bottom - top), Image.Transform.EXTENT,
                                   (0, top - shift * a, width, bottom - shift * b),
                                   Image.Resampling.BICUBIC)
            result.paste(band, (0, top))
    return result


def export(preview, target):
    html = preview.read_text(encoding="utf-8")
    data = json.loads(re.search(r'<script type="application/json" data-motion>(.*?)</script>', html, re.S)[1])
    atlas = Image.open(io.BytesIO(base64.b64decode(data["image"].split(",", 1)[1]))).convert("RGBA")
    tiles = [atlas.crop((x, y, x + w, y + h)) for x, y, w, h in data["rects"]]
    width, height = data["size"]
    target.mkdir(parents=True, exist_ok=True)
    icon = Image.new("RGBA", (96, 96))
    icon.paste(tiles[data["motions"]["idle"]["base"]], ((96 - width) // 2, 0))
    icon.save(target / "xiaoba.ico", sizes=[(16, 16), (32, 32), (48, 48), (64, 64)])
    catalog = []
    for name, motion in data["motions"].items():
        samples = motion["samples"]
        unique = {}
        indices = []
        for i, (patch, x, y, offset) in enumerate(samples):
            frame = Image.new("RGBA", (width, height))
            frame.paste(tiles[motion["base"]], (0, offset))
            if patch >= 0:
                frame.paste(tiles[patch], (x, y + offset))
            frame = body_motion(frame, motion, data, i * data["step"])
            indices.append(unique.setdefault(frame.tobytes(), len(unique)))
        sheet = Image.new("RGBA", (width * 12, math.ceil(len(unique) / 12) * height))
        for pixels, index in unique.items():
            frame = Image.frombytes("RGBA", (width, height), pixels)
            sheet.paste(frame, (index % 12 * width, index // 12 * height))
        sheet.save(target / (name + ".png"), optimize=True)
        catalog.append(f"{name} {len(samples)} {width} {height} 12 {data['step']} "
                       + ",".join(map(str, indices)))
    (target / "animations.txt").write_text("\n".join(catalog) + "\n", encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("preview", type=Path)
    args = parser.parse_args()
    export(args.preview, Path(__file__).with_name("art"))
