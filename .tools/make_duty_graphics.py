"""Draws the six "janitor duty" pictures for the Workshop page (1920x1080), in the style of make_label_maker_graphic.py.

python .tools/make_duty_graphics.py .tools/workshop [number ...]
"""
import math
import os
import random
import sys
from PIL import Image, ImageDraw, ImageFilter

import make_label_maker_graphic as base
from make_label_maker_graphic import (S, W, H, OUT, YELLOW, CREAM, TEAL, BLUE, p, font, rrect, text, background, cabinet,
                                      bottle, bar, can, hop)

SANS = "DejaVuSansCondensed-Bold.ttf"
SUIT, SUIT_DARK = (66, 116, 136, 255), (48, 88, 106, 255)
SKIN = (226, 178, 142, 255)
FLOOR = 846
GREEN = (134, 206, 92, 255)
RX0, RX1, RY0 = 80, 1840, 300


def limb(d, pts, width, fill, ow=4):
    """A rounded limb through the points, with an outline."""
    for w, c in ((width + 2 * ow, OUT), (width, fill)):
        for a, b in zip(pts, pts[1:]):
            d.line(p(*a, *b), fill=c, width=int(w * S))
        for a in pts:
            d.ellipse(p(a[0] - w / 2, a[1] - w / 2, a[0] + w / 2, a[1] + w / 2), fill=c)


def janitor(d, x, y, pose, k=1.0, flip=False, held=None, held_front=None, mood="calm",
            suit=SUIT, dark=SUIT_DARK, band=YELLOW, cap=YELLOW, brim=(178, 142, 34, 255), moustache=True, eyes="open"):
    """The janitor, standing on y. Pose: joints in units from the feet, x forwards."""
    m = -1 if flip else 1

    def q(pt):
        return x + pt[0] * k * m, y + pt[1] * k

    hip, neck, head = pose["hip"], pose["neck"], pose["head"]

    def leg(knee, foot, fill):
        limb(d, [q(hip), q(knee), q(foot)], 36 * k, fill)
        fx, fy = q(foot)
        limb(d, [(fx, fy + 4 * k), (fx + 22 * k * m, fy + 8 * k)], 26 * k, (44, 42, 40, 255))

    def arm(elbow, hand, fill):
        sh = (neck[0], neck[1] + 16)
        limb(d, [q(sh), q(elbow), q(hand)], 27 * k, fill)
        hx, hy = q(hand)
        d.ellipse(p(hx - 18 * k, hy - 18 * k, hx + 18 * k, hy + 18 * k), fill=(240, 196, 60, 255), outline=OUT, width=int(4 * S * k))

    arm(*pose["back_arm"], dark)
    if held:
        held(d, *q(pose["back_arm"][1]))
    leg(*pose["back_leg"], dark)
    leg(*pose["front_leg"], suit)
    limb(d, [q(hip), q((neck[0], neck[1] + 22))], 78 * k, suit)
    # hi-vis band and belt
    (ax, ay), (bx, by) = q(hip), q((neck[0], neck[1] + 22))
    n = math.dist((ax, ay), (bx, by))
    ux, uy = (bx - ax) / n, (by - ay) / n
    for at, c, half in ((.60, band, 10), (.04, (44, 42, 40, 255), 6)):
        cx, cy = ax + (bx - ax) * at, ay + (by - ay) * at
        d.polygon([p(cx + (-uy * s + ux * e) * 1, cy + (ux * s + uy * e) * 1) for s, e in
                   ((-38 * k, -half * k), (38 * k, -half * k), (38 * k, half * k), (-38 * k, half * k))], fill=c)
    # head: neck, face, moustache, cap
    limb(d, [q(neck), q(head)], 24 * k, SKIN)
    hx, hy = q(head)
    r = 37 * k
    d.ellipse(p(hx - r, hy - r, hx + r, hy + r), fill=SKIN, outline=OUT, width=int(4 * S * k))
    ex = hx + 15 * k * m
    if eyes == "dead":
        for s in (-1, 1):
            d.line(p(ex - 6 * k, hy - 2 * k - 6 * k * s, ex + 6 * k, hy - 2 * k + 6 * k * s), fill=OUT, width=int(4 * S * k))
    elif eyes == "dizzy":
        d.ellipse(p(ex - 10 * k, hy - 12 * k, ex + 10 * k, hy + 8 * k), fill=CREAM, outline=OUT, width=int(3 * S * k))
        d.ellipse(p(ex - 4 * k, hy - 6 * k, ex + 4 * k, hy + 2 * k), outline=(150, 84, 190, 255), width=int(3 * S * k))
    else:
        d.ellipse(p(ex - 4.5 * k, hy - 7 * k, ex + 4.5 * k, hy + 4 * k), fill=OUT)
    if mood == "angry":
        d.line(p(ex - 12 * k * m, hy - 17 * k, ex + 11 * k * m, hy - 9 * k), fill=OUT, width=int(5 * S * k))
    nx = hx + 35 * k * m
    d.ellipse(p(nx - 9 * k, hy - 3 * k, nx + 9 * k, hy + 13 * k), fill=(214, 156, 122, 255), outline=OUT, width=int(3 * S * k))
    if moustache:
        limb(d, [(hx + 10 * k * m, hy + 18 * k), (hx + 30 * k * m, hy + 17 * k)], 10 * k, (112, 104, 96, 255), ow=2.5 * k)
    ear = hx - 8 * k * m
    d.ellipse(p(ear - 7 * k, hy - 5 * k, ear + 7 * k, hy + 13 * k), fill=(214, 156, 122, 255), outline=OUT, width=int(3 * S * k))
    d.pieslice(p(hx - 41 * k, hy - 46 * k, hx + 41 * k, hy + 26 * k), 180, 360, fill=cap, outline=OUT, width=int(4 * S * k))
    limb(d, [(hx + 4 * k * m, hy - 12 * k), (hx + 56 * k * m, hy - 10 * k)], 8 * k, brim, ow=3.5 * k)
    d.ellipse(p(hx - 5 * k, hy - 50 * k, hx + 5 * k, hy - 41 * k), fill=brim, outline=OUT, width=int(2 * S * k))
    if held_front:
        held_front(d, *q(pose["front_arm"][1]))
    arm(*pose["front_arm"], suit)


