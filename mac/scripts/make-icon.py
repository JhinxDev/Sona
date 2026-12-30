#!/usr/bin/env python3
"""Draws the Mac app icon into the asset catalog: five white bars on a near black rounded square.

The bars are the ones of tools/create-icon.py, placed on Apple's icon grid: an 824 point body
in a 1024 point canvas with a soft shadow. Needs Pillow. Run it from anywhere:

    python mac/scripts/make-icon.py
"""

import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

ICONS = Path(__file__).resolve().parent.parent / "Sona/Resources/Assets.xcassets/AppIcon.appiconset"
DARK = (23, 23, 23, 255)  # #171717
WHITE = (255, 255, 255, 255)

# x, y, width and height of the bars on the 32 unit grid of tools/create-icon.py.
BARS = [(4, 10, 4, 12), (9, 6, 4, 20), (14, 2, 4, 28), (19, 6, 4, 20), (24, 10, 4, 12)]

# At 16 and 32 pixels the shapes are placed on whole pixels, or the bars would run together.
SNAPPED = {
    16: {"body": (1, 1, 15, 15), "bars": [(x, 8 - h / 2, 1, h) for x, h in zip((3, 5, 7, 9, 11), (4, 6, 10, 6, 4))]},
    32: {"body": (3, 3, 29, 29), "bars": [(x, 16 - h / 2, 2, h) for x, h in zip((7, 11, 15, 19, 23), (8, 12, 18, 12, 8))]},
}


def geometry(size):
    """The body and the bars in pixels for an icon of this size."""
    if size in SNAPPED:
        return SNAPPED[size]["body"], SNAPPED[size]["bars"]
    point = size / 1024
    body = (100 * point, 100 * point, 924 * point, 924 * point)
    # The bars are 28 units tall. On a Mac they take 62 % of the body, like the marks of other apps.
    unit = 824 * 0.62 / 28
    bars = [
        ((512 + (x - 16) * unit) * point, (512 + (y - 16) * unit) * point, w * unit * point, h * unit * point)
        for x, y, w, h in BARS
    ]
    return body, bars


def rounded_square(box, steps=64):
    """The outline of a square with smooth corners, like the ones macOS uses."""
    left, top, right, bottom = box
    width = right - left
    extent = width * 237 / 824  # how far a corner reaches along each side
    power = 2 / 2.67
    curve = []
    for step in range(steps + 1):
        angle = math.pi / 2 * step / steps
        curve.append((extent * (1 - math.cos(angle) ** power), extent * (1 - math.sin(angle) ** power)))
    # curve runs from the side (0, extent) to the top (extent, 0) of a top left corner.
    return (
        [(left + x, top + y) for x, y in curve]
        + [(right - x, top + y) for x, y in reversed(curve)]
        + [(right - x, bottom - y) for x, y in curve]
        + [(left + x, bottom - y) for x, y in reversed(curve)]
    )


def draw(size):
    scale = max(4, 2048 // size)
    big = size * scale
    body, bars = geometry(size)
    outline = [(x * scale, y * scale) for x, y in rounded_square(body)]

    shadow = Image.new("L", (big, big), 0)
    ImageDraw.Draw(shadow).polygon([(x, y + 12 * big / 1024) for x, y in outline], fill=82)
    shadow = shadow.filter(ImageFilter.GaussianBlur(14 * big / 1024))
    icon = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    icon.putalpha(shadow)

    face = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    pen = ImageDraw.Draw(face)
    pen.polygon(outline, fill=DARK)
    for x, y, width, height in bars:
        pen.rounded_rectangle(
            (x * scale, y * scale, (x + width) * scale - 1, (y + height) * scale - 1),
            radius=width * scale / 2, fill=WHITE)
    icon.alpha_composite(face)
    return icon.resize((size, size), Image.Resampling.LANCZOS)


def main():
    ICONS.mkdir(parents=True, exist_ok=True)
    images = []
    for points in (16, 32, 128, 256, 512):
        for factor in (1, 2):
            name = f"icon_{points}x{points}{'@2x' if factor == 2 else ''}.png"
            draw(points * factor).save(ICONS / name, optimize=True)
            images.append({"filename": name, "idiom": "mac", "scale": f"{factor}x", "size": f"{points}x{points}"})
    contents = {"images": images, "info": {"author": "xcode", "version": 1}}
    (ICONS / "Contents.json").write_text(json.dumps(contents, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"Wrote {len(images)} icons to {ICONS}")


if __name__ == "__main__":
    main()
