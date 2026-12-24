"""Draws the pictures of the mod's optional features (its settings) for the Workshop page, 1920x1080, matching the duty pictures.

python .tools/make_option_graphics.py .tools/workshop [name ...]
"""
import math
import os
import random
import sys
from PIL import Image, ImageDraw

import make_duty_graphics as duty
from make_duty_graphics import (S, W, H, OUT, YELLOW, CREAM, TEAL, GREEN, SANS, FLOOR, RX0, RX1, STAND, RUN, CARRY, DRAG, p, font,
                                rrect, text, background, box, limb, janitor, scurrywag, cabinet, bar, bottle, pesticide, sprayer,
                                crate, big, bubble, room, over, shadow, spray, captions, chevrons, deconstructor, trash_can)

GREY = (142, 166, 164, 255)
PURPLE = (172, 108, 214, 255)
ON = (104, 176, 84, 255)
CREW = dict(suit=(196, 104, 52, 255), dark=(154, 78, 40, 255), band=(222, 216, 196, 255), cap=(92, 66, 46, 255), brim=(92, 66, 46, 255), moustache=False)
PIRATE = dict(suit=(92, 58, 62, 255), dark=(70, 44, 48, 255), band=(44, 42, 40, 255), cap=(176, 44, 40, 255), brim=(132, 32, 32, 255), moustache=True)
MIDL, MIDR = 946, 974  # the gap between two rooms side by side


def toggle(d, x, y, on, w=176, h=80):
    """A switch; x, y = top left."""
    r = h / 2
    rrect(d, x, y, x + w, y + h, r, ON if on else (74, 88, 92, 255), width=max(3, h / 18))
    kx = x + w - r if on else x + r
    d.ellipse(p(*box((kx, y + r), r - h * .11)), fill=CREAM, outline=OUT, width=int(max(2, h / 24) * S))
    text(d, x + (w - h) / 2 + h * .1 if on else x + h + (w - h) / 2 - h * .1, y + r, "ON" if on else "OFF", font("impact.ttf", h * .5),
         (24, 44, 20, 255) if on else CREAM, "mm")


def header(d, words, sub, on):
    f = font("impact.ttf", 118)
    x = 84
    if on is not None:
        toggle(d, 84, 80, on)
        x = 292
    text(d, x, 120, words[0], f, YELLOW, "lm")
    text(d, x + d.textlength(words[0] + " ", font=f) / S, 120, words[1], f, CREAM, "lm")
    text(d, 84, 212, sub, font(SANS, 34), TEAL)
    if words[0] != "OPTIONAL":
        rrect(d, 1622, 76, 1840, 128, 10, (38, 56, 60, 255), outline=(92, 116, 118, 255), width=3)
        text(d, 1731, 101, "OPTIONAL", font(SANS, 30), CREAM, "mm")
        text(d, 1836, 142, "defaults shown" if on is None else "on by default" if on else "off by default", font(SANS, 24), GREY, "ra")


def two_rooms(d):
    room(d, RX0, MIDL)
    room(d, MIDR, RX1)


def dust(d, x, y, seed=2):
    rnd = random.Random(seed)
    for i in range(9):
        r = rnd.uniform(9, 24)
        d.ellipse(p(*box((x - i * 17 + rnd.uniform(-8, 8), y - r - rnd.uniform(0, 16)), r)), fill=(176, 188, 182, 190), outline=(110, 124, 120, 255), width=3 * S)


def streaks(d, x, ys):
    for yy, l in ys:
        d.line(p(x - l, yy, x, yy), fill=(150, 176, 174, 255), width=6 * S)


# ---- haul ass ----

def haul_ass(img):
    img = over(img, two_rooms)
    img = shadow(img, (400, 110), (1430, 140))

    def front(d):
        toggle(d, 116, 362, False, 128, 58)
        toggle(d, 1010, 362, True, 128, 58)
        janitor(d, 420, FLOOR - 12, CARRY, 1.18, held_front=lambda d, x, y: crate(d, x + 24, y + 34))
        text(d, 760, 640, "in a minute", font(SANS, 30), GREY, "mm")
        for i in range(3):
            d.ellipse(p(*box((724 + i * 36, 690), 7)), fill=GREY)
        dust(d, 1310, FLOOR)
        streaks(d, 1262, ((560, 130), (625, 180), (690, 110)))
        janitor(d, 1430, FLOOR - 12, RUN, 1.18, held_front=lambda d, x, y: sprayer(d, x + 6, y + 2), mood="angry")
        text(d, 1728, 660, "NOW!", font("impact.ttf", 58), YELLOW, "mm")
    return over(img, front)


