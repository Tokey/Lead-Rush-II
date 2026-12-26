"""Fetches the photographed CC0 surfaces of Poly Haven that Tools/gen_photo_surfaces.py puts together, to _Local/photo/src
(not in git; checked by MD5; about 0.8 GB):  py -3 Tools/fetch_photo_surfaces.py [asset ...]"""
import hashlib, json, os, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor

ASSETS = """concrete_wall_007 dirty_concrete concrete_floor_01 garage_floor concrete_floor_02 gravel_concrete_03 plastered_wall_03
grey_plaster_02 peeling_painted_wall brick_wall_006 concrete_block_wall worn_corrugated_iron rusty_metal_05
container_side rust_coarse_01 rusty_metal_04 asphalt_02 worn_asphalt weathered_brown_planks metal_plate brown_mud_dry green_metal_rust""".split()
SRC, RES, H = "_Local/photo/src", "2k", {"User-Agent": "texture-fetch/1.0"}
MAPS = dict(diff=("Diffuse",), nor=("nor_gl",), rough=("Rough",), ao=("AO",), disp=("Displacement",))


def get(url): return urllib.request.urlopen(urllib.request.Request(url, headers=H), timeout=120).read()


def one(asset):
    files = json.loads(get(f"https://api.polyhaven.com/files/{asset}"))
    for kind, names in MAPS.items():
        name = next((n for n in names if n in files and RES in files[n]), None)
        if name is None: sys.exit(f"{asset} has no {kind} map in {RES}")
        have = files[name][RES]
        ext = "png" if kind in ("disp", "nor") and "png" in have else "jpg" if "jpg" in have else next(iter(have))
        path = f"{SRC}/{asset}_{kind}.{ext}"
        if os.path.exists(path) and hashlib.md5(open(path, "rb").read()).hexdigest() == have[ext]["md5"]: continue
        data = get(have[ext]["url"])
        if hashlib.md5(data).hexdigest() != have[ext]["md5"]: sys.exit(f"{path}: wrong checksum")
        open(path, "wb").write(data)
    return asset


if __name__ == "__main__":
    os.makedirs(SRC, exist_ok=True)
    with ThreadPoolExecutor(4) as pool:
        for a in pool.map(one, sys.argv[1:] or ASSETS): print(a, flush=True)
