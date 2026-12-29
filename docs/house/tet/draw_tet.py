"""Tet skin for Miri's House: prop sprites (sprites/), Tet frames of the new feeding animation (eat_tet.png) and the mockups.
source/ holds pixels lifted from the user's own Tet artwork. Run: python docs/house/tet/draw_tet.py (needs Pillow)."""
import json, math, os, random, sys
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
import draw_house as H
from draw_house import C, O, FUR, SH, PINK, W1, W2, W3, font, up
RED, RED2, RED3, RED0 = "#D7263D", "#A31621", "#6E0F1A", "#EE5A66"
GO, GO2, GO3, OR = "#FFD84A", "#F2B632", "#FFEFA8", "#C9702E"
GR, GR2, CRM = "#5FA652", "#3B7A3F", "#F0DFA8"
PK, PK2, BR = "#FFB8CB", "#E8799A", "#8A5530"
src = lambda n: Image.open(os.path.join(HERE, "source", n + ".png")).convert("RGBA")
rgb = lambda h: tuple(int(h[k:k + 2], 16) for k in (1, 3, 5))
def swap(i, m):
    m = {rgb(a): rgb(b) for a, b in m.items()}; i = i.copy(); px = i.load()
    for y in range(i.height):
        for x in range(i.width):
            q = px[x, y]
            if q[3] and q[:3] in m: px[x, y] = m[q[:3]] + (q[3],)
    return i
FABRIC = {H.LV: RED, H.LV2: RED2, H.LV3: RED3, "#EAE1F8": RED0, H.HE: GO, H.HE2: GO2, "#FFB3C4": GO3}
GOLD = {H.MT: GO2, H.MT2: OR, "#C4EBCF": GO3}
def on(i):                                            # keep drawing on a finished sprite
    c = C(i.width, i.height); c.i.alpha_composite(i); return c
def mai(c, x, y, col=GO, mid=OR, outline=False):      # five-petal blossom, 5x5
    c.stamp(x, y, [".yy..", "yyyyy", ".ymyy", "yyyyy", ".y.y."], {"y": col, "m": mid})
def lantern(c, x, y, lit=True):                       # hanging lantern, 11 wide x 16 high
    a, b = (RED, RED2) if lit else (RED2, RED3)
    c.r(x + 5, y, 1, 2, O).r(x + 3, y + 2, 5, 1, GO2).r(x + 2, y + 3, 7, 1, O).r(x + 1, y + 4, 9, 1, O).r(x, y + 5, 11, 4, O).r(x + 1, y + 9, 9, 1, O).r(x + 2, y + 10, 7, 1, O)
    c.r(x + 2, y + 4, 7, 6, a).r(x + 1, y + 5, 9, 4, a); c.r(x + 5, y + 4, 1, 6, GO if lit else GO2).r(x + 2, y + 5, 1, 4, b).r(x + 8, y + 5, 1, 4, b)
    c.r(x + 3, y + 11, 5, 1, GO2).r(x + 4, y + 12, 1, 3, GO2).r(x + 6, y + 12, 1, 3, GO2).r(x + 5, y + 12, 1, 4, RED)

# ---------------------------------------------------------------- the 16 props, same size and spots as the everyday ones
def bed():
    c = on(swap(H.bed(), {**FABRIC, H.HE: RED})); c.r(6, 3, 34, 9, CRM).r(6, 3, 34, 1, GO2)
    c.r(2, 11, 42, 1, GO2); mai(c, 21, 12); [c.p(GO2, (x, 14), (x + 1, 14)) for x in (6, 12, 33, 39)]; return c.i
def box():                                            # gift box; the open front stays low, so her face shows
    c = on(swap(H.box(), {W1: RED, W2: RED2, "#EBC398": RED0, "#8A5F3C": RED3, W3: RED})); c.r(19, 9, 4, 16, GO2).r(19, 9, 1, 16, GO).r(4, 14, 34, 2, GO2)
    c.r(4, 16, 15, 9, RED).r(23, 16, 14, 9, RED); c.stamp(14, 11, [".oo....oo.....", "oyyoooyyo", "oyyyyyyyo", ".oyoooyo.", "..o...o.."], {"o": O, "y": GO})
    for x, y in ((8, 18), (13, 21), (28, 21), (32, 18)): c.p(GO2, (x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1))
    return c.i