# ---- scrap ----

def scrap(d, x, y):
    """A bent plate with a gear on it."""
    d.polygon([p(x - 27, y), p(x - 30, y - 15), p(x - 12, y - 23), p(x - 4, y - 14), p(x + 14, y - 27), p(x + 29, y - 11), p(x + 24, y)],
              fill=(142, 106, 84, 255), outline=OUT, width=3 * S)
    d.line(p(x - 23, y - 12, x - 13, y - 17), fill=(196, 152, 120, 255), width=3 * S)
    gx, gy = x + 6, y - 11
    for t in range(8):
        a = t * math.pi / 4
        limb(d, [(gx, gy), (gx + math.cos(a) * 11, gy + math.sin(a) * 11)], 5, (156, 168, 168, 255), ow=1.5)
    d.ellipse(p(*box((gx, gy), 9.5)), fill=(156, 168, 168, 255))
    d.ellipse(p(*box((gx, gy), 3.5)), fill=OUT)


scrap.zoom = 1.12


def find_scrap(img):
    img = over(img, room)
    img = shadow(img, (330, 180), (820, 110), (1480, 170))
    sprite = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Content", "Items", "JanitorStation.png")).convert("RGBA")
    k = 1.26
    sprite = sprite.resize((int(sprite.width * k * S), int(sprite.height * k * S)), Image.LANCZOS)
    img.alpha_composite(sprite, p(140, FLOOR + 6 - 320 * k))

    def front(d):
        janitor(d, 800, FLOOR - 12, STAND, 1.18, held_front=lambda d, x, y: big(d, scrap, x + 6, y + 8, 2.1))
        for sx, sy, r in ((985, 480, 17), (1000, 590, 12), (820, 640 - 270, 13)):
            d.polygon([p(sx, sy - r), p(sx + r * .25, sy - r * .25), p(sx + r, sy), p(sx + r * .25, sy + r * .25), p(sx, sy + r),
                       p(sx - r * .25, sy + r * .25), p(sx - r, sy), p(sx - r * .25, sy - r * .25)], fill=CREAM)
        chevrons(d, 1070, 640)
        cabinet(d, 1330, FLOOR - 440, 290, 440, "MATERIALS", [[scrap] * 3, [scrap] * 3, [scrap] * 2], (104, 122, 118, 255))
        # how full: two stacks
        text(d, 1732, 436, "64 max", font("impact.ttf", 42), CREAM, "mm")
        rrect(d, 1700, 470, 1764, 820, 10, (22, 32, 34, 255), width=4)
        d.rounded_rectangle(p(1708, 566, 1756, 812), radius=5 * S, fill=(178, 124, 88, 255))
        d.line(p(1700, 645, 1764, 645), fill=OUT, width=4 * S)
    return over(img, front)


# ---- psychosis ----

def ghosts(img, spots):
    """See-through purple scurrywags that aren't there."""
    for x, y, k, m, a in spots:
        layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
        scurrywag(ImageDraw.Draw(layer), x, y, k, m, wave=x)
        tint = Image.new("RGBA", img.size, PURPLE)
        tint = Image.blend(layer, tint, .55)
        tint.putalpha(layer.getchannel("A").point(lambda v: int(v * a)))
        img = Image.alpha_composite(img, tint)
    return img


def spiral(d, x, y, r, color=PURPLE):
    pts = [(x + math.cos(t / 9) * r * t / 130, y + math.sin(t / 9) * r * t / 130) for t in range(131)]
    d.line([p(*c) for c in pts], fill=OUT, width=int(9 * S), joint="curve")
    d.line([p(*c) for c in pts], fill=color, width=int(5 * S), joint="curve")


