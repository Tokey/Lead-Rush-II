"""Makes a Lead Rush II public release for LR2Launcher.exe (12-19, user: "Is it possible to make a .exe launcher that will look at
gh public build update auto and stuff").

Every game file is listed in lr2-manifest.json with its size and SHA-256 and cut into pieces of at most 256 MiB, each named by its
own SHA-256. A piece that an earlier release already holds is not uploaded again: the manifest points at the old URL, so an
update uploads and downloads only what changed.

  py -3 publish_release.py <public build folder> <version> --local <folder>     test release on disk (file:// URLs);
                                                                               run the launcher with LR2_LAUNCHER_MANIFEST=<folder>/lr2-manifest.json
  py -3 publish_release.py <public build folder> <version> --publish [--title "Alpha 1.1"] [--notes "..."]
                                                                               GitHub release "public-v<version>" on Tokey/Lead-Rush-II;
                                                                               token from GITHUB_TOKEN or the git credential helper

Never shipped: logs, the build backup folders, launcher state, and the DLSS 5 mod (ReShade dxgi.dll, the RenoDX add-on and
NVIDIA's nvngx_dlssnr.dll): their licences do not allow handing them out, players add them themselves. Files named like an API key
are left out wherever they lie.
"""
import argparse, fnmatch, hashlib, json, os, pathlib, re, subprocess, sys, time, urllib.parse, urllib.request, urllib.error

REPO = "Tokey/Lead-Rush-II"
TAG_PREFIX = "public-v"
PIECE = 256 * 1024 * 1024
SCHEMA = 1                 # manifest format; LR2Launcher.cs Updater.Schema must be at least this
MIN_LAUNCHER = "1.1.0.0"   # oldest launcher that reads this manifest correctly
# Patterns match the path relative to the build folder (so "Logs" is only the top-level Logs folder) ...
SKIP_DIRS = ["Data/Logs", "Data/Presets", "Logs", ".lr2-update", "*_BackUpThisFolder_ButDontShipItWithYourGame", "*_BurstDebugInformation_DoNotShip", "reshade-shaders", "DLSS5 Screenshots"]
SKIP_FILES = ["dxgi.dll", "d3d11.dll", "d3d12.dll", "dinput8.dll", "winmm.dll", "version.dll", "renodx-*", "ReShade*", "*.dlss5oneclick",
              "Data/SessionState.csv", "lr2-installed.json", "LR2Launcher.exe*", "OptiScaler*"]
# ... except these, which match a file name anywhere
SKIP_ANYWHERE = ["*.log", "*.lr2new", "*.part", "*.pdb", "*.addon*", "nvngx_dlssnr*", "*groq*key*", "*api_key*", "*apikey*"]
UA = {"User-Agent": "LR2-Publisher/1.0"}


class TokenStaysHome(urllib.request.HTTPRedirectHandler):
    """An answer that sends us to another host, or to plain http, does not get the token along (urllib copies every header)."""
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        new = super().redirect_request(req, fp, code, msg, headers, newurl)
        if new is not None and urllib.parse.urlsplit(new.full_url)[:2] != urllib.parse.urlsplit(req.full_url)[:2]:
            new.remove_header("Authorization")
        return new


urllib.request.install_opener(urllib.request.build_opener(TokenStaysHome))


def game_files(root):
    out = []
    for d, dirs, files in os.walk(root):
        rel_d = os.path.relpath(d, root).replace("\\", "/")
        rel_d = "" if rel_d == "." else rel_d
        dirs[:] = [x for x in dirs if not any(fnmatch.fnmatch((rel_d + "/" + x).lstrip("/"), p) for p in SKIP_DIRS)]
        for f in files:
            rel = (rel_d + "/" + f).lstrip("/")
            if any(fnmatch.fnmatch(rel, p) for p in SKIP_FILES) or any(fnmatch.fnmatch(f, p) for p in SKIP_ANYWHERE):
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


