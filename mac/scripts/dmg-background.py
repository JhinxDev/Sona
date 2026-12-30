"""Draws the picture behind the installer window, in normal and Retina size."""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

FONTS = ("/System/Library/Fonts/SFNS.ttf", "/System/Library/Fonts/Helvetica.ttc")


def font(size: int) -> ImageFont.FreeTypeFont:
    for path in FONTS:
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    raise SystemExit("No system font found")


def draw(scale: int) -> Image.Image:
    # Light, because Finder writes the file names in black here.
    image = Image.new("RGB", (640 * scale, 400 * scale), "#F4F1F8")
    canvas = ImageDraw.Draw(image)
    line = "#68418E"
    y = 188 * scale
    canvas.line([(276 * scale, y), (356 * scale, y)], fill=line, width=4 * scale)
    canvas.polygon(
        [(370 * scale, y), (350 * scale, y - 11 * scale), (350 * scale, y + 11 * scale)], fill=line)
    rows = [
        (44, 20, "#241C31", "Drag Sona into Applications"),
        (322, 13, "#4E455C", "macOS stops the first start because Sona is not registered with Apple."),
        (344, 13, "#4E455C", "Click Done, then System Settings > Privacy & Security > Open Anyway."),
    ]
    for top, size, colour, text in rows:
        canvas.text((320 * scale, top * scale), text, font=font(size * scale), fill=colour, anchor="mt")
    return image


target = Path(sys.argv[1])
draw(1).save(target / "background.png", dpi=(72, 72))
draw(2).save(target / "background@2x.png", dpi=(144, 144))
