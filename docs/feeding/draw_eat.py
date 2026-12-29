"""Draws Miri's new feeding animation from her own parts in PixelArt.cs. Run: python docs/feeding/draw_eat.py (needs Pillow).
Writes eat.png (frames left to right, 32x32), eat.json (durations) and the previews."""
import json, os, re
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.join(HERE, "..", "..")
SRC = open(os.path.join(ROOT, "src/Miri.Pet/PixelArt.cs"), encoding="utf-8-sig").read()
def part(name):
    m = re.search(r"string\[\] " + name + r"\s*=[^{]*\{(.*?)\};", SRC, re.S)
    return re.findall(r'"([^"]*)"', re.sub(r"//.*", "", m[1]))
PAL = {m[0]: "#" + m[1] for m in re.findall(r"'(\w)' => 0xFF([0-9A-F]{6})", SRC)}; PAL["t"] = "#FF8FA8"   # tongue
HEAD, BODY, HAPPY = part("Head"), part("SitBody"), part("EyesHappy")
DOWN = ["wwww", "wggw", "geeg", "gppg"]                               # pupils low: looking into the bowl

class G:
    def __init__(s): s.g = [["."] * 32 for _ in range(32)]
    def stamp(s, rows, x, y):
        for j, r in enumerate(rows):
            for i, ch in enumerate(r):
                if ch in "._ " or not (0 <= x + i < 32 and 0 <= y + j < 32): continue
                s.g[y + j][x + i] = "." if ch == "x" else ch
    def img(s):
        i = Image.new("RGBA", (32, 32))
        for y, r in enumerate(s.g):
            for x, ch in enumerate(r):
                if ch != ".": i.putpixel((x, y), tuple(int(PAL[ch][k:k + 2], 16) for k in (1, 3, 5)) + (255,))
        return i

def bowl(g, food):
    x = 6
    heap = {4: ["....kjkkjk....", "..kkjkkkjkkj.."], 3: ["......kjk.....", "..kjkkjkkjkk.."], 2: ["..............", "...kjkkjkkj..."], 1: ["..............", ".....jk.kj...."], 0: []}[food]
    g.stamp(heap, x, 24)
    g.stamp([".oooooooooooooo.", "obllllllllllllbo", "obllbbbbbbbbbbbo", ".obbbbbbbbbbbbo.", "..obbbbbbbbbbo..", "...oooooooooo..."], x - 1, 26)

def frame(dy, eyes, food, chew=0, lick=0, crumbs=(), tail=0):
    g = G()
    g.stamp(BODY, 0, 17)
    if tail: g.stamp(part("TailFlick"), 24, 20)
    if dy >= 7:                                                        # her back shows behind the lowered head
        rows = ["..oooooo......", ".owwwwwwoo....", "owwwwwwwwwo...", "wwwwwwwwwwwo..", "wwwwwwwwwwwso.", "wwwwwwwwwwwso."]
        rows += ["wwwwwwwwwwwwss"] * 9                                 # meets the tail's own outline
        g.stamp(rows, 11, {7: 20, 8: 19, 9: 18, 10: 17}[dy])
        g.stamp(["oooooooooooooo"], 11, 31); g.stamp([row[24:] for row in BODY[4:]], 24, 21)
    h = [list(r) for r in HEAD]
    def put(rows, x, y):
        for j, r in enumerate(rows):
            for i, ch in enumerate(r):
                if ch != ".": h[y + j][x + i] = ch
    if eyes != "open":
        if eyes == "down": put([d + "wwww" + d for d in DOWN], 8, 9)
        else: put(["w" * 16] * 4, 6, 9); put([r.replace("_", ".") for r in HAPPY], 8, 9)
    if chew:                                                           # cheek bulges on one side, mouth shut
        put(["wwwowwowwwww", "wwwwoowwwwww"], 8, 14)
        if chew == 1: put(["ow", "ow", "ow"], 4, 13); put(["o"], 5, 16); put(["n"], 7, 14)
        if chew == 2: put(["so", "so", "so"], 21, 13); put(["o"], 21, 16); put(["n"], 19, 14)
    if lick == 1: put(["oww", "ott"], 12, 14); put([".tt"], 12, 16)
    if lick == 2: put(["ott"], 15, 14); put(["tt"], 16, 15)
    g.stamp(["".join(r) for r in h], 0, dy)
    if dy < 3: g.stamp(["wwwwwwww"], 10, 17 + dy)                      # open the chin into the chest
    bowl(g, food)
    for x, y in crumbs: g.stamp(["k"], x, y)
    return g.img()

