"""Tests of the telemetry loader, the trigger presses, the new-recording pickup, the validator, the pose reader and the
flags of the bench script, on small made-up matches written to a temp folder. No game data is read or written.

    py -3 -m unittest discover -s Tools/tests
"""
from __future__ import annotations

import contextlib
import io
import json
import re
import shutil
import struct
import sys
import tempfile
import unittest
import zlib
from pathlib import Path
from unittest import mock

import numpy as np
import pandas as pd

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))

import telemetry_schema as TS                 # noqa: E402
import validate_telemetry_schema as VAL       # noqa: E402
from hli3 import data as D                    # noqa: E402
from hli3 import features as F                # noqa: E402
from hli3 import presses as PR                # noqa: E402

RUNTIME = TOOLS.parent / "Assets" / "LR2" / "Runtime"
RECORDER = RUNTIME / "World" / "ExperimentTelemetryRecorder.Save.cs"
TAG = "0_P_abcd_m01"
DT, FRAME0, FRAMES = 0.01, 100, 200
HUMAN, BOT = 1, 2
SHOT_FRAMES = (150, 200, 210, 220, 230)       # one tap, then a spray of four
HIT_FRAMES = (200, 230)                        # the last of them kills the bot
DEATH_FRAME = 230


# ---------------------------------------------------------------------------------------------------- writing a match

def when(frame: int) -> float:
    return round((frame - FRAME0) * DT, 5)


def write_csv(path: Path, header: list, rows: list) -> None:
    def text(v):
        if v is None or (isinstance(v, float) and np.isnan(v)):
            return ""
        return str(v)
    lines = [",".join(header)] + [",".join(text(r.get(c)) for c in header) for r in rows]
    path.write_bytes(("\r\n".join(lines) + "\r\n").encode("utf-8"))


def base(header: list, **values) -> dict:
    row = {c: 0 for c in header}
    if "session_id" in header:
        row.update(session_id=0, run_id="abcd", condition_tag="test")
    row.update(values)
    return row


def tick_rows(version: int) -> list:
    header = TS.headers("Ticks", version)
    rows = []
    for frame in range(FRAME0, FRAME0 + FRAMES):
        for aid in (HUMAN, BOT):
            human = aid == HUMAN
            alive = human or frame < DEATH_FRAME
            row = base(header, match_time=when(frame), participant_id=aid, display_name="P" if human else "Bot",
                       is_human=int(human), archetype="Human" if human else "HumanFitted", team="Alpha" if human else "Bravo",
                       alive=int(alive), weapon="MK18", optic="Iron", hp=100 if alive else 0, ammo_mag=30,
                       nearest_enemy_dist=10 if alive else -1, near_cover_dist=2 if alive else -1, crosshair_ray_dist=20 if alive else -1, bot_goal="",
                       bot_order="", bot_planned_action="", llm_mode="")
            if version >= 7:
                row.update(frame=frame, real_time_s=when(frame), crosshair_zone="", scope_fov_deg="",
                           mouse_dx_counts=(3 if frame % 2 else -1) if human else "", mouse_dy_counts=1 if human else "",
                           look_deg_per_count=0.02 if human else "")
            firing = human and (150 <= frame <= 152 or 200 <= frame <= 239)
            row.update(is_firing=int(firing), is_aiming=int(human and frame >= 190))
            rows.append(row)
    return rows


def event(header: list, frame: int, kind: str, actor=0, target=0, weapon="", extra="", damage=0, dist=0, err=0) -> dict:
    return base(header, match_time=when(frame), event_type=kind, actor_id=actor, target_id=target, weapon=weapon,
                extra=extra, damage=damage, dist_m=dist, err_deg=err, zone="UpperTorso", frame=frame, real_time_s=when(frame))


