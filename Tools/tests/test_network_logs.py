"""Tests of the logs of network matches: the headers against the game's code, the loader and the HLI, which leave these matches out,
the validator, and the tool that lays the folders of two PCs side by side. The match is made up and written to a temp folder:
player 1 is the server and plays, player 2 is a client, soldier 3 is a bot of the server.

    py -3 -m unittest discover -s Tools/tests
"""
from __future__ import annotations

import contextlib
import io
import json
import math
import re
import sys
import unittest
from pathlib import Path

import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_telemetry_schema as T              # noqa: E402  (it puts Tools on the path)
import join_network_match as JOIN              # noqa: E402
import telemetry_schema as TS                  # noqa: E402
import validate_telemetry_schema as VAL        # noqa: E402

NET_LOG = T.RUNTIME / "Net" / "Game" / "NetLog.cs"
STUDY = T.RUNTIME / "Net" / "NetSession.Study.cs"
RECORDER_NET = T.RUNTIME / "World" / "ExperimentTelemetryRecorder.Net.cs"
SESSION = "20261222_201500_ab12"
MATCH = SESSION + "_m01"
HOST, CLIENT, BOT = 1, 2, 3
NAMES = {HOST: "Alpha", CLIENT: "Bravo", BOT: "Mamba"}
DT, FRAMES = 0.01, 200
OFFSET = 0.04                      # play began this much later on the client than on the server
BEHIND = 0.09                      # the client shows the others as they were this long ago
TRIP = 0.045                       # a packet from one PC to the other
HASH = 1234567
# bullets of the client: frame, whom it saw hit, whom the server hit, killed
BULLETS = ((50, -1, -1, 0), (60, BOT, BOT, 0), (70, BOT, -1, 0), (120, BOT, BOT, 1))
HOST_SHOT = 100                    # the host fires once and hits nobody


def place(who: int, t: float) -> dict:
    a = 0.8 * t + who
    return {"pos_x": round(8 * math.cos(a), 3), "pos_z": round(8 * math.sin(a), 3)}


