"""Vẽ icon của MyIsland: python3 tools/make-icon.py  ->  src/MyIsland/app.ico

Mỗi cỡ được vẽ riêng (phóng 8 lần rồi thu nhỏ) để nét ở cả 16 lẫn 256 điểm ảnh.
"""
from pathlib import Path

from PIL import Image, ImageDraw

SCALE = 8
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def mix(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def draw(size):
    n = size * SCALE
    unit = n / 256
    image = Image.new("RGBA", (n, n))

    # Ô nền: bầu trời từ xanh sang tím.
    sky = Image.new("RGBA", (n, n))
    pen = ImageDraw.Draw(sky)
    for y in range(n):
        pen.line([(0, y), (n, y)], fill=mix((92, 200, 255), (88, 70, 230), y / n) + (255,))
    mask = Image.new("L", (n, n))
    margin = 0 if size <= 24 else round(n * 0.03)
    ImageDraw.Draw(mask).rounded_rectangle([margin, margin, n - 1 - margin, n - 1 - margin], n * 0.235, fill=255)

    # Thanh dock kính và ba icon, icon giữa đang phóng to theo chuột.
    small = size <= 24
    glass = Image.new("RGBA", (n, n))
    pen = ImageDraw.Draw(glass)
    pen.rounded_rectangle([20 * unit, (104 if small else 112) * unit, 236 * unit, (206 if small else 198) * unit], 36 * unit,
                          fill=(255, 255, 255, 130 if small else 92), outline=None if small else (255, 255, 255, 150),
                          width=max(1, round(2.5 * unit)))
    side, middle = (52, 56) if small else (50, 80)
    floor = 186 if small else 180
    tall = 104 if small else middle  # Ở cỡ rất nhỏ, icon giữa cao hẳn lên thì mới nhận ra được.
    tiles = [(34, floor - side, 34 + side, floor), (128 - middle / 2, floor - tall, 128 + middle / 2, floor),
             (222 - side, floor - side, 222, floor)]
    colors = [((255, 134, 120), (255, 77, 77)), ((255, 255, 255), (226, 232, 255)), ((110, 231, 140), (32, 190, 84))]
    for box, (top, bottom) in zip(tiles, colors):
        x0, y0, x1, y1 = (round(v * unit) for v in box)
        tile = Image.new("RGBA", (x1 - x0, y1 - y0))
        fill = ImageDraw.Draw(tile)
        for y in range(y1 - y0):
            fill.line([(0, y), (x1 - x0, y)], fill=mix(top, bottom, y / (y1 - y0)) + (255,))
        shape = Image.new("L", tile.size)
        ImageDraw.Draw(shape).rounded_rectangle([0, 0, tile.width - 1, tile.height - 1], tile.width * 0.27, fill=255)
        glass.paste(tile, (x0, y0), shape)
    sky.alpha_composite(glass)

    image.paste(sky, (0, 0), mask)
    return image.resize((size, size), Image.LANCZOS)


frames = [draw(size) for size in SIZES]
target = Path(__file__).resolve().parent.parent / "src" / "MyIsland" / "app.ico"
frames[-1].save(target, sizes=[(s, s) for s in SIZES], append_images=frames[:-1])
print(target, target.stat().st_size, "bytes")