STAND = dict(hip=(0, -148), neck=(4, -246), head=(12, -300), back_leg=((-14, -78), (-26, -16)), front_leg=((22, -80), (16, -16)),
             back_arm=((26, -184), (74, -196)), front_arm=((34, -190), (86, -214)))
RUN = dict(hip=(-14, -152), neck=(22, -244), head=(40, -294), back_leg=((-26, -84), (-96, -70)), front_leg=((48, -112), (70, -26)),
           back_arm=((-22, -186), (-58, -156)), front_arm=((74, -198), (126, -226)))
DRAG = dict(hip=(-2, -146), neck=(34, -236), head=(56, -286), back_leg=((-34, -82), (-66, -16)), front_leg=((38, -92), (46, -16)),
            back_arm=((-8, -184), (-66, -132)), front_arm=((-2, -166), (-72, -120)))
CARRY = dict(hip=(-4, -148), neck=(-4, -246), head=(6, -300), back_leg=((-22, -80), (-52, -20)), front_leg=((30, -88), (40, -16)),
             back_arm=((28, -170), (84, -166)), front_arm=((14, -164), (66, -150)))


# ---- tools ----

def pesticide(d, x, y, k=1.0, m=1):
    rrect(d, x - 17 * k, y - 42 * k, x + 17 * k, y + 36 * k, 7 * k, (112, 182, 76, 255), width=3.5)
    d.rectangle(p(x - 15 * k, y - 34 * k, x + 15 * k, y - 22 * k), fill=YELLOW)
    for i in (-12, -2, 8):
        d.polygon([p(x + i * k, y - 22 * k), p(x + (i + 5) * k, y - 22 * k), p(x + (i + 9) * k, y - 34 * k), p(x + (i + 4) * k, y - 34 * k)], fill=OUT)
    rrect(d, x - 9 * k, y - 57 * k, x + 9 * k, y - 41 * k, 3 * k, (206, 62, 48, 255), width=3)
    a, b = sorted((x + 6 * k * m, x + 21 * k * m))
    rrect(d, a, y - 56 * k, b, y - 47 * k, 2 * k, (206, 62, 48, 255), width=3)


def sprayer(d, x, y):
    limb(d, [(x + 4, y + 6), (x - 4, y + 34)], 17, (58, 62, 64, 255), ow=3.5)
    rrect(d, x - 34, y - 24, x + 46, y + 6, 7, (222, 120, 50, 255), width=3.5)
    rrect(d, x + 44, y - 18, x + 104, y - 5, 4, (120, 132, 134, 255), width=3.5)
    rrect(d, x + 102, y - 24, x + 118, y + 1, 4, (58, 62, 64, 255), width=3.5)
    rrect(d, x - 28, y - 66, x + 18, y - 22, 10, (122, 196, 226, 255), width=3.5)
    d.line(p(x - 18, y - 54, x - 18, y - 36), fill=(206, 236, 246, 255), width=5 * S)


def crate(d, x, y, w=150, h=92):
    """x = middle, y = bottom."""
    rrect(d, x - w / 2, y - h, x + w / 2, y, 6, (128, 142, 142, 255), width=4)
    for i in (1, 2):
        yy = y - h + i * h / 3
        d.line(p(x - w / 2 + 6, yy, x + w / 2 - 6, yy), fill=(88, 100, 100, 255), width=4 * S)
    for sx in (x - w / 2 + 14, x + w / 2 - 14):
        d.line(p(sx, y - h + 5, sx, y - 5), fill=(88, 100, 100, 255), width=8 * S)


