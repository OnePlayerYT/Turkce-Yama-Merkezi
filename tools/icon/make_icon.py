# LoreTR uygulama ikonu üretici: python -I tools/icon/make_icon.py <çıktı.ico> [önizleme.png]
# Altın elmas (marka işareti) içinde "TR"; koyu yuvarlatılmış kare zemin. Yazı tipi: Georgia Bold (yalnızca çizim için).
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

S = 1024
def lerp(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))

def make(size_hint=None):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    # zemin: yuvarlatılmış kare, dikey koyu degrade
    bg = Image.new("RGBA", (S, S))
    px = bg.load()
    for y in range(S):
        c = lerp((34, 30, 23), (14, 13, 11), y / (S - 1))
        for x in range(S): px[x, y] = c + (255,)
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((24, 24, S - 24, S - 24), radius=210, fill=255)
    img.paste(bg, (0, 0), mask)
    d = ImageDraw.Draw(img)
    # ince altın çerçeve
    d.rounded_rectangle((24, 24, S - 24, S - 24), radius=210, outline=(88, 72, 40, 255), width=10)

    cx = cy = S // 2
    # dış elmas çizgisi
    r_out = 438
    d.polygon([(cx, cy - r_out), (cx + r_out, cy), (cx, cy + r_out), (cx - r_out, cy)], outline=(201, 162, 74, 120), width=8)
    # dolu altın elmas (degrade)
    r = 372
    dia = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dp = dia.load()
    dm = Image.new("L", (S, S), 0)
    ImageDraw.Draw(dm).polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], fill=255)
    for y in range(cy - r, cy + r):
        c = lerp((236, 202, 120), (176, 132, 52), (y - (cy - r)) / (2 * r))
        for x in range(cx - r, cx + r): dp[x, y] = c + (255,)
    img.paste(dia, (0, 0), dm)
    d = ImageDraw.Draw(img)
    # iç ince koyu çizgi (elmasın içinde ikinci kontur)
    r2 = 340
    d.polygon([(cx, cy - r2), (cx + r2, cy), (cx, cy + r2), (cx - r2, cy)], outline=(120, 88, 30, 150), width=6)
    # "TR"
    font = ImageFont.truetype("C:/Windows/Fonts/georgiab.ttf", 330)
    bbox = d.textbbox((0, 0), "TR", font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    d.text((cx - tw / 2 - bbox[0], cy - th / 2 - bbox[1] - 6), "TR", font=font, fill=(26, 20, 10, 255))
    return img

img = make()
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = [img.resize((s, s), Image.LANCZOS) for s in sizes]
frames[-1].save(sys.argv[1], format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
if len(sys.argv) > 2:
    prev = Image.new("RGBA", (560, 300), (15, 14, 12, 255))
    x = 20
    for s in (256, 128, 64, 32, 16):
        f = img.resize((s, s), Image.LANCZOS); prev.paste(f, (x, 20 if s == 256 else 160), f); x += s + 16
    prev.save(sys.argv[2])
print("ok")