def event_rows(version: int) -> list:
    h = TS.headers("Events", version)
    rows = []
    for frame in SHOT_FRAMES:
        hit = frame in HIT_FRAMES
        if hit:                                           # the game raises the hit before the shot, in one frame
            kill = frame == DEATH_FRAME
            words = ("lethal;" if kill else "") + "arm=0.0;pen=0;type=Bullet;gun=MK18"
            rows.append(event(h, frame, "HIT", HUMAN, BOT, "MK18", words, 34, 10))
        extra = "loud;end=0.00;0.00;0.00;tv=1"
        rows.append(event(h, frame, "SHOT", HUMAN, BOT, "MK18", extra + (";hit=2" if hit else ""), 0, 10))
        if frame == DEATH_FRAME:
            rows.append(event(h, frame, "KILL", HUMAN, BOT, "MK18", ";wb=0;type=Bullet"))
            rows.append(event(h, frame, "DEATH", BOT, HUMAN, "MK18", ";wb=0;type=Bullet"))
    return rows


def recoil_rows(version: int) -> list:
    h = TS.headers("Recoil", version)
    rows = []
    for i, frame in enumerate(SHOT_FRAMES):
        rows.append(base(h, actor_id=HUMAN, is_human=1, archetype="Human", burst_id=1 if i == 0 else 2,
                         shot_idx=1 if i == 0 else i, weapon="MK18", hit_target=int(frame in HIT_FRAMES),
                         match_time=when(frame), dist_m=10, post_closed_by="time", optic="Iron", hit_zone=""))
    return rows


def summary_rows(version: int) -> list:
    h = TS.headers("Summary", version)
    return [base(h, participant_id=HUMAN, display_name="P", is_human=1, archetype="Human", team="Alpha", kills=1,
                 deaths=0, shots=5, hits=2, log_category="Skirmish"),
            base(h, participant_id=BOT, display_name="Bot", is_human=0, archetype="HumanFitted", team="Bravo", kills=0,
                 deaths=1, shots=0, hits=0, log_category="Skirmish")]


def input_rows() -> list:
    return [base(TS.INPUT_HEADERS, match_time=when(f), real_time_s=when(f), frame=f, alive=1,
                 mouse_dx_counts=3 if f % 2 else -1, mouse_dy_counts=1) for f in range(FRAME0, FRAME0 + FRAMES)]


def key_rows() -> list:
    def key(action, t, down, control="/Mouse/leftButton"):
        return base(TS.KEYS_HEADERS, real_time_s=t, match_time=t, frame=FRAME0 + int(round(t / DT)), action=action,
                    control=control, down=down)
    return [key("MoveUp", 0.10, 1, "/Keyboard/w"), key("Fire", 0.50, 1), key("Fire", 0.535, 0),
            key("NextWeapon", 0.60, 1, "scroll"), key("Fire", 1.00, 1), key("MoveUp", 1.10, 0, "/Keyboard/w"),
            key("Fire", 1.34, 0)]


def mouse_rows() -> list:
    rows = []
    for f in range(FRAME0, FRAME0 + FRAMES):
        dx = 3 if f % 2 else -1
        for part in (dx - 1, 1):                              # two reports in one frame
            rows.append({"real_time_s": when(f), "frame": f, "dx_counts": part, "dy_counts": 0.5, "buttons": 0})
    return rows


def write_pose(path: Path, ticks_name: str, shift: float = 0.0) -> int:
    """A minimal LR2P version 2 file: one chunk per soldier, 17 words a sample, the first of them the match time."""
    head = json.dumps({"ticksFile": ticks_name}).encode()
    out = struct.pack("<IH", 0x5032524C, 2) + struct.pack("<i", len(head)) + head
    total = 0
    for aid in (HUMAN, BOT):
        t = np.array([when(f) + shift for f in range(FRAME0, FRAME0 + FRAMES, 2)], np.float32)
        u = np.zeros((len(t), 17), np.uint32)
        u[:, 0] = t.view(np.uint32)
        diff = np.zeros_like(u, dtype=np.int64)
        diff[1:] = (u[1:].astype(np.int64) - u[:-1].astype(np.int64) + 2 ** 31) % 2 ** 32 - 2 ** 31
        stored = (((diff << 1) ^ (diff >> 31)) & 0xFFFFFFFF).astype(np.uint32)
        stored[0] = u[0]
        planes = np.stack([(stored >> (8 * b)).astype(np.uint8) for b in range(4)], axis=0)   # byte x frame x word
        raw = planes.transpose(2, 0, 1).tobytes()                                               # word x byte x frame
        packer = zlib.compressobj(6, zlib.DEFLATED, -15)
        data = packer.compress(raw) + packer.flush()
        out += bytes([2]) + struct.pack("<ii", aid, 0)
        out += struct.pack("<iiffiiI", len(t), 17, float(t[0]), float(t[-1]), len(raw), len(data), zlib.crc32(raw)) + data
        total += len(t)
    path.write_bytes(out + bytes([255]))
    return total


