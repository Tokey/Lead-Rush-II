#!/usr/bin/env python3
"""Lay the logs of a network match side by side: what the server did and what each client saw.

Every PC writes its own half into Data/Logs/Multiplayer/<session>/match_<NN>_<who>. Give the session folder of one PC, or those of
several PCs (they carry the same name). Halves with the same match id belong together: the id was made by the server.

    py -3 Tools/join_network_match.py Data/Logs/Multiplayer/20261222_201500_ab12 "E:/from the other PC/20261222_201500_ab12"
    py -3 Tools/join_network_match.py <folders> --out shots.csv

For each client it prints
  shots      its reports against the bullets that the server traced for them (joined by shooter_id and shot_seq); the server
             traces none for a player who is dead there when the report comes, and says so
  clock      how long a report travelled: server_time_s of the server minus that of the client, which has the server's clock
             from net.clock; a value below 0 means that the clock of the client was off by at least that much
  others     the distance between a soldier as this client showed it and the same soldier on the server at the time the client
             was showing (view_time_s): what interpolation, extrapolation and lost packets did to the picture. The best fit says by
             how much the picture of running soldiers was older (below 0) or newer than view_time_s. The server goes back to this
             time when it tests a shot, so a value far from 0 costs hits. A few ms above 0 are the server's own frame
Exit code 1 when a match has no server half, or when two halves contradict each other. Nothing is changed.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
import telemetry_schema as TS  # noqa: E402

FROM_SERVER = ("server_time_s", "rule", "asked_ms", "rewind_ms", "bodies_posed", "victim_id", "zone", "damage", "killed", "agrees",
               "lag_ms", "incoming_delay_ms")
FROM_CLIENT = ("match_time", "frame", "server_time_s", "view_time_s", "view_extrapolated", "claimed_victim", "victim_id", "answer_ms")
JUMP_M = 1.5                    # a step between two samples of the server that nobody can walk: a new place after a death
VIEW_TOL_S = 0.002              # both PCs write the same moment, with 4 decimals
RUNNING_M_S = 1.5               # a slower soldier is at the same place whenever one looks
FITS_MS = range(-80, 81, 2)     # shifts of the picture that are tried


class Half:
    """One PC's folder of one match."""

    def __init__(self, meta_file: Path):
        self.meta_file = meta_file
        self.meta = TS.read_meta(meta_file)
        self.net = self.meta.get("net") or {}
        self.match = str(self.net.get("match"))
        self.role = self.net.get("role")
        self.player = int(self.net.get("playerId") or 0)
        self.who = f"{self.role}_p{self.player}" if self.player else str(self.role)

    @property
    def is_server(self) -> bool:
        return self.role in ("host", "server")

    def table(self, kind: str, columns: Optional[List[str]] = None) -> Optional[pd.DataFrame]:
        path = TS.file_of(self.meta_file, self.meta, kind)
        return TS.read_table(path, usecols=columns) if path.is_file() else None


def halves(folders: List[Path]) -> Dict[str, List[Half]]:
    out: Dict[str, List[Half]] = {}
    seen = set()
    for folder in folders:
        for meta_file in sorted(folder.rglob("NetMeta_*.json")):
            half = Half(meta_file)
            key = (half.match, half.who, meta_file.stem)
            if key in seen:                         # the same folder given twice, or copied together with the other one
                continue
            seen.add(key)
            out.setdefault(half.match, []).append(half)
    return out


def join_shots(server: Half, client: Half) -> Optional[pd.DataFrame]:
    """One row for each bullet the client reported, with the server's half of it: empty when no report arrived or it was refused, and
    with the rule "dead" and no bullet when its player was dead on the server by then."""
    mine, theirs = client.table("NetShots"), server.table("NetShots")
    if mine is None or theirs is None:
        return None
    theirs = theirs[(theirs["shooter_id"] == client.player) & theirs["shot_seq"].notna()]
    left = mine[["shooter_id", "shooter", "shot_seq", *FROM_CLIENT]].rename(columns={c: "client_" + c for c in FROM_CLIENT})
    right = theirs[["shooter_id", "shot_seq", "view_time_s", *FROM_SERVER]].rename(
        columns={c: "server_" + c for c in ("view_time_s", *FROM_SERVER)})
    j = left.merge(right, on=["shooter_id", "shot_seq"], how="outer", indicator="found_in", validate="one_to_one")
    j["found_in"] = j["found_in"].map({"both": "both", "left_only": "client", "right_only": "server"}).astype(str)
    j.insert(0, "match_id", client.match)
    j["travel_ms"] = (j["server_server_time_s"] - j["client_server_time_s"]) * 1000.0
    return j


