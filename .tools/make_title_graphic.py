"""Draws the title picture for the Workshop page (1920x1080), in the style of make_duty_graphics.py.

python .tools/make_title_graphic.py .tools/workshop/title.png
"""
import math
import os
import sys
from PIL import Image, ImageDraw, ImageFilter

from make_label_maker_graphic import (S, W, H, OUT, YELLOW, CREAM, TEAL, p, font, rrect, text, background, bottle, bar,
                                      can)
from make_duty_graphics import (SANS, STAND, FLOOR, GREEN, big, box, bubble, captions, janitor, over, pesticide, room,
                                scurrywag, shadow, spray)

RED = (214, 52, 40, 255)


def sparkle(d, x, y, r):
    pts = []
    for i in range(8):
        a, rr = i * math.pi / 4 - math.pi / 2, r if i % 2 == 0 else r * .3
        pts.append(p(x + math.cos(a) * rr, y + math.sin(a) * rr))
    d.polygon(pts, fill=(222, 240, 240, 255))


def sticker(img, cx, cy, r, angle):
    """A shop's discount star, slapped on at an angle."""
    size = int(r * 2.5)
    layer = Image.new("RGBA", (size * S, size * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    c = size / 2

    def star(radius, depth, fill, n=20):
        d.polygon([p(c + math.cos(i * math.pi / n) * (radius if i % 2 == 0 else radius - depth),
                     c + math.sin(i * math.pi / n) * (radius if i % 2 == 0 else radius - depth)) for i in range(2 * n)], fill=fill)
    star(r + 7, 27, OUT)
    star(r, 27, (250, 206, 52, 255))
    star(r - 15, 25, RED)
    d.ellipse(p(*box((c, c), r - 50)), outline=(250, 206, 52, 255), width=4 * S)
    for t, y, s, fill in (("NOW", -98, 58, CREAM), ("100%", -12, 132, (255, 222, 74, 255)), ("AI SLOP", 88, 78, CREAM)):
        d.text(p(c, c + y), t, font=font("impact.ttf", s), fill=fill, anchor="mm", stroke_width=5 * S, stroke_fill=(74, 14, 12, 255))
    layer = layer.rotate(angle, Image.BICUBIC)
    at = p(cx - c, cy - c)
    dark = Image.new("RGBA", layer.size, (0, 0, 0, 0))
    dark.putalpha(layer.getchannel("A").point(lambda a: a * 150 // 255))
    drop = Image.new("RGBA", img.size, (0, 0, 0, 0))
    drop.paste(dark, (at[0] + 10 * S, at[1] + 14 * S))
    img = Image.alpha_composite(img, drop.filter(ImageFilter.GaussianBlur(9 * S)))
    top = Image.new("RGBA", img.size, (0, 0, 0, 0))
    top.paste(layer, at)
    return Image.alpha_composite(img, top)


def place(img, thing, x, bottom, angle=0):
    """Something drawn around (0, 0) = middle of its bottom edge, turned, with its lowest point at the given height."""
    size = 400
    layer = Image.new("RGBA", (size * S, size * S), (0, 0, 0, 0))
    thing(ImageDraw.Draw(layer), size / 2, size * .7)
    layer = layer.rotate(angle, Image.BICUBIC)
    low = layer.getbbox()[3] if angle else int((size * .7 + 2) * S)
    top = Image.new("RGBA", img.size, (0, 0, 0, 0))
    top.paste(layer, (int((x - size / 2) * S), int((bottom + 2) * S) - low))
    img.alpha_composite(top)


def item(thing, k):
    return lambda d, x, y: big(d, thing, x, y, k)


def box_crate(tint, w=164, h=104, mark=None):
    """A cargo crate, optionally with a coloured band."""
    dark = tuple(int(c * .7) for c in tint[:3]) + (255,)

    def draw(d, x, y):
        rrect(d, x - w / 2, y - h, x + w / 2, y, 6, tint, width=4)
        for i in (1, 2):
            yy = y - h + i * h / 3
            d.line(p(x - w / 2 + 6, yy, x + w / 2 - 6, yy), fill=dark, width=4 * S)
        if mark:
            d.rectangle(p(x - 26, y - h + 3, x + 26, y - 3), fill=mark)
        for sx in (x - w / 2 + 14, x + w / 2 - 14):
            d.line(p(sx, y - h + 5, sx, y - 5), fill=dark, width=8 * S)
    return draw


def pile(img):
    """A "To Sorting" shelf with far too much on it."""
    steel, olive, rust, blue = (128, 142, 142, 255), (118, 126, 84, 255), (164, 100, 66, 255), (84, 118, 138, 255)
    base = FLOOR - 46
    r1, r2, r3 = base, base - 102, base - 204
    b, c, m = item(bottle, 1.5), item(can, 1.5), item(bar, 1.5)
    # back to front, so what sticks out of a crate is drawn before it
    for thing, x, y, a in (
            (b, 1506, r3 - 72, 14), (m, 1548, r3 - 78, 24), (c, 1590, r3 - 74, -12), (box_crate(rust), 1548, r3, 3),
            (b, 1404, r2 - 74, 16), (c, 1448, r2 - 78, -6), (box_crate(blue, mark=CREAM), 1448, r2, -2),
            (c, 1684, r2 - 76, 10), (m, 1722, r2 - 74, -30), (b, 1748, r2 - 70, -20), (box_crate(steel), 1712, r2, 2),
            (b, 1575, r2, 0), (c, 1604, r2, 0),
            (box_crate(steel, mark=YELLOW), 1376, r1, 0), (box_crate(olive), 1551, r1, 0), (box_crate(blue), 1726, r1, 0)):
        place(img, thing, x, y, a)

    def shelf(d):
        for x in (1306, 1790):
            rrect(d, x - 12, base + 8, x + 12, FLOOR, 3, (70, 84, 84, 255), width=4)
        rrect(d, 1282, base, 1822, base + 32, 5, (28, 28, 26, 255), width=4)
        for k in range(1290, 1792, 30):
            d.polygon([p(k, base + 29), p(k + 14, base + 29), p(k + 30, base + 3), p(k + 16, base + 3)], fill=YELLOW)
        rrect(d, 1448, base - 12, 1656, base + 40, 4, YELLOW, width=4)
        text(d, 1552, base + 14, "TO SORTING", font("impact.ttf", 38), (34, 34, 32, 255), "mm")
    img = over(img, shelf)
    for thing, x, a in ((b, 1262, 82), (m, 1400, 0), (c, 1722, 90)):
        place(img, thing, x, FLOOR + 10, a)
    return img


def main(path):
    img = over(background(), room)
    img = shadow(img, (260, 170), (695, 130), (985, 180), (1550, 290))
    here = os.path.dirname(os.path.abspath(__file__))
    station = Image.open(os.path.join(here, "..", "Content", "Items", "JanitorStation.png")).convert("RGBA")
    k = 1.22
    station = station.resize((int(station.width * k * S), int(station.height * k * S)), Image.LANCZOS)
    img.alpha_composite(station, p(838, FLOOR + 6 - 320 * k))
    img = over(img, lambda d: scurrywag(d, 268, FLOOR, 1.12, 1))
    img = spray(img, 518, 452, 330, 752, 5, 92, GREEN, seed=4)
    img = pile(img)

    def front(d):
        janitor(d, 692, FLOOR - 14, STAND, 1.42, flip=True, held_front=lambda d, x, y: pesticide(d, x - 7, y - 10, 1.4, -1))
        bubble(d, 786, 346, ["Welcome aboard.", "Wipe your feet."], (736, 424))
        for x, y, r in ((1196, 520, 24), (1226, 650, 15), (820, 540, 16), (150, 420, 20), (300, 520, 14)):
            sparkle(d, x, y, r)
        f = font("impact.ttf", 186)
        text(d, 78, 128, "OUTPOST", f, YELLOW, "lm")
        text(d, 78 + d.textlength("OUTPOST ", font=f) / S, 128, "JANITOR", f, CREAM, "lm")
        text(d, 84, 236, "Give a dweller a job: keeping your Home & Harbor outpost clean.", font(SANS, 34), TEAL)
        captions(d, (("Kills pests", "scurrywags and their nests"), ("Cleans up", "grime, bodies and loose items"),
                     ("Sorts your cargo", "into the cabinets you label")))
    img = over(img, front)
    img = sticker(img, 1676, 214, 206, -12)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(path, optimize=True)
    print("wrote", path)


if __name__ == "__main__":
    main(sys.argv[1])