def meta_of(version: int, files: dict, counts: dict) -> dict:
    meta = {"schemaVersion": version, "logCategory": "Skirmish", "debugHudSettings": {}, "scene": "LR2_Test",
            "durationSeconds": 2.0, "sampleHz": 0, "measuredSampleHz": 100.0, "counts": counts,
            "ticksFile": f"Ticks_{TAG}.csv", "buildVersion": "1", "unityVersion": "u", "graphics": {}, "gunplayFlags": {}}
    if version >= 7:
        meta.update(completed=True, endReason="score_limit", startedUtc="2026-12-21T10:00:00.000Z", files=files,
                    build={"stamped": True, "commit": "abcdef1234", "dirty": False}, saveErrors=[],
                    commandLine="game.exe", poseFile=f"Pose_{TAG}.lr2p")
    return meta


def make_match(root: Path, version: int = 7, name: str = "adhoc_20261221_100000_P_abcd") -> Path:
    """Skirmish/<sitting>/match_01_adhoc with the files of one match, and the sitting's session files."""
    sitting = root / "Skirmish" / name
    md = sitting / "match_01_adhoc"
    md.mkdir(parents=True)
    tables = {"Ticks": tick_rows(version), "Events": event_rows(version), "Flicks": [], "Recoil": recoil_rows(version),
              "Summary": summary_rows(version)}
    if version >= 7:
        tables.update(Input=input_rows(), Keys=key_rows(), Mouse=mouse_rows())
    for kind, rows in tables.items():
        write_csv(md / f"{kind}_{TAG}.csv", TS.headers(kind, version), rows)
    files = {k: len(v) for k, v in tables.items()}
    if version >= 7:
        files["Pose"] = write_pose(md / f"Pose_{TAG}.lr2p", f"Ticks_{TAG}.csv")
    counts = {"ticks": files["Ticks"], "events": files["Events"], "flicks": 0, "recoilShots": files["Recoil"], "targetTicks": 0}
    (md / f"Meta_{TAG}.json").write_text(json.dumps(meta_of(version, files, counts)), encoding="utf-8")
    write_csv(sitting / "SessionInfo_0_P.csv", ["key", "value"], [{"key": "a", "value": "b"}])
    write_csv(sitting / "SessionLog_0_P.csv", VAL.SESSION_LOG_HEADERS, [])
    return md


def edit_rows(md: Path, kind: str, change) -> None:
    path = md / f"{kind}_{TAG}.csv"
    lines = path.read_text(encoding="utf-8").splitlines()
    header = lines[0].split(",")
    rows = [dict(zip(header, line.split(","))) for line in lines[1:]]
    rows = change(rows) or rows
    write_csv(path, header, rows)


def edit_meta(md: Path, **values) -> None:
    path = md / f"Meta_{TAG}.json"
    meta = json.loads(path.read_text(encoding="utf-8"))
    meta.update(values)
    path.write_text(json.dumps(meta), encoding="utf-8")


def validate(path: Path) -> tuple[int, str]:
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = VAL.main([str(path)])
    return code, out.getvalue() + err.getvalue()


class TempCase(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="lr2tel_"))
        self.addCleanup(shutil.rmtree, self.root, True)


# ---------------------------------------------------------------------------------------------------- tests

