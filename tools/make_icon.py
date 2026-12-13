"""Generate app.ico for DellFanControl (no external assets)."""
from PIL import Image, ImageDraw, ImageFilter
import math
from pathlib import Path

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# ---- rounded-square background ----
d.rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.22), fill=(14, 18, 24, 255))

cx = cy = S / 2.0
R = S * 0.375          # fan outer radius (housing)
r0 = S * 0.082         # hub radius

def polar(r, deg):
    a = math.radians(deg)
    return (cx + r * math.cos(a), cy + r * math.sin(a))

def blade(base_deg, sweep_deg, max_w_px):
    left, right = [], []
    steps = 48
    for i in range(steps + 1):
        u = i / steps
        r = r0 + (R - r0) * u
        th = base_deg + sweep_deg * (u ** 1.2)
        wpx = max_w_px * (0.28 + 0.95 * math.sin(math.pi * (0.10 + 0.80 * u)) ** 0.9) * (1.0 - 0.25 * u)
        dth = math.degrees(wpx / max(r, 1.0))
        left.append(polar(r, th - dth))
        right.append(polar(r, th + dth))
    return left + right[::-1]

# ---- blades (drawn directly, clipped by housing) ----
N = 7
for i in range(N):
    base = -90 + i * (360 / N)
    t = i / (N - 1)
    col = (int(56 + 34 * math.sin(math.pi * t)), int(138 + 46 * math.sin(math.pi * t)),
           int(226 + 24 * math.sin(math.pi * t)), 255)
    d.polygon(blade(base, 52, S * 0.062), fill=col)

# clip fan art to housing circle, then paste onto background
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).ellipse([cx - R, cy - R, cx + R, cy + R], fill=255)
fan_layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
fan_layer.paste(img, (0, 0), mask)
img2 = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(img2).rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.22), fill=(14, 18, 24, 255))
img2.alpha_composite(fan_layer)
img = img2
d = ImageDraw.Draw(img)

# ---- housing ring ----
ring_w = int(S * 0.034)
d.ellipse([cx - R, cy - R, cx + R, cy + R], outline=(70, 86, 106, 255), width=ring_w)
inner = R - ring_w * 1.5
d.ellipse([cx - inner, cy - inner, cx + inner, cy + inner], outline=(28, 36, 48, 255), width=int(S * 0.007))

# ---- hub ----
hr = r0 * 1.5
d.ellipse([cx - hr, cy - hr, cx + hr, cy + hr], fill=(12, 16, 22, 255),
          outline=(104, 186, 255, 255), width=int(S * 0.012))
d.ellipse([cx - hr * 0.42, cy - hr * 0.42, cx + hr * 0.42, cy + hr * 0.42], fill=(128, 200, 255, 255))

img = img.filter(ImageFilter.SMOOTH)

sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
img.save(Path(__file__).resolve().parents[1] / "src/DellFanControl/app.ico", format="ICO", sizes=[(s, s) for s in sizes])
