"""Draws the Label Maker picture for the Workshop page (1920x1080): the label maker, and cargo going from "To Sorting"
storage into labeled cabinets. Uses Windows fonts (Impact, DejaVu Sans Condensed Bold). Drawn at 2x and downsampled.

python .tools/make_label_maker_graphic.py .tools/workshop/label-maker.png
"""
import math
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

W, H, S = 1920, 1080, 2
OUT = (18, 20, 20, 255)
YELLOW, CREAM, TEAL, BLUE = (214, 178, 52, 255), (236, 232, 214, 255), (170, 196, 192, 255), (92, 178, 236, 255)
FONTS = "C:/Windows/Fonts/"


def font(name, size):
    return ImageFont.truetype(FONTS + name, int(size * S))


zoom = None  # (x, y, factor) while drawing an item bigger around its bottom middle


def p(*v):
    if zoom:
        v = [(c - zoom[i % 2]) * zoom[2] + zoom[i % 2] for i, c in enumerate(v)]
    return tuple(int(round(x * S)) for x in v)


def rrect(d, x0, y0, x1, y1, r, fill, outline=OUT, width=3):
    d.rounded_rectangle(p(x0, y0, x1, y1), radius=int(r * S), fill=fill, outline=outline, width=int(width * S))


def text(d, x, y, t, f, fill, anchor="la"):
    d.text(p(x, y), t, font=f, fill=fill, anchor=anchor)


def background():
    img = Image.new("RGBA", (W * S, H * S))
    d = ImageDraw.Draw(img)
    for y in range(H * S):
        t = y / (H * S - 1)
        d.line([(0, y), (W * S, y)], fill=(int(14 + 10 * t), int(30 + 14 * t), int(36 + 10 * t), 255))
    for x in range(0, W, 120):
        d.line(p(x, 0, x, H), fill=(30, 48, 54, 255), width=S)
    for y in range(0, H, 120):
        d.line(p(0, y, W, y), fill=(30, 48, 54, 255), width=S)
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    g = ImageDraw.Draw(glow)
    g.ellipse((20, 380, 800, 980), fill=(214, 178, 52, 34))
    g.ellipse((900, 300, 1900, 980), fill=(92, 178, 236, 22))
    glow = glow.filter(ImageFilter.GaussianBlur(90)).resize(img.size)
    return Image.alpha_composite(img, glow)


def label_maker(d, ox, oy, k):
    """The item's sprite (make_label_maker.py) redrawn large, printing a longer label."""
    def q(*v):
        return tuple(int(round((c * k + (ox if i % 2 == 0 else oy)) * S)) for i, c in enumerate(v))

    def rr(x0, y0, x1, y1, r, fill, outline=OUT, w=0.6):
        d.rounded_rectangle(q(x0, y0, x1, y1), radius=int(r * k * S), fill=fill, outline=outline, width=int(w * k * S))
    d.rectangle(q(60, -10, 80, 17), fill=(246, 244, 236, 255), outline=OUT, width=int(0.6 * k * S))
    d.line(q(62.2, -8, 62.2, 14), fill=(222, 218, 204, 255), width=int(0.4 * k * S))
    for i, (y, h) in enumerate(((-7, 1.4), (-4.6, .7), (-2.8, 2), (.4, .7), (2.2, 1.4), (4.8, .7), (6.6, 2), (9.8, .7), (11.4, 1.2))):
        d.rectangle(q(65, y, 76.5, y + h), fill=(40, 40, 40, 255))
    rr(6, 14, 90, 60, 8, (232, 182, 34, 255), w=0.9)
    rr(7.2, 40, 88.8, 58.8, 6, (204, 150, 22, 255), outline=None, w=0)
    d.line(q(13, 16.4, 55, 16.4), fill=(250, 214, 96, 255), width=int(0.8 * k * S))
    d.rectangle(q(56, 13.4, 84, 18), fill=(54, 50, 46, 255), outline=OUT, width=int(0.6 * k * S))
    rr(12.5, 20.5, 51.5, 35.5, 2, (40, 46, 40, 255))
    d.rectangle(q(15, 23, 49, 33), fill=(150, 190, 120, 255))
    d.text(q(32, 28), "TO SORTING", font=font("impact.ttf", 6.4 * k), fill=(38, 56, 34, 255), anchor="mm")
    for row in range(3):
        for col in range(4):
            x, y = 14 + col * 9, 39.5 + row * 6
            rr(x, y, x + 7, y + 4, 1, (70, 66, 62, 255), outline=(40, 36, 32, 255), w=0.3)
            d.line(q(x + 1, y + 1, x + 6, y + 1), fill=(120, 116, 110, 255), width=int(0.4 * k * S))
    d.ellipse(q(60, 25, 74, 39), fill=(196, 54, 40, 255), outline=OUT, width=int(0.6 * k * S))
    d.ellipse(q(63, 27.4, 70, 31.6), fill=(232, 110, 90, 255))
    for x in (78, 82, 86):
        d.line(q(x, 30, x, 54), fill=(166, 120, 16, 255), width=int(1 * k * S))