class Headers(unittest.TestCase):
    def test_columns_grow_and_keep_their_place(self):
        v5, v6, v7 = (TS.headers("Ticks", v) for v in (5, 6, 7))
        self.assertEqual((len(v5), len(v6), len(v7)), (71, 91, 120))
        self.assertEqual(v6[:71], v5)
        self.assertEqual(v7[:91], v6)
        self.assertIsNone(TS.headers("Input", 6))

    @unittest.skipUnless(RECORDER.is_file(), "recorder source not here")
    def test_headers_match_the_recorder(self):
        source = RECORDER.read_text(encoding="utf-8-sig")
        for kind in ("Ticks", "Events", "Flicks", "Recoil", "Targets", "Input", "Keys", "Mouse", "Summary"):
            found = re.search(r'const string %sHeader\s*=\s*((?:"[^"]*"\s*\+?\s*)+);' % kind, source)
            self.assertIsNotNone(found, kind)
            written = "".join(re.findall(r'"([^"]*)"', found.group(1))).split(",")
            self.assertEqual(written, TS.headers(kind, TS.CURRENT_SCHEMA), kind)


class Loader(TempCase):
    def test_schema7_is_read_as_written(self):
        md = make_match(self.root)
        m = TS.load_match(md)
        self.assertEqual((m["schema"], m["gate"], m["notes"]), (7, "settings_fov", []))
        self.assertEqual(int(m["recoil"]["hit_target"].sum()), 2)
        self.assertTrue(m["ticks"].loc[m["ticks"]["participant_id"].astype(int) == BOT, "mouse_dx_counts"].isna().all())
        self.assertEqual(len(TS.load_input(md)), FRAMES)
        self.assertEqual(len(TS.load_keys(md)), 7)
        self.assertEqual(len(TS.load_mouse(md)), 2 * FRAMES)

    def test_a_named_file_that_is_missing_is_an_error(self):
        md = make_match(self.root)
        (md / f"Keys_{TAG}.csv").unlink()
        with self.assertRaises(FileNotFoundError):
            TS.load_keys(md)

    def test_unfinished_matches_are_left_out_unless_asked(self):
        md = make_match(self.root)
        edit_meta(md, completed=False)
        with self.assertRaises(TS.UnfinishedMatch):
            TS.load_match(md)
        self.assertEqual(TS.load_match(md, include_unfinished=True)["schema"], 7)
        edit_meta(md, completed=True)
        moved = md.rename(md.with_name(md.name + "_unfinished"))
        with self.assertRaises(TS.UnfinishedMatch):
            TS.load_match(moved)

    def test_cache_tag_follows_the_ticks_file(self):
        md = make_match(self.root)
        first = TS.cache_tag(md)
        self.assertEqual(first, TS.cache_tag(md))
        with (md / f"Ticks_{TAG}.csv").open("ab") as f:
            f.write(b"\r\n")
        self.assertNotEqual(first, TS.cache_tag(md))

    def test_schema6_gets_the_schema7_meaning_back(self):
        md = make_match(self.root, version=6)

        def ticks(rows):
            for r in rows:
                if r["participant_id"] != str(HUMAN):
                    continue
                # aim was 2 deg right of the view and 1 deg below it; errors were measured from the aim
                r.update(target_id=str(BOT), sight_off_yaw_deg="2", sight_off_pitch_deg="1", err_yaw_deg="5", err_pitch_deg="3",
                         recoil_dx="0.1", flinch_dx="0.05", recoil_pat_dy="-0.5", flinch_dy="0")
                r.update(recoil_dy="-0.5", raw_look_dy="0.25")
            for r in rows:
                if r["participant_id"] == str(BOT) and r["alive"] == "0":
                    r.update(is_firing="1", move_x="1", has_visible_enemy="1", nearest_enemy_dist="7")
        edit_rows(md, "Ticks", ticks)
        edit_rows(md, "Recoil", lambda rows: [r.update(hit_target="0") for r in rows] and None)
        m = TS.load_match(md)
        self.assertEqual(m["gate"], "live_fov")
        t = m["ticks"]
        mine = t[t["participant_id"].astype(int) == HUMAN].iloc[0]
        self.assertAlmostEqual(mine["err_yaw_deg"], 3.0)      # aim - target = 5, aim - view = 2: view - target = 3
        self.assertAlmostEqual(mine["err_pitch_deg"], 4.0)    # target - aim = 3, aim - view = 1: target - view = 4
        self.assertAlmostEqual(mine["recoil_dx"], 0.15)
        dead = t[t["alive"] == 0]
        self.assertEqual((dead["is_firing"].sum(), dead["has_visible_enemy"].sum()), (0, 0))
        self.assertTrue((dead["nearest_enemy_dist"] == -1).all())
        rc = m["recoil"]
        self.assertEqual(rc["hit_target"].astype(int).tolist(), [0, 1, 0, 0, 1])
        self.assertEqual(float(rc["raw_pulldown_pitch"].iloc[1]), 0.0)      # first shot of a burst
        self.assertAlmostEqual(float(rc["raw_pulldown_pitch"].iloc[2]), 10 * 0.25)    # the 10 frames between two shots

    def test_schema5_hit_flags_come_from_the_events(self):
        md = make_match(self.root, version=5)
        edit_rows(md, "Recoil", lambda rows: [r.update(hit_target=str(v)) for r, v in zip(rows, (1, 0, 0, 1, 0))] and None)
        m = TS.load_match(md)
        self.assertEqual(m["recoil"]["hit_target"].astype(int).tolist(), [0, 1, 0, 0, 1])
        self.assertEqual(m["gate"], "settings_fov")