class Side:
    """One PC: its folder, its clock and its rows."""

    def __init__(self, root: Path, client: bool, hidden: bool = False):
        self.client, self.hidden = client, hidden
        self.player = CLIENT if client else HOST
        self.who = f"client_p{CLIENT}" if client else f"host_p{HOST}"
        self.tag = f"{MATCH}_{self.who}"
        self.session = root / "Multiplayer" / SESSION
        self.dir = self.session / f"match_01_{self.who}"
        self.frame0 = 5000 if client else 100
        self.own = {CLIENT} if client else {HOST, BOT}      # soldiers whose hand is on this PC

    def file(self, kind: str) -> Path:
        return self.dir / f"{kind}_{self.tag}.{'json' if kind == 'NetMeta' else 'csv'}"

    def row(self, header: list, **values) -> dict:
        return T.base(header, **values) | {"run_id": SESSION, "match_index": 1, "condition_tag": "net_" + self.who} if "run_id" in header else values

    def blank(self, header: list, **values) -> dict:
        """A row with nothing but the given cells."""
        return self.row(header) | {c: "" for c in header[4:]} | values

    def driver(self, who: int) -> dict:
        if self.hidden and who != self.player:
            return {"is_human": "", "archetype": "", "difficulty": ""}
        bot = who == BOT
        return {"is_human": int(not bot), "archetype": "HumanFitted" if bot else "HumanLike", "difficulty": 2 if bot else -1}

    def ticks(self) -> list:
        h, rows = TS.headers("Ticks", 7), []
        for n in range(FRAMES):
            now = n * DT
            for who in (HOST, CLIENT, BOT):
                own = who in self.own
                shown = now + OFFSET - BEHIND if self.client and not own else now + (OFFSET + TRIP if self.client else 0)
                same = {"match_time": round(now, 5), "real_time_s": round(now, 5), "frame": self.frame0 + n, "participant_id": who,
                        "display_name": NAMES[who], "team": "None", "alive": 1, "weapon": "MK18", "hp": 100, **self.driver(who), **place(who, shown)}
                if own:
                    hand = who == self.player
                    rows.append(self.row(h, **same, optic="Iron", ammo_mag=30, nearest_enemy_dist=10, near_cover_dist=2, bot_goal="", bot_order="",
                                         bot_planned_action="", llm_mode="", crosshair_zone="", scope_fov_deg="", is_grounded=1,
                                         mouse_dx_counts=(3 if n % 2 else -1) if hand else "", mouse_dy_counts=0 if hand else "",
                                         look_deg_per_count=0.02 if hand else ""))
                else:
                    body = {c: 0 for c in TS.REMOTE_TICK_COLUMNS[4:]}
                    rows.append(self.blank(h, **(body | same | {"is_grounded": "" if self.client else 1})))
        return rows

    def event(self, frame: int, kind: str, actor=0, target=0, extra="", damage=0, err="") -> dict:
        now = round(frame * DT, 5)
        return self.row(TS.headers("Events", 7), match_time=now, real_time_s=now, frame=self.frame0 + frame, event_type=kind, actor_id=actor,
                        target_id=target, weapon="MK18", extra=extra, damage=damage, zone="UpperTorso", err_deg=err)

    def events(self) -> list:
        rows = [] if self.client else [self.event(HOST_SHOT, "SHOT", HOST, BOT, "loud;end=0.00;0.00;0.00;tv=1", err=1.5)]
        for frame, _, hit, killed in BULLETS:
            if self.client:
                rows.append(self.event(frame, "SHOT", CLIENT, BOT, "loud;end=0.00;0.00;0.00;tv=1", err=1.5))
            at = frame + 9                                  # the word comes a round trip later; on the server the report arrives
            if hit > 0:
                rows.append(self.event(at, "HIT", CLIENT, hit, "lethal;type=Bullet;gun=MK18" if killed else "type=Bullet;gun=MK18", 34))
            if killed:
                rows += [self.event(at, "KILL", CLIENT, hit), self.event(at, "DEATH", hit, CLIENT)]
            if not self.client:
                rows.append(self.event(at, "SHOT", CLIENT, 0, "loud;end=0.00;0.00;0.00" + (f";hit={hit}" if hit > 0 else "")))
        return sorted(rows, key=lambda r: r["frame"])

    def recoil(self) -> list:
        h = TS.headers("Recoil", 7)
        fired = [b[0] for b in BULLETS] if self.client else [HOST_SHOT]
        rows = [self.row(h, actor_id=self.player, burst_id=1, shot_idx=i + 1, weapon="MK18", match_time=round(f * DT, 5), dist_m=10, post_closed_by="time",
                         optic="Iron", hit_zone="", **self.driver(self.player)) for i, f in enumerate(fired)]
        if self.client:
            for r in rows:
                r.update(hit_target="", hit_target_id="", hit_damage="", hit_kill="", hit_through_cover="")
        return rows

    def summary(self) -> list:
        h, rows = TS.headers("Summary", 7), []
        hits, kills = sum(b[2] > 0 for b in BULLETS), sum(b[3] for b in BULLETS)
        for who in (HOST, CLIENT, BOT):
            r = self.row(h, participant_id=who, display_name=NAMES[who], team="None", log_category="Multiplayer", kills=kills if who == CLIENT else 0,
                         deaths=kills if who == BOT else 0, shots=len(BULLETS) if who == CLIENT else int(who == HOST), hits=hits if who == CLIENT else 0,
                         **self.driver(who))
            if who not in self.own:
                r.update({c: "" for c in ("avg_flick_s", "avg_react_s", "reloads", "llm_orders_received")})
                if self.client:
                    r.update({c: "" for c in ("shots", "hits", "acc_pct", "headshots", "hs_pct", "damage_dealt", "damage_taken")})
            rows.append(r)
        return rows

    def shots(self) -> list:
        h, rows = TS.NET_SHOT_HEADERS, []
        for i, (frame, claimed, hit, killed) in enumerate(BULLETS):
            fired = frame * DT + OFFSET                                  # on the clock of the server
            same = {"shooter_id": CLIENT, "shooter": NAMES[CLIENT], "kind": "Human", "shot_seq": 11 + i, "lag_ms": 90, "settings_hash": HASH, "count": 1,
                    "view_time_s": round(fired - BEHIND, 4), "view_extrapolated": 0, "claimed_victim": claimed}
            struck = {"zone": "UpperTorso", "damage": 34} if hit > 0 else {}
            if self.client:
                word = {"victim_id": hit, **struck, "killed": killed, "agrees": int(hit == claimed), "answer_ms": 90} if hit > 0 else {}
                rows.append(self.blank(h, match_time=round(frame * DT, 5), frame=self.frame0 + frame, server_time_s=round(fired, 4), **same, **word))
            else:
                at = frame + 9
                rows.append(self.blank(h, match_time=round(at * DT, 5), frame=self.frame0 + at, server_time_s=round(fired + TRIP, 4), **same, **struck,
                                       incoming_delay_ms=0, asked_ms=135, rewind_ms=135, rule="Applied", bodies_posed=1, victim_id=hit, killed=killed,
                                       agrees=int(hit == claimed)))
        if not self.client:
            mine = {"shooter": NAMES[HOST], "kind": "Human", "lag_ms": 0, "settings_hash": HASH}
            rows.append(self.blank(h, match_time=HOST_SHOT * DT, frame=self.frame0 + HOST_SHOT, server_time_s=HOST_SHOT * DT, shooter_id=HOST, **mine,
                                   asked_ms=0, rewind_ms=0, rule="NotNeeded", bodies_posed=0, victim_id=-1, damage=0, killed=0, count=1))
            rows.sort(key=lambda r: r["match_time"])
            rows.append(self.blank(h, server_time_s=1.3, shooter_id=CLIENT, shooter=NAMES[CLIENT], kind="Human", lag_ms=90, incoming_delay_ms=0,
                                   rule="rate", settings_hash=HASH, count=2))
        return rows

    def frames(self) -> list:
        h, rows = TS.NET_FRAME_HEADERS, []
        for n in range(FRAMES):
            now, server = round(n * DT, 5), round(n * DT + (OFFSET if self.client else 0), 5)
            seen = server - (BEHIND if self.client else BEHIND + TRIP)
            rows.append(self.blank(h, match_time=now, real_time_s=now, frame=self.frame0 + n, player_id=CLIENT, server_time_s=server, view_time_s=round(seen, 4),
                                   view_extrapolated=0, command_seq=n + 1, rtt_ms=90, server_delay_ms=0, starved=0, interacting=0))
        return rows

    def meta(self, counts: dict) -> dict:
        def player(who: int) -> dict:
            known = not self.hidden or who == self.player
            bot = who == BOT
            return {"id": who, "name": NAMES[who], "thisPc": who == self.player, "kind": ("ServerBot" if bot else "Human") if known else None,
                    "playedBy": ("ai" if bot else "person") if known else None, "archetype": "HumanFitted" if known and bot else None,
                    "subtype": "Research" if known and bot else None, "difficulty": 2 if known and bot else None, "studyRole": None, "team": 0,
                    "weapon": "MK18" if known and not bot else None, "sight": "IRON SIGHTS" if known and not bot else None,
                    "joined_s": None, "left_s": None, "pingMs": 90 if known and who == CLIENT else None,
                    "condition": {"preset": "Off"} if known and not bot else None}

        def actor(who: int) -> dict:
            if who in self.own:
                return {"id": who, "name": NAMES[who], "isHuman": who != BOT, "archetype": "HumanFitted" if who == BOT else None}
            hide, bot = self.hidden, who == BOT
            return {"id": who, "name": NAMES[who], "isHuman": None if hide else not bot, "team": "None",
                    "archetype": "HumanFitted" if bot and not hide else None, "tier": 2 if bot and not hide else None, "remote": True}
        offset = OFFSET if self.client else 0
        net = {"protocol": 4, "match": MATCH, "session": SESSION, "matchNumber": 1, "role": "client" if self.client else "host", "playerId": self.player,
               "matchSeed": 77, "clock": {"offsetSeconds": offset, "offsetLowest": offset, "offsetHighest": offset, "samples": 8 if self.client else 0},
               "lobby": {"map": "LR2_Test", "blind": self.hidden, "turing": False}, "settings": {"preset": "Raw", "hash": HASH, "values": {"tickRate": 64}},
               "settingsChanged": [], "players": [player(w) for w in (HOST, CLIENT, BOT)], "conditionsChanged": None if self.hidden else [], "totals": {}}
        return {"schemaVersion": 7, "completed": True, "endReason": "score_limit", "logCategory": "Multiplayer", "debugHudSettings": {}, "scene": "LR2_Test",
                "durationSeconds": FRAMES * DT, "sampleHz": 0, "buildVersion": "1", "unityVersion": "u", "graphics": {}, "gunplayFlags": {}, "saveErrors": [],
                "commandLine": "game.exe -lr2NetJoin ***", "build": {"stamped": True, "commit": "abcdef1234", "dirty": False}, "files": counts,
                "rules": {"netRole": "Client" if self.client else "Server"}, "actors": [actor(w) for w in (HOST, CLIENT, BOT)], "net": net,
                "counts": {"ticks": counts["Ticks"], "events": counts["Events"], "flicks": 0, "recoilShots": counts["Recoil"], "targetTicks": 0}}

    def write(self) -> "Side":
        self.dir.mkdir(parents=True)
        frame = [self.frame0 + n for n in range(FRAMES)]
        mouse = [3 if n % 2 else -1 for n in range(FRAMES)]
        tables = {"Ticks": self.ticks(), "Events": self.events(), "Flicks": [], "Recoil": self.recoil(), "Summary": self.summary(),
                  "Input": [self.row(TS.INPUT_HEADERS, match_time=round(n * DT, 5), real_time_s=round(n * DT, 5), frame=frame[n], alive=1,
                                     mouse_dx_counts=mouse[n]) for n in range(FRAMES)],
                  "Keys": [self.row(TS.KEYS_HEADERS, real_time_s=t, match_time=t, frame=frame[int(t / DT)], action="Fire", control="/Mouse/leftButton", down=d)
                           for t, d in ((0.5, 1), (0.75, 0))],
                  "Mouse": [{"real_time_s": round(n * DT, 5), "frame": frame[n], "dx_counts": mouse[n], "dy_counts": 0, "buttons": 0} for n in range(FRAMES)],
                  "NetShots": self.shots(), "NetFrames": self.frames()}
        for kind, rows in tables.items():
            T.write_csv(self.file(kind), TS.headers(kind, 7), rows)
        self.file("NetMeta").write_text(json.dumps(self.meta({k: len(v) for k, v in tables.items()})), encoding="utf-8")
        T.write_csv(self.session / f"SessionInfo_{SESSION}_{self.who}.csv", ["key", "value"], [{"key": "a", "value": "b"}])
        T.write_csv(self.session / f"SessionLog_{SESSION}_{self.who}.csv", VAL.SESSION_LOG_HEADERS, [])
        return self

    def edit(self, kind: str, change) -> None:
        header, *lines = self.file(kind).read_text(encoding="utf-8").splitlines()
        rows = [dict(zip(header.split(","), line.split(","))) for line in lines]
        for r in rows:
            change(r)
        T.write_csv(self.file(kind), header.split(","), rows)

    def edit_meta(self, change) -> None:
        meta = json.loads(self.file("NetMeta").read_text(encoding="utf-8"))
        change(meta)
        self.file("NetMeta").write_text(json.dumps(meta), encoding="utf-8")