# ---- things that go into cabinets; (x, y) = middle of the bottom edge ----

def bottle(d, x, y):
    rrect(d, x - 15, y - 42, x + 15, y, 5, (206, 92, 58, 255))
    rrect(d, x - 11, y - 54, x + 11, y - 41, 3, (232, 230, 220, 255))
    d.rectangle(p(x - 13, y - 30, x + 13, y - 12), fill=(236, 232, 214, 255))
    d.line(p(x - 7, y - 24, x + 7, y - 24), fill=(90, 90, 86, 255), width=2 * S)
    d.line(p(x - 7, y - 18, x + 3, y - 18), fill=(90, 90, 86, 255), width=2 * S)


def bar(d, x, y):
    d.polygon([p(x - 27, y), p(x - 19, y - 22), p(x + 19, y - 22), p(x + 27, y)], fill=(190, 122, 72, 255), outline=OUT, width=3 * S)
    d.line(p(x - 15, y - 17, x + 15, y - 17), fill=(232, 176, 128, 255), width=3 * S)


bar.zoom = 1.15


def can(d, x, y):
    rrect(d, x - 17, y - 44, x + 17, y, 5, (150, 160, 162, 255))
    d.rectangle(p(x - 15.5, y - 34, x + 15.5, y - 11), fill=(98, 158, 78, 255))
    d.ellipse(p(x - 7, y - 30, x + 7, y - 15), fill=(222, 74, 54, 255))


def cabinet(d, x, y, w, h, title, shelves, tint, sorting=False, aimed=False):
    global zoom
    if aimed:
        for i, a in ((16, 50), (11, 110), (6, 255)):
            d.rounded_rectangle(p(x - i, y - i, x + w + i, y + h + i), radius=(8 + i) * S, outline=BLUE[:3] + (a,), width=5 * S)
    rrect(d, x, y, x + w, y + h, 8, tint, width=4)
    d.line(p(x + 10, y + 7, x + w - 10, y + 7), fill=(150, 168, 164, 255), width=3 * S)
    # the label, slightly crooked tape look
    lx0, ly0, lx1, ly1 = x + 14, y + 22, x + w - 14, y + 78
    rrect(d, lx0, ly0, lx1, ly1, 3, YELLOW if sorting else (246, 244, 236, 255))
    size = 34
    f = font("impact.ttf", size)
    while d.textlength(title, font=f) > (lx1 - lx0 - 18) * S:
        size -= 1
        f = font("impact.ttf", size)
    text(d, (lx0 + lx1) / 2, (ly0 + ly1) / 2, title, f, (34, 34, 32, 255), "mm")
    # open front with shelves
    ix0, iy0, ix1, iy1 = x + 14, y + 96, x + w - 14, y + h - 40
    rrect(d, ix0, iy0, ix1, iy1, 4, (22, 32, 34, 255))
    n = len(shelves)
    step = (iy1 - iy0) / n
    for i, row in enumerate(shelves):
        by = iy0 + step * (i + 1) - 6
        d.rectangle(p(ix0 + 2, by, ix1 - 2, by + 7), fill=(92, 110, 108, 255))
        for j, thing in enumerate(row):
            x_mid = ix0 + (ix1 - ix0) * (j + 0.5) / len(row)
            zoom = (x_mid, by, getattr(thing, "zoom", 1.42))
            thing(d, x_mid, by)
            zoom = None
    # hazard kick plate, like the station's
    ky0, ky1 = y + h - 30, y + h - 4
    if sorting:
        d.rectangle(p(x + 4, ky0, x + w - 4, ky1), fill=(28, 28, 26, 255))
        for k in range(int(x) + 6, int(x + w) - 34, 30):
            d.polygon([p(k, ky1), p(k + 14, ky1), p(k + 32, ky0), p(k + 18, ky0)], fill=YELLOW)
    else:
        for rx in (x + 16, x + w - 16):
            d.ellipse(p(rx - 4, y + h - 21, rx + 4, y + h - 13), fill=(48, 60, 60, 255))


