"""Create the Cyrillic glyph tables and texture atlases on the player's machine."""
import os
from pathlib import Path
import struct
import sys


STYLES = {
    "FONT_DEFAULT": 18,
    "FONT_OLD_10_WHITE": 18,
    "FONT_OLD_10_WHITE_HI": 18,
    "FONT_OLD_20_WHITE": 32,
    "FONT_OLD_20_WHITE_HI": 32,
    "FONT_10_BOOK": 17,
    "FONT_10_BOOK_HI": 17,
    "FONT_20_BOOK": 32,
    "FONT_20_BOOK_HI": 32,
}


def make_font(face, name, height):
    from PIL import Image, ImageDraw, ImageFont
    book = "_BOOK" in name
    highlight = name.endswith("_HI")
    if book:
        ink = (117, 41, 12) if highlight else (45, 28, 17)
    else:
        ink = (255, 217, 115) if highlight else (246, 238, 216)
    small = height < 20
    stroke = 0 if book else 1
    font = ImageFont.truetype(str(face), 13 if small else 24)
    baseline = 13 if small else 24
    cell = 32 if small else 64
    atlas = Image.new("RGBA", (16 * cell, 16 * cell))
    draw = ImageDraw.Draw(atlas)
    widths = bytearray(256)
    starts = bytearray()
    ends = bytearray()
    for i, char in enumerate(bytes(range(256)).decode("cp1251", "replace")):
        x = i % 16 * cell + 2
        y = i // 16 * cell + 2
        if char.isprintable() and char != "\ufffd":
            left, top, right, bottom = font.getbbox(char, anchor="ls")
            width = right - left + 2
            if width > cell - 4 or bottom - top > height:
                raise ValueError(f"Glyph too large: {char!r}")
            widths[i] = width if char != " " else (5 if small else 8)
            offset = min(max(baseline, -top + stroke), height - bottom - stroke)
            draw.text((x + 1 - left, y + offset), char, anchor="ls", font=font,
                      fill=ink, stroke_width=stroke, stroke_fill=(19, 13, 9, 220))
        starts.extend(struct.pack("<ff", x / atlas.width, y / atlas.height))
        ends.extend(struct.pack("<ff", (x + widths[i]) / atlas.width, (y + height) / atlas.height))
    metrics = f"1\n{name}.TGA\n".encode("ascii") + struct.pack("<II", height, 256)
    texture = struct.pack("<4s8I", b"ZTEX", 0, 0, *atlas.size, 1, *atlas.size, 0)
    return metrics + widths + starts + ends, texture + atlas.tobytes("raw", "BGRA")


def build_fonts(stamp):
    if sys.platform == "darwin":
        face = Path("/System/Library/Fonts/Supplemental/Georgia Bold.ttf")
    else:
        face = Path(os.environ["WINDIR"]) / "Fonts" / "georgiab.ttf"
    if not face.is_file():
        raise FileNotFoundError(f"Georgia Bold required: {face}")
    files = {}
    for name, height in STYLES.items():
        files[name + ".FNT"], files[name + "-C.TEX"] = make_font(face, name, height)
    files["FONT_10_BOOK-HI.FNT"] = files["FONT_10_BOOK_HI.FNT"]
    return texture_volume(files, stamp)


def texture_volume(files, stamp):
    directories = ("_WORK", "DATA", "TEXTURES", "_COMPILED")
    count = len(directories) + len(files)
    header = b"Local Russian text display, for personal use".ljust(256, b"\x1a")
    header += struct.pack("<16s6I", b"PSVDSC_V2.00\n\r\n\r", count, len(files),
                          stamp, sum(map(len, files.values())), 296, 80)
    index = bytearray()
    for i, folder in enumerate(directories):
        index.extend(struct.pack("<64s4I", folder.encode().ljust(64), i + 1, 0, 0xC0000000, 0))
    content = bytearray()
    for i, (name, data) in enumerate(sorted(files.items())):
        flags = 0x40000000 if i + 1 == len(files) else 0
        start = 296 + count * 80 + len(content)
        index.extend(struct.pack("<64s4I", name.encode().ljust(64), start, len(data), flags, 32))
        content.extend(data)
    return header + index + content
