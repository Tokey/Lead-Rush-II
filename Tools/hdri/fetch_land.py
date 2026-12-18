"""B323: download the sky photos with their land (Poly Haven, CC0, 8k Radiance .hdr) into Assets/LR2/Resources/HDRI.

Usage:  python -I Tools/hdri/fetch_land.py

The game's skies are Poly Haven "puresky" files (the ground painted out, in git). Their full versions keep the real land at
the horizon; LR2SkyCatalog.landSlug names them and LR2RayTracingController loads them when present. At about 100 MB each they
are kept out of git (.gitignore), so a fresh clone runs this once before building. Files already present are skipped.
The file list and sizes come from the Poly Haven API (api.polyhaven.com/files/<slug>).
"""
import json
import os
import sys
import urllib.request

SLUGS = ["kloofendal_48d_partly_cloudy", "autumn_field", "citrus_orchard_road", "overcast_soil"]
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEST = os.path.join(ROOT, "Assets", "LR2", "Resources", "HDRI")
HEADERS = {"User-Agent": "lr2-hdri-fetch/1.0"}


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120)


def main():
    os.makedirs(DEST, exist_ok=True)
    for slug in SLUGS:
        files = json.load(get("https://api.polyhaven.com/files/" + slug))
        info = files["hdri"]["8k"]["hdr"]
        path = os.path.join(DEST, slug + "_8k.hdr")
        if os.path.exists(path) and os.path.getsize(path) == info["size"]:
            print(f"{slug}: present ({info['size'] / 1e6:.0f} MB)")
            continue
        print(f"{slug}: downloading {info['size'] / 1e6:.0f} MB")
        tmp = os.path.join(DEST, "." + slug + "_8k.hdr.part")   # Unity skips names that start with a dot
        with get(info["url"]) as r, open(tmp, "wb") as f:
            while True:
                chunk = r.read(1 << 20)
                if not chunk:
                    break
                f.write(chunk)
        if os.path.getsize(tmp) != info["size"]:
            os.remove(tmp)
            sys.exit(f"{slug}: size mismatch, removed")
        os.replace(tmp, path)
    print("done")


if __name__ == "__main__":
    main()