def bowl(full=True):
    c = on(swap(H.bowl(full), {H.BL: RED0, H.BL2: RED})); c.r(2, 4, 12, 1, GO2); return c.i
def scratcher():                                      # a bamboo pole, like a small cay neu
    c = C(28, 48); c.box(2, 42, 24, 6, GO2, OR, GO3); c.box(10, 1, 8, 42, GR, GR2, None, 0); c.r(11, 1, 1, 41, "#8CC97C")
    for y in (9, 18, 27, 36): c.r(9, y, 10, 1, O); c.r(11, y + 1, 6, 1, "#8CC97C")
    for y in range(20, 26, 2): c.r(10, y, 8, 1, RED)
    for y in range(29, 35, 2): c.r(10, y, 8, 1, RED)
    c.stamp(0, 0, ["..ggg.....", "ggggggggg.", ".....ggggg"], {"g": GR}); c.r(18, 4, 6, 1, O); 
    c.r(22, 5, 1, 3, O).box(19, 8, 8, 8, RED, RED2, None, 1).r(20, 11, 6, 1, GO).r(22, 16, 2, 3, GO2); return c.i
def tree():
    c = on(swap(H.tree(), {**FABRIC, **{H.MT: RED, H.MT2: RED2, "#C4EBCF": RED0}, H.CR: GR, H.CR2: GR2, H.YE2: GO, "#4A4458": RED3}))
    c.r(6, 44, 28, 1, GO2).r(36, 9, 34, 1, GO2); mai(c, 37, 65); mai(c, 62, 65); c.r(36, 63, 32, 1, GO2); return c.i
