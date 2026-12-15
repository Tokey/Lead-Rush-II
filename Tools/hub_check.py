"""Browser check of Lead_Rush_II_Explained.html (the page built by Tools/build_hub.py).

  python Tools/hub_check.py                 run every ride and control in headless Chrome or Edge, report script errors
  python Tools/hub_check.py --shots DIR     also save screenshots of every zone (1280 px and 400 px wide, light and dark)

How it works: a copy of the page gets a small script in front that records every error and console.error, replaces
IntersectionObserver (so every ride starts as soon as its zone is shown) and, after load, opens each
zone, presses every button, moves every slider to both ends, walks every select, hovers and clicks the chart targets,
answers the quizzes, opens the glossary popover and asks the guide a question. The result is written into the page
and read back with --dump-dom. Exit code 1 if any error was recorded or any ride failed to start.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PAGE = ROOT / "Lead_Rush_II_Explained.html"
BROWSERS = [r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            "/usr/bin/google-chrome", "/usr/bin/chromium", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"]

PRE = r"""<script>
window.__errs = [];
window.addEventListener('error', function (e) { window.__errs.push('error: ' + (e.message || e) + ' @' + (e.lineno || '') + ':' + (e.colno || '')); });
window.addEventListener('unhandledrejection', function (e) { window.__errs.push('rejection: ' + (e.reason && (e.reason.message || e.reason.code) || e.reason)); });
(function () { var ce = console.error; console.error = function () { window.__errs.push('console.error: ' + Array.prototype.map.call(arguments, function (a) { return a && a.stack ? a.stack.split('\n').slice(0, 3).join(' | ') : String(a); }).join(' ')); ce.apply(console, arguments); }; })();
if (!/keepio/.test(location.search)) (function () {
  /* A stand-in IntersectionObserver: an element counts as on screen as soon as its zone is shown. Rides therefore start
     the way they do for a reader (inside a visible zone), and a ride that fails on its first draw is caught. */
  var all = [];
  function IO(cb) { this.cb = cb; this.els = []; all.push(this); }
  IO.prototype.observe = function (el) { this.els.push(el); };
  IO.prototype.unobserve = function (el) { this.els = this.els.filter(function (e) { return e !== el; }); };
  IO.prototype.disconnect = function () { this.els = []; };
  setInterval(function () { all.forEach(function (io) { var vis = io.els.filter(function (e) { return e.offsetParent !== null; }); if (vis.length) { try { io.cb(vis.map(function (e) { return { isIntersecting: true, target: e }; }), io); } catch (x) { console.error(x); } } }); }, 25);
  window.IntersectionObserver = IO;
})();
__MOCK__
</script>"""

MOCK = r"""
window.claude = { use: function (name) { return Promise.resolve(name === 'sample' ? Object.assign(function (input, opts) {
  window.__sampleCalls = (window.__sampleCalls || 0) + 1; window.__lastInput = input;
  return new Promise(function (res, rej) {
    if (!Array.isArray(input) || input[0].role !== 'user' || input[input.length - 1].role !== 'user') return rej({ code: 'invalid_request', message: 'bad turns' });
    var text = 'The gate is a penalty.\n\n- It uses `E_tremor` among others.\n- **Bold** point.\n\nSEE: hli-gate, hli-runs\nFILES: Docs/Research/HLI_v3/HLI_V3_METHOD.md';
    setTimeout(function () { if (opts && opts.onText) opts.onText({ text: text.slice(0, 20), delta: text.slice(0, 20) }); }, 10);
    setTimeout(function () { if (opts && opts.onText) opts.onText({ text: text, delta: text.slice(20) }); res({ text: text, truncated: false, modelTierApplied: 'default' }); }, 30);
  });
}, { limits: function () { return Promise.resolve({ maxPromptBytes: 262144 }); } }) : null); } };
"""

POST = r"""<script>
(function () {
  var out = { zones: [], rides: 0, failed: [], controls: 0, guide: null, notes: [] };
  function fire(el, type, init) { try { el.dispatchEvent(new (window.PointerEvent && /^pointer/.test(type) ? PointerEvent : type === 'click' ? MouseEvent : Event)(type, Object.assign({ bubbles: true, cancelable: true, clientX: 200, clientY: 200 }, init || {}))); } catch (e) { window.__errs.push('fire ' + type + ': ' + e.message); } }
  function later(ms) { return new Promise(function (r) { setTimeout(r, ms); }); }
  async function run() {
    await later(400);
    var zones = Array.prototype.slice.call(document.querySelectorAll('.zone'));
    for (var z = 0; z < zones.length; z++) {
      location.hash = zones[z].id; await later(160);
      var rides = zones[z].querySelectorAll('figure.ride');
      out.zones.push(zones[z].id + ':' + rides.length + (zones[z].classList.contains('on') ? '' : ' (NOT SHOWN)'));
      for (var r = 0; r < rides.length; r++) {
        var f = rides[r]; out.rides++;
        if (/failed to start|not built yet/.test(f.textContent)) out.failed.push(f.getAttribute('data-ride') + ': ' + (f.querySelector('.stage .cap') || {}).textContent);
        if (!f.querySelector('.stage').children.length) out.failed.push(f.getAttribute('data-ride') + ': empty stage');
        var sv = f.querySelector('.stage svg'); if (sv && !sv.children.length) out.failed.push(f.getAttribute('data-ride') + ': empty svg');
        var els = f.querySelectorAll('.ctl button, .stage button, .ride-main > .tablewrap button');
        for (var i = 0; i < els.length && i < 60; i++) { els[i].click(); out.controls++; await later(4); }
        var sels = f.querySelectorAll('select');
        for (i = 0; i < sels.length; i++) { for (var o = 0; o < sels[i].options.length && o < 80; o++) { sels[i].selectedIndex = o; fire(sels[i], 'change'); out.controls++; } sels[i].selectedIndex = 0; fire(sels[i], 'change'); }
        var rg = f.querySelectorAll('input[type=range]');
        for (i = 0; i < rg.length; i++) { [rg[i].min, rg[i].max, String((+rg[i].min + +rg[i].max) / 2)].forEach(function (v) { rg[i].value = v; fire(rg[i], 'input'); out.controls++; }); }
        var tx = f.querySelectorAll('input[type=search], input[type=text]');
        for (i = 0; i < tx.length; i++) { tx[i].value = 'tremor'; fire(tx[i], 'input'); tx[i].value = 'zzzz-no-match'; fire(tx[i], 'input'); tx[i].value = ''; fire(tx[i], 'input'); out.controls++; }
        var hits = f.querySelectorAll('svg .hit, svg .clk');
        for (i = 0; i < hits.length && i < 24; i++) { fire(hits[i], 'pointerenter'); fire(hits[i], 'pointermove'); fire(hits[i], 'click'); fire(hits[i], 'pointerleave'); out.controls++; }
        var stageEl = f.querySelector('.stage svg, .stage canvas');
        if (stageEl) { var bb = stageEl.getBoundingClientRect(); [0.2, 0.5, 0.8].forEach(function (k) { var p = { clientX: bb.left + bb.width * k, clientY: bb.top + bb.height * 0.5, pointerId: 1 }; fire(stageEl, 'pointerdown', p); fire(stageEl, 'pointermove', p); fire(stageEl, 'pointerup', p); fire(stageEl, 'click', p); }); fire(stageEl, 'pointerleave'); }
        var keysEl = f.querySelector('.stage svg[tabindex], .stage canvas[tabindex]');
        if (keysEl) ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', ' ', 'Enter'].forEach(function (k) { try { keysEl.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true })); } catch (e) { /* skip */ } });
        await later(30);
        if (/failed to start/.test(f.textContent)) out.failed.push(f.getAttribute('data-ride') + ' (after controls)');
      }
      var qz = zones[z].querySelectorAll('.quiz .opts'); for (i = 0; i < qz.length; i++) { var b = qz[i].querySelector('button'); if (b) b.click(); }
      var g = zones[z].querySelector('.g'); if (g) { g.click(); await later(10); if (!document.querySelector('.pop')) out.notes.push('no popover in ' + zones[z].id); document.body.click(); }
    }
    var d = document.getElementById('depthBtn'); if (d) { d.click(); d.click(); }
    var t = document.getElementById('themeBtn'); if (t) { t.click(); await later(60); t.click(); }
    if (window.LR && LR.guide) {
      LR.guide.open('Explain the biomechanics gate'); await later(500);
      var log = document.querySelector('.guide-log');
      out.guide = { mode: LR.guide.mode(), msgs: log ? log.children.length : 0, passages: log ? log.querySelectorAll('.passage').length : 0, refs: log ? log.querySelectorAll('.refs button, .refs a').length : 0, sample: window.__sampleCalls || 0,
        promptChars: window.__lastInput ? window.__lastInput.reduce(function (n, m) { return n + m.content.length; }, 0) : 0, text: log ? log.textContent.slice(0, 260) : '' };
      var hits2 = await LR.guide.search('staircase defect tracking flick trigger', 3); out.search = hits2.map(function (c) { return (c.id || c.s) + ' | ' + c.t; });
      LR.guide.close();
    } else out.notes.push('no guide');
    out.tried = document.querySelectorAll('.ride.tried').length;
    out.untried = Array.prototype.map.call(document.querySelectorAll('figure.ride:not(.tried)'), function (f) { return f.getAttribute('data-ride'); });
    out.overflow = document.documentElement.scrollWidth > document.documentElement.clientWidth + 1 ? document.documentElement.scrollWidth + ' > ' + document.documentElement.clientWidth : '';
    out.errors = window.__errs.filter(function (e) { return e.indexOf('ResizeObserver loop') < 0; });
    var pre = document.createElement('pre'); pre.id = '__test'; pre.textContent = JSON.stringify(out); document.body.appendChild(pre);
  }
  if (document.readyState === 'complete') run(); else window.addEventListener('load', run);
})();
</script>"""


def browser():
    for b in BROWSERS:
        if os.path.exists(b):
            return b
    sys.exit("no Chrome or Edge found")


def run_dom(exe, url, width=1280, height=900, budget=30000):
    with tempfile.TemporaryDirectory() as prof:
        r = subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", f"--user-data-dir={prof}", f"--window-size={width},{height}",
                            f"--virtual-time-budget={budget}", "--dump-dom", url], capture_output=True, timeout=240)
    return r.stdout.decode("utf-8", "replace")


def shot(exe, url, path, width, height, dark=False):
    with tempfile.TemporaryDirectory() as prof:
        args = [exe, "--headless=new", "--disable-gpu", "--no-first-run", "--hide-scrollbars", f"--user-data-dir={prof}", f"--window-size={width},{height}",
                "--virtual-time-budget=9000", f"--screenshot={path}", url]
        if dark:
            args.insert(1, "--force-dark-mode")
            args.insert(1, "--enable-features=WebContentsForceDark:inversion_method/cielab_based")
        subprocess.run(args, capture_output=True, timeout=240)


def check(exe, html, name, mock, width):
    test = html.replace("<body>", "<body>" + PRE.replace("__MOCK__", MOCK if mock else ""), 1).replace("</body>", POST + "</body>", 1)
    p = ROOT / "Temp"
    p.mkdir(exist_ok=True)
    f = p / f"hub_check_{name}.html"
    f.write_text(test, encoding="utf-8")
    dom = run_dom(exe, f.as_uri(), width=width)
    m = re.search(r'<pre id="__test">(.*?)</pre>', dom, re.S)
    try:
        f.unlink()
    except OSError:
        pass
    if not m:
        print(f"[{name}] no result block: the page script did not finish (dom {len(dom)} bytes)")
        return False
    import html as _h
    out = json.loads(_h.unescape(m.group(1)))
    ok = not out["errors"] and not out["failed"]
    print(f"[{name}] zones {len(out['zones'])} | rides {out['rides']} | controls pressed {out['controls']} | stamped {out.get('tried')} | errors {len(out['errors'])} | failed rides {len(out['failed'])}")
    print(f"   zones: {', '.join(out['zones'])}")
    if out.get("untried"):
        print(f"   NOTE rides the check could not try: {', '.join(out['untried'])}")
    print(f"   guide: {out['guide']}")
    print(f"   search: {out.get('search')}")
    if out.get("overflow"):
        print(f"   HORIZONTAL OVERFLOW at {width} px: {out['overflow']}")
        ok = False
    for n in out["notes"]:
        print("   note: " + n)
    for e in out["failed"][:40]:
        print("   FAILED " + e)
    for e in out["errors"][:40]:
        print("   ERROR " + e[:400])
    return ok


# A window of headless Chrome is never narrower than about 500 px, so the narrow layout is tested inside an iframe of 400 px.
WRAP = r"""<!DOCTYPE html><html><head><meta charset="utf-8"></head><body style="margin:0;background:#000">
<iframe id="f" src="__SRC__" style="width:400px;height:__H__px;border:0;display:block"></iframe>
<script>
var f = document.getElementById('f'), zones = __ZONES__, res = {}, i = 0;
function probe(w, d) {
  var bad = [], all = d.body.querySelectorAll('*');
  for (var k = 0; k < all.length && bad.length < 6; k++) {
    var e = all[k], r = e.getBoundingClientRect();
    if (!r.width || !r.height || r.right <= 401) continue;
    var p = e.parentElement, clipped = false;
    while (p && p !== d.body) {
      var cs = w.getComputedStyle(p);
      if ((/(auto|scroll|hidden|clip)/.test(cs.overflowX) || p.tagName.toLowerCase() === 'svg') && p.getBoundingClientRect().right <= 401) { clipped = true; break; }
      p = p.parentElement;
    }
    if (!clipped) bad.push(e.tagName.toLowerCase() + (e.id ? '#' + e.id : '') + (typeof e.className === 'string' && e.className ? '.' + e.className.split(' ').join('.') : '') + ' right=' + Math.round(r.right) + ' "' + (e.textContent || '').slice(0, 30) + '"');
  }
  return bad;
}
function step() {
  var w = f.contentWindow, d = w.document;
  if (i >= zones.length) { var pre = document.createElement('pre'); pre.id = '__narrow'; pre.textContent = JSON.stringify(res); document.body.appendChild(pre); return; }
  w.location.hash = '#' + zones[i];
  setTimeout(function () { res[zones[i]] = { sw: d.documentElement.scrollWidth, bad: probe(w, d) }; i++; step(); }, 900);
}
f.addEventListener('load', function () { setTimeout(step, 900); });
</script></body></html>"""


def narrow(exe, zones):
    """Reports elements that stick out of a 400 px wide layout, zone by zone. Returns True when nothing does."""
    with tempfile.TemporaryDirectory() as td:
        wrap = Path(td) / "wrap.html"
        wrap.write_text(WRAP.replace("__SRC__", PAGE.as_uri()).replace("__H__", "3000").replace("__ZONES__", json.dumps(zones)), encoding="utf-8")
        with tempfile.TemporaryDirectory() as prof:
            r = subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", "--allow-file-access-from-files", f"--user-data-dir={prof}", "--window-size=520,900",
                                f"--virtual-time-budget={4000 + 1200 * len(zones)}", "--dump-dom", wrap.as_uri()], capture_output=True, timeout=300)
    m = re.search(r'<pre id="__narrow">(.*?)</pre>', r.stdout.decode("utf-8", "replace"), re.S)
    if not m:
        print("[narrow-400] no result")
        return False
    import html as _html
    res = json.loads(_html.unescape(m.group(1)))
    ok = True
    for z, v in res.items():
        if v["sw"] > 401 or v["bad"]:
            ok = False
            print(f"[narrow-400] {z}: page width {v['sw']} px; sticking out: {v['bad']}")
    print("[narrow-400] " + ("no element is wider than 400 px in any zone" if ok else "FAILED"))
    return ok


def shot_narrow(exe, zone, path, height):
    with tempfile.TemporaryDirectory() as td:
        wrap = Path(td) / "wrap.html"
        wrap.write_text(WRAP.replace("__SRC__", PAGE.as_uri() + "#" + zone).replace("__H__", str(height)).replace("__ZONES__", "[]"), encoding="utf-8")
        with tempfile.TemporaryDirectory() as prof:
            subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", "--hide-scrollbars", "--allow-file-access-from-files", f"--user-data-dir={prof}",
                            f"--window-size=400,{height}", "--virtual-time-budget=9000", f"--screenshot={path}", wrap.as_uri()], capture_output=True, timeout=240)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--shots")
    ap.add_argument("--zones", default="")
    ap.add_argument("--tall", type=int, default=5200, help="height of the 1280 px screenshots")
    ap.add_argument("--shots-only", action="store_true", help="skip the three passes and only take screenshots")
    args = ap.parse_args()
    exe = browser()
    html = PAGE.read_text(encoding="utf-8")
    ok = True
    if not args.shots_only:
        ok = check(exe, html, "local-1280", False, 1280)
        ok = check(exe, html, "claude-mock-1280", True, 1280) and ok
        ok = check(exe, html, "local-400", False, 400) and ok
        ok = narrow(exe, re.findall(r'<section class="zone" id="([a-z0-9]+)"', html)) and ok
    if args.shots:
        d = Path(args.shots)
        d.mkdir(parents=True, exist_ok=True)
        zones = [z for z in args.zones.split(",") if z] or re.findall(r'<section class="zone" id="([a-z0-9]+)"', html)
        for z in zones:
            shot(exe, PAGE.as_uri() + "#" + z, str(d / f"{z}_1280.png"), 1280, args.tall)
            shot_narrow(exe, z, str(d / f"{z}_400.png"), int(args.tall * 1.6))
        print(f"screenshots of {len(zones)} zones in {d}")
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