def api(method, url, token, body=None, data=None, ctype="application/json", tries=6):
    """One GitHub call; 403/429 (rate limits) and 5xx/network errors are retried with backoff, honouring Retry-After."""
    headers = dict(UA, Accept="application/vnd.github+json")
    if token:
        headers["Authorization"] = "Bearer " + token
    if body is not None:
        data = json.dumps(body).encode()
    if data is not None:
        headers["Content-Type"] = ctype
    for attempt in range(1, tries + 1):
        try:
            req = urllib.request.Request(url, data=data, headers=headers, method=method)
            with urllib.request.urlopen(req, timeout=900) as r:
                raw = r.read()
                return json.loads(raw) if raw else None
        except urllib.error.HTTPError as e:
            retry = e.code in (403, 429) or e.code >= 500
            if not retry or attempt == tries:
                raise
            after = e.headers.get("Retry-After") or ""      # seconds; the other form, a date, falls back to our own wait
            wait = int(after) if after.isdigit() and int(after) > 0 else min(5 * 2 ** attempt, 300)
            print(f"  {method} {url.split('?')[0]} -> HTTP {e.code}, waiting {wait} s (try {attempt})")
            time.sleep(wait)
        except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
            if attempt == tries:
                raise
            wait = min(5 * 2 ** attempt, 300)
            print(f"  {method} {url.split('?')[0]} -> {e}, waiting {wait} s (try {attempt})")
            time.sleep(wait)


def releases(token):
    out, page = [], 1
    while True:
        got = api("GET", f"https://api.github.com/repos/{REPO}/releases?per_page=100&page={page}", token)
        out += got
        if len(got) < 100:
            return out
        page += 1


def previous_manifest(local_dir=None, token=None):
    """Piece SHA-256 -> URL from every published public release (or the local test folder). Errors stop the publish:
    a silent empty answer would upload the whole game again."""
    known = {}
    if local_dir:
        p = os.path.join(local_dir, "lr2-manifest.json")
        if os.path.exists(p):
            for f in json.load(open(p, encoding="utf-8"))["files"]:
                for pc in f["pieces"]:
                    known[pc["sha256"]] = pc["url"]
        return known
    rels = [r for r in releases(token)
            if not r["draft"] and not r["prerelease"] and r["tag_name"].startswith(TAG_PREFIX)]
    # a piece URL counts only while some published release still holds that file
    live = {x["browser_download_url"] for r in rels for x in r["assets"] if x["state"] == "uploaded"}
    for r in rels:
        a = next((a for a in r["assets"] if a["name"] == "lr2-manifest.json"), None)
        if not a:
            continue
        m = api("GET", a["browser_download_url"], None)   # no token; retried like every other call
        for f in m["files"]:
            for pc in f["pieces"]:
                if pc["url"] in live:
                    known.setdefault(pc["sha256"], pc["url"])
    return known