def psychosis(img):
    img = over(img, two_rooms)
    img = shadow(img, (215, 80), (520, 80), (800, 120), (1110, 80), (1410, 80), (1690, 120))
    img = ghosts(img, ((715, 500, .55, -1, .6), (790, 630, .5, 1, .5), (395, 446, .42, 1, .45)))
    img = over(img, lambda d: (scurrywag(d, 815, FLOOR, .8, -1), scurrywag(d, 1705, FLOOR, .8, -1)))
    look = dict(k=.98)

    def left(d):
        toggle(d, 116, 362, True, 128, 58)
        janitor(d, 200, FLOOR - 11, STAND, held_front=lambda d, x, y: pesticide(d, x + 5, y - 6), **look)
        janitor(d, 520, FLOOR - 11, dict(STAND, front_arm=((38, -200), (52, -268)), back_arm=((-34, -196), (-40, -262))), eyes="dizzy", **CREW, **look)
        spiral(d, 520, 452, 30)
        # held fire
        cx, cy = 368, 640
        d.ellipse(p(*box((cx, cy), 36)), fill=(206, 62, 48, 255), outline=OUT, width=4 * S)
        for dx in (-11, 11):
            d.rounded_rectangle(p(cx + dx - 6, cy - 17, cx + dx + 6, cy + 17), radius=3 * S, fill=CREAM)
    img = over(img, left)

    def right(d):
        toggle(d, 1010, 362, False, 128, 58)
        janitor(d, 1095, FLOOR - 11, STAND, held_front=lambda d, x, y: pesticide(d, x + 5, y - 6), **look)
        janitor(d, 1410, FLOOR - 11, dict(STAND, front_arm=((30, -176), (44, -128)), back_arm=((-24, -176), (-30, -126))), **CREW, **look)
    img = over(img, right)
    return spray(img, 1214, 571, 1610, 768, 5, 62, GREEN, seed=4, n=170)


# ---- bodies ----

def lying(img, x, y, k, look, angle):
    """Someone lying down; x, y = where their feet end up, roughly."""
    size = 900
    layer = Image.new("RGBA", (size * S, size * S), (0, 0, 0, 0))
    pose = dict(STAND, front_arm=((26, -168), (22, -112)), back_arm=((-16, -176), (-22, -120)))
    janitor(ImageDraw.Draw(layer), size / 2, size / 2, pose, k, eyes="dead", **look)
    layer = layer.rotate(angle, Image.BICUBIC)
    img.alpha_composite(layer, (int((x - size / 2) * S), int((y - size / 2) * S)))
    return img


def pet(d, x, y, k=1.0):
    """A small round pet, on its back."""
    c, dark = (222, 142, 62, 255), (178, 102, 42, 255)
    for dx in (-40, 38):
        limb(d, [(x + dx * k, y - 62 * k), (x + dx * 1.25 * k, y - 98 * k)], 17 * k, dark, ow=4)
    d.ellipse(p(x - 82 * k, y - 88 * k, x + 82 * k, y), fill=c, outline=OUT, width=4 * S)
    d.ellipse(p(x - 52 * k, y - 82 * k, x + 50 * k, y - 34 * k), fill=(242, 186, 116, 255))
    for ex in (-34, 6):
        for s in (-1, 1):
            d.line(p(x + (ex - 8) * k, y - (30 + 8 * s) * k, x + (ex + 8) * k, y - (30 - 8 * s) * k), fill=OUT, width=int(5 * S * k))
    limb(d, [(x - 22 * k, y - 11 * k), (x - 4 * k, y - 11 * k)], 3 * k, OUT, ow=1)


def flower(d, x, y, h, c):
    d.line(p(x, y, x, y - h), fill=(104, 156, 84, 255), width=6 * S)
    d.ellipse(p(x + 1, y - h * .55, x + 20, y - h * .38), fill=(104, 156, 84, 255))
    for t in range(6):
        a = t * math.pi / 3
        d.ellipse(p(*box((x + math.cos(a) * 11, y - h + math.sin(a) * 11), 8.5)), fill=c, outline=OUT, width=2 * S)
    d.ellipse(p(*box((x, y - h), 7)), fill=YELLOW, outline=OUT, width=2 * S)


def bodies(img):
    w = (RX1 - RX0 - 48) // 3
    xs = [RX0 + i * (w + 24) for i in range(3)]
    img = over(img, lambda d: [room(d, x, x + w) for x in xs])
    img = shadow(img, (230, 130), (500, 90), (960, 170), (1560, 130))
    img = lying(img, 414, FLOOR - 112, .95, PIRATE, 105)

    def front(d):
        for x, on in zip(xs, (True, True, False)):
            toggle(d, x + 30, 362, on, 128, 58)
        janitor(d, 510, FLOOR - 11, DRAG, .98)
        deconstructor(d, 810, FLOOR, 300, 345)
        d.line(p(960, 404, 960, 420), fill=YELLOW, width=10 * S)
        d.polygon([p(940, 416), p(980, 416), p(960, 438)], fill=YELLOW)
        scurrywag(d, 975, 399, .58, 1, dead=True)
        pet(d, 1550, FLOOR, 1.15)
        flower(d, 1696, FLOOR, 88, (226, 226, 236, 255))
        flower(d, 1732, FLOOR, 64, (214, 130, 160, 255))
        flower(d, 1408, FLOOR, 72, (150, 170, 226, 255))
    return over(img, front)


# ---- comments ----

