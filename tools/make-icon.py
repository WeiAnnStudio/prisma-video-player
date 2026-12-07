"""Generate the shared Prisma mark and the multi-size Windows application icon."""
from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[1]
SCALE = 4
SIZE = 256 * SCALE
ICON_SIZES = (16, 24, 32, 48, 64, 128, 256)


def points_at_scale(points):
    return [(round(x * SCALE), round(y * SCALE)) for x, y in points]


def corner(start, control, end):
    points = []
    for step in range(13):
        t = step / 12
        u = 1 - t
        x = u * u * start[0] + 2 * u * t * control[0] + t * t * end[0]
        y = u * u * start[1] + 2 * u * t * control[1] + t * t * end[1]
        points.append((x, y))
    return points


def gradient(start, end):
    ramp = Image.linear_gradient('L').rotate(90).resize((SIZE, SIZE))
    return Image.composite(
        Image.new('RGBA', ramp.size, end),
        Image.new('RGBA', ramp.size, start),
        ramp,
    )


def draw_mark():
    tile = Image.new('RGBA', (SIZE, SIZE))
    tile_mask = Image.new('L', tile.size)
    ImageDraw.Draw(tile_mask).rounded_rectangle(
        (4 * SCALE, 4 * SCALE, 252 * SCALE - 1, 252 * SCALE - 1),
        radius=57 * SCALE, fill=255,
    )
    rim = Image.new('RGBA', tile.size, '#3a484e')
    tile.paste(rim, mask=tile_mask)
    tile_fill = Image.new('L', tile.size)
    ImageDraw.Draw(tile_fill).rounded_rectangle(
        (7 * SCALE, 7 * SCALE, 249 * SCALE - 1, 249 * SCALE - 1),
        radius=54 * SCALE, fill=255,
    )
    tile.paste(gradient('#242d34', '#141b20'), mask=tile_fill)

    silhouette = Image.new('L', tile.size)
    outline = (
        corner((75, 68), (75, 54), (88, 61))
        + corner((193, 119), (209, 128), (193, 137))
        + corner((88, 195), (75, 202), (75, 188))
    )
    ImageDraw.Draw(silhouette).polygon(points_at_scale(outline), fill=255)
    prism = gradient('#c0f9e3', '#53d5b2')
    lower = Image.new('L', tile.size)
    ImageDraw.Draw(lower).polygon(
        points_at_scale([(75, 202), (111, 128), (211, 128), (203, 202)]), fill=255,
    )
    prism.paste(gradient('#79e5bf', '#339f9b'), mask=lower)
    left = Image.new('L', tile.size)
    ImageDraw.Draw(left).polygon(
        points_at_scale([(70, 52), (111, 128), (70, 208)]), fill=255,
    )
    prism.paste('#b5fbe1', (0, 0, SIZE, SIZE), left)
    tile.paste(prism, mask=silhouette)
    return tile.resize((256, 256), Image.Resampling.LANCZOS)


if __name__ == '__main__':
    mark = draw_mark()
    mark.save(ROOT / 'src' / 'PrismaMark.png', optimize=True)
    mark.save(ROOT / 'Prisma' / 'Prisma.ico', sizes=[(size, size) for size in ICON_SIZES])