class Presses(TempCase):
    def tables(self):
        md = make_match(self.root)
        m = TS.load_match(md)
        ticks = m["ticks"][m["ticks"]["participant_id"].astype(int) == HUMAN]
        return ticks, m["events"][m["events"]["event_type"] == "SHOT"], TS.load_keys(md)

    def test_keys_give_the_exact_hold_and_the_ticks_whole_samples(self):
        t, shots, keys = self.tables()
        keyed = PR.press_table_keys(t, shots, keys)
        np.testing.assert_allclose(keyed["hold"], [0.035, 0.34], atol=1e-6)
        self.assertEqual(keyed["shots"].tolist(), [1, 4])
        self.assertAlmostEqual(keyed["gap"].iloc[1], 1.00 - 0.535, places=6)
        self.assertEqual(keyed["ads"].tolist(), [False, True])
        framed = PR.press_table_frames(t, shots)
        self.assertEqual(framed["shots"].tolist(), [1, 4])
        np.testing.assert_allclose(framed["hold"], [0.03, 0.40], atol=1e-6)
        self.assertIsNone(PR.press_table_keys(t, shots, keys[keys["action"] != "Fire"]))

    def test_a_pause_inside_a_press_is_not_held_time(self):
        t, shots, keys = self.tables()
        keys.loc[keys.index[-1], "real_time_s"] = 31.34        # 30 s of pause before the release
        self.assertAlmostEqual(PR.press_table_keys(t, shots, keys)["hold"].iloc[1], 0.34, places=6)

    def test_the_features_take_everybodys_presses_from_the_ticks(self):
        """The Fire key is finer than a frame: a person measured by it could be told from a bot by the clock alone."""
        md = make_match(self.root)
        edit_rows(md, "Ticks", lambda rows: [r | {"is_firing": 1} if int(r["participant_id"]) == BOT and int(r["frame"]) in
                                             (200, 201) else r for r in rows])
        edit_rows(md, "Events", lambda rows: rows + [event(TS.headers("Events", 7), 201, "SHOT", BOT, HUMAN, "MK18", "", 0, 10)])
        got = {}

        def take(*args, pr=None, pr_keys=None):
            got[args[6]] = (pr, pr_keys)
            return {}
        meta = json.loads((md / f"Meta_{TAG}.json").read_text(encoding="utf-8"))
        m = D.Match("made_up", "human_session", 1, md, meta=meta, meta_file=md / f"Meta_{TAG}.json", schema=7)
        with mock.patch.object(D, "CACHE", self.root / "cache"), mock.patch.object(F, "segment_features", take), \
                mock.patch.object(F, "HZ", 0.01):              # so that two seconds are long enough to judge
            F.extract_match(m)
        person, keyed = got[HUMAN]
        np.testing.assert_allclose(person["hold"], [0.03, 0.40], atol=1e-6)
        np.testing.assert_allclose(keyed["hold"], [0.035, 0.34], atol=1e-6)
        bot, none = got[BOT]
        np.testing.assert_allclose(bot["hold"], [0.02], atol=1e-6)
        self.assertIsNone(none)


