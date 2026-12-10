"""Draws the Janitor's Station sprite (a utility locker with a mop and a bucket).

Output: a 256x320 RGBA PNG, drawn at 2x and downsampled for smooth edges.
"""
import sys
from PIL import Image, ImageDraw, ImageFilter

W, H = 256, 320
S = 2  # supersampling factor


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def vgrad(draw, box, top, bottom):
    x0, y0, x1, y1 = box
    for y in range(y0, y1):
        t = (y - y0) / max(1, (y1 - y0 - 1))
        draw.line([(x0, y), (x1 - 1, y)], fill=lerp(top, bottom, t))


def hgrad(draw, box, left, right):
    x0, y0, x1, y1 = box
    for x in range(x0, x1):
        t = (x - x0) / max(1, (x1 - x0 - 1))
        draw.line([(x, y0), (x, y1 - 1)], fill=lerp(left, right, t))


def main(out_path):
    img = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    s = lambda *v: tuple(int(x * S) for x in v)

    outline = (22, 26, 26, 255)

    # --- soft floor shadow
    shadow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.ellipse(s(10, 300, 250, 320), fill=(0, 0, 0, 110))
    shadow = shadow.filter(ImageFilter.GaussianBlur(6 * S))
    img = Image.alpha_composite(img, shadow)
    d = ImageDraw.Draw(img)

    # --- locker body
    lx0, ly0, lx1, ly1 = 14, 18, 164, 308
    d.rounded_rectangle(s(lx0 - 3, ly0 - 3, lx1 + 3, ly1 + 3), radius=6 * S, fill=outline)
    hgrad(d, s(lx0, ly0, lx1, ly1), (92, 108, 102, 255), (58, 70, 66, 255))
    # top cap
    vgrad(d, s(lx0, ly0, lx1, ly0 + 14), (122, 138, 130, 255), (84, 98, 92, 255))
    d.line(s(lx0, ly0 + 14, lx1, ly0 + 14), fill=outline, width=2 * S)

    # door panel
    dx0, dy0, dx1, dy1 = lx0 + 10, ly0 + 24, lx1 - 10, ly1 - 30
    d.rectangle(s(dx0 - 2, dy0 - 2, dx1 + 2, dy1 + 2), fill=(40, 48, 46, 255))
    hgrad(d, s(dx0, dy0, dx1, dy1), (104, 120, 113, 255), (70, 84, 79, 255))
    # vent slats
    for i in range(6):
        y = dy0 + 14 + i * 9
        d.rounded_rectangle(s(dx0 + 22, y, dx1 - 22, y + 4), radius=2 * S, fill=(30, 36, 35, 255))
        d.line(s(dx0 + 23, y + 5, dx1 - 23, y + 5), fill=(126, 142, 134, 255), width=1 * S)

    # sign plate with a mop-and-bucket pictogram
    px0, py0, px1, py1 = dx0 + 26, dy0 + 82, dx1 - 26, dy0 + 140
    d.rounded_rectangle(s(px0, py0, px1, py1), radius=4 * S, fill=(214, 178, 52, 255), outline=outline, width=2 * S)
    cx = (px0 + px1) / 2
    # bucket icon
    d.polygon(s(cx - 4, py0 + 30, cx + 18, py0 + 30, cx + 15, py0 + 50, cx - 1, py0 + 50), fill=outline)
    d.arc(s(cx - 3, py0 + 20, cx + 17, py0 + 40), start=180, end=360, fill=outline, width=2 * S)
    # mop icon
    d.line(s(cx - 16, py0 + 8, cx - 6, py0 + 44), fill=outline, width=3 * S)
    d.polygon(s(cx - 14, py0 + 42, cx + 0, py0 + 42, cx + 2, py0 + 52, cx - 16, py0 + 52), fill=outline)

    # handle + lock
    d.rounded_rectangle(s(dx1 - 16, dy0 + 70, dx1 - 8, dy0 + 112), radius=3 * S, fill=(34, 40, 40, 255))
    d.rounded_rectangle(s(dx1 - 15, dy0 + 72, dx1 - 9, dy0 + 108), radius=2 * S, fill=(150, 160, 156, 255))
    d.ellipse(s(dx1 - 15, dy0 + 120, dx1 - 9, dy0 + 126), fill=(30, 34, 34, 255))

    # hinges
    for hy in (dy0 + 12, dy1 - 24):
        d.rectangle(s(dx0 - 4, hy, dx0 + 2, hy + 14), fill=(38, 44, 44, 255))

    # rivets
    for rx in (lx0 + 5, lx1 - 7):
        for ry in range(ly0 + 22, ly1 - 26, 26):
            d.ellipse(s(rx, ry, rx + 3, ry + 3), fill=(140, 154, 148, 255))

    # hazard stripe base
    bx0, by0, bx1, by1 = lx0, ly1 - 24, lx1, ly1
    d.rectangle(s(bx0, by0, bx1, by1), fill=(214, 178, 52, 255))
    stripe = Image.new("RGBA", img.size, (0, 0, 0, 0))
    st = ImageDraw.Draw(stripe)
    for k in range(-40, 200, 18):
        st.polygon(s(bx0 + k, by1, bx0 + k + 9, by1, bx0 + k + 33, by0, bx0 + k + 24, by0), fill=(30, 30, 28, 255))
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rectangle(s(bx0, by0, bx1, by1), fill=255)
    img.paste(stripe, (0, 0), Image.composite(stripe.split()[3], Image.new("L", img.size, 0), mask))
    d = ImageDraw.Draw(img)
    d.line(s(bx0, by0, bx1, by0), fill=outline, width=2 * S)

    # grime on the locker (subtle)
    grime = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(grime)
    gd.ellipse(s(lx0 + 6, ly1 - 70, lx0 + 70, ly1 - 20), fill=(40, 46, 20, 70))
    gd.ellipse(s(lx1 - 60, ly0 + 30, lx1 - 10, ly0 + 70), fill=(30, 34, 18, 45))
    grime = grime.filter(ImageFilter.GaussianBlur(8 * S))
    body_mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(body_mask).rectangle(s(lx0, ly0, lx1, ly1 - 24), fill=255)
    img = Image.composite(Image.alpha_composite(img, grime), img, body_mask)
    d = ImageDraw.Draw(img)

    # --- mop leaning on the locker's right side
    d.line(s(232, 40, 182, 290), fill=outline, width=9 * S)
    d.line(s(232, 40, 182, 290), fill=(150, 112, 70, 255), width=5 * S)
    d.line(s(231, 44, 207, 160), fill=(182, 140, 92, 255), width=2 * S)
    # mop head
    for i in range(9):
        x = 160 + i * 6
        d.line(s(178, 286, x, 312), fill=outline, width=5 * S)
        d.line(s(178, 286, x, 311), fill=(196, 192, 170, 255), width=3 * S)
    d.rounded_rectangle(s(168, 280, 192, 292), radius=3 * S, fill=(70, 74, 78, 255), outline=outline, width=2 * S)

    # --- bucket in front of the mop
    bk = (196, 252, 250, 308)
    d.polygon(s(bk[0] - 3, bk[1] - 3, bk[2] + 3, bk[1] - 3, bk[2] - 4, bk[3] + 3, bk[0] + 4, bk[3] + 3), fill=outline)
    bucket = Image.new("RGBA", img.size, (0, 0, 0, 0))
    bd = ImageDraw.Draw(bucket)
    hgrad(bd, s(bk[0], bk[1], bk[2], bk[3]), (236, 198, 60, 255), (178, 140, 30, 255))
    bmask = Image.new("L", img.size, 0)
    ImageDraw.Draw(bmask).polygon(s(bk[0], bk[1], bk[2], bk[1], bk[2] - 6, bk[3], bk[0] + 6, bk[3]), fill=255)
    img.paste(bucket, (0, 0), bmask)
    d = ImageDraw.Draw(img)
    d.rectangle(s(bk[0] - 2, bk[1] - 4, bk[2] + 2, bk[1] + 2), fill=(120, 96, 26, 255), outline=outline, width=1 * S)
    d.ellipse(s(bk[0] + 4, bk[1] - 3, bk[2] - 4, bk[1] + 3), fill=(70, 96, 92, 255))  # dirty water
    d.arc(s(bk[0] + 2, bk[1] - 26, bk[2] - 2, bk[1] + 8), start=200, end=340, fill=outline, width=2 * S)
    d.line(s(bk[0] + 8, bk[3] - 12, bk[2] - 8, bk[3] - 12), fill=(150, 116, 24, 255), width=2 * S)

    # spray bottle on top of the locker
    sx = 48
    d.rounded_rectangle(s(sx - 1, -1 + 4, sx + 23, 19 + 0), radius=3 * S, fill=outline)
    d.rounded_rectangle(s(sx, 5, sx + 22, 18), radius=3 * S, fill=(80, 150, 200, 255))
    d.rectangle(s(sx + 6, 0, sx + 14, 6), fill=(40, 44, 48, 255))
    d.polygon(s(sx + 14, 1, sx + 26, 2, sx + 26, 5, sx + 14, 5), fill=(40, 44, 48, 255))

    img = img.resize((W, H), Image.LANCZOS)
    img.save(out_path)
    print("wrote", out_path, img.size)


if __name__ == "__main__":
    main(sys.argv[1])
