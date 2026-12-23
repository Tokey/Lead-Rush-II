#!/usr/bin/env python3
"""A stand-in for the language service of the LLM bots, on this PC only.

It answers like the real endpoint (chat completions of OpenAI, as Groq speaks them): plans for every person of the prompt, the
limits per minute and per day of each model with the same headers and the same refusal texts, and on request every kind of trouble:
429, 404, 401, 503, slow answers, broken JSON, empty answers, a connection that is cut. Nothing goes out to the net and no key is
needed. Only the standard library is used.

  python Tools/llm_standin.py                                 port 8765, limits 10 a minute and 100 a day for each model
  python Tools/llm_standin.py --script ok,slow,broken,ok      the first answers in this order, then always ok
  python Tools/llm_standin.py --always minute                 always this one
  python Tools/llm_standin.py --speed 20                      its clock runs 20 times too fast (for Tools/llmtest)

The game talks to it with   -lr2LlmEndpoint http://127.0.0.1:8765   on the command line (the real key is not used then).

Kinds: ok chatty badjson broken cut empty copies refuse slow busy minute day gone badkey down
GET  /state   what was asked so far        POST /set   {"reset":true,"script":[..],"always":"ok","gone":[..],"used":{"model":90}}
"""
import argparse
import json
import random
import re
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

KINDS = ("ok", "chatty", "badjson", "broken", "cut", "empty", "copies", "refuse", "slow", "busy", "minute", "day", "gone", "badkey", "down")


class State:
    def __init__(self, args):
        self.args = args
        self.lock = threading.Lock()
        self.start = time.monotonic()
        self.reset()

    def reset(self):
        self.script = [k for k in (self.args.script or "").split(",") if k]
        self.always = self.args.always
        self.gone = set(self.args.gone or [])
        self.used = {}                       # model -> (requests used of the day, at)
        self.minute = {}                     # model -> times of the last minute
        self.tokens = {}                     # model -> [(time, tokens)]
        self.calls = []
        self.rng = random.Random(self.args.seed)
        for m in self.args.used_model or []:
            name, n = m.rsplit("=", 1)
            self.used[name] = (float(n), self.now())

    def now(self):
        return (time.monotonic() - self.start) * self.args.speed

    def day_used(self, model):
        used, at = self.used.get(model, (float(self.args.used_today), 0.0))
        return max(0.0, used - (self.now() - at) * self.args.rpd / 86400.0)