def hop(d, x0, x1, y, height, color):
    """A dashed half ellipse from x0 over to x1, coming down into an arrow head."""
    n, w = 2000, 7
    pts = [((x0 + x1) / 2 - (x1 - x0) / 2 * math.cos(math.pi * t / n), y - 24 - height * math.sin(math.pi * t / n)) for t in range(n + 1)]
    length = sum(math.dist(a, b) for a, b in zip(pts, pts[1:]))
    period = length / (round(length / 30) + 0.6)  # ends on a full dash, so the head is attached
    dist = 0.0
    for a, b in zip(pts, pts[1:]):
        if dist % period < period * 0.6:
            d.ellipse(p(a[0] - w / 2, a[1] - w / 2, a[0] + w / 2, a[1] + w / 2), fill=color)
        dist += math.dist(a, b)
    d.polygon([p(x1 - 17, y - 26), p(x1 + 17, y - 26), p(x1, y)], fill=color)


def main(out_path):
    img = background()
    # soft shadows on the floor
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    g = ImageDraw.Draw(sh)
    g.ellipse((110, 800, 740, 868), fill=(0, 0, 0, 150))
    g.ellipse((800, 838, 1870, 884), fill=(0, 0, 0, 150))
    img = Image.alpha_composite(img, sh.filter(ImageFilter.GaussianBlur(16)).resize(img.size))
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)

    title = font("impact.ttf", 150)
    text(d, 80, 48, "LABEL", title, YELLOW)
    text(d, 80 + d.textlength("LABEL ", font=title) / S, 48, "MAKER", title, CREAM)
    text(d, 84, 236, "Tell every cabinet what belongs inside.", font("DejaVuSansCondensed-Bold.ttf", 31), TEAL)

    label_maker(d, 60, 408, 7.2)

    cw, ch, gap, x0, y0 = 230, 460, 28, 832, 400
    xs = [x0 + i * (cw + gap) for i in range(4)]
    metal = (104, 122, 118, 255)
    cabinet(d, xs[0], y0, cw, ch, "TO SORTING", [[can, bar, bottle], [bottle, can, bar], [bar, bottle, can]], metal, sorting=True)
    cabinet(d, xs[1], y0, cw, ch, "MEDICAL", [[bottle] * 4, [bottle] * 4, [bottle] * 2], metal, aimed=True)
    cabinet(d, xs[2], y0, cw, ch, "MATERIALS", [[bar] * 3, [bar] * 3, [bar] * 2], metal)
    cabinet(d, xs[3], y0, cw, ch, "FOOD", [[can] * 4, [can] * 4, [can] * 3], metal)
    mid = [x + cw / 2 for x in xs]
    hop(d, mid[0] + 44, mid[1], y0 - 22, 48, (222, 112, 74, 255))
    hop(d, mid[0], mid[2], y0 - 12, 104, (226, 170, 112, 255))
    hop(d, mid[0] - 44, mid[3], y0 - 12, 158, (122, 184, 98, 255))

    big, small = font("DejaVuSansCondensed-Bold.ttf", 30), font("DejaVuSansCondensed-Bold.ttf", 24)
    text(d, 406, 896, "Aim, click, tick the labels.", big, CREAM, "ma")
    text(d, 406, 946, "1 plastic + 1 copper, or 40 mk", small, TEAL, "ma")
    text(d, (xs[0] + xs[3] + cw) / 2, 896, "The janitor puts everything where it belongs.", big, CREAM, "ma")
    text(d, (xs[0] + xs[3] + cw) / 2, 946, "Drop your cargo in To Sorting and walk away.", small, TEAL, "ma")

    for k in range(-60, W + 60, 56):
        d.polygon([p(k, H), p(k + 28, H), p(k + 60, H - 26), p(k + 32, H - 26)], fill=YELLOW)

    img = Image.alpha_composite(img, layer).convert("RGB").resize((W, H), Image.LANCZOS)
    img.save(out_path, optimize=True)
    print("wrote", out_path, img.size)


if __name__ == "__main__":
    main(sys.argv[1])
