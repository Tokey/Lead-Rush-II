"""Compares the broken walls of the PCs of one network match (B329): does every client have the server's map?

  python Tools/compare_net_walls.py server.log client.log [client2.log ...]

Each file is the text log of one PC (-logFile, or Player.log), in any order. Every 5 s, when something broke, the server puts a check
between its messages about the walls. In a run with -lr2NetTest or -lr2NetWallCheck each PC then writes what it has at that place:

  [LR2] B329 net wall: match 3 check 12 id 1a2b3c4d cells 312 hash 9f0a1b2c <wall>       one for each wall that changed since the last check
  [LR2] B329 net walls check: match 3 check 12 messages 57 walls 14 cells 8123 hash 1a2b3c4d things 5 1f2e3d4c (server)

"messages" is the number of the last message that was used, "walls" the walls with a hole, "cells" how many cells they lost, "hash" is made
from the standing cells of all of them, and "things" are props, parts of dumpsters and lamps. A client leaves a check out while a wall
is on its way down there, and one that came late has none of the checks before it. Those that both logs have are compared.

Exit code 0: the same in all of them. 1: a difference, or a client reports an error. 2: nothing to compare.
"""
from __future__ import annotations

import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

CHECK = re.compile(r"\[LR2\] B329 net walls check: match (\d+) check (\d+) messages (\d+) walls (\d+) cells (\d+) hash ([0-9a-f]{8}) "
                   r"things (\d+) ([0-9a-f]{8}) \((server|client)\)")
WALL = re.compile(r"\[LR2\] B329 net wall: match (\d+) check (\d+) id ([0-9a-f]{8}) cells (\d+) hash ([0-9a-f]{8}) (.+)")
TROUBLE = re.compile(r"\[LR2\] B329 net walls: .*(?:not the server's|another one than|cannot be read|came after|does not have|no holes can be cut|has none).*")
SHOWN = 8       # so many walls are named


@dataclass
class Check:
    messages: int
    walls: int
    cells: int
    hash: str
    things: int
    things_hash: str
    state: dict = field(default_factory=dict)      # id of a wall: (cells gone, hash, path)

    def numbers(self) -> tuple:
        return self.messages, self.walls, self.cells, self.hash, self.things, self.things_hash


@dataclass
class Log:
    name: str
    server: bool = False
    checks: dict = field(default_factory=dict)     # (match, check): Check, in the order of the log
    twice: int = 0
    trouble: list = field(default_factory=list)


def read(path: Path) -> Log:
    log = Log(path.name)
    state, match = {}, None
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            if "[LR2] B329 net wall" not in line:
                continue
            if m := WALL.search(line):
                if m[1] != match:
                    state, match = {}, m[1]
                state[m[3]] = (int(m[4]), m[5], m[6].strip())
            elif m := CHECK.search(line):
                if m[1] != match:
                    state, match = {}, m[1]
                key = int(m[1]), int(m[2])
                log.twice += key in log.checks         # hosted twice by one program: the numbers began again, the last ones count
                log.checks[key] = Check(int(m[3]), int(m[4]), int(m[5]), m[6], int(m[7]), m[8], dict(state))
                log.server |= m[9] == "server"
            elif m := TROUBLE.search(line):
                log.trouble.append(m[0])
    return log


def compare(server: Log, client: Log) -> tuple[int, list[str]]:
    """How many checks both have, and what differs at the first one that is not the same (empty: nothing)."""
    both = [k for k in server.checks if k in client.checks]
    for k in both:
        a, b = server.checks[k], client.checks[k]
        if a.numbers() == b.numbers():
            continue
        out = [f"match {k[0]} check {k[1]}, server and here: message {a.messages} and {b.messages}, walls {a.walls} and {b.walls}, "
               f"cells gone {a.cells} and {b.cells}, wall hash {a.hash} and {b.hash}, other things {a.things} {a.things_hash} and {b.things} {b.things_hash}"]
        none = (0, "whole", "")
        differ = [i for i in {**a.state, **b.state} if a.state.get(i, none)[:2] != b.state.get(i, none)[:2]]
        for i in differ[:SHOWN]:
            x, y = a.state.get(i, none), b.state.get(i, none)
            out.append(f"  wall {i}: {x[0]} cells gone on the server ({x[1]}), {y[0]} here ({y[1]})  {x[2] or y[2]}")
        if len(differ) > SHOWN:
            out.append(f"  and {len(differ) - SHOWN} more walls")
        return len(both), out
    return len(both), []


def main(argv: list[str]) -> int:
    if len(argv) < 2:
        print(__doc__)
        return 2
    logs = [read(Path(a)) for a in argv]
    servers = [x for x in logs if x.server]
    if len(servers) != 1:
        print(f"{len(servers)} of these logs are from a server with checks; one is needed. Did the run have -lr2NetWalls and -lr2NetTest or -lr2NetWallCheck?")
        return 2
    server = servers[0]
    (match, number), last = list(server.checks.items())[-1]
    print(f"{server.name}: the server, {len(server.checks)} checks, the last one (match {match} check {number}) after message {last.messages}: "
          f"{last.walls} walls with {last.cells} cells gone, {last.things} other things broken")
    code = 0
    for log in logs:
        if log.twice:
            print(f"{log.name}: {log.twice} checks are in it twice, the later ones count")
        if log is not server:
            both, differs = compare(server, log)
            print(f"{log.name}: compared at {both} of the {len(server.checks)} checks")
            if differs:
                print("  NOT THE SAME at " + "\n  ".join(differs))
                code = 1
            elif not both:
                code = code or 2
        for line in log.trouble[:SHOWN]:
            print(f"  {line}")
            code = 1
    print({0: "The same map on every PC.", 1: "The maps are NOT the same, or a client had trouble.", 2: "Nothing to compare for at least one PC."}[code])
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