def comments(img):
    img = over(img, room)
    img = shadow(img, (960, 120), (1660, 90))

    def front(d):
        trash_can(d, 1660, FLOOR)
        janitor(d, 940, FLOOR - 12, dict(STAND, back_arm=((-34, -182), (-14, -146)), front_arm=((42, -200), (72, -262))), 1.18)
        bubble(d, 402, 366, ["Someone left me a pile", "to sort. Lovely."], (870, 446))
        bubble(d, 352, 512, ["If I find one more wrench", "in the medicine cabinet..."], (870, 516))
        bubble(d, 330, 658, ["Another one for the chute."], (862, 640))
        bubble(d, 1130, 366, ["My sprayer's empty, and there's", "no ethanol to refill it with."], (1048, 440))
        bubble(d, 1130, 530, ["Empties go in the bin,", "not on the floor."], (1062, 520))
    return over(img, front)


# ---- all of them ----

SETTINGS = [
    ("Sort cabinets", "misplaced items go where they belong", True),
    ("Dispose of hostile humans", "dead pirates and raiders", True),
    ("Use the deconstructor", "small bodies go in, if it has room", True),
    ("Comment on their work", "in the chat", True),
    ("Pesticide psychosis", "a mild dose for people in the spray", True),
    ("Haul ass", "runs everywhere, not just after pests", False),
    ("Find scrap", "0.5 per work shift, up to 64", False),
    ("Dispose of pets", "dead ones, to be clear", False),
]


def overview(img):
    def front(d):
        cw, ch, gx, gy = 866, 142, 28, 18
        for i, (name, what, on) in enumerate(SETTINGS):
            x, y = RX0 + (i // 4) * (cw + gx), 290 + (i % 4) * (ch + gy)
            rrect(d, x, y, x + cw, y + ch, 16, (58, 76, 78, 255), width=5)
            d.line(p(x + 18, y + 7, x + cw - 18, y + 7), fill=(96, 112, 110, 255), width=3 * S)
            toggle(d, x + 34, y + 31, on)
            text(d, x + 246, y + 28, name, font(SANS, 42), CREAM)
            text(d, x + 246, y + 85, what, font(SANS, 28), TEAL)
        text(d, W / 2, 952, "Shown as they come. Change them in the mod settings menu; in multiplayer, the host's settings count for everyone.", font(SANS, 27), GREY, "ma")
        for k in range(-60, W + 60, 56):
            d.polygon([p(k, H), p(k + 28, H), p(k + 60, H - 26), p(k + 32, H - 26)], fill=YELLOW)
    return over(img, front)


OPTIONS = [
    ("options-overview", ("OPTIONAL", "FEATURES"), "Eight switches to make the janitor yours.", None, overview, None),
    ("option-haul-ass", ("HAUL", "ASS"), "The janitor is always running.", False, haul_ass,
     (("Off: walks to work", "and runs only after scurrywags"), ("On: runs to every job", "walls, bodies, cabinets, the lot"), ("Quick either way", "20% faster than usual while on duty"))),
    ("option-scrap", ("FINDS", "SCRAP"), "All that cleaning turns up something useful.", False, find_scrap,
     (("1 scrap every 2 work shifts", "while a janitor is assigned"), ("Up to two full stacks", "64, counting what you already have"), ("Goes into storage", "with your other materials"))),
    ("option-psychosis", ("PESTICIDE", "PSYCHOSIS"), "The can never hurts people, but breathing it in isn't great.", True, psychosis,
     (("On: a mild psychosis", "never above 25 out of 100"), ("On: janitors hold fire", "while someone's in the way"), ("Off: no side effects", "and they don't wait for people to move"))),
    ("option-bodies", ("WHOSE", "BODIES?"), "Three switches decide who gets hauled away, and where to.", None, bodies,
     (("Hostile humans", "dead pirates and raiders"), ("Small bodies: deconstructor", "off: they go to the station"), ("Pets", "off: left where they are"))),
    ("option-comments", ("JANITOR", "COMMENTS"), "They have opinions about your outpost.", True, comments,
     (("Tells you what's missing", "ethanol, pesticide, tools"), ("Remarks on the job", "with a few variations"), ("Off: works in silence", "no warnings about supplies either"))),
]


def main(out_dir, only):
    for name, words, sub, on, scene, facts in OPTIONS:
        if only and name not in only:
            continue
        img = scene(background())

        def labels(d):
            header(d, words, sub, on)
            if facts:
                captions(d, facts)
        img = over(img, labels)
        path = os.path.join(out_dir, name + ".png")
        img.convert("RGB").resize((W, H), Image.LANCZOS).save(path, optimize=True)
        print("wrote", path)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2:])
