"""从 assets/chatgpt-logo.svg 生成快捷方式用的多尺寸图标。

Windows 只对 256×256 那一档认 PNG 压缩的条目，更小的尺寸必须是 BMP（DIB）条目，
否则资源管理器/GDI 取图会拿到错位或错色的数据——所以这里自己拼 ICO，而不是直接
交给 Pillow 的 ico 编码器（它会把所有尺寸都写成 PNG）。

依赖：cairosvg、Pillow。用法：python3 assets/make-icon.py
"""

import io
import struct
from pathlib import Path

import cairosvg
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SVG = ROOT / "assets" / "chatgpt-logo.svg"
OUT = ROOT / "src" / "GPTProxy.Core" / "Assets" / "ChatGpt.ico"
PREVIEW = ROOT / "assets" / "chatgpt-logo-256.png"

SIZES = (16, 24, 32, 48, 64, 128, 256)
TILE = 256
RADIUS = 58
GLYPH = 168
BACKGROUND = (13, 13, 13, 255)


def render_tile() -> Image.Image:
    """深色圆角底 + 白色标识，返回 256×256 的 RGBA 图。"""
    knot = Image.open(io.BytesIO(
        cairosvg.svg2png(url=str(SVG), output_width=1024, output_height=1024)
    )).convert("RGBA")

    tile = Image.new("RGBA", (TILE, TILE), (0, 0, 0, 0))
    ImageDraw.Draw(tile).rounded_rectangle(
        [0, 0, TILE - 1, TILE - 1], radius=RADIUS, fill=BACKGROUND)

    glyph = knot.resize((GLYPH, GLYPH), Image.LANCZOS)
    white = Image.new("RGBA", (GLYPH, GLYPH), (255, 255, 255, 255))
    white.putalpha(glyph.split()[3])
    tile.alpha_composite(white, ((TILE - GLYPH) // 2, (TILE - GLYPH) // 2))
    return tile


def dib_entry(image: Image.Image) -> bytes:
    """32 位 BGRA 的 BMP 条目：BITMAPINFOHEADER + 自下而上的像素 + AND 掩码。"""
    size = image.size[0]
    header = struct.pack(
        "<IiiHHIIiiII",
        40, size, size * 2, 1, 32, 0, size * size * 4 + size * ((size + 31) // 32) * 4,
        0, 0, 0, 0)

    pixels = bytearray()
    for y in range(size - 1, -1, -1):
        for x in range(size):
            r, g, b, a = image.getpixel((x, y))
            pixels += bytes((b, g, r, a))

    mask_row = (size + 31) // 32 * 4
    return header + bytes(pixels) + bytes(mask_row * size)


def png_entry(image: Image.Image) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG")
    return buffer.getvalue()


def build_ico(tile: Image.Image) -> bytes:
    entries = []
    for size in SIZES:
        scaled = tile.resize((size, size), Image.LANCZOS)
        entries.append((size, png_entry(scaled) if size == 256 else dib_entry(scaled)))

    out = bytearray(struct.pack("<HHH", 0, 1, len(entries)))
    offset = 6 + 16 * len(entries)
    for size, payload in entries:
        out += struct.pack(
            "<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(payload), offset)
        offset += len(payload)

    for _, payload in entries:
        out += payload
    return bytes(out)


def main() -> None:
    tile = render_tile()
    tile.save(PREVIEW)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_bytes(build_ico(tile))
    print(f"wrote {OUT.relative_to(ROOT)} ({OUT.stat().st_size} bytes)")


if __name__ == "__main__":
    main()