# (head drop, eyes, food left, ms, extras). One pass is 4.5 s, the time Feed() plays it; the last frame holds.
F = [(1, "down", 4, 120, {}), (2, "down", 4, 60, {}), (4, "down", 4, 50, {}), (7, "down", 4, 50, {}), (9, "happy", 4, 60, {})]
def bite(a, b, side):
    return [(10, "happy", a, 90, {}), (9, "happy", a, 80, {"crumbs": [(4, 24)]}), (10, "happy", a, 90, {"crumbs": [(3, 26)]}), (9, "happy", b, 80, {"crumbs": [(23, 23)]}), (10, "happy", b, 90, {"crumbs": [(24, 25)]})]
rise = lambda n: [(8, "happy", n, 50, {}), (5, "down", n, 50, {}), (3, "happy", n, 60, {})]
def chewing(n, tail): return [(2, "happy", n, 90, {"chew": 1}), (1, "happy", n, 90, {"chew": 2, "tail": tail}), (2, "happy", n, 90, {"chew": 1, "tail": tail}), (1, "happy", n, 90, {"chew": 2})]
drop = lambda n: [(2, "down", n, 60, {}), (4, "down", n, 50, {}), (7, "down", n, 50, {}), (9, "happy", n, 60, {})]
F += bite(4, 3, 1) + bite(3, 3, 1)[:2] + rise(3) + chewing(3, 1) + drop(3) + bite(3, 2, 2) + bite(2, 1, 2)[2:] + rise(1) + chewing(1, 0) + drop(1) + bite(1, 0, 1) + rise(0)
F += [(2, "happy", 0, 100, {"chew": 1}), (1, "happy", 0, 100, {"lick": 1}), (1, "happy", 0, 100, {"lick": 2, "tail": 1}), (1, "happy", 0, 100, {}), (0, "open", 0, 300, {})]
imgs = [frame(d, e, n, **x) for d, e, n, _, x in F]; ms = [f[3] for f in F]
ms[-1] += max(0, 4500 - sum(ms)); print(len(F), "frames", sum(ms), "ms; last", ms[-1])

if __name__ == "__main__":
    s = Image.new("RGBA", (32 * len(imgs), 32))
    for n, i in enumerate(imgs): s.paste(i, (n * 32, 0))
    s.save(os.path.join(HERE, "eat.png")); json.dump({"Name": "Eat", "Frames": len(imgs), "DurationsMs": ms}, open(os.path.join(HERE, "eat.json"), "w"))
    bg = "#F6E7D5"
    cols = 10; k = 5; sh = Image.new("RGBA", (cols * 34 * k, -(-len(imgs) // cols) * 34 * k), bg)
    for n, i in enumerate(imgs): b = i.resize((32 * k, 32 * k), 0); sh.alpha_composite(b, ((n % cols) * 34 * k + k, (n // cols) * 34 * k + k))
    sh.convert("RGB").save(os.path.join(HERE, "frames.png"))
    # old and new side by side, on one 20 ms clock
    sheet = Image.open(os.path.join(ROOT, "assets/sprites/miri.png")).convert("RGBA")
    a = next(a for a in json.load(open(os.path.join(ROOT, "assets/sprites/miri.json"), encoding="utf-8-sig"))["Animations"] if a["Name"] == "Eat")
    old = os.path.join(HERE, "old.png")
    if a["Frames"] == 6: sheet.crop((0, a["Row"] * 32, 192, a["Row"] * 32 + 32)).save(old)   # keep the old frames for comparing later
    o = Image.open(old).convert("RGBA"); oms = [220, 200, 240, 200, 200, 200]
    at = lambda t, d: next(n for n in range(len(d)) if t % sum(d) < sum(d[:n + 1]))
    seq, dur, last = [], [], None
    for t in range(0, sum(ms), 10):
        key = (at(t, oms), at(t, ms))
        if key == last: dur[-1] += 10; continue
        c = Image.new("RGBA", (72, 36), bg); c.alpha_composite(o.crop((key[0] * 32, 0, key[0] * 32 + 32, 32)), (2, 2)); c.alpha_composite(imgs[key[1]], (38, 2))
        seq.append(c.resize((72 * 8, 36 * 8), 0).convert("RGB")); dur.append(10); last = key
    seq[0].save(os.path.join(HERE, "old-vs-new.gif"), save_all=True, append_images=seq[1:], duration=[max(20, d) for d in dur], loop=0)
    big = [Image.alpha_composite(Image.new("RGBA", (32, 32), bg), i).resize((384, 384), 0).convert("RGB") for i in imgs]
    big[0].save(os.path.join(HERE, "eat.gif"), save_all=True, append_images=big[1:], duration=ms, loop=0)