class NewRecordings(TempCase):
    def pickup(self):
        keep = (D.BUILD_LOGS, D.NEW_HUMAN_MIN_ALIVE_S)
        D.BUILD_LOGS, D.NEW_HUMAN_MIN_ALIVE_S = self.root / "Experiments", 1.0
        D.BUILD_LOGS.mkdir(exist_ok=True)
        D._scan_new.cache_clear()
        out = io.StringIO()
        try:
            with contextlib.redirect_stdout(out):
                found = D.new_human_matches()
        finally:
            D.BUILD_LOGS, D.NEW_HUMAN_MIN_ALIVE_S = keep
            D._scan_new.cache_clear()
        return found, out.getvalue()

    def test_a_finished_match_is_taken_and_a_quit_one_is_named(self):
        make_match(self.root)
        other = make_match(self.root, name="adhoc_20261221_110000_P_efgh")
        other.rename(other.with_name(other.name + "_unfinished"))
        found, said = self.pickup()
        self.assertEqual(len(found), 1, said)
        self.assertEqual((found[0].schema, found[0].source), (7, "new1221"))
        self.assertIn("1 taken, 1 left out", said)
        self.assertIn("_unfinished", said)

    def test_a_scripted_run_is_not_a_human_recording(self):
        md = make_match(self.root)
        edit_meta(md, commandLine="game.exe -lr2AimBench")
        found, said = self.pickup()
        self.assertEqual(found, [], said)
        self.assertIn("scripted run", said)


