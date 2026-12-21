"""Build a text overlay from the player's Archolos Steam installation."""
import argparse
import hashlib
import json
from pathlib import Path
import struct

from fonts import build_fonts

ROOT = Path(__file__).resolve().parent
SOURCES = {
    "KM_ScriptsPL.mod": "3e58c02fda9dacabe4a54ab2b32048fbb6c8582d9b1fa77aff1e73d978ee305f",
    "KM_ScriptsEN.mod": "788eb403ed281ed6ef07ff747b5499e82add87dbfe00dcc9434bf87b988b0d96",
}
# Two seconds after the source volume in VDFS DOS time.
STAMP = 3961585665
OU_COUNT = 62150


def read_source(folder):
    for name, digest in SOURCES.items():
        path = folder / "Data" / name
        if path.is_file():
            data = path.read_bytes()
            if hashlib.sha256(data).hexdigest() != digest:
                raise ValueError(f"Unsupported {name}. Expected Steam build 27571737.")
            return data
    raise FileNotFoundError("Select the Archolos game folder with Polish or English scripts.")


def encode(text):
    if not text.strip() or not text.isprintable():
        raise ValueError(f"Empty string or unexpected control character: {text!r}")
    return text.encode("cp1251")


def rows(name):
    with (ROOT / "ru" / name).open(encoding="utf-8") as stream:
        for line in stream:
            yield json.loads(line)


def patch_dialogue(data):
    # BIN_SAFE text values include a 16-bit byte length. Block order and
    # recording identifiers stay unchanged, including repeated recordings.
    texts = [None] * OU_COUNT
    for blocks, text in rows("dialogue.jsonl"):
        value = encode(text)
        for block in blocks:
            if not 0 <= block < OU_COUNT or texts[block] is not None:
                raise ValueError(f"Invalid or duplicate dialogue block {block}")
            texts[block] = value
    if None in texts:
        raise ValueError(f"Missing dialogue block {texts.index(None)}")

    pointer = data.index(b"END\n") + 12
    table = struct.unpack_from("<I", data, pointer)[0]
    marker = struct.pack("<BIB", 18, 5, 1)
    result = bytearray()
    pos = 0
    for value in texts:
        start = data.index(marker, pos, table) + len(marker)
        size = struct.unpack_from("<H", data, start)[0]
        result.extend(data[pos:start])
        result.extend(struct.pack("<H", len(value)))
        result.extend(value)
        pos = start + 2 + size
    if marker in data[pos:table]:
        raise ValueError("Unexpected extra dialogue block")
    result.extend(data[pos:])
    struct.pack_into("<I", result, pointer, table + len(result) - len(data))
    return result


def patch_dat(data, filename):
    # Strings in this build's Daedalus symbol table are LF terminated.
    # Bytecode addresses are relative to the bytecode section.
    mapping = {}
    for symbol, element, text in rows(filename):
        if (symbol, element) in mapping:
            raise ValueError(f"Duplicate symbol {symbol}, element {element}")
        mapping[symbol, element] = encode(text)
    expected = {"menu.jsonl": 382, "gothic.jsonl": 22254}
    if len(mapping) != expected[filename]:
        raise ValueError(f"Incorrect number of strings in {filename}")
    count = struct.unpack_from("<I", data, 1)[0]
    pos = 5 + count * 4
    result = bytearray()
    last = 0
    for symbol in range(count):
        named = struct.unpack_from("<I", data, pos)[0]
        pos += 4
        if named:
            pos = data.index(b"\n", pos) + 1
        props = struct.unpack_from("<I", data, pos + 4)[0]
        pos += 28
        kind = (props >> 12) & 15
        length = props & 4095
        if not (props & 0x40000):
            if kind in (1, 2):
                pos += length * 4
            elif kind == 3:
                for element in range(length):
                    end = data.index(b"\n", pos)
                    value = mapping.pop((symbol, element), None)
                    if value is not None:
                        result.extend(data[last:pos])
                        result.extend(value)
                        last = end
                    pos = end + 1
            elif kind >= 4:
                pos += 4
        pos += 4
    if mapping or pos + 4 + struct.unpack_from("<I", data, pos)[0] != len(data):
        raise ValueError(f"Unmatched strings or invalid bytecode boundary in {filename}")
    result.extend(data[last:])
    return result


def build_scripts(source):
    # The validated PL and EN volumes have identical directory layouts.
    result = bytearray(source[:1016])
    label = b"Archolos_RU_Text.mod\nBased on " + source[:256].split(b"\n", 1)[1].rstrip(b"\x1a")
    result[:256] = label.ljust(256, b"\x1a")
    for slot, name in enumerate(("OU.BIN", "GOTHIC.DAT", "MENU.DAT"), 6):
        entry = 296 + 80 * slot
        if source[entry:entry + 64].rstrip() != name.encode("ascii"):
            raise ValueError(f"Unexpected volume layout at {name}")
        start, size = struct.unpack_from("<II", source, entry + 64)
        data = source[start:start + size]
        if name == "OU.BIN":
            payload = patch_dialogue(data)
        else:
            payload = patch_dat(data, name.lower().replace(".dat", ".jsonl"))
        struct.pack_into("<II", result, entry + 64, len(result), len(payload))
        result.extend(payload)
    struct.pack_into("<II", result, 280, STAMP, len(result) - 1016)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="Archolos installation folder")
    game = parser.parse_args().game
    source = read_source(game)
    target = ROOT / "build" / "Data"
    scripts = target / "Archolos_RU_Text.mod"
    fonts = target / "Archolos_RU_Fonts.vdf"
    if scripts.exists() or fonts.exists():
        raise FileExistsError("Move the previous build/Data folder before rebuilding.")
    translation = build_scripts(source)
    atlas = build_fonts(STAMP)
    target.mkdir(parents=True, exist_ok=True)
    for path, data in ((scripts, translation), (fonts, atlas)):
        with path.open("xb") as out:
            out.write(data)
        print(hashlib.sha256(data).hexdigest(), path)


if __name__ == "__main__":
    main()