def source_text(path: Path, name: str) -> list:
    """The columns of a header that the game's code holds as one text in several parts."""
    found = re.search(r'const string %s\s*=\s*((?:"[^"]*"\s*\+?\s*)+);' % name, path.read_text(encoding="utf-8-sig"))
    return "".join(re.findall(r'"([^"]*)"', found.group(1))).replace("\\n", "").split(",")


@unittest.skipUnless(NET_LOG.is_file(), "the source of the game is not here")
class Headers(unittest.TestCase):
    def test_headers_match_the_game(self):
        self.assertEqual(source_text(NET_LOG, "ShotsHeader"), TS.NET_SHOT_HEADERS)
        self.assertEqual(source_text(NET_LOG, "FramesHeader"), TS.NET_FRAME_HEADERS)
        self.assertEqual(source_text(STUDY, "StudyHeader"), VAL.STUDY_HEADERS)

    def cells(self, method: str) -> list:
        """One entry for each cell that a method writes: whether it holds something."""
        text = RECORDER_NET.read_text(encoding="utf-8-sig")
        body = re.search(r"static void %s\(.*?\n        \}" % method, text, re.S).group(0)
        body = re.sub(r"//[^\n]*", "", body)
        body = re.sub(r"if \([\w.]+\) f\.Empty\(\); else (f\.Flag\([^;]*\);)", r"\1", body)          # one cell, either way
        body = re.sub(r"if \(j\.client\) Gap\(f, \d+\);\s*else (f\.[^;]*;)", r"\1", body)
        out = []
        for gap, driver, cell in re.findall(r"Gap\(f, (\d+)\)|(WriteDriver)\(|\.(Number|Whole|Text|Flag|Empty)\(", body):
            out += [False] * int(gap) if gap else [True] * 3 if driver else [cell != "Empty"]
        return out

    def test_the_row_of_a_soldier_played_elsewhere_fits_the_columns(self):
        """A column that is added to Ticks or Summary needs its cell in this row as well, and the validator has to know which ones are filled."""
        header, cells = TS.headers("Ticks", 7), self.cells("WriteBody")
        self.assertEqual(len(cells) + 4, len(header))
        filled = [c for c, full in zip(header[4:], cells) if full]
        self.assertEqual(sorted(filled), sorted(TS.REMOTE_TICK_COLUMNS[4:]))
        self.assertEqual(len(self.cells("WriteSummaryOfBody")) + 4, len(TS.headers("Summary", 7)))


