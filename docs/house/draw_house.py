"""Draws the Miri's House design: 1x prop sprites (sprites/) and the mockups (*.png). Run: python docs/house/draw_house.py (needs Pillow)."""
import json, math, os, random
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, "..", "..", "assets", "sprites")
O, FUR, SH, PINK = "#5A5E6B", "#F4F4F2", "#C9CDD6", "#E8A9A6"          # Miri's own palette
W1, W2, W3 = "#D9A877", "#BE8656", "#94613D"                           # wood light / mid / dark
CR, CR2 = "#F7E9D7", "#E6D0B8"
LV, LV2, LV3 = "#D8CBEE", "#B9A7D9", "#9482BB"
MT, MT2, MT3 = "#9ED6B0", "#6DB48A", "#458763"
BL, BL2 = "#8FC1EE", "#4F8FD8"
HE, HE2 = "#FF6F91", "#D94F72"
YE, YE2 = "#FFE08A", "#FFD84A"

class C:
    """Small pixel canvas."""
    def __init__(s, w, h): s.i = Image.new("RGBA", (w, h)); s.d = ImageDraw.Draw(s.i); s.w, s.h = w, h
    def r(s, x, y, w, h, c): 
        if w > 0 and h > 0: s.d.rectangle((x, y, x + w - 1, y + h - 1), fill=c)
        return s
    def p(s, c, *pts):
        for x, y in pts: s.d.point((x, y), fill=c)
        return s
    def box(s, x, y, w, h, f, sh=None, hi=None, cut=1):
        """outlined block, light top, shaded right + bottom, clipped corners"""
        s.r(x + cut, y, w - 2 * cut, h, O); s.r(x, y + cut, w, h - 2 * cut, O)
        s.r(x + 1, y + 1, w - 2, h - 2, f)
        if sh: s.r(x + w - 2, y + 1, 1, h - 2, sh); s.r(x + 1, y + h - 2, w - 2, 1, sh)
        if hi: s.r(x + 1, y + 1, w - 3, 1, hi)
        if cut:
            for a, b in ((x + 1, y + 1), (x + w - 2, y + 1), (x + 1, y + h - 2), (x + w - 2, y + h - 2)): s.p(O, (a, b))
        return s
    def ell(s, x, y, w, h, f): s.d.ellipse((x, y, x + w - 1, y + h - 1), fill=f, outline=O); return s
    def stamp(s, x, y, rows, pal):
        for j, row in enumerate(rows):
            for i, ch in enumerate(row):
                if ch in pal: s.d.point((x + i, y + j), fill=pal[ch])
        return s

HEART = ["xx.xx", "xxxxx", ".xxx.", "..x.."]
PAW = ["x.x.x", ".....", ".xxx.", "xxxxx", ".x.x."]

# ---------------------------------------------------------------- props (each returns a 1x sprite)
def bed():
    c = C(46, 18)
    c.box(3, 0, 40, 14, LV3, None, LV2, 2)
    c.r(6, 3, 34, 9, CR).r(6, 3, 34, 1, CR2)
    c.box(0, 9, 46, 9, LV, LV2, "#EAE1F8", 2)            # flat front rim (Miri is clipped at y=9)
    c.stamp(20, 12, HEART, {"x": HE})
    for x in (7, 13, 32, 38): c.p(LV2, (x, 13), (x + 1, 13))
    return c.i
def box():
    c = C(42, 26)
    c.box(4, 2, 34, 12, "#8A5F3C", None, None, 0)
    c.box(3, 8, 36, 18, W1, W2, "#EBC398", 0)
    c.d.polygon([(3, 8), (0, 13), (3, 15)], fill=W2, outline=O); c.d.polygon([(38, 8), (41, 13), (38, 15)], fill=W2, outline=O)
    c.r(19, 9, 4, 5, "#F0DCB8"); c.stamp(18, 17, PAW, {"x": W3})
    return c.i
def bowl(full=True):
    """same bowl and full heap as Miri's Eat frames (PixelArt.cs: Bowl, Kibble[4])"""
    c = C(16, 8); pal = {"o": O, "l": BL, "b": BL2, "k": "#C8854A", "j": "#8A5530"}
    if full: c.stamp(1, 0, ["....kjkkjk....", "..kkjkkkjkkj.."], pal)
    c.stamp(0, 2, [".oooooooooooooo.", "obllllllllllllbo", "obllbbbbbbbbbbbo", ".obbbbbbbbbbbbo.", "..obbbbbbbbbbo..", "...oooooooooo..."], pal)
    return c.i