class Validator(TempCase):
    def test_a_good_match_passes_and_prints_its_numbers(self):
        md = make_match(self.root)
        code, said = validate(md.parent)
        self.assertEqual(code, 0, said)
        for part in ("schema 7", "ticks 400", "shots 5 gun-hits 2 shots-hit 2", "kills 1/1 deaths 1/1", "poses 200",
                     "build abcdef12"):
            self.assertIn(part, said)

    def test_a_hand_that_never_moved_passes_with_header_only_files(self):
        md = make_match(self.root)
        edit_rows(md, "Keys", lambda rows: [])
        write_csv(md / f"Keys_{TAG}.csv", TS.KEYS_HEADERS, [])
        write_csv(md / f"Mouse_{TAG}.csv", TS.MOUSE_HEADERS, [])
        for kind in ("Input", "Ticks"):
            edit_rows(md, kind, lambda rows: [r.update(mouse_dx_counts="0", mouse_dy_counts="0")
                                              for r in rows if r["mouse_dx_counts"]] and None)
        meta = json.loads((md / f"Meta_{TAG}.json").read_text(encoding="utf-8"))
        edit_meta(md, files={**meta["files"], "Keys": 0, "Mouse": 0})
        code, said = validate(md.parent)
        self.assertEqual(code, 0, said)
        self.assertEqual((len(TS.load_keys(md)), len(TS.load_mouse(md))), (0, 0))

    def test_a_match_with_a_pause_passes(self):
        """In a pause the frames and the Input file go on, the clock and the other files stand still."""
        md = make_match(self.root)
        last, frames = 160, 40                                 # the last frame played before the pause, and its length

        def later(rows):
            for r in rows:
                if int(r["frame"]) > last:
                    r.update(frame=int(r["frame"]) + frames, real_time_s=round(float(r["real_time_s"]) + frames * DT, 5))

        def with_pause(rows):
            later(rows)
            row = next(r for r in rows if int(r["frame"]) == last)
            still = [row | {"frame": last + k, "real_time_s": round(when(last) + k * DT, 5), "time_scale": 0, "mouse_dx_counts": 0,
                            "mouse_dy_counts": 0} for k in range(1, frames + 1)]
            return sorted(rows + still, key=lambda r: int(r["frame"]))

        def with_events(rows):
            later(rows)
            h = TS.headers("Events", 7)
            marks = [event(h, last, "PAUSE") | {"frame": last + 1},
                     event(h, last + 1, "RESUME", damage=frames * DT) | {"frame": last + frames + 1}]
            return sorted(rows + marks, key=lambda r: int(r["frame"]))
        for kind in ("Ticks", "Keys", "Mouse"):
            edit_rows(md, kind, later)
        edit_rows(md, "Input", with_pause)
        edit_rows(md, "Events", with_events)
        meta = json.loads((md / f"Meta_{TAG}.json").read_text(encoding="utf-8"))
        edit_meta(md, files={**meta["files"], "Input": FRAMES + frames, "Events": meta["files"]["Events"] + 2},
                  counts={**meta["counts"], "events": meta["counts"]["events"] + 2}, pauseCount=1, pausedSeconds=frames * DT)
        code, said = validate(md.parent)
        self.assertEqual(code, 0, said)
        self.assertIn(f"input {FRAMES + frames} (tick frames missing 0)", said)

    def fails(self, expect: str, damage) -> None:
        md = make_match(self.root)
        damage(md)
        code, said = validate(md.parent)
        self.assertEqual(code, 1, said)
        self.assertIn(expect, said)

    def test_missing_file_named_by_meta(self):
        self.fails("Meta names it", lambda md: (md / f"Keys_{TAG}.csv").unlink())

    def test_missing_pose(self):
        self.fails("Meta names it", lambda md: (md / f"Pose_{TAG}.lr2p").unlink())

    def test_match_without_meta(self):
        self.fails("missing Meta_*.json", lambda md: (md / f"Meta_{TAG}.json").unlink())

    def test_quoted_field(self):
        self.fails("quote characters", lambda md: edit_rows(md, "Events", lambda rows: rows[0].update(weapon='"MK18"')))

    def test_dead_row_with_input(self):
        def damage(md):
            edit_rows(md, "Ticks", lambda rows: rows[-1].update(move_x="1"))
        self.fails("rows of dead soldiers have move_x", damage)

    def test_repeated_row(self):
        def damage(md):
            edit_rows(md, "Ticks", lambda rows: rows + [rows[-1]])
        self.fails("repeat a participant and frame", damage)

    def test_time_going_back(self):
        def damage(md):
            edit_rows(md, "Ticks", lambda rows: rows[10].update(match_time="1.9"))
        self.fails("goes back", damage)

    def test_kills_that_do_not_add_up(self):
        def damage(md):
            edit_rows(md, "Summary", lambda rows: rows[0].update(kills="3"))
        self.fails("kills in the Summary", damage)

    def test_hit_without_a_shot(self):
        def damage(md):
            edit_rows(md, "Events", lambda rows: rows[1].update(frame="199"))
        self.fails("no SHOT of the same actor and frame", damage)

    def test_hit_flags_that_do_not_match(self):
        def damage(md):
            edit_rows(md, "Recoil", lambda rows: rows[0].update(hit_target="1"))
        self.fails("have hit_target", damage)

    def test_input_with_a_frame_left_out(self):
        def damage(md):
            edit_rows(md, "Input", lambda rows: rows[:50] + rows[51:])
        self.fails("Ticks frames have no Input row", damage)

    def test_two_presses_in_a_row(self):
        def damage(md):
            edit_rows(md, "Keys", lambda rows: rows[2].update(down="1"))
        self.fails("do not alternate", damage)

    def test_mouse_that_does_not_add_up(self):
        def damage(md):
            edit_rows(md, "Mouse", lambda rows: rows[0].update(dx_counts="50"))
        self.fails("in Mouse and", damage)

    def test_pose_times_off_the_ticks(self):
        self.fails("pose times are Tick times", lambda md: write_pose(md / f"Pose_{TAG}.lr2p", f"Ticks_{TAG}.csv", 0.004))

    def test_no_build_stamp(self):
        self.fails("no build stamp", lambda md: edit_meta(md, build={}))

    def test_row_count_that_differs_from_meta(self):
        def damage(md):
            edit_rows(md, "Events", lambda rows: rows[:-1])
        self.fails("Meta.files says", damage)

    def test_leftover_part_file(self):
        self.fails("never finished", lambda md: (md / f"Input_{TAG}.csv.part").write_bytes(b"x"))


