"""Builds the Workshop preview image (PreviewImage.png) from the station sprite."""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

sprite_path, out_path = sys.argv[1], sys.argv[2]
W = H = 512
ANTON = "/usr/share/fonts/truetype/google-fonts/ofl/anton/Anton-Regular.ttf"
SANS = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed-Bold.ttf"

img = Image.new("RGBA", (W, H), (0, 0, 0, 255))
d = ImageDraw.Draw(img)
# deep-water background gradient
for y in range(H):
    t = y / (H - 1)
    d.line([(0, y), (W, y)], fill=(int(14 + 10 * t), int(30 + 14 * t), int(36 + 10 * t), 255))
# faint wall panel lines
for x in range(0, W, 64):
    d.line([(x, 0), (x, H)], fill=(30, 48, 54, 255))
for y in range(0, H, 64):
    d.line([(0, y), (W, y)], fill=(30, 48, 54, 255))

# grime splotches the janitor is about to deal with
grime = Image.new("RGBA", (W, H), (0, 0, 0, 0))
g = ImageDraw.Draw(grime)
for (x, y, r) in [(420, 400, 70), (80, 430, 55), (460, 120, 40)]:
    g.ellipse((x - r, y - r, x + r, y + r), fill=(60, 66, 26, 90))
img = Image.alpha_composite(img, grime.filter(ImageFilter.GaussianBlur(18)))

sprite = Image.open(sprite_path).convert("RGBA")
sprite = sprite.resize((int(sprite.width * 1.12), int(sprite.height * 1.12)), Image.LANCZOS)
img.alpha_composite(sprite, (18, H - sprite.height - 22))

d = ImageDraw.Draw(img)
title = ImageFont.truetype(ANTON, 70)
sub = ImageFont.truetype(SANS, 21)
w1 = d.textlength("OUTPOST ", font=title)
w2 = d.textlength("JANITOR", font=title)
x = (W - (w1 + w2)) / 2
d.text((x, 14), "OUTPOST", font=title, fill=(214, 178, 52, 255))
d.text((x + w1, 14), "JANITOR", font=title, fill=(236, 232, 214, 255))
lines = ["A workstation for", "Home & Harbor", "outposts.", "", "Scrubs walls,", "burns out nests,", "tidies up, hauls", "away the bodies."]
for i, line in enumerate(lines):
    d.text((318, 150 + i * 27), line, font=sub, fill=(170, 196, 192, 255))
# hazard stripe along the bottom
for k in range(-40, W + 40, 28):
    d.polygon([(k, H), (k + 14, H), (k + 30, H - 12), (k + 16, H - 12)], fill=(214, 178, 52, 255))

img.convert("RGB").save(out_path)
print("wrote", out_path)
