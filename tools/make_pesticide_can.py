"""Draws the Pesticide Can: an upright aerosol can whose nozzle points right (the item's forward direction).

64x128 RGBA, used at scale 0.5 in game. Layout (unscaled pixels):
  actuator + nozzle : top, nozzle orifice at about (52, 15), pointing right
  dome              : y 24..40
  body              : x 10..54, y 34..124, green with a yellow hazard band and a bug label
Drawn at 4x and downsampled for smooth edges.
"""
import sys
from PIL import Image, ImageDraw

W, H = 64, 128
S = 4
OUTLINE = (20, 24, 22, 255)


def s(*v):
    return tuple(int(round(x * S)) for x in v)


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def cylinder_fill(img, box, dark, light, peak=0.32):
    """Horizontal shading that reads as a cylinder lit from the upper left."""
    x0, y0, x1, y1 = [int(v * S) for v in box]
    d = ImageDraw.Draw(img)
    for x in range(x0, x1):
        t = (x - x0) / max(1, x1 - x0 - 1)
        shade = max(0.0, 1.0 - abs(t - peak) * 1.6)
        d.line([(x, y0), (x, y1 - 1)], fill=lerp(dark, light, shade))


def clip_paste(dst, layer, mask_box, radius):
    mask = Image.new("L", dst.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(s(*mask_box), radius=radius * S, fill=255)
    alpha = Image.composite(layer.getchannel("A"), Image.new("L", dst.size, 0), mask)
    dst.paste(layer, (0, 0), alpha)


def bug_icon(d, cx, cy, r):
    d.ellipse(s(cx - r, cy - r, cx + r, cy + r), fill=(236, 226, 190, 255), outline=OUTLINE, width=S)
    br = r * 0.45
    ink = (40, 34, 30, 255)
    d.ellipse(s(cx - br * 0.8, cy - br, cx + br * 0.8, cy + br * 1.1), fill=ink)
    d.ellipse(s(cx - br * 0.5, cy - br * 1.6, cx + br * 0.5, cy - br * 0.8), fill=ink)
    for k in (-1, 0, 1):
        y = cy + k * br * 0.6
        d.line(s(cx - br * 0.8, y, cx - br * 1.5, y + k * 1.5 - 1), fill=ink, width=max(1, S // 2))
        d.line(s(cx + br * 0.8, y, cx + br * 1.5, y + k * 1.5 - 1), fill=ink, width=max(1, S // 2))
    off = r * 0.7
    d.line(s(cx - off, cy + off, cx + off, cy - off), fill=(196, 40, 32, 255), width=int(S * r * 0.22))


def main(out_path):
    img = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    bx0, by0, bx1, by1 = 10, 34, 54, 124

    # actuator (the button you press) with the nozzle sticking out to the right
    d.rounded_rectangle(s(20, 6, 44, 24), radius=4 * S, fill=OUTLINE)
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    cylinder_fill(layer, (22, 8, 42, 22), (150, 28, 24, 255), (232, 80, 64, 255))
    clip_paste(img, layer, (22, 8, 42, 22), 3)
    d.rounded_rectangle(s(40, 11, 54, 19), radius=2 * S, fill=OUTLINE)
    d.rectangle(s(42, 13, 52, 17), fill=(214, 168, 46, 255))
    d.ellipse(s(50, 13, 54, 17), fill=OUTLINE)

    # dome / shoulder
    d.ellipse(s(bx0 - 1, 21, bx1 + 1, 47), fill=OUTLINE)
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    cylinder_fill(layer, (bx0, 22, bx1, 46), (120, 126, 132, 255), (226, 230, 234, 255))
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).ellipse(s(bx0 + 1, 22, bx1 - 1, 46), fill=255)
    img.paste(layer, (0, 0), Image.composite(layer.getchannel("A"), Image.new("L", img.size, 0), mask))
    d.rounded_rectangle(s(20, 21, 44, 25), radius=1 * S, fill=(96, 100, 104, 255), outline=OUTLINE, width=S)

    # body
    d.rounded_rectangle(s(bx0 - 2, by0 - 2, bx1 + 2, by1 + 2), radius=4 * S, fill=OUTLINE)
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    cylinder_fill(layer, (bx0, by0, bx1, by1), (40, 82, 28, 255), (150, 212, 88, 255))
    ld = ImageDraw.Draw(layer)
    # hazard band near the top
    hb0, hb1 = by0 + 6, by0 + 16
    ld.rectangle(s(bx0, hb0, bx1, hb1), fill=(222, 182, 40, 255))
    for i in range(-2, 10):
        x = bx0 + i * 7
        ld.polygon([s(x, hb1), s(x + 3.5, hb1), s(x + 13.5, hb0), s(x + 10, hb0)], fill=(30, 30, 30, 255))
    band_mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(band_mask).rectangle(s(bx0, hb0, bx1, hb1), fill=255)
    stripes_only = layer.copy()
    layer2 = Image.new("RGBA", img.size, (0, 0, 0, 0))
    cylinder_fill(layer2, (bx0, by0, bx1, by1), (40, 82, 28, 255), (150, 212, 88, 255))
    layer2.paste(stripes_only, (0, 0), band_mask)
    l2d = ImageDraw.Draw(layer2)
    l2d.line(s(bx0, hb0, bx1, hb0), fill=OUTLINE, width=S)
    l2d.line(s(bx0, hb1, bx1, hb1), fill=OUTLINE, width=S)
    # label panel
    l2d.rounded_rectangle(s(bx0 + 4, by0 + 24, bx1 - 4, by0 + 66), radius=3 * S, fill=(232, 224, 190, 255), outline=OUTLINE, width=S)
    # bottom rim
    l2d.rectangle(s(bx0, by1 - 6, bx1, by1), fill=(110, 116, 120, 255))
    l2d.line(s(bx0, by1 - 6, bx1, by1 - 6), fill=OUTLINE, width=S)
    # highlight
    l2d.rounded_rectangle(s(bx0 + 5, by0 + 2, bx0 + 9, by1 - 8), radius=2 * S, fill=(200, 238, 160, 140))
    clip_paste(img, layer2, (bx0, by0, bx1, by1), 3)
    d.rounded_rectangle(s(bx0, by0, bx1, by1), radius=3 * S, outline=OUTLINE, width=S)

    bug_icon(d, (bx0 + bx1) / 2, by0 + 45, 13)

    img = img.resize((W, H), Image.LANCZOS)
    img.save(out_path)


if __name__ == "__main__":
    main(sys.argv[1])
