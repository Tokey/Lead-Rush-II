"""Turns the raw light of icon.exe into the icon: bloom, tone curve, coverage, PNG."""
import sys, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
raw, out, size = sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 0
a = np.fromfile(raw, np.float32); n = int(round((a.size / 4) ** .5)); a = a.reshape(n, n, 4).astype(np.float64)
rgb, cov = a[..., :3], a[..., 3]
exposure = 0.95
L = rgb * exposure
# bloom: light that spreads in the lens, three widths
hot = np.maximum(L - 0.9, 0)
bloom = sum(w * np.stack([gaussian_filter(hot[..., c], s * n / 1024) for c in range(3)], -1) for w, s in ((.16, 5), (.10, 18), (.075, 55)))
L = L + bloom
def aces(x):
    m1 = np.array([[.59719,.35458,.04823],[.07600,.90834,.01566],[.02840,.13383,.83777]])
    m2 = np.array([[1.60475,-.53108,-.07367],[-.10208,1.10813,-.00605],[-.00327,-.07276,1.07602]])
    v = x @ m1.T; v = (v * (v + .0245786) - .000090537) / (v * (.983729 * v + .4329510) + .238081)
    return np.clip(v @ m2.T, 0, 1)
c = aces(L * 1.25)
srgb = np.where(c <= .0031308, 12.92 * c, 1.055 * c ** (1 / 2.4) - .055)
# nothing is cut at the edge of the picture
y, x = np.mgrid[0:n, 0:n] / (n - 1.0)
edge = np.clip(np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) / 0.045, 0, 1); edge = edge * edge * (3 - 2 * edge)
srgb = srgb * (cov + (1 - cov) * edge)[..., None]
# outside the plate only the light of the trail stays, as a glow with its own transparency
glow = np.clip(srgb.max(-1), 0, 1)
alpha = np.clip(cov + (1 - cov) * glow ** .9 * 0.62, 0, 1)
hue = srgb / np.maximum(srgb.max(-1, keepdims=True), 1e-4)
col = np.where(cov[..., None] > 0.999, srgb, np.clip(srgb * cov[..., None] + hue * (1 - cov[..., None]), 0, 1))
im = Image.fromarray((np.dstack([col, alpha]) * 255 + .5).astype(np.uint8), 'RGBA')
if size and size != n: im = im.resize((size, size), Image.LANCZOS)
im.save(out); print(out, im.size)
