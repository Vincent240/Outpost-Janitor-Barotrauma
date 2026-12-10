"""Draws the Pesticide Sprayer and Pesticide Canister into one 256x112 RGBA atlas.

Layout (pixels, unscaled; the items use scale 0.5 in game):
  sprayer  : 0,0,200,88   - a pistol-grip spray gun with a green tank, nozzle pointing right
  canister : 200,0,56,104 - a small green pressure canister with a pest label
Drawn at 4x and downsampled for smooth edges.
"""
import sys
from PIL import Image, ImageDraw

W, H = 256, 112
S = 4

OUTLINE = (20, 24, 22, 255)


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def vgrad(draw, box, top, bottom):
    x0, y0, x1, y1 = box
    for y in range(y0, y1):
        t = (y - y0) / max(1, (y1 - y0 - 1))
        draw.line([(x0, y), (x1 - 1, y)], fill=lerp(top, bottom, t))


def s(*v):
    return tuple(int(round(x * S)) for x in v)


def bug_icon(d, cx, cy, r):
    """A little beetle with a red slash: the universal 'pests go here' sign."""
    d.ellipse(s(cx - r, cy - r, cx + r, cy + r), fill=(236, 226, 190, 255), outline=OUTLINE, width=S)
    br = r * 0.45
    d.ellipse(s(cx - br * 0.8, cy - br, cx + br * 0.8, cy + br * 1.1), fill=(40, 34, 30, 255))
    d.ellipse(s(cx - br * 0.5, cy - br * 1.6, cx + br * 0.5, cy - br * 0.8), fill=(40, 34, 30, 255))
    for k in (-1, 0, 1):
        y = cy + k * br * 0.6
        d.line(s(cx - br * 0.8, y, cx - br * 1.5, y + k * 1.5 - 1), fill=(40, 34, 30, 255), width=max(1, S // 2))
        d.line(s(cx + br * 0.8, y, cx + br * 1.5, y + k * 1.5 - 1), fill=(40, 34, 30, 255), width=max(1, S // 2))
    off = r * 0.7
    d.line(s(cx - off, cy + off, cx + off, cy - off), fill=(196, 40, 32, 255), width=int(S * r * 0.22))


def draw_sprayer(d, ox, oy):
    # pistol grip (behind the tank)
    d.polygon([s(ox + 62, oy + 50), s(ox + 86, oy + 50), s(ox + 80, oy + 84), s(ox + 58, oy + 84)], fill=OUTLINE)
    d.polygon([s(ox + 64, oy + 52), s(ox + 84, oy + 52), s(ox + 78, oy + 82), s(ox + 60, oy + 82)], fill=(58, 60, 62, 255))
    for i in range(4):
        y = oy + 58 + i * 6
        d.line(s(ox + 63 - i * 0.3, y, ox + 82 - i * 1.2, y), fill=(40, 42, 44, 255), width=S)
    # trigger and guard
    d.arc(s(ox + 84, oy + 46, ox + 108, oy + 72), start=10, end=170, fill=OUTLINE, width=2 * S)
    d.rounded_rectangle(s(ox + 88, oy + 48, ox + 94, oy + 62), radius=2 * S, fill=(150, 30, 26, 255), outline=OUTLINE, width=S)

    # pump body / valve block
    d.rounded_rectangle(s(ox + 56, oy + 40, ox + 126, oy + 54), radius=3 * S, fill=OUTLINE)
    vgrad(d, s(ox + 58, oy + 42, ox + 124, oy + 52), (150, 156, 160, 255), (88, 92, 96, 255))

    # wand (tube) and nozzle
    d.rounded_rectangle(s(ox + 120, oy + 37, ox + 186, oy + 47), radius=4 * S, fill=OUTLINE)
    vgrad(d, s(ox + 122, oy + 39, ox + 184, oy + 45), (196, 200, 204, 255), (120, 124, 128, 255))
    # nozzle cone
    d.polygon([s(ox + 182, oy + 35), s(ox + 198, oy + 31), s(ox + 198, oy + 53), s(ox + 182, oy + 49)], fill=OUTLINE)
    d.polygon([s(ox + 184, oy + 37), s(ox + 196, oy + 34), s(ox + 196, oy + 50), s(ox + 184, oy + 47)], fill=(214, 168, 46, 255))
    d.line(s(ox + 189, oy + 36, ox + 189, oy + 48), fill=(150, 112, 26, 255), width=S)

    # tank: gradient clipped to a rounded shape, with a hazard band clipped to the tank
    tx0, ty0, tx1, ty1 = ox + 10, oy + 4, ox + 122, oy + 42
    d.rounded_rectangle(s(tx0 - 2, ty0 - 2, tx1 + 2, ty1 + 2), radius=18 * S, fill=OUTLINE)
    layer = Image.new("RGBA", IMG.size, (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    vgrad(ld, s(tx0, ty0, tx1, ty1), (132, 196, 74, 255), (56, 104, 36, 255))
    ld.rounded_rectangle(s(tx0 + 12, ty0 + 4, tx1 - 16, ty0 + 9), radius=3 * S, fill=(178, 226, 128, 255))
    bx0, bx1 = tx0 + 26, tx0 + 44
    ld.rectangle(s(bx0, ty0, bx1, ty1), fill=(222, 182, 40, 255))
    band = Image.new("L", IMG.size, 0)
    ImageDraw.Draw(band).rectangle(s(bx0, ty0, bx1, ty1), fill=255)
    stripes = Image.new("RGBA", IMG.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(stripes)
    for i in range(-3, 6):
        x = bx0 + i * 7
        sd.polygon([s(x, ty1), s(x + 3.5, ty1), s(x + 13.5, ty0), s(x + 10, ty0)], fill=(30, 30, 30, 255))
    layer.paste(stripes, (0, 0), Image.composite(stripes.getchannel("A"), Image.new("L", IMG.size, 0), band))
    ld.line(s(bx0, ty0, bx0, ty1), fill=OUTLINE, width=S)
    ld.line(s(bx1, ty0, bx1, ty1), fill=OUTLINE, width=S)
    mask = Image.new("L", IMG.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(s(tx0, ty0, tx1, ty1), radius=16 * S, fill=255)
    IMG.paste(layer, (0, 0), Image.composite(layer.getchannel("A"), Image.new("L", IMG.size, 0), mask))
    # pump plunger cap on top
    d.rounded_rectangle(s(tx0 + 4, ty0 - 2, tx0 + 18, ty0 + 6), radius=2 * S, fill=(60, 62, 64, 255), outline=OUTLINE, width=S)
    # bug icon
    bug_icon(d, tx0 + 76, (ty0 + ty1) / 2 + 1, 12)


def draw_canister(d, ox, oy):
    cx0, cy0, cx1, cy1 = ox + 6, oy + 22, ox + 50, oy + 100
    # valve and handle
    d.rounded_rectangle(s(ox + 20, oy + 4, ox + 36, oy + 24), radius=2 * S, fill=OUTLINE)
    vgrad(d, s(ox + 22, oy + 6, ox + 34, oy + 22), (170, 174, 178, 255), (98, 102, 106, 255))
    d.rounded_rectangle(s(ox + 12, oy + 2, ox + 44, oy + 8), radius=3 * S, fill=(150, 30, 26, 255), outline=OUTLINE, width=S)
    # body
    d.rounded_rectangle(s(cx0 - 2, cy0 - 2, cx1 + 2, cy1 + 2), radius=12 * S, fill=OUTLINE)
    for x in range(int(cx0 * S), int(cx1 * S)):
        t = (x - cx0 * S) / ((cx1 - cx0) * S)
        shade = 1.0 - abs(t - 0.35) * 1.1
        col = lerp((44, 86, 30, 255), (140, 204, 80, 255), max(0.0, min(1.0, shade)))
        d.line([(x, int((cy0 + 8) * S)), (x, int((cy1 - 8) * S))], fill=col)
    d.rounded_rectangle(s(cx0, cy0, cx1, cy0 + 18), radius=11 * S, fill=(112, 176, 66, 255))
    d.rounded_rectangle(s(cx0, cy1 - 18, cx1, cy1), radius=11 * S, fill=(62, 112, 40, 255))
    d.rounded_rectangle(s(cx0, cy0, cx1, cy1), radius=11 * S, outline=OUTLINE, width=S)
    # label
    d.rectangle(s(cx0 + 2, cy0 + 26, cx1 - 2, cy0 + 54), fill=(232, 224, 190, 255), outline=OUTLINE, width=S)
    bug_icon(d, (cx0 + cx1) / 2, cy0 + 40, 10)
    # highlight
    d.rounded_rectangle(s(cx0 + 8, cy0 + 4, cx0 + 12, cy1 - 8), radius=2 * S, fill=(196, 236, 150, 150))


IMG = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))


def main(out_path):
    img = IMG
    d = ImageDraw.Draw(img)
    draw_sprayer(d, 0, 0)
    draw_canister(d, 200, 0)
    img = img.resize((W, H), Image.LANCZOS)
    img.save(out_path)


if __name__ == "__main__":
    main(sys.argv[1])