def span(sec):
    """A time as the service writes it: 14m24s, 6s, 7.66s."""
    if sec >= 60:
        return "%dm%ss" % (int(sec // 60), ("%.2f" % (sec % 60)).rstrip("0").rstrip("."))
    return ("%.2f" % sec).rstrip("0").rstrip(".") + "s"


WORDS = {
    "near": ["push", "strafe", "back"], "far": ["hold", "peek", "close", "leave"], "many": ["fight", "cover", "leave"],
    "unseen": ["turn", "cover", "run"], "hurt": ["cover", "fight", "run"], "ammo": ["cover", "fight", "away"],
    "lost": ["watch", "chase", "wait", "flank", "leave"], "heard": ["go", "wait", "pass"], "quiet": ["roam", "listen", "centre", "edge", "seek"],
    "nade": ["none", "rare", "some", "often"], "pace": ["slow", "normal", "fast"],
}


def persons_of(prompt):
    """The letters in the prompt with their line, and the places of the map."""
    people = re.findall(r"(?m)^([A-Z][A-Z]?), (.*)$", prompt)
    first = prompt.split("\n", 1)[0]
    places = re.findall(r"\bP\d+\b", first)
    return people, places or ["P1", "P2", "P3"]


def plan_for(line, places, rng):
    p = {"me": "plays as told: " + line.split(".")[0][:40]}
    p["go"] = rng.sample(places, min(len(places), rng.randint(2, 4)))
    p["why"] = "stand-in plan"
    p["stay"] = rng.randint(0, 12)
    bold = "goes in hard" in line or "rusher" in line
    shy = "avoids open fights" in line or "careful" in line
    for k, words in WORDS.items():
        p[k] = rng.choice(words)
    if bold:
        p.update(near="push", many="fight", pace="fast", lost="chase")
    if shy:
        p.update(near="back", many="cover", pace="slow", lost="wait")
    p["hurtAt"] = rng.choice([20, 30, 40, 50])
    p["nadeFor"] = rng.sample(["flush", "corner", "group", "escape"], 2)
    p["change"] = rng.sample(["death", "kill", "quiet", "losing"], 1)
    return p


# --------------------------------------------------------------------- the three old modes of the game ask in another form
def old_answer(prompt, rng):
    ids = re.findall(r'"?id"?\s*[:=]\s*(\d+)', prompt) or ["0"]
    order = rng.choice(["free_roam", "patrol", "flank"])
    return json.dumps({"orders": [{"id": int(i), "action": order, "duration_sec": 12, "reason": "stand-in"} for i in ids[:8]]})


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    state = None

    def log_message(self, *_):
        pass

    def handle_one_request(self):
        try:
            super().handle_one_request()
        except (OSError, ValueError):        # the connection was cut, by the other side or on purpose
            self.close_connection = True

    def finish(self):
        try:
            super().finish()
        except (OSError, ValueError):
            pass

    def send(self, status, body, headers=None):
        data = body.encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        for k, v in (headers or {}).items():
            self.send_header(k, str(v))
        self.end_headers()
        self.wfile.write(data)

    def error(self, status, message, code, headers=None, **more):
        self.send(status, json.dumps({"error": dict({"message": message, "type": code, "code": code}, **more)}), headers)

    def do_GET(self):
        s = self.state
        if self.path.startswith("/state"):
            with s.lock:
                self.send(200, json.dumps({"calls": s.calls, "count": len(s.calls)}))
        else:
            self.error(404, "Unknown request URL", "unknown_url")

    def do_POST(self):
        s = self.state
        raw = self.rfile.read(int(self.headers.get("Content-Length") or 0))
        try:
            req = json.loads(raw.decode("utf-8"))
        except ValueError:
            self.error(400, "invalid JSON in the request", "invalid_request_error")
            return
        if self.path.startswith("/set"):
            with s.lock:
                if req.get("reset"):
                    s.reset()
                if "script" in req:
                    s.script = list(req["script"])
                if "always" in req:
                    s.always = req["always"]
                if "gone" in req:
                    s.gone = set(req["gone"])
                for m, n in (req.get("used") or {}).items():
                    s.used[m] = (float(n), s.now())
            self.send(200, "{}")
            return
        if not self.path.endswith("/chat/completions"):
            self.error(404, "Unknown request URL: POST " + self.path, "unknown_url")
            return
        self.chat(req)

    def chat(self, req):
        s, a = self.state, self.state.args
        model = str(req.get("model", ""))
        messages = req.get("messages") or []
        prompt = "\n".join(str(m.get("content", "")) for m in messages if m.get("role") == "user")
        system = "\n".join(str(m.get("content", "")) for m in messages if m.get("role") == "system")
        tokens = (len(prompt) + len(system)) // 4
        with s.lock:
            now = s.now()
            kind = s.script.pop(0) if s.script else s.always
            if model in s.gone:
                kind = "gone"
            minute = s.minute.setdefault(model, [])
            minute[:] = [t for t in minute if now - t < 60]
            spent = s.tokens.setdefault(model, [])
            spent[:] = [(t, n) for t, n in spent if now - t < 60]
            used = s.day_used(model)
            limits = "Need more tokens? Upgrade to Dev Tier today."
            wait, what = 0.0, ""
            if kind == "minute" or (kind not in ("gone", "badkey", "down") and len(minute) >= a.rpm):
                wait = max(1.0, 60 - (now - minute[0])) if len(minute) >= a.rpm else 6.0
                what = "requests per minute (RPM): Limit %d, Used %d, Requested 1" % (a.rpm, a.rpm)
                kind = "minute"
            elif kind == "day" or (kind not in ("gone", "badkey", "down") and used + 1 > a.rpd):
                wait = max(1.0, (used + 1 - a.rpd) * 86400.0 / a.rpd)
                what = "requests per day (RPD): Limit %d, Used %d, Requested 1" % (a.rpd, a.rpd)
                kind = "day"
            elif sum(n for _, n in spent) + tokens > a.tpm and kind not in ("gone", "badkey", "down"):
                wait = 20.0
                what = "tokens per minute (TPM): Limit %d, Used %d, Requested %d" % (a.tpm, sum(n for _, n in spent), tokens)
                kind = "tokens"
            else:
                if kind not in ("gone", "badkey", "down"):
                    minute.append(now)
                    s.used[model] = (used + 1, now)
                    spent.append((now, tokens))
                    used += 1
            left_tokens = max(0, a.tpm - sum(n for _, n in spent))
            s.calls.append({"t": round(now, 1), "model": model, "kind": kind, "promptChars": len(prompt), "systemChars": len(system),
                            "authorization": "none" if not self.headers.get("Authorization") else "sent"})
            rng = random.Random(s.rng.random())
        print("%7.1f  %-24s %s" % (now, model, kind), flush=True)
        head = {"x-ratelimit-limit-requests": a.rpd, "x-ratelimit-remaining-requests": max(0, int(a.rpd - used)),
                "x-ratelimit-limit-tokens": a.tpm, "x-ratelimit-remaining-tokens": left_tokens,
                "x-ratelimit-reset-requests": span(864), "x-ratelimit-reset-tokens": span((a.tpm - left_tokens) * 60.0 / a.tpm)}
        if what:
            head["retry-after"] = int(wait) + 1
            self.error(429, "Rate limit reached for model `%s` in organization `org_standin` service tier `on_demand` on %s. Please try again in %s. %s"
                       % (model, what, span(wait), limits), "rate_limit_exceeded", head)
            return
        if kind == "gone":
            self.error(404, "The model `%s` does not exist or you do not have access to it." % model, "model_not_found")
            return
        if kind == "badkey":
            self.error(401, "Invalid API Key", "invalid_api_key")
            return
        if kind == "busy":
            self.error(503, "Service unavailable", "service_unavailable")
            return
        if kind == "down":
            self.close_connection = True
            self.connection.close()
            return
        time.sleep((a.slow if kind == "slow" else a.delay * rng.uniform(0.7, 1.6)) / a.speed)
        people, places = persons_of(prompt)
        if people:
            plans = {k: plan_for(line, places, rng) for k, line in people}
            if kind == "copies":
                one = next(iter(plans.values()))
                plans = {k: one for k in plans}
            text = json.dumps(plans)
        else:
            text = old_answer(prompt, rng)
        if kind == "chatty":
            text = "Sure! Here are the plans you asked for:\n```json\n" + json.dumps(json.loads(text), indent=2) + "\n```\nGood luck in the match!"
        elif kind == "broken":
            text = text.replace('": "', '": ').replace("]", "", 1).replace("{", "", 1) + " } ]"
        elif kind == "cut":
            text = text[: int(len(text) * 0.6)]
        elif kind == "empty":
            text = ""
        elif kind == "refuse":
            text = "I am sorry, but I cannot help with that."
        elif kind == "badjson":
            self.error(400, "Failed to validate JSON. Please adjust your prompt. See 'failed_generation' for more details.", "json_validate_failed",
                       head, failed_generation=text[: int(len(text) * 0.7)])
            return
        body = {"id": "standin", "object": "chat.completion", "model": model,
                "choices": [{"index": 0, "message": {"role": "assistant", "content": text}, "finish_reason": "stop"}],
                "usage": {"prompt_tokens": tokens, "completion_tokens": len(text) // 4, "total_tokens": tokens + len(text) // 4,
                          "prompt_tokens_details": {"cached_tokens": 0}}}
        try:
            self.send(200, json.dumps(body), head)
        except (BrokenPipeError, ConnectionError):
            pass                             # the other side did not wait


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--port", type=int, default=8765)
    p.add_argument("--rpm", type=int, default=10, help="requests a minute for each model")
    p.add_argument("--rpd", type=int, default=100, help="requests a day for each model")
    p.add_argument("--tpm", type=int, default=8000, help="tokens a minute for each model")
    p.add_argument("--used-today", type=int, default=0, help="requests of the day that are gone already, for every model")
    p.add_argument("--used-model", action="append", metavar="MODEL=N", help="the same for one model")
    p.add_argument("--gone", action="append", metavar="MODEL", help="this model answers 404")
    p.add_argument("--script", default="", help="kinds of the first answers, with commas")
    p.add_argument("--always", default="ok", choices=KINDS)
    p.add_argument("--delay", type=float, default=0.4, help="usual time of an answer (s)")
    p.add_argument("--slow", type=float, default=40.0, help="time of a slow answer (s)")
    p.add_argument("--speed", type=float, default=1.0, help="how much too fast its clock runs")
    p.add_argument("--seed", type=int, default=1)
    a = p.parse_args()
    for k in a.script.split(","):
        if k and k not in KINDS:
            p.error("unknown kind " + k)
    Handler.state = State(a)
    server = ThreadingHTTPServer(("127.0.0.1", a.port), Handler)
    server.daemon_threads = True
    print("stand-in on http://127.0.0.1:%d, limits for each model: %d a minute, %d a day, %d tokens a minute" % (a.port, a.rpm, a.rpd, a.tpm), flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