def launcher_info(tag):
    exe = os.path.join(os.path.dirname(os.path.abspath(__file__)), "LR2Launcher.exe")
    src = os.path.join(os.path.dirname(os.path.abspath(__file__)), "LR2Launcher.cs")
    if not os.path.exists(exe):
        sys.exit("LR2Launcher.exe is missing: run build.bat first")
    if os.path.getmtime(exe) < os.path.getmtime(src):
        sys.exit("LR2Launcher.exe is older than LR2Launcher.cs: run build.bat first")
    ver = re.search(r'AssemblyVersion\("([0-9.]+)"\)', open(src, encoding="utf-8").read()).group(1)
    data = open(exe, "rb").read()
    # git gives both files the same age: ask the exe itself. An old exe sent out under a new number would update itself forever.
    if ("Assembly Version\0" + ver).encode("utf-16-le") not in data:
        sys.exit(f"LR2Launcher.exe is not version {ver} like LR2Launcher.cs: run build.bat first")
    return exe, {"version": ver, "sha256": hashlib.sha256(data).hexdigest(), "size": len(data),
                 "url": f"https://github.com/{REPO}/releases/download/{tag}/LR2Launcher.exe"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("build")
    ap.add_argument("version")
    g = ap.add_mutually_exclusive_group(required=True)
    g.add_argument("--local")
    g.add_argument("--publish", action="store_true")
    ap.add_argument("--notes", default="")
    ap.add_argument("--title", default="", help='name players see, e.g. "Alpha 1.1" (default: the version)')
    a = ap.parse_args()

    root = os.path.abspath(a.build)
    if not os.path.exists(os.path.join(root, "Lead Rush II.exe")):
        sys.exit("not a game folder: " + root)
    if not re.fullmatch(r"[0-9A-Za-z.\-]{1,40}", a.version):
        sys.exit("version: letters, digits, dots and dashes only")
    files = game_files(root)
    tag = TAG_PREFIX + a.version
    token = None if a.local else gh_token()
    known = previous_manifest(a.local, token)
    title = a.title or a.version
    manifest = {"schema": SCHEMA, "minLauncher": MIN_LAUNCHER, "version": title, "edition": "public", "exe": "Lead Rush II.exe",
                "notes": "", "files": []}
    launcher_exe = None
    if not a.local:
        launcher_exe, manifest["launcher"] = launcher_info(tag)
    new_pieces = []          # (sha, size, file path, index)
    for rel in files:
        full = os.path.join(root, rel)
        whole, pcs = pieces_of(full)
        entry = {"path": rel, "size": sum(n for _, n in pcs), "sha256": whole, "pieces": []}
        for i, (sha, size) in enumerate(pcs):
            url = known.get(sha)
            if url is None:
                if a.local:
                    url = pathlib.Path(os.path.abspath(os.path.join(a.local, "pieces", sha + ".piece"))).as_uri()   # escapes # and %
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

    # Re-runnable: a draft with this tag (from a stopped run) is reused and its finished uploads are kept.
    same = [r for r in releases(token) if r["tag_name"] == tag]
    if any(not r["draft"] for r in same):
        sys.exit(f"release {tag} is already published: pick a new version")
    if same:
        rel = same[0]
        for extra in same[1:]:
            api("DELETE", f"https://api.github.com/repos/{REPO}/releases/{extra['id']}", token)
        print("resuming draft", rel["id"])
    else:
        body = a.notes or "Public edition."
        body += ("\n\n**Install:** download `LR2Launcher.exe` below, put it in an empty folder and run it. It installs the game into a "
                 "`Lead Rush II` folder next to itself, checks every file, and on later starts downloads only what changed.\n\n"
                 "The other files (`*.piece`, `lr2-manifest.json`) are the game in parts for the launcher; you do not need them by hand.")
        rel = api("POST", f"https://api.github.com/repos/{REPO}/releases", token,
                  {"tag_name": tag, "target_commitish": "main", "name": f"Lead Rush II {title}", "body": body,
                   "draft": True, "prerelease": False})
    up = rel["upload_url"].split("{")[0]

    def assets():
        out, page = {}, 1
        while True:
            got = api("GET", f"https://api.github.com/repos/{REPO}/releases/{rel['id']}/assets?per_page=100&page={page}", token)
            out.update({x["name"]: x for x in got})
            if len(got) < 100:
                return out
            page += 1

    def upload(name, data, ctype):
        for attempt in range(1, 6):
            have = assets().get(name)
            if have and have["state"] == "uploaded" and have["size"] == len(data):
                return
            if have:   # half-made or wrong size: GitHub refuses a second asset of the same name
                api("DELETE", f"https://api.github.com/repos/{REPO}/releases/assets/{have['id']}", token)
            try:
                t = time.time()
                api("POST", f"{up}?name={urllib.parse.quote(name)}", token, data=data, ctype=ctype, tries=1)
                if time.time() - t < 1.0:
                    time.sleep(1.0)   # stay well under GitHub's content-creation rate limit
                return
            except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
                if attempt == 5 or getattr(e, "code", 0) in (400, 401, 404):   # asking again does not change these
                    raise
                print(f"  upload {name} failed ({e}), retry {attempt}")
                time.sleep(min(10 * 2 ** attempt, 300))

    done = assets()
    for k, (sha, size, full, i) in enumerate(new_pieces):
        name = sha + ".piece"
        if name in done and done[name]["state"] == "uploaded" and done[name]["size"] == size:
            continue
        data = read_piece(full, i)
        if hashlib.sha256(data).hexdigest() != sha:   # the build folder changed after it was listed
            sys.exit(f"{full} changed since it was hashed: stop, rebuild nothing, and run again")
        print(f"upload {k + 1}/{len(new_pieces)} {sha[:12]} {size / 2**20:.0f} MiB")
        upload(name, data, "application/octet-stream")
    upload("lr2-manifest.json", json.dumps(manifest, indent=1).encode(), "application/json")
    upload("LR2Launcher.exe", open(launcher_exe, "rb").read(), "application/octet-stream")
    have = assets()
    missing = [n for n in [s + ".piece" for s, *_ in new_pieces] + ["lr2-manifest.json", "LR2Launcher.exe"]
               if n not in have or have[n]["state"] != "uploaded"]
    if missing:
        sys.exit(f"{len(missing)} assets missing after upload (first: {missing[0]}); the draft stays, run again to finish")
    done = api("PATCH", f"https://api.github.com/repos/{REPO}/releases/{rel['id']}", token, {"draft": False, "make_latest": "true"})
    print("published", done["html_url"])


if __name__ == "__main__":
    main()