def scratcher():
    c = C(28, 48)
    c.box(2, 42, 24, 6, MT, MT2, "#C4EBCF"); c.box(9, 4, 10, 39, CR, CR2, None, 0)
    for y in range(6, 42, 3): c.r(10, y, 8, 1, CR2); c.p(W1, (11 + y % 5, y))
    c.box(6, 0, 16, 6, MT, MT2, "#C4EBCF")
    c.r(23, 5, 1, 9, O); c.r(21, 4, 3, 1, O); c.ell(20, 13, 7, 7, HE); c.p("#FFB3C4", (22, 15))
    return c.i
def tree():
    c = C(74, 98)
    c.box(2, 91, 70, 7, W1, W2, "#EBC398")
    for x, y, h in ((14, 45, 47), (48, 8, 84)):
        c.box(x, y, 9, h, CR, CR2, None, 0)
        for k in range(y + 3, y + h - 1, 3): c.r(x + 1, k, 7, 1, CR2)
    c.box(4, 40, 32, 7, MT, MT2, "#C4EBCF"); c.box(34, 5, 38, 7, MT, MT2, "#C4EBCF")
    c.box(34, 62, 36, 30, LV, LV2, "#EAE1F8", 2)          # cubby
    c.ell(42, 69, 20, 20, "#4A4458"); c.r(42, 84, 20, 7, LV); c.r(46, 83, 12, 2, "#4A4458"); c.r(46, 85, 12, 1, O)
    c.r(8, 47, 1, 8, O); c.ell(5, 54, 7, 7, YE2)
    c.stamp(66, 12, ["x", "x", "x", "x", "x", "x"], {"x": O}); c.ell(63, 17, 7, 7, HE)
    return c.i
def shelf():
    c = C(58, 11); c.box(0, 0, 58, 6, W1, W2, "#EBC398")
    for x in (8, 46): c.d.polygon([(x, 5), (x + 4, 5), (x, 10)], fill=W3, outline=O)
    return c.i
def window(night=False):
    c = C(78, 72); c.box(5, 4, 68, 60, W1, W2, "#EBC398", 0)
    sky = ("#22264F", "#2F3568", "#43487F") if night else ("#8FCBF5", "#AEDBFA", "#D2ECFC")
    c.r(9, 8, 60, 52, O); 
    for k, s in enumerate(sky): c.r(10, 9 + k * 17, 58, 17, s)
    hill, hill2 = ("#2C4A4A", "#243C40") if night else ("#8FD19A", "#6DB48A")
    for x in range(58):
        a = int(41 + 4 * math.sin(x / 9)); b = int(46 + 3 * math.sin(x / 6 + 2))
        c.r(10 + x, 9 + a, 1, 50 - a, hill); c.r(10 + x, 9 + b, 1, 50 - b, hill2)
    if night:
        c.d.ellipse((49, 13, 59, 23), fill="#FFF3C4"); c.d.ellipse((46, 11, 55, 20), fill=sky[0])
        for x, y in ((15, 14), (24, 24), (32, 12), (43, 28), (20, 36), (62, 32), (30, 32), (55, 40)): c.p("#FFF3C4", (x, y))
    else:
        c.d.ellipse((52, 12, 61, 21), fill=YE2)
        for x, y in ((15, 17), (42, 29)): c.r(x, y, 14, 3, "#FFFFFF").r(x + 3, y - 2, 7, 2, "#FFFFFF")
    c.r(37, 9, 4, 51, W1).r(37, 9, 1, 51, O).r(41, 9, 1, 51, O).r(10, 32, 58, 3, W1).r(10, 31, 58, 1, O).r(10, 35, 58, 1, O).r(38, 32, 3, 3, W1)
    c.box(2, 0, 74, 4, W3, None, None, 0)
    for side in (0, 1):
        for y in range(3, 60):
            w = int(18 - 10 * math.sin(min(y, 50) / 50 * math.pi / 2)) if y < 46 else 8 + (y - 46) // 3
            for x in range(w):
                col = O if x == w - 1 else (LV2 if x % 4 == 3 else LV)
                c.p(col, (4 + x if not side else 73 - x, y))
        c.r(3 if not side else 63, 45, 12, 3, HE); 
    c.box(0, 63, 78, 8, W1, W2, "#EBC398")                 # sill: she sits here
    return c.i
