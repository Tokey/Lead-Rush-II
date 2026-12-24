"""Tests of the script that compares the broken walls of the PCs of a network match: the lines it reads against the game's code, and
made-up logs that agree, that differ, and that have nothing in common.

    py -3 -m unittest discover -s Tools/tests
"""
from __future__ import annotations

import contextlib
import io
import re
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
import compare_net_walls as C              # noqa: E402

NET_WORLD = ROOT / "Assets" / "LR2" / "Runtime" / "World" / "NetWorld.cs"


def wall(match: int, check: int, name: str, cells: int, mark: str = "0") -> str:
    ident = {"North": "0000aaaa", "South": "0000bbbb"}[name]
    return f"[LR2] B329 net wall: match {match} check {check} id {ident} cells {cells} hash {mark * 8} Structures#0/{name} wall#3\n"


def check(match: int, number: int, message: int, walls: int, cells: int, mark: str, things: int = 0, who: str = "server") -> str:
    return (f"[LR2] B329 net walls check: match {match} check {number} messages {message} walls {walls} cells {cells} hash {mark * 8} "
            f"things {things} 0000000{things} ({who})\nUnityEngine.Debug:Log (object)\n\n")


SERVER = ("something else\n"
          + wall(2, 1, "North", 40, "1") + check(2, 1, 5, 1, 40, "1")
          + wall(2, 2, "North", 90, "2") + wall(2, 2, "South", 12, "3") + check(2, 2, 9, 2, 102, "4", 1)
          + wall(2, 3, "South", 30, "5") + check(2, 3, 14, 2, 120, "6", 2))


class CompareNetWalls(unittest.TestCase):
    def run_on(self, **texts: str) -> tuple[int, str]:
        with tempfile.TemporaryDirectory() as folder:
            paths = []
            for name, text in texts.items():
                paths.append(str(Path(folder) / f"{name}.log"))
                Path(paths[-1]).write_text(text, encoding="utf-8")
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                code = C.main(paths)
        return code, out.getvalue()

    def test_lines_of_the_game(self):
        code = NET_WORLD.read_text(encoding="utf-8")
        for start, pattern in (("[LR2] B329 net walls check: ", C.CHECK), ("[LR2] B329 net wall: ", C.WALL)):
            text = re.search(re.escape('$"' + start) + r'[^"]*"', code)
            self.assertIsNotNone(text, start)
            line = text[0][2:-1].replace("{who}", "server")
            line = re.sub(r"\{[^{}]*:x8\}", "0a1b2c3d", line)
            line = re.sub(r"\{WallBreach[^{}]*\}", "Structures#0/A wall#1", line)
            line = re.sub(r"\{[^{}]*\}", "7", line)
            self.assertIsNotNone(pattern.fullmatch(line), line)
        errors = [t for t in re.findall(r'Debug\.LogError\((?:System\.FormattableString\.Invariant\()?\$?"([^"]*)"', code) if "net walls:" in t]
        self.assertGreater(len(errors), 4)
        for text in errors:
            self.assertIsNotNone(C.TROUBLE.search(text), text)

    def test_the_same(self):
        code, out = self.run_on(client=SERVER.replace("(server)", "(client)"), server=SERVER)
        self.assertEqual(0, code, out)
        self.assertIn("server.log: the server, 3 checks", out)
        self.assertIn("client.log: compared at 3 of the 3 checks", out)

    def test_a_check_left_out_and_a_late_joiner(self):
        # the client had a wall on its way down at check 2; its lines for that time come with check 3
        client = (wall(2, 1, "North", 40, "1") + check(2, 1, 5, 1, 40, "1", 0, "client")
                  + wall(2, 3, "North", 90, "2") + wall(2, 3, "South", 30, "5") + check(2, 3, 14, 2, 120, "6", 2, "client"))
        late = wall(2, 3, "North", 90, "2") + wall(2, 3, "South", 30, "5") + check(2, 3, 14, 2, 120, "6", 2, "client")
        code, out = self.run_on(server=SERVER, client=client, late=late)
        self.assertEqual(0, code, out)
        self.assertIn("client.log: compared at 2 of the 3 checks", out)
        self.assertIn("late.log: compared at 1 of the 3 checks", out)

    def test_a_wall_differs(self):
        client = (wall(2, 1, "North", 40, "1") + check(2, 1, 5, 1, 40, "1", 0, "client")
                  + wall(2, 2, "North", 88, "7") + wall(2, 2, "South", 12, "3") + check(2, 2, 9, 2, 100, "8", 1, "client"))
        code, out = self.run_on(server=SERVER, client=client)
        self.assertEqual(1, code, out)
        self.assertIn("NOT THE SAME at match 2 check 2", out)
        self.assertIn("wall 0000aaaa: 90 cells gone on the server", out)
        self.assertIn("North wall#3", out)
        self.assertNotIn("0000bbbb", out)

    def test_a_wall_only_one_pc_has(self):
        client = wall(2, 1, "South", 40, "1") + check(2, 1, 5, 1, 40, "1", 0, "client").replace("11111111", "99999999")
        code, out = self.run_on(server=SERVER, client=client)
        self.assertEqual(1, code, out)
        self.assertIn("wall 0000aaaa: 40 cells gone on the server (11111111), 0 here (whole)", out)
        self.assertIn("wall 0000bbbb: 0 cells gone on the server (whole), 40 here", out)

    def test_another_thing_differs(self):
        client = SERVER.replace("(server)", "(client)").replace("things 2 00000002", "things 1 00000001")
        code, out = self.run_on(server=SERVER, client=client)
        self.assertEqual(1, code, out)
        self.assertIn("NOT THE SAME at match 2 check 3", out)

    def test_an_error_of_the_client(self):
        client = SERVER.replace("(server)", "(client)") + "[LR2] B329 net walls: message 20 came after 18. Asking for the whole map.\n"
        code, out = self.run_on(server=SERVER, client=client)
        self.assertEqual(1, code, out)
        self.assertIn("message 20 came after 18", out)

    def test_nothing_to_compare(self):
        code, out = self.run_on(server=SERVER, client="a client that left before the first check\n")
        self.assertEqual(2, code, out)
        other_match = SERVER.replace("(server)", "(client)").replace("match 2", "match 3")
        self.assertEqual(2, self.run_on(server=SERVER, client=other_match)[0])
        self.assertEqual(2, self.run_on(server="no checks\n", client="none\n")[0])
        self.assertEqual(2, self.run_on(server=SERVER)[0])


if __name__ == "__main__":
    unittest.main()
