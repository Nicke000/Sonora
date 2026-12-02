from PIL import Image, ImageDraw, ImageFilter
import math, os

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# rounded square background with vertical gradient
bg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
bd = ImageDraw.Draw(bg)
top = (13, 20, 36)
bot = (24, 34, 58)
for y in range(S):
    t = y / (S - 1)
    # ease
    t = t * t * (3 - 2 * t)
    c = tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3)) + (255,)
    bd.line([(0, y), (S, y)], fill=c)

mask = Image.new("L", (S, S), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([0, 0, S - 1, S - 1], radius=226, fill=255)
img.paste(bg, (0, 0), mask)

# inner border glow
border = Image.new("RGBA", (S, S), (0, 0, 0, 0))
brd = ImageDraw.Draw(border)
brd.rounded_rectangle([10, 10, S - 11, S - 11], radius=218, outline=(120, 200, 255, 42), width=6)
img = Image.alpha_composite(img, border)

# soft radial glow behind bars
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gd = ImageDraw.Draw(glow)
for r in range(420, 60, -12):
    a = int(16 * (1 - r / 430) ** 1.5)
    gd.ellipse([S/2 - r, S/2 - r, S/2 + r, S/2 + r], fill=(80, 190, 255, a))
glow = glow.filter(ImageFilter.GaussianBlur(48))
img = Image.alpha_composite(img, glow)

# five equalizer bars with gradient
bar_w = 86
gap = 52
heights = [0.34, 0.63, 0.98, 0.63, 0.34]
max_h = 520
total_w = len(heights) * bar_w + (len(heights) - 1) * gap
x0 = (S - total_w) / 2
cy = S / 2

grad = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gdr = ImageDraw.Draw(grad)
c1 = (34, 211, 238)   # cyan
c2 = (139, 92, 246)   # violet
c3 = (244, 114, 182)  # pink
for y in range(S):
    t = y / (S - 1)
    if t < 0.55:
        u = t / 0.55
        c = tuple(int(c1[i] + (c2[i] - c1[i]) * u) for i in range(3))
    else:
        u = (t - 0.55) / 0.45
        c = tuple(int(c2[i] + (c3[i] - c2[i]) * u) for i in range(3))
    gdr.line([(0, y), (S, y)], fill=c + (255,))

bars = Image.new("L", (S, S), 0)
bd2 = ImageDraw.Draw(bars)
for i, h in enumerate(heights):
    hh = max_h * h
    x = x0 + i * (bar_w + gap)
    y1 = cy - hh / 2
    y2 = cy + hh / 2
    bd2.rounded_rectangle([x, y1, x + bar_w, y2], radius=bar_w / 2, fill=255)
colored = Image.new("RGBA", (S, S), (0, 0, 0, 0))
colored.paste(grad, (0, 0), bars)

# glow copy
shadow = colored.filter(ImageFilter.GaussianBlur(26))
shadow.putalpha(shadow.getchannel("A").point(lambda v: int(v * 0.55)))
img = Image.alpha_composite(img, shadow)
img = Image.alpha_composite(img, colored)


os.makedirs("src/Sonora/Assets", exist_ok=True)
img.save("src/Sonora/Assets/app.png")
sizes = [(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)]
img.save("src/Sonora/Assets/app.ico", sizes=sizes)
print("saved", img.size)
