"""Makes the map of the thin, high clouds (T_LR2_HighClouds.png).

HDRP reads the map by direction: across = compass angle, up = height above the horizon.
Every pixel is worked out from its place on a flat cloud deck above the player, so there is
no edge where the compass closes and no pinch at the top of the sky.

  R  patches of high cloud          G, B  thin streaks drawn out by the wind          A  both

py -3 Tools/sky/make_high_clouds.py [out.png]
"""
import sys
import numpy as np
from PIL import Image

W, H = 2048, 1024
OUT = sys.argv[1] if len(sys.argv) > 1 else "Assets/LR2/Data/Lighting/T_LR2_HighClouds.png"


def noise(x, y, seed):
    """Smooth gradient noise, about -0.7 to 0.7."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - xi, y - yi

    def corner(dx, dy):
        h = ((xi + dx) * 374761393 + (yi + dy) * 668265263 + seed * 1274126177) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
        a = ((h ^ (h >> 16)) & 0xFFFF) / 65536.0 * 2 * np.pi
        return np.cos(a) * (fx - dx) + np.sin(a) * (fy - dy)

    u, v = (f * f * f * (f * (f * 6 - 15) + 10) for f in (fx, fy))
    top = corner(0, 0) * (1 - u) + corner(1, 0) * u
    low = corner(0, 1) * (1 - u) + corner(1, 1) * u
    return top * (1 - v) + low * v


def fbm(x, y, seed, octaves, far, gain=0.5):
    """Sum of noises; the fine ones fade where the deck is so far away that they would flicker."""
    total, amp, freq = 0.0, 1.0, 1.0
    for o in range(octaves):
        total = total + noise(x * freq + o * 17.3, y * freq - o * 9.1, seed + o) * amp * np.clip(1.6 - far * freq, 0, 1)
        amp *= gain
        freq *= 2.03
    return total


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


az = ((np.arange(W) + 0.5) / W - 0.5) * 2 * np.pi
el = (np.arange(H) + 0.5) / H * np.pi / 2
az, el = np.meshgrid(az, el)
dist = np.cos(el) / (np.sin(el) + 0.09)                    # how far out on the deck, 0 = straight up
x, y = np.sin(az) * dist, np.cos(az) * dist
far = dist * dist / 60.0                                    # size of one pixel on the deck, about

# wind direction of the streaks, with a slow bend over the sky
wx, wy = 0.80, 0.60
bend = fbm(x * 0.35, y * 0.35, 5, 3, far * 0.3)
along = x * wx + y * wy
over = -x * wy + y * wx + bend * 1.1

# streaks: long along the wind, fine across it, combed by a second noise, gathered in fields
warp = fbm(along * 0.9, over * 1.6, 21, 4, far)
comb = fbm(along * 0.55 + warp * 0.5, over * 5.2 + warp * 1.5, 31, 5, far * 4.0, 0.56)
body = fbm(along * 0.5 + warp * 0.35, over * 1.7 + warp * 0.7, 41, 6, far * 1.6, 0.55)
field = step(-0.24, 0.34, fbm(x * 0.42 + 3.7, y * 0.42 - 1.9, 51, 3, far * 0.4))
streak = np.clip(body * 1.05 + comb * 0.55 + 0.10, 0, None) * field
streak = np.clip(streak * 1.9, 0, 1) ** 1.15

# patches: a thin sheet broken into tufts
w1 = fbm(x * 1.1, y * 1.1, 61, 4, far)
w2 = fbm(x * 1.1 + 5.2, y * 1.1 + 1.3, 71, 4, far)
sheet = fbm(x * 0.55 + w1 * 0.8, y * 0.55 + w2 * 0.8, 81, 6, far * 0.8, 0.52)
tuft = fbm(x * 3.4 + w2 * 1.6, y * 3.4 + w1 * 1.6, 91, 4, far * 3.4, 0.55)
patch = np.clip(step(0.02, 0.55, sheet) * (0.78 + tuft * 0.75), 0, 1)

low = step(0.0, 0.16, el)                                   # thins out into the haze above the horizon
red, green = patch * low, streak * low
img = np.stack([red, green, green, np.maximum(red, green)], -1)
Image.fromarray((img * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT, optimize=True)
print(OUT, "patches", red.mean().round(3), "streaks", green.mean().round(3),
      "step at the wrap", np.abs(green[:, 0] - green[:, -1]).mean().round(4),
      "between neighbours", np.abs(np.diff(green, axis=1)).mean().round(4))
