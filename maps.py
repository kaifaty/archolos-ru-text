"""Pack the official Russian legends into the current island maps."""
import hashlib
from pathlib import Path
import struct
import sys

from fonts import texture_volume

MAPS = ("MAP_ARCHOLOS_02-C.TEX", "MAP_ARCHOLOS_ARAXOS_02-C.TEX")


def textures(path, digest):
    data = Path(path).read_bytes()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError(f"Unexpected localization archive: {path}")
    count, = struct.unpack_from("<I", data, 272)
    result = {}
    for i in range(count):
        raw, start, size = struct.unpack_from("<64sII", data, 296 + 80*i)
        name = raw.rstrip(b" \0").decode("ascii")
        if name in MAPS:
            result[name] = data[start:start+size]
    return result


def localize(current, legacy):
    # Native DXT3 blocks, smallest mip first. Keep the 2.0 shields and terrain.
    out = bytearray(current)
    offset = 36
    for level in range(8):
        width = 8 << level
        stride = width * 4
        left = 72 * width // 4096
        right = (268 * width + 4095) // 4096
        for row in range(428 * width // 4096, (840 * width + 4095) // 4096):
            pos = offset + row * stride
            span = slice(pos + 16 * left, pos + 16 * right)
            out[span] = legacy[span]
        offset += width * width
    if offset != len(current) or offset != len(legacy):
        raise ValueError("Unexpected mip chain")
    return out


if __name__ == "__main__":
    en = textures(sys.argv[1], "022b5613ec2ae865800a71a04ea51a37cd935197bd109c276d5612eff8594309")
    ru = textures(sys.argv[2], "d17f01bffae5dd0d31a9de0dd1db8a8984cf4841605f16849ecae4f1dd7839c7")
    volume = texture_volume({n: localize(en[n], ru[n]) for n in MAPS}, 3961585665)
    path = Path("build/Data/Archolos_RU_Maps.vdf")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(volume)
    print(hashlib.sha256(volume).hexdigest(), path)