class LeftOut(T.TempCase):
    def test_the_loader_names_a_network_match_and_reads_it_when_asked(self):
        side = Side(self.root, client=True).write()
        for call in (lambda: TS.find_meta(side.dir), lambda: TS.load_match(side.dir), lambda: TS.load_match(side.dir, side.file("NetMeta"))):
            with self.assertRaisesRegex(TS.UnfinishedMatch, "network match"):
                call()
        self.assertIn("network match", TS.unfinished_reason(side.dir, TS.read_meta(side.file("NetMeta"))))
        m = TS.load_match(side.dir, include_network=True)
        self.assertEqual((m["schema"], len(m["ticks"])), (7, 3 * FRAMES))
        self.assertTrue(m["recoil"]["hit_target"].isna().all())

    def test_the_hli_never_takes_one(self):
        """Not from its own folder, and not when somebody copies it to the recordings, even under the name of a plain match."""
        side = Side(self.root, client=False).write()
        copy = Side(self.root / "x", client=False).write()
        (self.root / "Skirmish").mkdir()
        moved = copy.session.rename(self.root / "Skirmish" / "adhoc_20261222_201500_P_abcd")
        meta = next(moved.rglob("NetMeta_*.json"))
        found, said = T.NewRecordings.pickup(self)
        self.assertEqual(found, [], said)
        meta.rename(meta.with_name(meta.name[3:]))
        found, said = T.NewRecordings.pickup(self)
        self.assertEqual(found, [], said)
        self.assertIn("network match", said)
        self.assertTrue(side.dir.is_dir())


