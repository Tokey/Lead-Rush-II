"""Makes a Lead Rush II public release for LR2Launcher.exe (12-19, user: "Is it possible to make a .exe launcher that will look at
gh public build update auto and stuff").

Every game file is listed in lr2-manifest.json with its size and SHA-256 and cut into pieces of at most 256 MiB, each named by its
own SHA-256. A piece that an earlier release already holds is not uploaded again: the manifest points at the old URL, so an
update uploads and downloads only what changed.

  py -3 publish_release.py <public build folder> <version> --local <folder>     test release on disk (file:// URLs);
                                                                               run the launcher with LR2_LAUNCHER_MANIFEST=<folder>/lr2-manifest.json
  py -3 publish_release.py <public build folder> <version> --publish [--notes "..."]
                                                                               GitHub release "public-v<version>" on Tokey/Lead-Rush-II;
                                                                               token from GITHUB_TOKEN or the git credential helper

Never shipped: logs, the build backup folders, launcher state, and the DLSS 5 mod (ReShade dxgi.dll, the RenoDX add-on and
NVIDIA's nvngx_dlssnr.dll): their licences do not allow handing them out, players add them themselves.
"""
import argparse, fnmatch, hashlib, json, os, shutil, subprocess, sys, urllib.request, urllib.error

REPO = "Tokey/Lead-Rush-II"
TAG_PREFIX = "public-v"
PIECE = 256 * 1024 * 1024
SKIP_DIRS = ["Data/Logs", "Logs", ".lr2-update", "*_BackUpThisFolder_ButDontShipItWithYourGame", "*_BurstDebugInformation_DoNotShip", "reshade-shaders", "DLSS5 Screenshots"]
SKIP_FILES = ["dxgi.dll", "winmm.dll", "version.dll", "nvngx_dlssnr*.dll", "renodx-*", "ReShade*", "*.dlss5oneclick", "*.log",
              "lr2-installed.json", "LR2Launcher.exe", "OptiScaler*", "*.addon64", "*.lr2new"]
UA = {"User-Agent": "LR2-Publisher/1.0"}


def game_files(root):
    out = []
    for d, dirs, files in os.walk(root):
        rel_d = os.path.relpath(d, root).replace("\\", "/")
        rel_d = "" if rel_d == "." else rel_d
        dirs[:] = [x for x in dirs if not any(fnmatch.fnmatch((rel_d + "/" + x).lstrip("/"), p) or fnmatch.fnmatch(x, p) for p in SKIP_DIRS)]
        for f in files:
            if any(fnmatch.fnmatch(f, p) for p in SKIP_FILES):
                continue
            out.append((rel_d + "/" + f).lstrip("/"))
    return sorted(out)


def pieces_of(path):
    whole = hashlib.sha256()
    pieces = []
    with open(path, "rb") as f:
        while True:
            chunk = f.read(PIECE)
            if not chunk:
                break
            whole.update(chunk)
            pieces.append((hashlib.sha256(chunk).hexdigest(), len(chunk)))
    return whole.hexdigest(), pieces


def read_piece(path, index):
    with open(path, "rb") as f:
        f.seek(index * PIECE)
        return f.read(PIECE)


def gh_token():
    t = os.environ.get("GITHUB_TOKEN")
    if t:
        return t
    r = subprocess.run(["git", "credential", "fill"], input="protocol=https\nhost=github.com\n\n", capture_output=True, text=True)
    for line in r.stdout.splitlines():
        if line.startswith("password="):
            return line[len("password="):]
    sys.exit("no GitHub token (set GITHUB_TOKEN or sign in with git)")


def api(method, url, token, body=None, data=None, ctype="application/json"):
    headers = dict(UA, Accept="application/vnd.github+json")
    if token:
        headers["Authorization"] = "Bearer " + token
    if body is not None:
        data = json.dumps(body).encode()
    if data is not None:
        headers["Content-Type"] = ctype
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=600) as r:
        raw = r.read()
        return json.loads(raw) if raw else None