# ---- creatures and rooms ----

def curve(a, c, b, n=16):
    return [((1 - s) ** 2 * a[0] + 2 * s * (1 - s) * c[0] + s * s * b[0], (1 - s) ** 2 * a[1] + 2 * s * (1 - s) * c[1] + s * s * b[1])
            for s in (i / n for i in range(n + 1))]


def scurrywag(d, x, y, k=1.0, m=1, dead=False, wave=0.0, lift=0):
    """A fat bronze worm with a mouth full of teeth. x, y = under its middle; m = 1 looks right; lift = raises the tail."""
    f = -1 if dead else 1
    top = y - (54 if dead else 47) * k
    skin = (150, 112, 82, 255)

    def q(px, py):
        return x + px * k * m, top + py * k * f
    body = [(-120 + i * 6, -7 + 7 * math.sin(i / 34 * math.pi * 1.5 + wave) - f * lift * (1 - i / 33) ** 2,
             9 + 29 * math.sin(min(1, i / 24) * math.pi / 2)) for i in range(34)]
    bx, by, r = body[-1]
    gape = 12 if dead else 24
    jaws = []
    for s in (-1, 1):
        tip = (bx + 112, by + s * gape)
        outer = curve((bx, by + s * (r - 1)), (bx + 78, by + s * (r + 8)), tip)
        inner = curve(tip, (bx + 72, by + s * gape * .55), (bx + 32, by))
        jaws.append((s, outer, inner))
    for s, outer, inner in jaws:
        pts = [p(*q(*c)) for c in outer + inner + [(bx, by)]]
        d.polygon(pts, fill=skin, outline=OUT, width=int(8 * S))
        d.line([p(*q(*c)) for c in outer], fill=OUT, width=int(8 * S), joint="curve")
    for cx_, cy_, r_ in body:
        cx, cy = q(cx_, cy_)
        d.ellipse(p(*box((cx, cy), r_ * k + 4)), fill=OUT)
    d.polygon([p(*q(*c)) for c in jaws[0][2] + jaws[1][2][::-1]], fill=(52, 74, 44, 255))
    for s, outer, inner in jaws:
        d.polygon([p(*q(*c)) for c in outer + inner + [(bx, by)]], fill=skin)
        d.line([p(*q(*c)) for c in inner], fill=OUT, width=int(3 * S), joint="curve")
        for i in range(1, 15, 2):
            (x0, y0), (x1, y1) = inner[i], inner[i + 1]
            h = 8 + gape * .22
            d.polygon([p(*q(x0 + 3, y0)), p(*q(x1 - 3, y1)), p(*q((x0 + x1) / 2, (y0 + y1) / 2 - s * h))], fill=(240, 238, 222, 255), outline=OUT, width=int(1.2 * S))
    for cx_, cy_, r_ in body:
        d.ellipse(p(*box(q(cx_, cy_), r_ * k)), fill=skin)
    for cx_, cy_, r_ in body[6:]:  # shine along the back
        d.ellipse(p(*box(q(cx_, cy_ - r_ * .42), r_ * k * .30)), fill=(196, 156, 118, 255))
    for i in (9, 15, 21, 27):  # rings
        cx_, cy_, r_ = body[i]
        d.arc(p(*box(q(cx_ - 6, cy_), r_ * k * .95)), *((290, 70) if m > 0 else (110, 250)), fill=(112, 80, 58, 255), width=int(4 * S * k))
    for i in (12, 18, 25):  # stubby feet
        cx_, cy_, r_ = body[i]
        limb(d, [q(cx_, cy_ + r_ - 4), q(cx_ + 4, cy_ + r_ + 7)], 11 * k, (96, 70, 54, 255), ow=3)
    ex, ey = q(bx + 14, by - r * .5)
    if dead:
        for s in (-1, 1):
            d.line(p(ex - 8 * k, ey - 8 * k * s, ex + 8 * k, ey + 8 * k * s), fill=OUT, width=int(5 * S))
    else:
        d.ellipse(p(*box((ex, ey), 9 * k)), fill=(236, 226, 120, 255), outline=OUT, width=int(3 * S))
        d.ellipse(p(*box((ex + 2.5 * m * k, ey), 3.6 * k)), fill=OUT)


def box(c, r):
    return c[0] - r, c[1] - r, c[0] + r, c[1] + r


def vent(d, x, y, w=250, h=190):
    rrect(d, x, y, x + w, y + h, 10, (112, 130, 126, 255), width=5)
    rrect(d, x + 22, y + 22, x + w - 22, y + h - 22, 5, (20, 26, 28, 255), width=4)
    for i in range(6):
        yy = y + 38 + i * (h - 70) / 5.4
        d.line(p(x + 28, yy, x + w - 28, yy), fill=(76, 90, 88, 255), width=8 * S)
    for cx in (x + 11, x + w - 11):
        for cy in (y + 11, y + h - 11):
            d.ellipse(p(*box((cx, cy), 4)), fill=(46, 56, 56, 255))


