import sys, subprocess, os
from PIL import Image, ImageDraw
out = sys.argv[1]; tag = sys.argv[2]
names = {0: 'paint on steel', 1: 'blued steel', 2: 'phosphate', 3: 'anodized'}
ims = []
for f in (3, 0, 1, 2):
    p = f'{tag}_{f}.ppm'
    subprocess.run([os.path.join(os.path.dirname(os.path.abspath(__file__)), 'bin', 'Release', 'net10.0', 'edge.exe'), str(f), '1', p], check=True)
    im = Image.open(p).convert('RGB'); d = ImageDraw.Draw(im); d.text((8, 6), f'{tag}: {names[f]}', fill=(255, 255, 0))
    ims.append(im)
w, h = ims[0].size
sheet = Image.new('RGB', (w * 2 + 6, h * 2 + 6), (20, 20, 20))
for i, im in enumerate(ims): sheet.paste(im, ((i % 2) * (w + 6), (i // 2) * (h + 6)))
sheet.save(out)
print(out, sheet.size)