def shelf():
    c = on(H.shelf()); c.r(12, 1, 34, 4, RED).r(12, 4, 34, 1, GO2)
    for k in range(17):
        c.r(12 + k, 5, 1, max(0, min(k, 16 - k) // 2 + 1), RED).p(GO2, (12 + k, 5 + min(k, 16 - k) // 2)); c.r(29 + k, 5, 1, max(0, min(k, 16 - k) // 2 + 1), RED).p(GO2, (29 + k, 5 + min(k, 16 - k) // 2))
    return c.i
def window(night=False, fire=0):
    c = on(swap(H.window(night), {H.LV: RED, H.LV2: RED2, H.HE: GO2}))
    if night and fire:                                # the user's own firework frames, behind the wooden bars and curtains
        f = src(f"fire_{fire}"); g = src(f"fire_{(fire % 4) + 1}")
        for i, cx, cy in ((f, 27, 22), (g, 51, 22)):
            for y in range(i.height):
                for x in range(i.width):
                    X, Y = cx - i.width // 2 + x, cy - i.height // 2 + y; q = i.getpixel((x, y))
                    if q[3] and 10 <= X < 68 and 9 <= Y < 59 and c.i.getpixel((X, Y))[:3] in SKY: c.p(q, (X, Y))
    mai(c, 6, 57); mai(c, 67, 57)
    c.r(20, 0, 38, 4, RED).r(20, 3, 38, 1, GO2); [mai(c, x, -1) for x in (24, 36, 48)]; return c.i
SKY = {rgb(h) for h in ("#22264F", "#2F3568", "#43487F", "#FFF3C4")}
def tv(on_=True):
    c = on(swap(H.tv(on_), {H.HE: GO2, H.HE2: OR, "#FFA5BA": GO3, H.CR: RED}))
    if on_:
        c.r(7, 14, 24, 16, "#7A1019"); g = src("goat").crop((0, 0, 28, 16)); i = Image.new("RGBA", (24, 16)); i.alpha_composite(g.crop((2, 0, 26, 16))); c.i.alpha_composite(i, (7, 14))
        for x, y in ((8, 26), (28, 26), (9, 28), (27, 28)): c.p(GO, (x, y))
    return c.i
def tank(f=0):
    c = on(H.tank()); c.r(12, 7, 26, 19, H.BL); c.i.alpha_composite(src("carp_a" if f == 0 else "carp_b"), (11, 6)); c.i.alpha_composite(src("carp_b" if f == 0 else "carp_a").transpose(0), (22, 16))
    for x, y in ((29, 8), (31, 6), (19, 19), (17, 17)): c.p("#FFFFFF", (x, y))
    c.r(4, 32, 40, 1, GO2); c.box(20, 33, 8, 8, RED, RED2, None, 0); c.stamp(22, 35, ["y..y", ".yy.", ".yy.", "y..y"], {"y": GO}); return c.i
def lamp(on_=False):                                  # lantern on the same stand, same cord
    c = C(28, 70); c.box(5, 64, 18, 6, W2, W3, W1); c.r(12, 20, 4, 45, O).r(13, 20, 2, 45, RED2); c.r(11, 0, 6, 2, GO2).r(12, 0, 4, 1, O)
    a, b, m = (RED, RED2, GO) if on_ else (RED2, RED3, OR)
    c.d.ellipse((1, 2, 26, 21), fill=a, outline=O)
    for x in (6, 21): c.d.line((x, 5, x, 18), fill=b)
    c.d.line((13, 3, 13, 20), fill=b); c.r(9, 9, 9, 6, a); mai(c, 11, 9, GO3 if on_ else m, OR if on_ else RED3)
    if on_: c.d.arc((3, 4, 14, 19), 120, 250, fill=RED0)
    c.r(9, 2, 10, 1, GO2).r(9, 21, 10, 2, GO2).r(9, 23, 10, 1, O); c.r(20, 21, 1, 13, O).r(19, 34, 3, 3, GO2).r(20, 37, 1, 2, RED); return c.i
def branch_tree(c, cx, base, h, n, col, mid, buds, seed):
    rnd = random.Random(seed); c.r(cx, base - h, 2, h, BR).r(cx, base - h // 2, 1, h // 2, "#5E3A22"); tips = []
    for k in range(n):
        s = 1 if k % 2 else -1; y = base - 6 - k * (h - 8) // max(1, n - 1); L = max(4, 13 - k * 8 // n)
        for j in range(L): c.p(BR, (cx + s * j, y - j * 2 // 3), (cx + s * j, y - j * 2 // 3 + 1))
        tips.append((cx + s * L, y - L * 2 // 3)); tips.append((cx + s * L // 2, y - L // 3 - 2))
    for x, y in tips:
        if rnd.random() < buds: c.r(x - 1, y - 1, 2, 2, GR)
        else: c.d.ellipse((x - 3, y - 3, x + 3, y + 3), fill=O); mai(c, x - 2, y - 2, col, mid)
def pot(c, x, y, w, h):
    c.box(x, y, w, 5, RED, RED2, RED0, 0); c.box(x + 2, y + 4, w - 4, h - 4, RED, RED2, None, 0); m = x + w // 2; c.stamp(m - 2, y + 6, [".yy.", "yyyy", "yyyy", ".yy."], {"y": GO2})
def plant(stage=3):                                   # hoa mai: bare with buds, half open, full bloom
    c = C(34, 48); branch_tree(c, 16, 34, {1: 14, 2: 24, 3: 30}[stage], {1: 2, 2: 4, 3: 6}[stage], GO, OR, {1: 1, 2: .5, 3: 0}[stage], 3); pot(c, 8, 34, 18, 14); return c.i
def yarn(): return swap(H.yarn(), {H.HE: GO2, "#FFB3C4": GO3, H.HE2: OR})
def rug():
    c = on(swap(H.rug(), {H.LV: RED, H.LV2: RED2, H.HE: GO2, H.CR: GO3, H.CR2: GO2})); return c.i
def bookcase():
    c = on(swap(H.bookcase(), {H.BL2: RED, H.MT2: GO2, H.LV2: RED2, H.PINK: OR})); b = src("banhchung").resize((13, 12), 0)
    c.r(21, 31, 18, 18, W3); c.box(22, 38, 16, 12, GR, GR2, None, 0); c.r(29, 39, 2, 10, CRM).r(23, 43, 14, 2, CRM); c.r(28, 42, 4, 4, RED)
    c.r(3, 2, 50, 2, GO2); return c.i
def picture():
    c = C(32, 32); c.d.line((16, 0, 6, 6), fill=O); c.d.line((16, 0, 26, 6), fill=O); c.box(0, 5, 32, 27, GO, OR, GO3, 0); c.box(3, 8, 26, 21, RED, None, None, 0)
    m = src("miri_lixi").crop((3, 0, 23, 16)); c.i.alpha_composite(m, (6, 12)); c.r(3, 28, 26, 1, O); return c.i
def lights(phase=0, on_=True):                        # string of lanterns and mai
    c = C(150, 20); f = lambda x: int(1 + 4 * (1 - ((x % 50 - 25) / 25) ** 2))
    for x in range(150): c.p(O, (x, f(x)))
    for n, x in enumerate(range(8, 150, 17)):
        y = f(x); lit = on_ and (n + phase) % 2 == 0; a, b = (RED, GO) if lit else (RED2, OR if on_ else RED3)
        c.r(x - 2, y + 1, 5, 1, GO2).r(x - 4, y + 3, 9, 5, O).r(x - 3, y + 2, 7, 7, O).r(x - 3, y + 3, 7, 5, a).r(x, y + 3, 1, 5, b).r(x - 1, y + 9, 3, 1, GO2).r(x, y + 10, 1, 3, RED)
        if x + 9 < 148: c.stamp(x + 7, f(x + 8), [".y.", "ymy", ".y."], {"y": GO if on_ and not lit else GO2, "m": OR})
    return c.i

# ---------------------------------------------------------------- Tet-only props
def kumquat():                                        # cay quat
    c = C(44, 64); c.r(21, 38, 3, 14, BR); rnd = random.Random(8)
    for y in range(2, 44):
        w = int(6 + 17 * min(1, y / 26) - (max(0, y - 36) * 1.2)); c.r(22 - w, y, 2 * w, 1, O); c.r(23 - w, y, 2 * w - 2, 1, GR)
    c.r(16, 1, 12, 1, O)
    for _ in range(150):
        x, y = rnd.randint(3, 39), rnd.randint(4, 41)
        if c.i.getpixel((x, y))[:3] == rgb(GR) and c.i.getpixel((x + 1, y))[:3] == rgb(GR): c.p(rnd.choice((GR2, GR2, "#8CC97C")), (x, y), (x + 1, y))
    for x, y in ((19, 6), (26, 11), (13, 14), (21, 17), (31, 19), (8, 23), (16, 25), (27, 27), (35, 29), (6, 33), (20, 34), (13, 38), (30, 37)): c.r(x, y, 4, 4, O).r(x, y, 3, 3, "#FF9A2E").p(GO3, (x, y))
    pot(c, 9, 48, 26, 16); return c.i
def peach():                                          # hoa dao: the user's own branch in a blue-and-white vase
    c = C(44, 56); c.i.alpha_composite(src("dao"), (3, 0)); c.r(29, 27, 3, 6, BR)
    c.box(22, 30, 16, 5, FUR, SH, None, 0); c.d.ellipse((17, 33, 42, 54), fill=FUR, outline=O); c.r(23, 34, 14, 2, FUR).r(20, 40, 20, 1, H.BL2).r(20, 48, 20, 1, H.BL2).r(22, 54, 16, 2, O)
    c.stamp(25, 42, [".b..b..b.", "b.bb.bb.b", ".b..b..b."], {"b": H.BL2}); return c.i
def banhchung():                                      # stack; she sits on top
    c = C(46, 44); b = src("banhchung"); c.i.alpha_composite(b, (0, 20)); c.i.alpha_composite(b, (20, 20)); c.i.alpha_composite(b, (10, 0)); return c.i
def goat(): return src("goat")                        # plush of the year's animal
def lixi(open_=False):
    c = C(15, 22); 
    if open_: c.box(3, 0, 9, 9, "#9ED6B0", "#6DB48A", None, 0); c.p("#458763", (7, 3), (6, 4), (7, 4), (8, 4), (7, 5))
    c.i.alpha_composite(src("envelope"), (1, 6))
    if open_: c.r(2, 7, 11, 1, RED3)
    return c.i
FONT = {"C": [" ### ", "#   #", "#    ", "#   #", " ### "], "H": ["#   #", "#   #", "#####", "#   #", "#   #"], "U": ["#   #", "#   #", "#   #", "#   #", " ### "], "M": ["#   #", "## ##", "# # #", "#   #", "#   #"],
        "N": ["#   #", "##  #", "# # #", "#  ##", "#   #"], "G": [" ### ", "#    ", "#  ##", "#   #", " ### "], "A": [" ### ", "#   #", "#####", "#   #", "#   #"], "O": [" ### ", "#   #", "#   #", "#   #", " ### "], "I": ["#", "#", "#", "#", "#"]}
def text(c, x, y, s, col):
    """5 px capitals with hand-placed Vietnamese marks: ' acute, ` grave, ( breve, + horn (after the letter)"""
    for ch in s:
        if ch == " ": x += 4; continue
        if ch in "'`(+":
            m = x - 6 if last != "I" else x - 4
            pts = {"'": [(3, -2), (2, -1)], "`": [(1, -2), (2, -1)], "(": [(1, -2), (2, -1), (3, -2)], "+": [(5, -1), (5, 0)]}[ch]
            if ch == "'" and last == "I": pts = [(3, -2), (2, -1)]
            c.p(col, *[(m + a, y + b) for a, b in pts]); x += 1 if ch == "+" else 0; marks = True; continue
        for j, r in enumerate(FONT[ch]):
            for i, v in enumerate(r):
                if v == "#": c.p(col, (x + i, y + j))
        x += len(FONT[ch][0]) + 1; last = ch
    return x
def banner():
    c = C(118, 21); c.box(5, 2, 108, 16, RED, RED2, RED0, 0); c.r(7, 4, 104, 1, GO2).r(7, 15, 104, 1, GO2); c.box(0, 0, 6, 20, GO2, OR, GO3); c.box(112, 0, 6, 20, GO2, OR, GO3)
    text(c, 13, 9, "CHU'C MU+`NG NA(M MO+'I", GO); return c.i
SPR = {"window_night": window(True, 3), "tank": tank(), "bed": bed(), "box": box(), "bowl_full": bowl(), "bowl_empty": bowl(False), "scratcher": scratcher(), "tree": tree(), "shelf": shelf(), "window_day": window(),
       **{f"window_night_{n}": window(True, n) for n in (1, 2, 3, 4)}, "tv_on": tv(), "tv_off": tv(False), "tank_a": tank(), "tank_b": tank(1), "lamp_off": lamp(), "lamp_on": lamp(True),
       "plant_1": plant(1), "plant_2": plant(2), "plant_3": plant(3), "yarn": yarn(), "rug": rug(), "bookcase": bookcase(), "picture": picture(), "lights_a": lights(), "lights_b": lights(1), "lights_off": lights(on_=False),
       "kumquat": kumquat(), "peach": peach(), "banhchung": banhchung(), "goat": goat(), "lixi": lixi(), "lixi_open": lixi(True), "banner": banner()}

# ---------------------------------------------------------------- Miri in her Tet outfit
def overlay(name, rows):
    a, b = src(name), H.frame(name.capitalize()); o = Image.new("RGBA", (32, 32))
    for y in rows:
        for x in range(32):
            if a.getpixel((x, y)) != b.getpixel((x, y)): o.putpixel((x, y), a.getpixel((x, y)))
    return o
HAT, SCARF = overlay("sit", range(0, 9)), overlay("sit", range(16, 24)); WSCARF = overlay("walk", range(20, 28))
EAR = [(x, y) for y in range(3, 8) for x in range(5, 11) if H.frame("Sit").getpixel((x, y))[3]]
def paste(dst, i, dx, dy):
    for y in range(32):
        for x in range(32):
            q = i.getpixel((x, y))
            if q[3] and 0 <= x + dx < 32 and 0 <= y + dy < 32: dst.putpixel((x + dx, y + dy), q)
def head_at(f):                                       # where is her head? match the left ear of the sitting frame
    s = H.frame("Sit"); return max(((sum(0 <= x + dx < 32 and 0 <= y + dy < 32 and f.getpixel((x + dx, y + dy)) == s.getpixel((x, y)) for x, y in EAR), -abs(dx) - abs(dy), dx, dy) for dx in range(-6, 12) for dy in range(-4, 20)))[2:]
def dress(name, f=0):
    i = H.frame(name, f).copy(); dx, dy = head_at(i); keep = i.copy()
    if name == "Walk": paste(i, WSCARF, 0, dy - head_at(H.frame("Walk"))[1])
    elif name == "Sleep":
        for x in range(32):
            for y, col in ((28, RED), (29, RED2)):
                if 5 <= x <= 18 and i.getpixel((x, y))[3]: i.putpixel((x, y), rgb(col) + (255,))
    elif name != "Eat": paste(i, SCARF, dx, dy)
    if name in ("ReachUp", "Point"):                  # her raised arm stays in front of the scarf
        for y in range(32):
            for x in range(20, 32): i.putpixel((x, y), keep.getpixel((x, y)))
    paste(i, HAT, dx, dy); return i
def eat_tet():
    """the new 55-frame meal in hat + scarf, with the red bowl"""
    s = Image.open(os.path.join(H.HERE, "..", "feeding", "eat.png")).convert("RGBA"); out = Image.new("RGBA", s.size); food = {rgb("#C8854A"), rgb("#8A5530")}
    for n in range(s.width // 32):
        i = s.crop((n * 32, 0, n * 32 + 32, 32)); base = i.copy(); dx, dy = head_at(i); paste(i, HAT, dx, dy)
        if dy < 3: paste(i, SCARF, 0, dy)
        elif dy < 7:
            for y, col in ((18 + dy, RED), (19 + dy, RED2)):
                for x in range(8, 20):
                    if y < 26: i.putpixel((x, y), rgb(col) + (255,))
        for y in range(24, 32):                       # food and bowl stay in front
            for x in range(32):
                q = base.getpixel((x, y))
                if q[:3] in food or (y >= 26 and 5 <= x <= 20): i.putpixel((x, y), q)
        i = swap(i, {H.BL: RED0, H.BL2: RED})
        for x in range(7, 19): i.putpixel((x, 28), rgb(GO2) + (255,))
        out.paste(i, (n * 32, 0))
    return out
EAT = eat_tet()
def miri(dst, name, x, feet, f=0, flip=False, clip=None):
    i = EAT.crop((f * 32, 0, f * 32 + 32, 32)) if name == "Eat" else dress(name, f)
    if flip: i = i.transpose(0)
    if clip is not None and clip < feet: i = i.crop((0, 0, 32, 32 - (feet - clip)))
    dst.alpha_composite(i, (x, feet - 32))

# ---------------------------------------------------------------- room
def room(w, h, floor_y, night=False):
    c = C(w, h); top = floor_y - 34; n = night
    a, b, dot = ("#4A1A2C", "#431727", "#6B2A38") if n else ("#FFF4DC", "#FCECCB", "#F6D79A")
    for x in range(0, w, 20): c.r(x, 0, 10, h, a).r(x + 10, 0, 10, h, b)
    for j, y in enumerate(range(10, top - 30, 40)):
        for x in range(12 + (j % 2) * 20, w, 40): mai(c, x, y, dot, a)
    r1, r2, r3, g = ("#7A1626", "#651020", "#3E0A14", "#B98A2A") if n else ("#FFFAEC", "#FFFAEC", "#E3B565", GO2)
    rail, base = (r1, r2) if n else (RED, RED2)
    c.r(0, top - 44, w, 44, r1).r(0, top - 47, w, 4, rail).r(0, top - 47, w, 1, r3 if n else RED2).r(0, top - 43, w, 1, g)
    for x in range(8, w, 40): c.r(x, top - 36, 28, 26, r3).r(x + 1, top - 35, 27, 25, r2).r(x + 1, top - 35, 26, 1, g).r(x + 1, top - 35, 1, 24, g)
    c.r(0, top - 6, w, 6, base).r(0, top - 6, w, 1, g).r(0, top - 1, w, 1, r3 if n else RED3)
    f1, f2, f3 = ("#5C3A33", "#523229", "#3A211C") if n else ("#C98F5A", "#BD8350", "#94613D")
    for j, y in enumerate(range(top, h, 9)):
        c.r(0, y, w, 9, f1 if j % 2 == 0 else f2).r(0, y + 8, w, 1, f3)
        for x in range((j * 37) % 70, w, 70): c.r(x, y, 1, 8, f3)
    return c.i
FL = H.FL
LAY = {"banner": (243, 40), "lights_a": (56, 62), "lights_b": (400, 62), "window": (262, 96), "picture": (196, 136), "shelf": (400, 176), "plant_3": (398, 128), "lixi": (438, 154), "goat": (126, FL - 109),
       "tv_on": (58, FL - 44), "bookcase": (112, FL - 78), "scratcher": (176, FL - 48), "kumquat": (208, FL - 64), "rug": (262, FL - 7), "bed": (292, FL - 18), "yarn": (352, FL - 13), "tank_a": (384, FL - 46), "lamp": (438, FL - 70),
       "tree": (476, FL - 98), "peach": (547, FL - 56), "banhchung": (590, FL - 44), "bowl_full": (249, FL - 8)}
def scene(night=False):
    im = room(640, 360, FL, night)
    if night:
        g = Image.new("RGBA", im.size); d = ImageDraw.Draw(g)
        for r, a in ((62, 24), (46, 32), (30, 42)): d.ellipse((452 - r, 286 - r, 452 + r, 286 + r), fill=(255, 150, 80, a))
        for (x0, y0), ph in ((LAY["lights_a"], 0), (LAY["lights_b"], 1)):
            for n, x in enumerate(range(8, 150, 17)):
                if (n + ph) % 2 == 0: d.ellipse((x0 + x - 11, y0 - 3, x0 + x + 11, y0 + 19), fill=(255, 150, 80, 34))
        im = Image.alpha_composite(im, g)
    for k, (x, y) in LAY.items():
        s = SPR[{"window": "window_night_3" if night else "window_day", "lamp": "lamp_on" if night else "lamp_off"}.get(k, k)]
        if night and k not in ("window", "lamp", "tv_on", "tank_a", "lights_a", "lights_b"):
            al = s.getchannel("A"); t = Image.blend(s, Image.new("RGBA", s.size, "#3E1424"), .25); t.putalpha(al); s = t
        im.alpha_composite(s, (x, y))
    if night: miri(im, "Sit", LAY["window"][0] + 22, LAY["window"][1] + 63)
    else: miri(im, "Smug", LAY["banhchung"][0] + 8, LAY["banhchung"][1])
    if night:                                         # midnight on Tet: fireworks over the whole wall, click-through
        for n, x, y in ((3, 180, 26), (4, 420, 26), (2, 560, 40), (3, 505, 100), (2, 120, 110), (4, 575, 130), (1, 385, 110)): im.alpha_composite(src(f"fire_{n}"), (x, y))
    d = ImageDraw.Draw(im)
    for n, col in enumerate((H.BL, H.YE2, H.MT, PINK)):
        y = 12 + n * 34; d.rectangle((16, y, 31, y + 15), fill=col, outline=O); d.rectangle((12, y + 20, 35, y + 21), fill="#FFFFFF" if night else O)
    d.rectangle((0, FL, 640, 360), fill="#202431" if night else "#E9EDF5"); d.line((0, FL, 640, FL), fill="#3A3F52" if night else "#C5CCDA")
    for n, col in enumerate((H.BL2, H.CR2, H.YE2, H.MT2, H.HE)): d.rectangle((280 + n * 16, 347, 289 + n * 16, 356), fill=col)
    return im
CELLS = [("Đệm đỏ (bed)", "click: call her", "naps in it when you're away", "bed", 0, ("Sleep", 2, 6, 13, 9)), ("Hộp quà (gift box)", "click: call her", "hides inside your present", "box", 0, ("Sit", 0, 7, 24, 8)),
    ("Bát đỏ (food bowl)", "click: fill it", "eats, with the new animation", "bowl_full", 0, ("Eat", 6, -5, 8, None)), ("Cây nêu (scratching post)", "click: call her", "scratches the bamboo", "scratcher", 0, ("ReachUp", 2, -17, 48, None)),
    ("Cat tree", "click: call her", "climbs up", "tree", 0, ("Sit", 0, 5, 40, None)), ("Shelf", "drag anywhere on the wall", "hops up and watches you", "shelf", 44, ("Sit", 0, 12, 0, None)),
    ("Pháo hoa (window)", "nothing: follows your clock", "watches the fireworks at night", "window_night_3", 6, ("Sit", 0, 22, 63, None)), ("TV", "click: on / off", "watches the goat show", "tv_on", 0, ("Think", 0, 44, 44, None)),
    ("Cá chép (fish tank)", "click: drop fish food", "paws at the carp", "tank_a", 0, ("Point", 2, -26, 46, None)), ("Đèn lồng (lamp)", "click: on / off", "pulls the cord at dusk", "lamp_on", 0, ("ReachUp", 2, -5, 70, None)),
    ("Hoa mai (plant)", "click: water it, it blooms", "head-bumps it; petals fall", "plant_3", 0, ("Nudge", 1, -16, 48, None)), ("Gold yarn", "drag and throw it", "chases it", "yarn", 0, ("Walk", 2, -36, 13, None)),
    ("Rug", "drag to place", "flops down and purrs", "rug", 0, ("Purr", 2, 40, 5, None)), ("Bookcase", "click: call her", "sits on top, very smug", "bookcase", 0, ("Smug", 0, 12, 0, None)),
    ("Portrait", "drag anywhere on the wall", "(decoration)", "picture", 40, None), ("Lanterns", "click: on / off", "(decoration)", "lights_a", 60, None),
    ("NEW Cây quất (kumquat)", "click: shake it", "a kumquat drops, she chases it", "kumquat", 0, ("Nudge", 1, -19, 64, None)), ("NEW Hoa đào (peach)", "click: call her", "sniffs it; petals fall", "peach", 0, ("Point", 1, -13, 56, None)),
    ("NEW Bánh chưng", "click: call her", "sits on top like a queen", "banhchung", 0, ("Smug", 0, 8, 0, None)), ("NEW Goat plush", "drag anywhere", "cuddles it", "goat", 0, ("Purr", 1, -25, 31, None)),
    ("NEW Lì xì", "click: open it, a wish pops up", "paws at it", "lixi_open", 0, ("ReachDown", 2, -30, 22, None)), ("NEW Banner", "drag anywhere on the wall", "(decoration)", "banner", 60, None)]
def interactions():
    k, cw, ch, cols = 3, 156, 152, 4; rows = -(-len(CELLS) // cols); im = Image.new("RGBA", (cols * cw * k, rows * ch * k), "#FFF4DC"); d = ImageDraw.Draw(im)
    for n, (t, you, she, p, off, pose) in enumerate(CELLS):
        cell = room(cw - 4, 120, 114, "night" in p or p == "lamp_on"); s = SPR[p]; x = (cw - 4 - s.width) // 2; y = 114 - off - s.height
        if pose and pose[2] < 0: x += 10
        cell.alpha_composite(s, (max(x, 0), y))
        if pose: miri(cell, pose[0], x + pose[2], y + pose[3], pose[1], clip=y + pose[4] if pose[4] is not None else None)
        X, Y = (n % cols) * cw * k, (n // cols) * ch * k; new = t.startswith("NEW ")
        im.paste(up(cell, k), (X + 6, Y + 6)); d.rectangle((X + 5, Y + 5, X + 6 + (cw - 4) * k, Y + 6 + 120 * k), outline=GO2 if new else O, width=5 if new else 3)
        if new: d.rectangle((X + 14, Y + 14, X + 72, Y + 42), fill=RED); d.text((X + 43, Y + 28), "NEW", font=font(18, True), fill=GO, anchor="mm")
        d.text((X + 10, Y + 372), t.replace("NEW ", ""), font=font(22, True), fill=RED2); d.text((X + 10, Y + 401), "You:  " + you, font=font(15), fill="#3A3D47"); d.text((X + 10, Y + 424), "Miri: " + she, font=font(15), fill="#B5476A")
    return im
if __name__ == "__main__":
    for n, i in SPR.items(): i.save(os.path.join(HERE, "sprites", n + ".png"))
    EAT.save(os.path.join(HERE, "eat_tet.png")); up(scene(), 3).convert("RGB").save(os.path.join(HERE, "1-tet-day.png")); up(scene(True), 3).convert("RGB").save(os.path.join(HERE, "2-tet-giao-thua.png"))
    interactions().convert("RGB").save(os.path.join(HERE, "3-tet-interactions.png"))
    ms = json.load(open(os.path.join(H.HERE, "..", "feeding", "eat.json")))["DurationsMs"]
    fr = [Image.alpha_composite(Image.new("RGBA", (32, 32), "#FFF4DC"), EAT.crop((n * 32, 0, n * 32 + 32, 32))).resize((384, 384), 0).convert("RGB") for n in range(len(ms))]
    fr[0].save(os.path.join(HERE, "4-tet-eat.gif"), save_all=True, append_images=fr[1:], duration=ms, loop=0)