class PoseReader(TempCase):
    """lr2p_read.py --ticks: two runs of one bench write the same file names, so the name alone proves nothing."""

    def read(self, md: Path) -> tuple[int, str, dict]:
        said, report = io.StringIO(), self.root / "report.json"
        args = ["lr2p_read.py", str(md / f"Pose_{TAG}.lr2p"), "--ticks", str(md / f"Ticks_{TAG}.csv"), "--json", str(report)]
        code = 0
        with mock.patch.object(sys, "argv", args), contextlib.redirect_stdout(said), contextlib.redirect_stderr(said):
            try:
                VAL.lr2p_read.main()
            except SystemExit as stop:
                code = stop.code
        return code, said.getvalue(), json.loads(report.read_text(encoding="utf-8"))

    def test_the_ticks_of_the_same_match_pass(self):
        code, said, report = self.read(make_match(self.root))
        self.assertEqual(code, 0, said)
        self.assertEqual(report["ticks_root_pos_err_m"]["p95"], 0)
        self.assertNotIn("ticks_problem", report)

    def test_the_ticks_of_another_match_fail(self):
        md = make_match(self.root)
        edit_rows(md, "Ticks", lambda rows: [r | {"pos_x": "0.2"} for r in rows])
        code, said, report = self.read(md)
        self.assertEqual(code, 1, said)
        self.assertIn("another match", report["ticks_problem"])

    def test_ticks_without_a_common_time_fail(self):
        md = make_match(self.root)
        write_pose(md / f"Pose_{TAG}.lr2p", f"Ticks_{TAG}.csv", 100.0)
        code, said, report = self.read(md)
        self.assertEqual(code, 1, said)
        self.assertIn("no pose has a tick at its time", report["ticks_problem"])

    def test_a_table_without_positions_fails(self):
        md = make_match(self.root)
        (md / f"Ticks_{TAG}.csv").write_bytes((md / f"Events_{TAG}.csv").read_bytes())
        code, said, report = self.read(md)
        self.assertEqual(code, 1, said)
        self.assertIn("not recognised", report["ticks_problem"])


class BenchScript(unittest.TestCase):
    def test_the_game_knows_every_gunplay_flag_of_the_bench(self):
        """A flag with a slip of the pen is no error in the game: the bench would silently play by other rules than a person."""
        script = (TOOLS / "run_hli3_iteration.ps1").read_text(encoding="utf-8")
        start = script.index("$gunplayFlags = if")
        flags = set(re.findall(r"-lr2\w+", script[start:script.index("\n}", start)]))
        self.assertLessEqual({"-lr2LiveSenses", "-lr2CoverWear", "-lr2Breach"}, flags)
        code = "".join(p.read_text(encoding="utf-8", errors="replace") for p in RUNTIME.rglob("*.cs"))
        self.assertEqual([f for f in sorted(flags) if f'"{f}"' not in code], [])
        # what the script refuses an older copy of the player by: the name under which Meta gives the switch
        asked = re.findall(r"gunplayFlags\.switches\.'([\w.]+)'", script)
        self.assertEqual(asked, ["BotPerception.LiveSenses"])
        self.assertIn(f'"{asked[0]}"', code)


if __name__ == "__main__":
    unittest.main()
