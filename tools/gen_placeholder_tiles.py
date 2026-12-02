#!/usr/bin/env python3
"""Generate neutral placeholder iso tiles (64x32 floor diamonds, 64x64 wall blocks).

Pure standard library (no Pillow). Output is original work released as CC0 (see /CREDITS.md).
Run from the repo root:  python3 tools/gen_placeholder_tiles.py
Outputs: game/art/tiles/placeholder_floor.png (4 variants, 256x32)
         game/art/tiles/placeholder_walls.png (2 variants, 128x64)
"""
import struct
import zlib
from pathlib import Path

OUT = Path(__file__).resolve().parent.parent / "game" / "art" / "tiles"
SS = 4  # supersampling per axis for anti-aliased edges


def write_png(path, width, height, rgba):
    raw = b"".join(b"\x00" + bytes(rgba[y * width * 4:(y + 1) * width * 4]) for y in range(height))

    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    path.write_bytes(png)


def inside(poly, x, y):
    """Point-in-convex-polygon (either winding)."""
    sign = 0
    for i in range(len(poly)):
        x1, y1 = poly[i]
        x2, y2 = poly[(i + 1) % len(poly)]
        cross = (x2 - x1) * (y - y1) - (y2 - y1) * (x - x1)
        if cross != 0:
            s = 1 if cross > 0 else -1
            if sign and s != sign:
                return False
            sign = s
    return True


def render(width, height, layers):
    """layers: list of (polygon, (r,g,b)) painted in order. Returns RGBA bytes."""
    buf = bytearray(width * height * 4)
    for py in range(height):
        for px in range(width):
            acc = [0.0, 0.0, 0.0, 0.0]
            for sy in range(SS):
                for sx in range(SS):
                    x = px + (sx + 0.5) / SS
                    y = py + (sy + 0.5) / SS
                    col = None
                    for poly, rgb in layers:
                        if inside(poly, x, y):
                            col = rgb
                    if col:
                        acc[0] += col[0]; acc[1] += col[1]; acc[2] += col[2]; acc[3] += 255
            n = SS * SS
            i = (py * width + px) * 4
            a = acc[3] / n
            if a > 0:
                cov = acc[3] / 255.0
                buf[i] = int(acc[0] / cov); buf[i + 1] = int(acc[1] / cov); buf[i + 2] = int(acc[2] / cov)
            buf[i + 3] = int(round(a))
    return buf


def shade(rgb, f):
    return tuple(max(0, min(255, int(c * f))) for c in rgb)


def floor_tile(base, edge_f=0.78):
    outer = [(32, 0), (64, 16), (32, 32), (0, 16)]
    inner = [(32, 1.5), (61, 16), (32, 30.5), (3, 16)]
    return [(outer, shade(base, edge_f)), (inner, base)]


def wall_block(top, left, right):
    # 64x64 image; the bottom diamond (y 32..64) is the ground footprint, the cube is 32px tall.
    top_face = [(32, 0), (64, 16), (32, 32), (0, 16)]
    left_face = [(0, 16), (32, 32), (32, 64), (0, 48)]
    right_face = [(32, 32), (64, 16), (64, 48), (32, 64)]
    return [(left_face, left), (right_face, right), (top_face, top)]


def compose(tiles, tw, th):
    w = tw * len(tiles)
    buf = bytearray(w * th * 4)
    for i, t in enumerate(tiles):
        for y in range(th):
            buf[(y * w + i * tw) * 4:(y * w + (i + 1) * tw) * 4] = t[y * tw * 4:(y + 1) * tw * 4]
    return w, buf


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    floors = [(96, 100, 108), (102, 106, 114), (90, 94, 102), (98, 104, 104)]
    w, buf = compose([render(64, 32, floor_tile(c)) for c in floors], 64, 32)
    write_png(OUT / "placeholder_floor.png", w, 32, buf)
    walls = [
        wall_block((170, 172, 182), (118, 120, 132), (82, 84, 96)),
        wall_block((190, 160, 120), (140, 112, 80), (100, 78, 56)),
    ]
    w, buf = compose([render(64, 64, wl) for wl in walls], 64, 64)
    write_png(OUT / "placeholder_walls.png", w, 64, buf)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
