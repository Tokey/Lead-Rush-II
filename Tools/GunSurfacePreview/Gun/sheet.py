"""py -3 sheet.py out.png a.png b.png ...   contact sheet with the file names on it.
   py -3 sheet.py out.png --pairs dirA dirB   the pictures that both folders have, A left, B right."""
import os, sys
from PIL import Image, ImageDraw, ImageFont


def make(out, files, cols=2, width=960):
    if not files:
        return
    ims = []
    for f in files:
        im = Image.open(f).convert('RGB')
        im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
        d = ImageDraw.Draw(im)
        label = os.path.basename(os.path.dirname(f)) + '/' + os.path.basename(f)
        d.rectangle([0, 0, 8 + d.textlength(label), 18], fill=(0, 0, 0))
        d.text((4, 3), label, fill=(255, 255, 0))
        ims.append(im)
    h = max(i.height for i in ims)
    rows = (len(ims) + cols - 1) // cols
    sheet = Image.new('RGB', (cols * width + (cols - 1) * 6, rows * h + (rows - 1) * 6), (20, 20, 20))
    for k, im in enumerate(ims):
        sheet.paste(im, ((k % cols) * (width + 6), (k // cols) * (h + 6)))
    sheet.save(out)
    print(out, sheet.size)


if __name__ == '__main__':
    a = sys.argv[1:]
    if len(a) >= 4 and a[1] == '--pairs':
        names = sorted(n for n in os.listdir(a[2]) if n.endswith('.png') and not n.startswith('sheet') and os.path.exists(os.path.join(a[3], n)))
        make(a[0], [os.path.join(d, n) for n in names for d in a[2:4]], 2, 960)
    else:
        make(a[0], a[1:], 2, 960)