def shown_against_server(server: Half, client: Half) -> Optional[Tuple[np.ndarray, Optional[int]]]:
    """Distances in m between the soldiers as the client showed them and where the server had them at that time, and the shift of that
    time in ms with which the running ones fit best (None when too few ran)."""
    cols = ["participant_id", "frame", "real_time_s", "alive", "pos_x", "pos_y", "pos_z"]
    theirs, mine, frames = server.table("Ticks", cols), client.table("Ticks", cols), client.table("NetFrames", ["frame", "view_time_s"])
    if theirs is None or mine is None or frames is None:
        return None
    mine = mine[(mine["participant_id"] != client.player) & (mine["alive"] == 1)].merge(frames.dropna(), on="frame")
    pairs = []
    for who, shown in mine.groupby("participant_id"):
        real = theirs[theirs["participant_id"] == who].sort_values("real_time_s")
        if len(real) >= 2:
            pairs.append((real["real_time_s"].to_numpy(np.float64), real[["pos_x", "pos_y", "pos_z"]].to_numpy(np.float64), real["alive"].to_numpy() == 1,
                          shown["view_time_s"].to_numpy(np.float64), shown[["pos_x", "pos_y", "pos_z"]].to_numpy(np.float64)))
    if not pairs:
        return np.empty(0), None

    def apart(t, a, alive, at, shown):                          # the server's clock is the clock of the match
        k = np.clip(np.searchsorted(t, at), 1, len(t) - 1)
        step, dt = a[k] - a[k - 1], np.maximum(t[k] - t[k - 1], 1e-9)
        way = np.linalg.norm(step, axis=1)
        whole = (at > t[0]) & (at < t[-1]) & (way < JUMP_M) & alive[k] & alive[k - 1]
        return np.linalg.norm(shown - (a[k - 1] + step * ((at - t[k - 1]) / dt)[:, None]), axis=1), whole, way / dt

    out, running = [], []
    for t, a, alive, at, shown in pairs:
        d, whole, speed = apart(t, a, alive, at, shown)
        out.append(d[whole])
        fast = whole & (speed > RUNNING_M_S)
        running.append((t, a, alive, at[fast], shown[fast]))
    n = sum(len(r[3]) for r in running)
    fit = None
    if n >= 200:
        thin = max(1, n // 20000)
        tried = {}
        for ms in FITS_MS:
            d = [apart(t, a, alive, at[::thin] + ms / 1000.0, shown[::thin])[:2] for t, a, alive, at, shown in running]
            tried[ms] = float(np.median(np.concatenate([x[ok] for x, ok in d]))) if any(ok.any() for _, ok in d) else np.inf
        fit = min(tried, key=lambda ms: (tried[ms], abs(ms)))
    return np.concatenate(out), fit


def quantiles(values, unit: str, form: str = "{:.1f}") -> str:
    v = np.asarray(values, dtype=np.float64)
    v = v[np.isfinite(v)]
    if not len(v):
        return "none"
    return ("median " + form + ", 5 to 95 % " + form + " to " + form + " {}").format(*np.percentile(v, (50, 5, 95)), unit)


def report(match: str, sides: List[Half], problems: List[str]) -> Optional[pd.DataFrame]:
    servers = [h for h in sides if h.is_server]
    clients = [h for h in sides if not h.is_server]
    print(f"{match}: " + ", ".join(h.who + ("" if h.meta.get("completed") else " (unfinished)") for h in sides))
    if not servers:
        problems.append(f"{match}: no log of the server, only {', '.join(h.who for h in clients)}")
        return None
    server = servers[0]
    if len(servers) > 1:
        problems.append(f"{match}: {len(servers)} logs of a server")
    joined = []
    for client in clients:
        for key in ("matchSeed", "protocol", "session"):
            if client.net.get(key) != server.net.get(key):
                problems.append(f"{match}: {key} is {server.net.get(key)} on the server and {client.net.get(key)} on {client.who}")
        said = {p.get("id"): p.get("name") for p in server.net.get("players") or []}
        for p in client.net.get("players") or []:
            if said.get(p.get("id")) != p.get("name"):
                problems.append(f"{match}: player {p.get('id')} is {said.get(p.get('id'))!r} on the server and {p.get('name')!r} on {client.who}")
        shots = join_shots(server, client)
        if shots is not None:
            joined.append(shots)
            both = shots[shots["found_in"] == "both"]
            traced = both[both["server_rule"] != "dead"]
            fired, late = int((shots["found_in"] != "server").sum()), len(both) - len(traced)
            gap = (traced["client_view_time_s"] - traced["server_view_time_s"]).abs()
            print(f"  {client.who}  shots   {fired} reported, {len(traced)} traced by the server, "
                  f"{int((traced['client_claimed_victim'] > 0).sum())} on somebody for the client, {int((traced['server_victim_id'] > 0).sum())} for the server"
                  + (f", {late} came when the player was dead on the server" if late else ""))
            print(f"  {client.who}  clock   a report travelled {quantiles(both['travel_ms'], 'ms')}")
            strangers = int((shots["found_in"] == "server").sum())
            if strangers:
                problems.append(f"{match}: the server traced {strangers} bullets of {client.who} that its own log does not hold")
            off = int((gap > VIEW_TOL_S).sum())
            if off:
                problems.append(f"{match}: {off} of {len(traced)} bullets of {client.who} have another view time on the server (up to {gap.max():.3f} s)")
            told = both[both["client_victim_id"].notna() & (both["client_victim_id"] != both["server_victim_id"])]     # a dead player gets no answer
            if len(told):
                problems.append(f"{match}: {len(told)} answers to {client.who} name another victim than the log of the server")
        shown = shown_against_server(server, client)
        if shown is not None:
            away, fit = shown
            print(f"  {client.who}  others  {quantiles(away * 100.0, 'cm')} from the server ({len(away)} samples)"
                  + (f", best fit at view_time_s {fit:+d} ms" if fit is not None else ""))
    if not clients:
        print("  no log of a client: only the server's half is here")
    return pd.concat(joined, ignore_index=True) if joined else None


def main(argv: Optional[List[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folders", nargs="+", type=Path, help="session folders, of one PC or of several")
    parser.add_argument("--out", type=Path, help="write one row for each bullet of a client with both halves of it")
    args = parser.parse_args(argv)
    found = halves(args.folders)
    problems: List[str] = [] if found else ["no log of a network match (NetMeta_*.json) in " + ", ".join(str(f) for f in args.folders)]
    tables = [t for t in (report(m, sides, problems) for m, sides in sorted(found.items())) if t is not None]
    if args.out and tables:
        pd.concat(tables, ignore_index=True).to_csv(args.out, index=False, lineterminator="\n")
        print(f"{sum(len(t) for t in tables)} bullets written to {args.out}")
    for problem in problems:
        print("PROBLEM: " + problem, file=sys.stderr)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
