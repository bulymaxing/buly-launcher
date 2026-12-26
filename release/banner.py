"""Poster for a new version: python3 release/banner.py -> banner.png"""
import json, math, os, random
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont
here = os.path.dirname(os.path.abspath(__file__)); root = os.path.dirname(here)
notes = json.load(open(os.path.join(here, 'notes.json'), encoding='utf-8'))
W, H = 1920, 1080
HOT, HOT2, INK, BACK, SOFT = (255, 122, 26), (255, 164, 92), (246, 242, 238), (10, 9, 8), (188, 180, 172)
def font(px, it=True): return ImageFont.truetype(os.path.join(root, 'BulyWide-BoldItalic.ttf' if it else 'BulyWide-Bold.ttf'), px)
def logo(d, x, y, n, plate=HOT, mark=BACK):
    k = n / 42; r = 2.3 * k
    if plate: d.rounded_rectangle((x, y, x + n, y + n), n * .23, fill=plate)
    for p in ((9, 11, 17, 31), (33, 11, 25, 31)):
        a, b = (x + p[0] * k, y + p[1] * k), (x + p[2] * k, y + p[3] * k); d.line((a, b), fill=mark, width=round(2 * r))
        for c in (a, b): d.ellipse((c[0] - r, c[1] - r, c[0] + r, c[1] + r), fill=mark)
    d.ellipse((x + 15 * k, y + 10 * k, x + 27 * k, y + 17 * k), fill=mark)
def slant(d, x, y, w, h, fill): k = h * .28; d.polygon([(x + k, y), (x + w, y), (x + w - k, y + h), (x, y + h)], fill=fill)
def glow(im, x, y, r, color, power):
    g = Image.new('L', (W // 8, H // 8), 0); d = ImageDraw.Draw(g); d.ellipse(((x - r) / 8, (y - r) / 8, (x + r) / 8, (y + r) / 8), fill=power)
    g = g.filter(ImageFilter.GaussianBlur(r / 8 * .55)).resize((W, H), Image.BICUBIC); im.paste(Image.composite(Image.new('RGB', (W, H), color), im, g), (0, 0))
def scene():
    """Ice against the light: rink lines, skate marks and a large mark."""
    im = Image.new('RGB', (W, H), BACK); glow(im, 1640, 260, 620, (214, 84, 10), 235); glow(im, 1500, 900, 520, (120, 44, 6), 200); glow(im, 1800, 120, 260, HOT2, 190)
    ice = Image.new('RGBA', (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(ice)
    for r, w in ((520, 12), (120, 10)): d.ellipse((1420 - r * 1.5, 1010 - r * .42, 1420 + r * 1.5, 1010 + r * .42), outline=(255, 176, 110, 70), width=w)
    d.polygon([(1270, H), (1306, H), (1560, 560), (1544, 560)], fill=(255, 150, 70, 46))
    random.seed(7)
    for _ in range(190):
        x, y = random.uniform(760, W), random.uniform(640, H); a = random.uniform(-.5, .25); n = random.uniform(30, 260); s = (y - 560) / 520
        d.line([(x + t * n * math.cos(a), y + t * n * math.sin(a) * .35 + 14 * math.sin(t * 2.2) * s) for t in (0, .25, .5, .75, 1)], fill=(255, 214, 180, random.randint(10, 46)), width=random.choice((1, 1, 2)))
    fade = Image.linear_gradient('L').resize((W, H)).point(lambda v: max(0, min(255, (v - 128) * 3))); ice.putalpha(ImageChops.multiply(ice.getchannel('A'), fade))
    im.paste(ice, (0, 0), ice)
    mark = Image.new('L', (W, H), 0); logo(ImageDraw.Draw(mark), 1080, -150, 1050, None, 30); im.paste(Image.new('RGB', (W, H), (255, 190, 130)), (0, 0), mark)
    for _ in range(120):
        x, y, r = random.uniform(980, W), random.uniform(0, H), random.uniform(1, 4); ImageDraw.Draw(im).ellipse((x - r, y - r, x + r, y + r), fill=random.choice((HOT, HOT2, (150, 70, 20))))
    return im
def paste(im, shot, x, y, w, tilt, skew):
    """The app window with round corners, tilted and with a shadow."""
    a = Image.open(os.path.join(here, shot)).convert('RGB'); h = round(a.height * w / a.width); S = 2; a = a.resize((w * S, h * S), Image.LANCZOS)
    m = Image.new('L', a.size, 0); ImageDraw.Draw(m).rounded_rectangle((0, 0, a.width - 1, a.height - 1), 22 * S, fill=255); ImageDraw.Draw(a).rounded_rectangle((1, 1, a.width - 2, a.height - 2), 22 * S, outline=(255, 140, 60), width=3 * S); a.putalpha(m)
    grown = Image.new('RGBA', (a.width + round(a.height * skew), a.height), (0, 0, 0, 0)); grown.paste(a, (0, 0)); a = grown.transform(grown.size, Image.AFFINE, (1, skew, -a.height * skew, 0, 1, 0), Image.BICUBIC).rotate(tilt, Image.BICUBIC, expand=True)
    a = a.resize((a.width // S, a.height // S), Image.LANCZOS); shade = Image.new('L', (W, H), 0); shade.paste(a.getchannel('A').point(lambda v: v * 220 // 255), (x - 10, y + 34)); im.paste(Image.new('RGB', (W, H), (0, 0, 0)), (0, 0), shade.filter(ImageFilter.GaussianBlur(34))); im.paste(a, (x, y), a)
def poster():
    t = notes; im = scene(); paste(im, 'app.png', 1010, 150, 900, 5, .1); paste(im, 'card.png', 1290, 640, 560, 5, .1)
    dark = Image.new('L', (W, 1), 0); [dark.putpixel((x, 0), max(0, min(255, round(255 * (1 - (x - 860) / 330))))) for x in range(W)]; im.paste(Image.new('RGB', (W, H), BACK), (0, 0), dark.resize((W, H)))
    d = ImageDraw.Draw(im); logo(d, 84, 62, 84); d.text((192, 86), 'BULY', font=font(46), fill=INK, anchor='lm'); d.text((194, 128), f"NEW IN {notes['version']}", font=font(23), fill=HOT, anchor='lm')
    size = 104
    while max(d.textlength(x, font=font(size)) for x in t['headline']) > 900: size -= 2
    d.text((78, 176), t['headline'][0], font=font(size), fill=INK); d.text((78, 176 + size * 1.08), t['headline'][1], font=font(size), fill=HOT)
    items = t['items'][:6]; top = 176 + size * 2.16 + 56; step = min(92, (H - 150 - top) / len(items))
    for i, (name, text) in enumerate(items):
        y = top + i * step; slant(d, 82, y + 3, 74, 44, HOT); d.text((118, y + 25), f'{i + 1:02d}', font=font(23), fill=BACK, anchor='mm')
        d.text((184, y - 4), name, font=font(31, False), fill=INK)
        s = 20
        while d.textlength(text, font=font(s, False)) > 800: s -= 1
        d.text((185, y + 36), text, font=font(s, False), fill=SOFT)
    f = font(27); w = d.textlength('RESTART BULY TO UPDATE', font=f) + 90; slant(d, 82, H - 112, w, 66, HOT); d.text((82 + w / 2, H - 79), 'RESTART BULY TO UPDATE', font=f, fill=BACK, anchor='mm')
    im.save(os.path.join(here, 'banner.png'), optimize=False)
poster()