def tv(on=True):
    c = C(46, 44)
    c.d.line((22, 8, 14, 0), fill=O); c.d.line((23, 8, 31, 0), fill=O); c.p(HE, (14, 0), (31, 0))
    c.box(1, 8, 44, 28, HE, HE2, "#FFA5BA", 2); c.box(5, 12, 28, 20, "#2B2F3D", None, None, 1)
    if on:
        c.r(7, 14, 24, 16, "#9BD8EF"); c.r(7, 26, 24, 4, "#7CC98B")
        c.stamp(15, 17, [".oo......", "obbo..oo.", "obpbbbbo.", ".obbbbo..", "..oooo...", "...y.y..."], {"o": O, "b": YE2, "p": O, "y": "#E58A2E"})
        c.p("#FFFFFF", (9, 15), (10, 15), (9, 16))
    else: c.d.line((9, 20, 14, 15), fill="#4A5068")
    c.ell(36, 13, 6, 6, CR); c.ell(36, 21, 6, 6, CR)
    for y in (29, 31): c.r(36, y, 6, 1, HE2)
    for x in (7, 34): c.box(x, 35, 5, 9, W2, W3, None, 0)
    return c.i
def tank():
    c = C(48, 46); c.box(3, 30, 42, 16, W1, W2, "#EBC398", 0); c.r(23, 31, 1, 14, O); c.p(O, (20, 37), (27, 37), (20, 38), (27, 38))
    c.box(0, 0, 48, 31, BL, None, None, 0); c.r(1, 1, 46, 4, "#E4F4FD"); c.r(1, 4, 46, 1, "#FFFFFF")
    c.r(1, 26, 46, 4, "#F0DCA8"); c.p(W1, (6, 27), (15, 28), (26, 27), (38, 28), (43, 27))
    for x, h in ((5, 14), (8, 9), (40, 16), (43, 10)):
        for k in range(h): c.p(MT3 if k % 4 < 2 else MT2, (x + (k // 2) % 2, 25 - k), (x + 1 + (k // 2) % 2, 25 - k))
    fish = ["o...oo.", "aoooaao", "aaaaapa", "aoaaaa.", "o......"]
    c.stamp(15, 9, fish, {"o": "#E5702E", "a": "#FF9A4A", "p": O}); c.stamp(27, 17, [r[::-1] for r in fish], {"o": HE2, "a": HE, "p": O})
    c.p("#FFFFFF", (24, 7), (25, 9), (24, 11), (36, 12), (35, 15)); c.r(3, 7, 1, 10, "#C9E6FB")
    return c.i
def lamp(on=False):
    c = C(28, 70); c.box(5, 64, 18, 6, W2, W3, W1); c.r(12, 20, 4, 45, O).r(13, 20, 2, 45, W1)
    a, b = (YE, YE2) if on else (CR, CR2)
    for y in range(20):
        w = 14 + y * 13 // 19; x = 14 - w // 2
        c.r(x, 2 + y, w, 1, O); c.r(x + 1, 2 + y, w - 2, 1, O if y in (0, 19) else (b if y > 15 else a))
        if 0 < y < 19: c.p(b, (x + w - 2, 2 + y), (x + w - 3, 2 + y))
    c.r(20, 22, 1, 12, O); c.r(19, 34, 3, 3, HE)
    return c.i
def plant(stage=3):
    c = C(34, 48); h = {1: 8, 2: 18, 3: 30}[stage]
    c.r(16, 36 - h, 2, h, MT3)
    leaves = {1: [(16, 30, 1), (16, 30, -1)], 2: [(16, 30, 1), (16, 28, -1), (16, 20, 1), (16, 19, -1)],
              3: [(16, 31, 1), (16, 30, -1), (16, 22, 1), (16, 20, -1), (16, 12, 1), (16, 11, -1)]}[stage]
    for x, y, s in leaves:
        for k in range(12):
            t = int(3.4 * math.sin((k + 1) / 13 * math.pi)); yy = y - int(5 * math.sin(k / 11 * 2.2)) + (k // 5)
            c.r(x + s * k + (1 if s > 0 else 0), yy - t, 1, 2 * t + 1, MT2 if k % 4 else MT)
            c.p(MT3, (x + s * k + (1 if s > 0 else 0), yy + t))
    if stage == 3: c.stamp(14, 2, [".pp.", "pyyp", "pyyp", ".pp."], {"p": HE, "y": YE2})
    c.box(8, 34, 18, 5, PINK, "#D48B88", "#F6C9C7", 0); c.box(10, 38, 14, 10, PINK, "#D48B88", None, 0)
    c.p(O, (14, 42), (19, 42), (16, 44), (17, 44))
    return c.i
def yarn():
    c = C(18, 13); c.ell(0, 0, 13, 13, HE)
    for a in ((3, 9, 9, 3), (2, 6, 7, 2), (5, 11, 11, 6)): c.d.line(a, fill="#FFB3C4")
    c.d.line((4, 3, 10, 8), fill=HE2); c.r(12, 12, 6, 1, HE); c.p(HE, (17, 11)); return c.i
def rug():
    c = C(112, 7); c.box(3, 0, 106, 7, LV, LV2, None, 2)
    for x in range(8, 104, 8): c.r(x, 2, 4, 3, HE if (x // 8) % 2 else CR)
    for y in (1, 3, 5): c.r(0, y, 3, 1, CR2).r(109, y, 3, 1, CR2)
    return c.i
def bookcase():
    c = C(56, 78); c.box(0, 0, 56, 78, W1, W2, "#EBC398", 0); rnd = random.Random(4)
    for y in (5, 29, 53):
        c.r(3, y, 50, 21, O).r(4, y + 1, 48, 19, W3); x = 5
        while x < 44:
            w, h = rnd.choice((3, 4, 5)), rnd.choice((12, 14, 16))
            if y == 29 and 20 < x < 36: x += 4; continue
            col = rnd.choice((HE, BL2, MT2, YE2, LV2, CR, PINK)); c.r(x, y + 20 - h, w, h, col).r(x + w - 1, y + 20 - h, 1, h, O).r(x, y + 22 - h, w - 1, 1, FUR); x += w
    c.stamp(24, 38, ["x....x", "xx..xx", "xxxxxx", "xoxxox", "xxnnxx", ".xxxx.", "xxxxxx", "xxxxxx", "xxxxxx", "xxxxxx", "xxxxxx"], {"x": FUR, "o": O, "n": PINK})
    return c.i
def picture():
    c = C(32, 32); c.d.line((16, 0, 6, 6), fill=O); c.d.line((16, 0, 26, 6), fill=O); c.box(0, 5, 32, 27, YE2, "#D9A82E", "#FFF0B8", 0); c.box(3, 8, 26, 21, MT, None, None, 0)
    head = frame("Sit").crop((3, 2, 26, 18)); c.i.alpha_composite(head, (5, 12)); c.r(3, 28, 26, 1, O); return c.i
def lights(phase=0, on=True):
    c = C(150, 20); cols = (HE, YE2, BL, MT)
    f = lambda x: int(2 + 11 * (1 - ((x % 50 - 25) / 25) ** 2))
    for x in range(150): c.p(O, (x, f(x)))
    for n, x in enumerate(range(6, 150, 12)):
        col = cols[n % 4] if on and (n + phase) % 2 == 0 else ({HE: HE2, YE2: "#C9A032", BL: BL2, MT: MT3}[cols[n % 4]] if on else SH)
        c.r(x - 1, f(x) + 1, 3, 1, O).r(x - 1, f(x) + 2, 3, 3, col).p(col, (x, f(x) + 5)); 
        if on and (n + phase) % 2 == 0: c.p("#FFFFFF", (x - 1, f(x) + 2))
    return c.i

# ---------------------------------------------------------------- Miri, from her real sheet
SHEET = Image.open(os.path.join(ASSETS, "miri.png")).convert("RGBA")
META = {a["Name"]: a for a in json.load(open(os.path.join(ASSETS, "miri.json"), encoding="utf-8-sig"))["Animations"]}
def frame(name, f=0, flip=False):
    y = META[name]["Row"] * 32; i = SHEET.crop((f * 32, y, f * 32 + 32, y + 32))
    return i.transpose(Image.FLIP_LEFT_RIGHT) if flip else i
def miri(dst, name, x, feet, f=0, flip=False, clip=None):
    """x = sprite left, feet = line under her paws, clip = hide her below this y (inside bed / box)"""
    i = frame(name, f, flip)
    if clip is not None and clip < feet: i = i.crop((0, 0, 32, 32 - (feet - clip)))
    dst.alpha_composite(i, (x, feet - 32))

# ---------------------------------------------------------------- room (wallpaper)
def room(w, h, floor_y, night=False):
    """floor_y = top of the taskbar: where paws and furniture stand"""
    c = C(w, h); top = floor_y - 34
    a, b, dot = ("#5B5480", "#544D78", "#6A6292") if night else ("#FBF1E4", "#F6E7D5", "#F0D6C6")
    for x in range(0, w, 20): c.r(x, 0, 10, h, a).r(x + 10, 0, 10, h, b)
    for j, y in enumerate(range(10, top - 30, 40)):
        for x in range(12 + (j % 2) * 20, w, 40): c.stamp(x, y, PAW, {"x": dot})
    n = night; wains = "#7A71A3" if n else "#FFFaf2"; wd = "#655D8C" if n else "#E3CDB8"; ol = "#3E3960" if n else "#C9A88C"
    c.r(0, top - 44, w, 44, wains).r(0, top - 46, w, 2, ol).r(0, top - 42, w, 1, wd)
    for x in range(8, w, 40): c.r(x, top - 36, 28, 26, wd).r(x + 1, top - 35, 27, 25, wains)
    c.r(0, top - 6, w, 6, wd).r(0, top - 1, w, 1, ol)
    f1, f2, f3 = ("#6B5270", "#604967", "#4B3853") if n else ("#D9A877", "#CF9C6A", "#B07C4E")
    for j, y in enumerate(range(top, h, 9)):
        c.r(0, y, w, 9, f1 if j % 2 == 0 else f2).r(0, y + 8, w, 1, f3)
        for x in range((j * 37) % 70, w, 70): c.r(x, y, 1, 8, f3)
    return c.i

FL = 344   # 1032 px: top of a 48 px taskbar on 1080p
LAYOUT = {"window": (262, 112), "lights": (226, 62), "lights2": (376, 62), "picture": (198, 148), "shelf": (430, 176),
          "bookcase": (120, FL - 78), "scratcher": (190, FL - 48), "bowl": (236, FL - 8), "rug": (262, FL - 2), "bed": (292, FL - 18), "tank": (384, FL - 46),
          "lamp": (442, FL - 70), "plant": (446, 128), "tree": (484, FL - 98), "tv": (62, FL - 44), "box": (572, FL - 26), "yarn": (350, FL - 13)}
def scene(night=False, act="Sleep"):
    im = room(640, 360, FL, night)
    spr = {"window": window(night), "lights": lights(), "lights2": lights(1), "picture": picture(), "shelf": shelf(), "bookcase": bookcase(), "scratcher": scratcher(),
           "bowl": bowl(), "rug": rug(), "bed": bed(), "tank": tank(), "lamp": lamp(night), "plant": plant(), "tree": tree(), "tv": tv(), "box": box(), "yarn": yarn()}
    if night:
        g = Image.new("RGBA", im.size); d = ImageDraw.Draw(g)
        for r, a in ((62, 22), (46, 30), (30, 40)): d.ellipse((456 - r, 286 - r, 456 + r, 286 + r), fill=(255, 224, 138, a))
        im = Image.alpha_composite(im, g)
    if night:   # props dimmed a little, light sources left bright
        for k in spr:
            if k not in ("lamp", "tv", "tank", "window", "lights", "lights2"):
                s = spr[k]; al = s.getchannel("A"); t = Image.blend(s, Image.new("RGBA", s.size, "#3E3960"), .28); t.putalpha(al); spr[k] = t
    for k, (x, y) in LAYOUT.items():
        if k == "rug": y = FL - 7
        im.alpha_composite(spr[k], (x, y))
    if act == "Sleep": bx, by = LAYOUT["bed"]; miri(im, "Sleep", bx + 6, by + 13, 2, clip=by + 9)
    else: miri(im, "Sit", LAYOUT["window"][0] + 22, LAYOUT["window"][1] + 63)
    d = ImageDraw.Draw(im)                                   # stand-in desktop icons + taskbar, only to show how they sit together
    for n, col in enumerate((BL, YE2, MT, PINK)):
        y = 12 + n * 34; d.rectangle((16, y, 31, y + 15), fill=col, outline=O); d.rectangle((12, y + 20, 35, y + 21), fill="#FFFFFF" if night else O)
    d.rectangle((0, FL, 640, 360), fill="#202431" if night else "#E9EDF5"); d.line((0, FL, 640, FL), fill="#3A3F52" if night else "#C5CCDA")
    for n, col in enumerate((BL2, CR2, YE2, MT2, HE)): d.rectangle((280 + n * 16, 347, 289 + n * 16, 356), fill=col)
    return im

# ---------------------------------------------------------------- output
def font(n, b=False):
    for p in (f"/usr/share/fonts/truetype/dejavu/DejaVuSansMono{'-Bold' if b else ''}.ttf", f"C:/Windows/Fonts/consola{'b' if b else ''}.ttf"):
        if os.path.exists(p): return ImageFont.truetype(p, n)
    return ImageFont.load_default(n)
up = lambda i, k: i.resize((i.width * k, i.height * k), Image.NEAREST)
SPRITES = {"bed": bed(), "box": box(), "bowl_full": bowl(), "bowl_empty": bowl(False), "scratcher": scratcher(), "tree": tree(), "shelf": shelf(), "window_day": window(), "window_night": window(True),
           "tv_on": tv(), "tv_off": tv(False), "tank": tank(), "lamp_off": lamp(), "lamp_on": lamp(True), "plant_1": plant(1), "plant_2": plant(2), "plant_3": plant(3), "yarn": yarn(), "rug": rug(),
           "bookcase": bookcase(), "picture": picture(), "lights_a": lights(), "lights_b": lights(1), "lights_off": lights(on=False)}

def interactions():
    cells = [  # title, what you do, what she does, prop, prop y offset from floor, pose(name, frame, dx from prop left, feet offset from prop top, clip, flip)
        ("Bed", "drag / click: call her", "naps in it when you're away", "bed", 0, ("Sleep", 2, 6, 13, 9, False)),
        ("Cardboard box", "click: call her", "hides, only her ears and eyes out", "box", 0, ("Sit", 0, 7, 24, 8, False)),
        ("Food bowl", "click: fill it", "eats; the bowl ends up empty", "bowl_full", 0, ("Eat", 5, -5, 8, None, False)),
        ("Scratching post", "click: call her", "stands up and scratches; it wobbles", "scratcher", 0, ("ReachUp", 2, -17, 48, None, False)),
        ("Cat tree", "click: call her", "climbs to the top or mid deck", "tree", 0, ("Sit", 0, 5, 40, None, False)),
        ("Wall shelf", "drag anywhere on the wall", "hops up and watches you", "shelf", 44, ("Sit", 0, 12, 0, None, False)),
        ("Window", "nothing: follows your clock", "sits on the sill, looks out", "window_day", 6, ("Sit", 0, 22, 63, None, False)),
        ("Retro TV", "click: on / off", "sits beside it watching the bird", "tv_on", 0, ("Think", 0, 44, 44, None, False)),
        ("Fish tank", "click: drop fish food", "paws at the glass", "tank", 0, ("Point", 2, -26, 46, None, False)),
        ("Lamp", "click: on / off", "pulls the cord at dusk", "lamp_on", 0, ("ReachUp", 2, -5, 70, None, False)),
        ("Plant", "click: water it, once a day", "head-bumps it; it wobbles", "plant_3", 0, ("Nudge", 1, -16, 48, None, False)),
        ("Yarn ball", "drag and throw it", "chases it and bats it away", "yarn", 0, ("Walk", 2, -36, 13, None, False)),
        ("Rug", "drag to place", "flops down and purrs", "rug", 0, ("Purr", 2, 40, 5, None, False)),
        ("Bookcase", "click: call her", "sits on top, very smug", "bookcase", 0, ("Smug", 0, 12, 0, None, False)),
        ("Portrait", "drag anywhere on the wall", "(decoration)", "picture", 40, None),
        ("Fairy lights", "click: on / off", "(decoration)", "lights_a", 60, None)]
    k, cw, ch = 3, 156, 152; im = Image.new("RGBA", (4 * cw * k, 4 * ch * k + 0), CR); d = ImageDraw.Draw(im)
    for n, (t, you, she, p, off, pose) in enumerate(cells):
        cell = room(cw - 4, 120, 114, p.startswith("lamp")).convert("RGBA"); s = SPRITES[p]; x = (cw - 4 - s.width) // 2; y = 114 - off - s.height
        if pose and pose[2] < 0: x += 10
        cell.alpha_composite(s, (max(x, 0), y), (0, 0))
        if pose: miri(cell, pose[0], x + pose[2], y + pose[3], pose[1], pose[5], y + pose[4] if pose[4] is not None else None)
        X, Y = (n % 4) * cw * k, (n // 4) * ch * k
        im.paste(up(cell, k), (X + 6, Y + 6)); d.rectangle((X + 5, Y + 5, X + 6 + (cw - 4) * k, Y + 6 + 120 * k), outline=O, width=3)
        d.text((X + 10, Y + 372), t, font=font(22, True), fill="#3A3D47"); d.text((X + 10, Y + 401), "You:  " + you, font=font(15), fill="#3A3D47"); d.text((X + 10, Y + 424), "Miri: " + she, font=font(15), fill="#B5476A")
    return im

def decorate():
    k = 3; c = C(300, 238); c.box(0, 0, 300, 238, FUR, SH, None, 2); c.r(1, 2, 297, 18, LV).r(1, 20, 298, 1, O)
    names = [("bed", "Bed"), ("box", "Box"), ("bowl_full", "Bowl"), ("scratcher", "Post"), ("tree", "Cat tree"), ("shelf", "Shelf"), ("window_day", "Window"), ("tv_on", "TV"),
             ("tank", "Fish tank"), ("lamp_off", "Lamp"), ("plant_3", "Plant"), ("yarn", "Yarn"), ("rug", "Rug"), ("bookcase", "Bookcase"), ("picture", "Portrait"), ("lights_a", "Lights")]
    for n, _ in enumerate(names): c.box(8 + (n % 4) * 48, 38 + (n // 4) * 48, 44, 45, "#E9E3F5" if n == 0 else "#FFFFFF", SH, None, 1)
    walls = ["#FBF1E4", "#F9D5DC", "#D5EBDD", "#D8CBEE", "#5B5480"]; floors = [W1, "#EAD9BF", "#C9D6E3", "#C98F9E"]
    for n, w in enumerate(walls): c.box(210 + n * 16, 38, 14, 14, w, None, None, 1)
    for n, w in enumerate(floors): c.box(210 + n * 16, 72, 14, 14, w, None, None, 1)
    c.r(210, 53, 14, 2, HE).r(210, 87, 14, 2, HE)
    for n, on in enumerate((1, 1, 0)):
        c.box(210, 100 + n * 15, 10, 10, "#FFFFFF", None, None, 0)
        if on: c.stamp(212, 103 + n * 15, HEART, {"x": HE})
    c.box(210, 156, 80, 18, HE, HE2, "#FFA5BA"); c.box(210, 180, 80, 18, "#FFFFFF", SH)
    im = up(c.i, k); d = ImageDraw.Draw(im)
    for n, (s, t) in enumerate(names):
        i = SPRITES[s]; X, Y = (8 + (n % 4) * 48) * k, (38 + (n // 4) * 48) * k
        kk = 2 if i.width * 2 <= 122 and i.height * 2 <= 80 else 1
        if i.width > 122: i = i.crop((0, 0, 110, i.height))
        i = up(i, kk); im.alpha_composite(i, (X + 66 - i.width // 2, Y + 57 - i.height // 2)); d.text((X + 66, Y + 121), t, font=font(14), fill="#3A3D47", anchor="mm")
    T = lambda x, y, s, z=15, b=False, col="#3A3D47", a="lm": d.text((x * k, y * k), s, font=font(z, b), fill=col, anchor=a)
    T(8, 11, "Decorate Miri's house", 24, True); T(290, 11, "x", 24, True, a="rm"); T(8, 30, "Click a thing to put it in the room", 15); T(210, 30, "Walls", 15, True); T(210, 65, "Floor", 15, True)
    for n, t in enumerate(("Room as wallpaper", "Lamp on at dusk", "Lock furniture")): T(224, 105 + n * 15, t, 14)
    T(250, 165, "Call Miri", 18, True, "#FFFFFF", "mm"); T(250, 189, "Clear the room", 15, a="mm")
    return im

if __name__ == "__main__":
    for n, i in SPRITES.items(): i.save(os.path.join(HERE, "sprites", n + ".png"))
    up(scene(False), 3).convert("RGB").save(os.path.join(HERE, "1-room-day.png"))
    up(scene(True, "Window"), 3).convert("RGB").save(os.path.join(HERE, "2-room-night.png"))
    interactions().convert("RGB").save(os.path.join(HERE, "3-interactions.png")); decorate().save(os.path.join(HERE, "4-decorate-panel.png"))