class Validator(T.TempCase):
    def test_good_folders_pass(self):
        host, client = Side(self.root / "one", client=False).write(), Side(self.root / "two", client=True).write()
        code, said = T.validate(host.session)
        self.assertEqual(code, 0, said)
        self.assertIn(f"network match {MATCH} as host_p1", said)
        self.assertIn("net shots 7 (on somebody 2)", said)
        code, said = T.validate(client.session)
        self.assertEqual(code, 0, said)
        for part in ("as client_p2", "net shots 4 (on somebody 2)", "server clock +0.040 s"):
            self.assertIn(part, said)

    def test_a_blind_client_passes(self):
        side = Side(self.root, client=True, hidden=True).write()
        code, said = T.validate(side.session)
        self.assertEqual(code, 0, said)

    def test_a_server_without_a_match_log_passes(self):
        side = Side(self.root, client=False).write()
        for kind in ("Ticks", "Events", "Flicks", "Recoil", "Summary", "Input", "Keys", "Mouse", "NetFrames"):
            side.file(kind).unlink()

        def alone(meta):
            meta["files"] = {"NetShots": meta["files"]["NetShots"]}
            for name in ("counts", "debugHudSettings", "graphics", "gunplayFlags", "actors", "sampleHz"):
                del meta[name]
        side.edit_meta(alone)
        code, said = T.validate(side.session)
        self.assertEqual(code, 0, said)

    def test_the_answers_of_a_study_are_checked(self):
        side = Side(self.root, client=False).write()
        T.write_csv(side.session / "study_20261222_203000.csv", VAL.STUDY_HEADERS, [{"match_id": MATCH, "truth": "bot"}])
        self.assertEqual(T.validate(side.session)[0], 0)
        T.write_csv(side.session / "study_20261222_203000.csv", VAL.STUDY_HEADERS[:-1], [])
        self.assertEqual(T.validate(side.session)[0], 1)

    def fails(self, expect: str, damage, client: bool = True, hidden: bool = False) -> None:
        side = Side(self.root, client, hidden).write()
        damage(side)
        code, said = T.validate(side.session)
        self.assertEqual(code, 1, said)
        self.assertIn(expect, said)

    def test_an_address(self):
        self.fails("holds an address (192...)", lambda s: s.edit_meta(lambda m: m.update(commandLine="game.exe -lr2NetJoin 192.168.0.17:27500")))

    def test_cells_that_this_pc_cannot_know(self):
        def damage(s):
            s.edit("Ticks", lambda r: r.update(ammo_mag="7") if r["participant_id"] == str(HOST) else None)
        self.fails("soldiers that are played elsewhere have values in ammo_mag", damage)

    def test_a_client_that_says_who_stands_on_the_ground(self):
        def damage(s):
            s.edit("Ticks", lambda r: r.update(is_grounded="1") if r["participant_id"] == str(BOT) else None)
        self.fails("whether others stand on the ground", damage)

    def test_a_client_that_decides_what_it_hit(self):
        self.fails("Recoil rows of a client say what was hit", lambda s: s.edit("Recoil", lambda r: r.update(hit_target="1")))

    def test_a_client_that_counts_the_shots_of_others(self):
        self.fails("counts the shots of participant 1", lambda s: s.edit("Summary", lambda r: r.update(shots="5") if r["participant_id"] == "1" else None))

    def test_a_blind_pc_that_names_a_bot(self):
        self.fails("the rows of others tell who they are", lambda s: s.edit("Ticks", lambda r: r.update(archetype="HumanFitted")), hidden=True)

    def test_a_blind_pc_that_names_a_bot_among_the_players(self):
        self.fails("net tells of the others: playedBy", lambda s: s.edit_meta(lambda m: m["net"]["players"][2].update(playedBy="ai")), hidden=True)

    def test_a_blind_pc_that_names_the_weapon_of_a_person(self):
        """A bot of the server has none in the lobby, so the empty place would mark it."""
        self.fails("net tells of the others: sight, weapon",
                   lambda s: s.edit_meta(lambda m: m["net"]["players"][0].update(weapon="MK18", sight="IRON SIGHTS")), hidden=True)

    def test_a_blind_pc_that_names_the_bot_which_took_an_order(self):
        order = {"event_type": "ORDER_CALLED", "actor_id": str(CLIENT), "target_id": "0", "weapon": "FOLLOW ME"}

        def damage(answer):
            return lambda s: s.edit("Events", lambda r: r.update(order, extra=answer) if r["event_type"] == "SHOT" and r["match_time"] == "0.5" else None)

        def fewer_shots(s):         # the row of a shot became the order
            s.edit("Summary", lambda r: r.update(shots=str(len(BULLETS) - 1)) if r["participant_id"] == str(CLIENT) else None)
            header, first, *lines = s.file("Recoil").read_text(encoding="utf-8").splitlines()
            s.file("Recoil").write_bytes(("\r\n".join([header] + lines) + "\r\n").encode())
            s.edit_meta(lambda m: (m["files"].update(Recoil=len(lines)), m["counts"].update(recoilShots=len(lines))))
        side = Side(self.root / "quiet", client=True, hidden=True).write()
        damage("")(side)
        fewer_shots(side)
        code, said = T.validate(side.session)
        self.assertEqual(code, 0, said)
        self.fails("1 ORDER_CALLED rows name the bot that answered", lambda s: (damage(NAMES[BOT])(s), fewer_shots(s)), hidden=True)

    def test_a_blind_pc_that_names_a_bot_among_the_soldiers(self):
        self.fails("actors tells of the others", lambda s: s.edit_meta(lambda m: m["actors"][2].update(tier=2)), hidden=True)

    def test_the_truth_of_a_round_on_a_client(self):
        self.fails("the truth of a round", lambda s: s.edit_meta(lambda m: m["net"].update(study={"round": 1, "truth": "bot"})))

    def test_a_clock_that_does_not_fit(self):
        def damage(s):
            s.edit_meta(lambda m: m["net"]["clock"].update(offsetSeconds=1.0, offsetHighest=1.0))
        self.fails("net.clock says 1.000 s", damage)

    def test_a_folder_of_another_match(self):
        self.fails("the folder of this log is called match_02_client_p2",
                   lambda s: s.edit_meta(lambda m: m["net"].update(matchNumber=2, match=SESSION + "_m02")))

    def test_a_shooter_that_nobody_knows(self):
        self.fails("shooter 9 is not in net.players", lambda s: s.edit("NetShots", lambda r: r.update(shooter_id="9")), client=False)

    def test_settings_that_nobody_knows(self):
        self.fails("is not one of the settings", lambda s: s.edit("NetShots", lambda r: r.update(settings_hash="5")), client=False)

    def test_a_bullet_with_the_number_of_another(self):
        self.fails("have the number of another one", lambda s: s.edit("NetShots", lambda r: r.update(shot_seq="11")))

    def test_a_frame_without_its_connection(self):
        def damage(s):
            header, *lines = s.file("NetFrames").read_text(encoding="utf-8").splitlines()
            s.file("NetFrames").write_bytes(("\r\n".join([header] + lines[:-1]) + "\r\n").encode())
            s.edit_meta(lambda m: m["files"].update(NetFrames=FRAMES - 1))
        self.fails("have no row of the connection", damage)

    def test_the_name_of_a_plain_match(self):
        """Under this name the tools of single matches would take it."""
        def damage(s):
            for kind in ("NetShots", "NetFrames"):
                s.file(kind).unlink()
            s.file("NetMeta").rename(s.dir / f"Meta_{s.tag}.json")
        self.fails("a network match has its metadata in NetMeta_", damage)