def room(d, RX0=RX0, RX1=RX1):
    """The room the scene happens in: wall panels, a pipe, two lamps and the floor."""
    d.rounded_rectangle(p(RX0, RY0, RX1, FLOOR + 34), radius=16 * S, fill=(58, 76, 78, 255), outline=OUT, width=6 * S)
    for i, x in enumerate(range(RX0 + 6, RX1 - 6, 220)):
        d.rectangle(p(x + 3, RY0 + 44, min(x + 217, RX1 - 8), FLOOR - 4), fill=(64, 84, 86, 255) if i % 2 else (61, 80, 82, 255))
        d.line(p(x, RY0 + 40, x, FLOOR), fill=(44, 60, 62, 255), width=4 * S)
        for yy in (RY0 + 60, FLOOR - 22):
            for xx in (x + 16, x + 204):
                if xx < RX1 - 12:
                    d.ellipse(p(*box((xx, yy), 4)), fill=(44, 60, 62, 255))
    d.rectangle(p(RX0 + 6, RY0 + 14, RX1 - 6, RY0 + 34), fill=(96, 112, 110, 255))
    d.line(p(RX0 + 6, RY0 + 18, RX1 - 6, RY0 + 18), fill=(134, 150, 146, 255), width=3 * S)
    d.line(p(RX0 + 6, RY0 + 36, RX1 - 6, RY0 + 36), fill=OUT, width=4 * S)
    d.rounded_rectangle(p(RX0 + 3, FLOOR, RX1 - 3, FLOOR + 31), radius=10 * S, fill=(92, 106, 104, 255))
    d.line(p(RX0 + 4, FLOOR, RX1 - 4, FLOOR), fill=OUT, width=5 * S)
    for x in range(RX0 + 30, RX1 - 40, 46):
        d.line(p(x, FLOOR + 15, x + 24, FLOOR + 15), fill=(66, 80, 78, 255), width=5 * S)


def over(img, draw, blur=0):
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    draw(ImageDraw.Draw(layer))
    if blur:
        layer = layer.filter(ImageFilter.GaussianBlur(blur * S))
    return Image.alpha_composite(img, layer)


def shadow(img, *spots):
    return over(img, lambda d: [d.ellipse(p(x - w, FLOOR - 7, x + w, FLOOR + 12), fill=(0, 0, 0, 120)) for x, w in spots], 5)