def previous_manifest(local_dir=None):
    """Piece SHA-256 -> URL from the latest public release (or the local test folder)."""
    known = {}
    try:
        if local_dir:
            p = os.path.join(local_dir, "lr2-manifest.json")
            m = json.load(open(p, encoding="utf-8")) if os.path.exists(p) else None
        else:
            m = None
            for r in api("GET", f"https://api.github.com/repos/{REPO}/releases?per_page=30", None):
                if r["draft"] or r["prerelease"] or not r["tag_name"].startswith(TAG_PREFIX):
                    continue
                a = next((a for a in r["assets"] if a["name"] == "lr2-manifest.json"), None)
                if a:
                    with urllib.request.urlopen(urllib.request.Request(a["browser_download_url"], headers=UA)) as f:
                        m = json.loads(f.read())
                    break
        if m:
            for f in m["files"]:
                for p in f["pieces"]:
                    known[p["sha256"]] = p["url"]
    except urllib.error.URLError as e:
        print("previous release not readable:", e)
    return known


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("build")
    ap.add_argument("version")
    g = ap.add_mutually_exclusive_group(required=True)
    g.add_argument("--local")
    g.add_argument("--publish", action="store_true")
    ap.add_argument("--notes", default="")
    a = ap.parse_args()

    root = os.path.abspath(a.build)
    if not os.path.exists(os.path.join(root, "Lead Rush II.exe")):
        sys.exit("not a game folder: " + root)
    files = game_files(root)
    known = previous_manifest(a.local)
    tag = TAG_PREFIX + a.version
    manifest = {"version": a.version, "edition": "public", "exe": "Lead Rush II.exe", "notes": a.notes, "files": []}
    new_pieces = []          # (sha, size, file path, index)
    for rel in files:
        full = os.path.join(root, rel)
        whole, pcs = pieces_of(full)
        entry = {"path": rel, "size": os.path.getsize(full), "sha256": whole, "pieces": []}
        for i, (sha, size) in enumerate(pcs):
            url = known.get(sha)
            if url is None:
                if a.local:
                    url = "file:///" + os.path.abspath(os.path.join(a.local, "pieces", sha + ".piece")).replace("\\", "/")
                else:
                    url = f"https://github.com/{REPO}/releases/download/{tag}/{sha}.piece"
                if not any(n[0] == sha for n in new_pieces):
                    new_pieces.append((sha, size, full, i))
                known[sha] = url
            entry["pieces"].append({"sha256": sha, "size": size, "url": url})
        manifest["files"].append(entry)
    total = sum(f["size"] for f in manifest["files"])
    upload = sum(n[1] for n in new_pieces)
    print(f"{len(files)} files, {total / 2**30:.2f} GiB; {len(new_pieces)} new pieces, {upload / 2**30:.2f} GiB to upload")

    if a.local:
        os.makedirs(os.path.join(a.local, "pieces"), exist_ok=True)
        for sha, size, full, i in new_pieces:
            with open(os.path.join(a.local, "pieces", sha + ".piece"), "wb") as o:
                o.write(read_piece(full, i))
        with open(os.path.join(a.local, "lr2-manifest.json"), "w", encoding="utf-8") as o:
            json.dump(manifest, o, indent=1)
        print("local release written to", a.local)
        return

    token = gh_token()
    rel = api("POST", f"https://api.github.com/repos/{REPO}/releases", token,
              {"tag_name": tag, "name": f"Lead Rush II {a.version} (public)", "body": a.notes or "Public edition. Install or update with LR2Launcher.exe.",
               "draft": True, "prerelease": False})
    up = rel["upload_url"].split("{")[0]
    for k, (sha, size, full, i) in enumerate(new_pieces):
        print(f"upload {k + 1}/{len(new_pieces)} {sha[:12]} {size / 2**20:.0f} MiB")
        api("POST", f"{up}?name={sha}.piece", token, data=read_piece(full, i), ctype="application/octet-stream")
    api("POST", f"{up}?name=lr2-manifest.json", token, data=json.dumps(manifest, indent=1).encode(), ctype="application/json")
    launcher = os.path.join(os.path.dirname(os.path.abspath(__file__)), "LR2Launcher.exe")
    if os.path.exists(launcher):
        api("POST", f"{up}?name=LR2Launcher.exe", token, data=open(launcher, "rb").read(), ctype="application/octet-stream")
    api("PATCH", f"https://api.github.com/repos/{REPO}/releases/{rel['id']}", token, {"draft": False})
    print("published", rel["html_url"])


if __name__ == "__main__":
    main()