class Join(T.TempCase):
    def join(self, *sides, out=None) -> tuple[int, str]:
        said = io.StringIO()
        with contextlib.redirect_stdout(said), contextlib.redirect_stderr(said):
            code = JOIN.main([str(s.session) for s in sides] + (["--out", str(out)] if out else []))
        return code, said.getvalue()

    def pair(self):
        return Side(self.root / "one", client=False).write(), Side(self.root / "two", client=True).write()

    def test_two_halves_fit(self):
        host, client = self.pair()
        out = self.root / "shots.csv"
        code, said = self.join(host, client, out=out)
        self.assertEqual(code, 0, said)
        self.assertIn("4 reported, 4 traced by the server, 3 on somebody for the client, 2 for the server", said)
        self.assertIn("a report travelled median 45.0, 5 to 95 % 45.0 to 45.0 ms", said)
        self.assertRegex(said, r"others  median 0\.\d, 5 to 95 % 0\.\d to 0\.\d cm.*best fit at view_time_s \+0 ms")      # the clocks and the view times put everybody where the server had them
        table = pd.read_csv(out)
        self.assertEqual((len(table), table["found_in"].unique().tolist(), table["server_agrees"].tolist()), (4, ["both"], [1, 1, 0, 1]))

    def test_a_picture_that_is_older_than_it_says(self):
        host, client = self.pair()

        def late(r):
            if r["participant_id"] != str(CLIENT):
                r.update({c: str(v) for c, v in place(int(r["participant_id"]), float(r["real_time_s"]) + OFFSET - BEHIND - 0.024).items()})
        client.edit("Ticks", late)
        code, said = self.join(host, client)
        self.assertEqual(code, 0, said)
        self.assertIn("best fit at view_time_s -24 ms", said)

    def test_a_client_that_never_fired(self):
        host, client = self.pair()
        header = client.file("NetShots").read_text(encoding="utf-8").splitlines()[0]
        client.file("NetShots").write_bytes((header + "\r\n").encode())
        host.edit("NetShots", lambda r: r.update(shooter_id=str(BOT), shooter=NAMES[BOT], shot_seq="") if r["shooter_id"] == str(CLIENT) else None)
        code, said = self.join(host, client)
        self.assertEqual(code, 0, said)
        self.assertIn("0 reported, 0 traced by the server", said)

    def test_a_report_that_was_lost(self):
        host, client = self.pair()
        header, *lines = host.file("NetShots").read_text(encoding="utf-8").splitlines()
        host.file("NetShots").write_bytes(("\r\n".join([header] + lines[1:]) + "\r\n").encode())
        code, said = self.join(host, client)
        self.assertEqual(code, 0, said)
        self.assertIn("4 reported, 3 traced by the server", said)

    def test_a_report_of_a_player_who_was_dead_on_the_server(self):
        host, client = self.pair()
        filled = ("match_id", "match_time", "server_time_s", "frame", "shooter_id", "shooter", "kind", "shot_seq", "lag_ms", "incoming_delay_ms",
                  "settings_hash", "count", "session_id", "run_id", "match_index", "condition_tag")

        def dead(r):
            if r["shot_seq"] == "13":
                r.update({c: "" for c in r if c not in filled}, rule="dead")
        host.edit("NetShots", dead)
        code, said = T.validate(host.session)
        self.assertEqual(code, 0, said)
        out = self.root / "shots.csv"
        code, said = self.join(host, client, out=out)
        self.assertEqual(code, 0, said)
        self.assertIn("4 reported, 3 traced by the server, 2 on somebody for the client, 2 for the server, 1 came when the player was dead on the server", said)
        self.assertEqual(pd.read_csv(out)["server_rule"].tolist(), ["Applied", "Applied", "dead", "Applied"])

    def test_halves_that_contradict_each_other(self):
        host, client = self.pair()
        client.edit("NetShots", lambda r: r.update(view_time_s=str(float(r["view_time_s"]) + 0.5)))
        code, said = self.join(host, client)
        self.assertEqual(code, 1, said)
        self.assertIn("4 of 4 bullets of client_p2 have another view time", said)

    def test_another_match_and_a_missing_half(self):
        host, client = self.pair()
        client.edit_meta(lambda m: m["net"].update(matchSeed=78))
        code, said = self.join(host, client)
        self.assertEqual(code, 1, said)
        self.assertIn("matchSeed is 77 on the server and 78 on client_p2", said)
        code, said = self.join(client)
        self.assertEqual(code, 1, said)
        self.assertIn("no log of the server", said)


if __name__ == "__main__":
    unittest.main()