def spray(img, x0, y0, x1, y1, w0, w1, color, seed=1, n=130):
    """A cone of mist from (x0, y0) to (x1, y1)."""
    rnd = random.Random(seed)
    ang = math.atan2(y1 - y0, x1 - x0)
    nx, ny = -math.sin(ang), math.cos(ang)

    def cone(d):
        d.polygon([p(x0 + nx * w0, y0 + ny * w0), p(x1 + nx * w1, y1 + ny * w1), p(x1 - nx * w1, y1 - ny * w1), p(x0 - nx * w0, y0 - ny * w0)], fill=color[:3] + (90,))

    def puffs(d):
        for _ in range(n):
            t = rnd.random() ** .8
            o = rnd.uniform(-1, 1) * (w0 + (w1 - w0) * t)
            r = 5 + 24 * t * rnd.uniform(.5, 1)
            d.ellipse(p(*box((x0 + (x1 - x0) * t + nx * o, y0 + (y1 - y0) * t + ny * o), r)), fill=color[:3] + (rnd.randint(50, 120),))

    def drops(d):
        for _ in range(n // 2):
            t = rnd.random()
            o = rnd.uniform(-1, 1) * (w0 + (w1 - w0) * t)
            d.ellipse(p(*box((x0 + (x1 - x0) * t + nx * o, y0 + (y1 - y0) * t + ny * o), rnd.uniform(2, 4.5))), fill=(236, 250, 226, 200))
    return over(over(over(img, cone, 14), puffs, 5), drops)


def bubble(d, x, y, lines, tip):
    """A speech bubble; x, y = top left, tip = where it points."""
    f = font(SANS, 29)
    w = max(d.textlength(t, font=f) for t in lines) / S + 52
    h = 38 * len(lines) + 34
    side = x + w if tip[0] > x + w else x
    inward = -10 if side > x else 10
    cy = min(max(tip[1] - 14, y + 30), y + h - 34)
    rrect(d, x, y, x + w, y + h, 22, CREAM, width=4)
    d.polygon([p(side + inward, cy - 17), p(side + inward, cy + 17), p(*tip)], fill=CREAM, outline=OUT, width=4 * S)
    a, b = sorted((side + inward * 1.8, side + inward * .35))
    d.rectangle(p(a, cy - 20, b, cy + 20), fill=CREAM)
    for i, t in enumerate(lines):
        text(d, x + w / 2, y + 17 + 38 * i, t, f, (38, 42, 42, 255), "ma")


def frame(d, number, words, sub, facts):
    f = font("impact.ttf", 118)
    rrect(d, 80, 62, 196, 178, 18, YELLOW, width=5)
    text(d, 138, 120, str(number), font("impact.ttf", 92), (30, 30, 28, 255), "mm")
    text(d, 226, 120, words[0], f, YELLOW, "lm")
    text(d, 226 + d.textlength(words[0] + " ", font=f) / S, 120, words[1], f, CREAM, "lm")
    text(d, 84, 212, sub, font(SANS, 34), TEAL)
    # which of the six this is
    for i in range(6):
        cx = 1592 + i * 47
        on = i + 1 == number
        d.ellipse(p(*box((cx, 104), 19)), fill=YELLOW if on else (38, 56, 60, 255), outline=YELLOW if on else (92, 116, 118, 255), width=3 * S)
        text(d, cx, 103, str(i + 1), font(SANS, 21), (30, 30, 28, 255) if on else (142, 166, 164, 255), "mm")
    text(d, 1846, 140, "most urgent first", font(SANS, 24), (142, 166, 164, 255), "ra")
    captions(d, facts)


def captions(d, facts):
    """Three facts under the scene, and the hazard stripe."""
    cw = (RX1 - RX0) / 3
    for i, (a, b) in enumerate(facts):
        cx = RX0 + cw * (i + .5)
        text(d, cx, 912, a, font(SANS, 31), CREAM, "ma")
        text(d, cx, 957, b, font(SANS, 25), TEAL, "ma")
        if i:
            d.line(p(RX0 + cw * i, 914, RX0 + cw * i, 986), fill=(62, 84, 88, 255), width=3 * S)
    for k in range(-60, W + 60, 56):
        d.polygon([p(k, H), p(k + 28, H), p(k + 60, H - 26), p(k + 32, H - 26)], fill=YELLOW)


# ---- the six duties ----

def duty1(img):
    img = shadow(img, (560, 130), (1160, 160), (1510, 160), (300, 130))
    img = over(img, lambda d: (scurrywag(d, 312, FLOOR, .92, -1, dead=True), scurrywag(d, 1500, FLOOR, 1.12, 1, wave=1.2),
                               scurrywag(d, 1160, FLOOR, 1.2, -1)))
    img = spray(img, 750, 502, 1040, 770, 5, 100, GREEN)

    def front(d):
        for i, (yy, l) in enumerate(((560, 90), (625, 130), (690, 70))):
            d.line(p(420 - l, yy, 420, yy), fill=(150, 176, 174, 255), width=6 * S)
        janitor(d, 560, FLOOR - 12, RUN, 1.18, held_front=lambda d, x, y: pesticide(d, x + 6, y - 8, 1.15), mood="angry")
        bubble(d, 790, 372, ["Hold still, you little pests..."], (700, 452))
    return over(img, front)


def nest(d, x, y, k=1.0, seed=3):
    rnd = random.Random(seed)
    blobs = [(math.cos(a) * rr * 128, math.sin(a) * rr * 98, rnd.uniform(24, 48)) for a, rr in ((rnd.uniform(0, 6.3), rnd.uniform(.1, 1)) for _ in range(46))]
    for i in range(7):
        sx = x + (-110 + i * 36) * k
        limb(d, [(sx, y + 70 * k), (sx + rnd.uniform(-8, 8), y + (118 + rnd.uniform(0, 34)) * k)], 9 * k, (122, 62, 58, 255), ow=3)
    for grow, c in ((5, OUT), (0, (122, 62, 58, 255))):
        for bx, by, r in blobs:
            d.ellipse(p(*box((x + bx * k, y + by * k), (r + grow) * k)), fill=c)
    for bx, by, r in blobs[::2]:
        d.ellipse(p(*box((x + (bx - 6) * k, y + (by - 8) * k), r * .55 * k)), fill=(152, 84, 74, 255))
    for ex, ey, r in ((-62, -30, 25), (6, -52, 21), (52, 8, 29), (-22, 38, 27), (-92, 34, 18), (90, -44, 17)):
        d.ellipse(p(*box((x + ex * k, y + ey * k), r * k)), fill=(222, 196, 110, 255), outline=OUT, width=4 * S)
        d.ellipse(p(*box((x + (ex - r * .3) * k, y + (ey - r * .35) * k), r * .3 * k)), fill=(250, 238, 184, 255))


def duty2(img):
    img = shadow(img, (600, 110), (1560, 150))
    img = over(img, lambda d: (vent(d, 905, 480, 290, 220), nest(d, 1050, 592, 1.12), vent(d, 1430, 480, 290, 220),
                               scurrywag(d, 1575, FLOOR, .95, 1, dead=True)))
    img = spray(img, 742, 517, 1000, 592, 5, 88, GREEN, seed=5)

    def front(d):
        janitor(d, 600, FLOOR - 12, STAND, 1.18, held_front=lambda d, x, y: pesticide(d, x + 6, y - 8, 1.15))
        bubble(d, 104, 390, ["That's the last of the nest", "in this vent."], (566, 484))
        # before -> after
        d.line(p(1262, 590, 1352, 590), fill=YELLOW, width=14 * S)
        d.polygon([p(1348, 560), p(1348, 620), p(1396, 590)], fill=YELLOW)
        text(d, 1575, 432, "2 seconds later", font(SANS, 28), CREAM, "ma")
        for sx, sy, r in ((1410, 500, 14), (1752, 520, 20), (1404, 690, 18)):
            d.polygon([p(sx, sy - r), p(sx + r * .25, sy - r * .25), p(sx + r, sy), p(sx + r * .25, sy + r * .25), p(sx, sy + r),
                       p(sx - r * .25, sy + r * .25), p(sx - r, sy), p(sx - r * .25, sy - r * .25)], fill=CREAM)
    return over(img, front)


def deconstructor(d, x, y, w=300, h=350):
    """x = left, y = bottom."""
    d.polygon([p(x + 40, y - h + 10), p(x + 8, y - h - 58), p(x + w - 8, y - h - 58), p(x + w - 40, y - h + 10)], fill=(146, 158, 154, 255), outline=OUT, width=5 * S)
    d.polygon([p(x + 34, y - h - 44), p(x + w - 34, y - h - 44), p(x + w - 58, y - h - 4), p(x + 58, y - h - 4)], fill=(24, 30, 32, 255))
    rrect(d, x, y - h, x + w, y, 12, (112, 130, 126, 255), width=5)
    rrect(d, x + 24, y - h + 24, x + w - 24, y - h + 78, 5, YELLOW, width=4)
    f = font("impact.ttf", 34)
    text(d, x + w / 2, y - h + 51, "DECONSTRUCTOR", f, (34, 34, 32, 255), "mm")
    rrect(d, x + 24, y - h + 98, x + w - 24, y - 62, 8, (24, 30, 32, 255), width=4)
    for gx, gy, r, c in ((x + 104, y - 156, 50, (186, 142, 74, 255)), (x + 196, y - 188, 40, (142, 154, 152, 255))):
        for t in range(10):
            a = t * math.pi / 5 + (.3 if r == 40 else 0)
            limb(d, [(gx, gy), (gx + math.cos(a) * r, gy + math.sin(a) * r)], 13, c, ow=3)
        d.ellipse(p(*box((gx, gy), r * .84)), fill=c)
        d.ellipse(p(*box((gx, gy), r * .3)), fill=(24, 30, 32, 255), outline=OUT, width=4 * S)
    for i, c in enumerate(((206, 62, 48, 255), YELLOW, GREEN)):
        d.ellipse(p(*box((x + 48 + i * 36, y - 32), 11)), fill=c, outline=OUT, width=3 * S)


def duty3(img):
    img = shadow(img, (330, 180), (940, 110), (700, 160), (1610, 190))
    sprite = Image.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Content", "Items", "JanitorStation.png")).convert("RGBA")
    k = 1.26
    sprite = sprite.resize((int(sprite.width * k * S), int(sprite.height * k * S)), Image.LANCZOS)
    img.alpha_composite(sprite, p(140, FLOOR + 6 - 320 * k))

    def front(d):
        deconstructor(d, 1470, FLOOR)
        scurrywag(d, 724, FLOOR - 2, 1.25, -1, dead=True, lift=68)
        janitor(d, 960, FLOOR - 12, DRAG, 1.18)
        bubble(d, 520, 372, ["Into the deconstructor.", "At least we'll get", "something out of it."], (976, 486))
        for i in range(3):
            xx = 1200 + i * 72
            d.line(p(xx, 700, xx + 26, 730), fill=YELLOW, width=12 * S, joint="curve")
            d.line(p(xx + 26, 730, xx, 760), fill=YELLOW, width=12 * S)
            d.ellipse(p(*box((xx + 26, 730), 6)), fill=YELLOW)
    return over(img, front)


def duty4(img):
    rnd = random.Random(11)
    cx, cy, r = 800, 610, 480
    # grime everywhere, then taken off behind the janitor (left part), with a soft edge
    grime = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    g = ImageDraw.Draw(grime)
    for _ in range(300):
        x, y, rr = rnd.uniform(RX0, RX1), rnd.uniform(RY0 + 30, FLOOR), rnd.uniform(20, 74)
        g.ellipse(box((x, y), rr), fill=(70 + rnd.randint(-12, 12), 64 + rnd.randint(-10, 10), 24, rnd.randint(50, 105)))
    grime = grime.filter(ImageFilter.GaussianBlur(9))
    g = ImageDraw.Draw(grime)
    for x, y, c in ((1290, 470, (142, 34, 30, 235)), (1640, 640, (22, 20, 22, 235)), (1440, 730, (142, 34, 30, 225)), (1560, 430, (22, 20, 22, 225))):
        for _ in range(26):
            a, q = rnd.uniform(0, 6.3), rnd.random() ** 1.6 * 78
            g.ellipse(box((x + math.cos(a) * q, y + math.sin(a) * q), max(3, 27 - q * .3)), fill=c)
    mask = Image.new("L", (W, H), 0)
    m = ImageDraw.Draw(mask)
    m.rounded_rectangle((RX0 + 6, RY0 + 38, RX1 - 6, FLOOR - 3), radius=8, fill=255)
    hole = Image.new("L", (W, H), 255)
    ImageDraw.Draw(hole).rectangle((0, 0, 1130, H), fill=0)
    hole = hole.filter(ImageFilter.GaussianBlur(46))
    mask = Image.composite(hole, Image.new("L", (W, H), 0), mask)
    grime.putalpha(Image.composite(grime.getchannel("A"), Image.new("L", (W, H), 0), mask))
    img = Image.alpha_composite(img, grime.resize(img.size, Image.BICUBIC))
    img = shadow(img, (700, 110))
    img = spray(img, 934, 572, 1200, 575, 6, 130, (188, 226, 240, 255), seed=8)

    def front(d):
        # the 5 metres
        yy = FLOOR - 40
        d.line(p(716, yy, 1236, yy), fill=BLUE, width=7 * S)
        for x in (716, 1236):
            d.line(p(x, yy - 17, x, yy + 17), fill=BLUE, width=7 * S)
        janitor(d, 700, FLOOR - 12, STAND, 1.18, held_front=lambda d, x, y: sprayer(d, x + 6, y + 2))
        rrect(d, 938, yy - 30, 1058, yy + 26, 12, BLUE, width=4)
        text(d, 998, yy - 2, "5 m", font("impact.ttf", 38), (22, 34, 42, 255), "mm")
        bubble(d, 310, 410, ["There. Spotless."], (662, 474))
        for sx, sy, rr in ((190, 560, 26), (330, 700, 18), (480, 580, 22), (240, 770, 14), (200, 420, 13)):
            d.polygon([p(sx, sy - rr), p(sx + rr * .22, sy - rr * .22), p(sx + rr, sy), p(sx + rr * .22, sy + rr * .22), p(sx, sy + rr),
                       p(sx - rr * .22, sy + rr * .22), p(sx - rr, sy), p(sx - rr * .22, sy - rr * .22)], fill=(222, 240, 240, 255))
    return over(img, front)


def wrench(d, x, y):
    limb(d, [(x - 26, y - 9), (x + 18, y - 9)], 9, (164, 176, 178, 255), ow=3)
    d.pieslice(p(*box((x + 26, y - 11), 15)), 40, 320, fill=(164, 176, 178, 255), outline=OUT, width=3 * S)
    d.ellipse(p(*box((x + 31, y - 11), 5)), fill=OUT)


def big(d, thing, x, y, k):
    base.zoom = (x, y, k)
    thing(d, x, y)
    base.zoom = None


def tilted(img, thing, x, y, k, angle):
    """The item lying on the floor at an angle."""
    size = 220
    layer = Image.new("RGBA", (size * S, size * S), (0, 0, 0, 0))
    big(ImageDraw.Draw(layer), thing, size / 2, size / 2 + 25 * k, k)
    layer = layer.rotate(angle, Image.BICUBIC)
    bottom = layer.getbbox()[3]
    img.alpha_composite(layer, (int((x - size / 2) * S), int((y + 3) * S) - bottom))


def chevrons(d, x, y=730):
    for i in range(3):
        xx = x + i * 58
        for yy in (y - 30, y + 30):
            d.line(p(xx, yy, xx + 26, y), fill=YELLOW, width=12 * S)
        d.ellipse(p(*box((xx + 26, y), 6)), fill=YELLOW)


def trash_can(d, x, y):
    """A bin with two empties sticking out."""
    pesticide(d, x - 22, y - 122, .95)
    pesticide(d, x + 26, y - 108, .95, -1)
    d.polygon([p(x - 66, y - 124), p(x + 66, y - 124), p(x + 54, y), p(x - 54, y)], fill=(112, 126, 128, 255), outline=OUT, width=4 * S)
    for dx in (-30, 0, 30):
        d.line(p(x + dx * 1.1, y - 104, x + dx * .95, y - 12), fill=(82, 96, 98, 255), width=7 * S)
    rrect(d, x - 72, y - 132, x + 72, y - 114, 6, (142, 156, 156, 255), width=4)


def duty5(img):
    img = shadow(img, (800, 110), (1290, 150), (1600, 150), (200, 90), (385, 60), (530, 50), (650, 50))
    for t, x, k, a in ((bottle, 380, 1.7, 90), (can, 525, 1.7, 0), (bottle, 645, 1.7, -68)):
        tilted(img, t, x, FLOOR, k, a)

    def front(d):
        cw, ch = 250, 440
        cabinet(d, 1230, FLOOR - ch, cw, ch, "MEDICAL", [[bottle] * 4, [bottle] * 3, [bottle] * 2], (104, 122, 118, 255))
        cabinet(d, 1525, FLOOR - ch, cw, ch, "FOOD", [[can] * 4, [can] * 4, [can]], (104, 122, 118, 255))
        trash_can(d, 200, FLOOR)
        janitor(d, 830, FLOOR - 12, STAND, 1.18, held_front=lambda d, x, y: big(d, bottle, x + 4, y + 26, 1.7))
        chevrons(d, 1010, 620)
        bubble(d, 340, 400, ["Empties go in the bin,", "not on the floor."], (790, 482))
    return over(img, front)


def wrong_bar(d, x, y):
    bar(d, x, y)
    r = 33
    d.ellipse(p(x - r, y - 13 - r, x + r, y - 13 + r), outline=(232, 74, 58, 255), width=5 * S)


wrong_bar.zoom = 1.15


def duty6(img):
    img = shadow(img, (250, 150), (530, 150), (810, 120), (1400, 150), (1675, 150))

    def front(d):
        cw, ch = 240, 440
        metal = (104, 122, 118, 255)
        cabinet(d, 125, FLOOR - ch, cw, ch, "MEDICAL", [[bottle] * 4, [bottle, wrong_bar, bottle], [bottle] * 3], metal)
        cabinet(d, 400, FLOOR - ch, cw, ch, "TO SORTING", [[can, bar, bottle], [bottle, can], [bar]], metal, sorting=True)
        cabinet(d, 1280, FLOOR - ch, cw, ch, "MATERIALS", [[bar] * 3, [bar] * 3, [bar]], metal)
        cabinet(d, 1555, FLOOR - ch, cw, ch, "FOOD", [[can] * 4, [can] * 3, [can]], metal)

        def load(d, x, y):
            for dx, t, k in ((-38, bar, 1.2), (6, can, 1.3), (44, bar, 1.2)):
                big(d, t, x + 24 + dx, y - 38, k)
            crate(d, x + 24, y + 34)
        janitor(d, 800, FLOOR - 12, CARRY, 1.18, held_front=load)
        chevrons(d, 1050)
        bubble(d, 916, 362, ["Does nobody read", "labels around here?"], (888, 446))
    return over(img, front)


DUTIES = [
    ("duty-1-scurrywags", ("KILLS", "SCURRYWAGS"), "Chases them down with a can of pesticide.", duty1,
     (("Dead in under a second", "of pesticide spray"), ("Safe around people", "a touch of psychosis at worst"), ("Always runs for this one", "walks to everything else"))),
    ("duty-2-vents", ("CLEARS", "VENTS"), "Burns the nest out before it spawns more scurrywags.", duty2,
     (("A full nest takes 2 seconds", "of pesticide spray"), ("Every nest counts", "infested vents keep spawning pests"), ("Out of pesticide?", "a welding tool does the job too"))),
    ("duty-3-bodies", ("HAULS AWAY", "BODIES"), "Dead scurrywags, other creatures and hostile humans.", duty3,
     (("Small ones: deconstructor", "if the outpost has an empty one"), ("The rest: Janitor's Station", "dragged there and disposed of"), ("Belongings are kept", "left behind in a duffel bag"))),
    ("duty-4-walls", ("SCRUBS", "THE WALLS"), "Grime, blood and oil come off with a sprayer and ethanol.", duty4,
     (("Cleans 5 meters around", "so a room takes a few stops"), ("Reloads the sprayer", "keep some ethanol in the locker"), ("Fewer infestations", "dirty rooms attract scurrywag nests"))),
    ("duty-5-loose-items", ("TIDIES", "LOOSE ITEMS"), "Whatever's lying on the floor goes into the right cabinet.", duty5,
     (("Follows your labels", "set them with the Label Maker"), ("Takes out the trash", "empty cans and ethanol bottles"), ("Outpost only", "your docked sub is left alone"))),
    ("duty-6-cabinets", ("SORTS", "CABINETS"), "Packs what doesn't belong into a crate and puts it where it does.", duty6,
     (("One wrong item is enough", "in a labeled cabinet"), ("Empties \"To Sorting\"", "drop your cargo there"), ("Can be turned off", "in the mod settings"))),
]


def main(out_dir, only):
    for i, (name, words, sub, scene, facts) in enumerate(DUTIES, 1):
        if only and str(i) not in only:
            continue
        img = over(background(), room)
        img = scene(img)
        img = over(img, lambda d: frame(d, i, words, sub, facts))
        path = os.path.join(out_dir, name + ".png")
        img.convert("RGB").resize((W, H), Image.LANCZOS).save(path, optimize=True)
        print("wrote", path)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2:])
