"""Draws the Label Maker: a chunky handheld label printer, held by its grip, with a strip of label tape coming out of the top.

96x64 RGBA, used at scale 0.5 in game. Layout (unscaled pixels):
  label tape : x 58..80, y 2..16, white with printed marks
  body       : x 6..90, y 14..60, yellow casing, rounded
  screen     : x 14..50, y 20..34, dark green LCD with a line of text
  keypad     : x 14..50, y 38..54, 3 rows of keys
  print slot : x 56..82, y 14..18
Drawn at 4x and downsampled for smooth edges.
"""
import sys
from PIL import Image, ImageDraw

W, H = 96, 64
S = 4
OUTLINE = (24, 22, 20, 255)


def s(*v):
    return tuple(int(round(x * S)) for x in v)


def main(out_path):
    img = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # label tape sticking out of the print slot
    d.rectangle(s(60, 2, 80, 17), fill=(246, 244, 236, 255), outline=OUTLINE, width=S)
    for x in (63, 66, 70, 73, 76):
        d.rectangle(s(x, 6, x + 2, 12), fill=(40, 40, 40, 255))

    # body: yellow casing with a darker lower half for shading
    d.rounded_rectangle(s(6, 14, 90, 60), radius=8 * S, fill=(232, 182, 34, 255), outline=OUTLINE, width=int(1.5 * S))
    d.rounded_rectangle(s(8, 40, 88, 58), radius=6 * S, fill=(204, 150, 22, 255))
    d.line(s(12, 17, 84, 17), fill=(250, 214, 96, 255), width=S)

    # print slot
    d.rectangle(s(56, 14, 84, 19), fill=(54, 50, 46, 255), outline=OUTLINE, width=S)

    # screen
    d.rounded_rectangle(s(13, 21, 51, 35), radius=2 * S, fill=(40, 46, 40, 255), outline=OUTLINE, width=S)
    d.rectangle(s(15, 23, 49, 33), fill=(150, 190, 120, 255))
    for i, w in enumerate((6, 4, 7, 5)):
        x = 17 + i * 8
        d.rectangle(s(x, 26, x + w, 30), fill=(46, 66, 40, 255))

    # keypad: 3 rows of 4 keys
    for row in range(3):
        for col in range(4):
            x = 14 + col * 9
            y = 39 + row * 6
            d.rounded_rectangle(s(x, y, x + 7, y + 4), radius=S, fill=(70, 66, 62, 255))
            d.line(s(x + 1, y + 1, x + 6, y + 1), fill=(120, 116, 110, 255), width=S // 2)

    # big print button and grip ridges on the right
    d.ellipse(s(60, 26, 74, 40), fill=(196, 54, 40, 255), outline=OUTLINE, width=S)
    d.ellipse(s(63, 28, 70, 33), fill=(232, 110, 90, 255))
    for x in (78, 82, 86):
        d.line(s(x, 30, x, 54), fill=(170, 124, 18, 255), width=S)

    img = img.resize((W, H), Image.LANCZOS)
    img.save(out_path)
    print("wrote", out_path, img.size)


if __name__ == "__main__":
    main(sys.argv[1])
