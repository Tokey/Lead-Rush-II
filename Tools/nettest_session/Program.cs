// B320: the real session code (NetSession, NetSession.Study, NetLobby and the network core) of a host and its clients, on a
// network in memory with its own clock: whole Turing tests and plain games in which PCs crash, leave and come back, cables go
// out, the pause changes, a test is stopped and begun again. Run with "dotnet run -c Release" and this project.
// Arguments: what (all, fixed, edit, chaos, more, plain), runs of each random kind, first seed. SHOWLOG=1 prints the first run with a fault.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using LR2.Net;

namespace Sim
{
    public sealed class Person
    {
        public string callsign, ip; public Pc pc; public int starts; public Random rng = new Random(5);
        public double answerAt = -1, pressAt = -1, crashedAt = -1, loadSeconds = 1.0;
        public bool answers = true, presses = true, comesBack, stranger; public double rejoinAt = -1;
        public byte role; public string name; public bool admin;     // as they were when the test began
        public bool Dead => pc == null || !pc.alive;

        public void Act(Table t)
        {
            if (Dead) return;
            var s = pc.s; double now = t.w.now;
            if (comesBack && s.Role == NetRole.Off && !s.Loading) // the connection was lost: this person joins again by hand, as often as it takes
            {
                if (rejoinAt < 0) rejoinAt = now + 1 + rng.NextDouble() * 8;
                else if (now >= rejoinAt) { rejoinAt = -1; t.Join(this); }
                return;
            }
            if (s.Role != NetRole.Off) rejoinAt = -1;
            if (s.Role == NetRole.Off || s.Loading || pc.game == null || !pc.game.running || !s.Lobby.turing || s.LocalPlayer == null) { answerAt = pressAt = -1; return; }
            var phase = (NetStudyPhase)s.Lobby.phase;
            if (s.LocalPlayer.role == NetRoles.Playtester)
            {
                if (!answers || phase != NetStudyPhase.Asking || s.StudyAnsweredRound == s.Lobby.round) { answerAt = -1; return; }
                if (answerAt < 0) answerAt = now + 0.5 + rng.NextDouble() * 3.0;
                else if (now >= answerAt) { answerAt = -1; pc.Do(() => s.StudyAnswer(1 + rng.Next(2), s.Lobby.askConfidence ? 1 + rng.Next(5) : 0)); }
                return;
            }
            string waits = null; pc.Do(() => waits = s.StudyWaits());
            if (!presses || phase != NetStudyPhase.Break || !s.Lobby.manualNext || !s.CanStartRound || waits != null) { pressAt = -1; return; }
            if (pressAt < 0) pressAt = now + 0.5 + rng.NextDouble() * 2.0;
            else if (now >= pressAt) { pressAt = -1; pc.Do(() => s.StudyNext()); }
        }
    }

    public sealed class Table
    {
        public readonly World w = new World();
        public readonly List<string> faults = new List<string>();
        public readonly List<Person> people = new List<Person>();
        public Pc server;
        public string dir;
        public const int Port = 27500;
        private static readonly FieldInfo StudyBot = typeof(NetSession).GetField("_studyBot", BindingFlags.Instance | BindingFlags.NonPublic);
        public readonly Dictionary<int, double> deadIn = new Dictionary<int, double>(); // seconds of a round with somebody's PC dead
        public readonly HashSet<int> startedWithout = new HashSet<int>();               // rounds that began while a PC was dead for over 3.5 s
        private int _lastRound; private double _stuck = -1; private NetStudyPhase _was;
        public readonly Dictionary<int, double> closedAt = new Dictionary<int, double>();
        public readonly List<(int round, double at)> crashesIn = new List<(int, double)>();
        public bool pairs;
        private readonly HashSet<string> _said = new HashSet<string>();

        public Table(int seed, string dir) { World.Of = w; Pc.Current = null; w.rng = new Random(seed); this.dir = dir; Directory.CreateDirectory(dir); }
        public void Fault(string text) { if (_said.Add(text) && faults.Count < 12) faults.Add(w.now.ToString("F2") + " " + text); w.log.Add(w.now.ToString("F2") + " FAULT " + text); }
        public NetLobby L => server.s.Lobby;
        public NetStudyPhase Phase => (NetStudyPhase)L.phase;
        public List<bool> Order => (List<bool>)StudyBot.GetValue(server.s);

        public Pc Boot(Person p)
        {
            p.starts++;
            p.pc = new Pc(p.callsign + "@" + p.ip + "#" + p.starts, p.callsign, p.ip, Path.Combine(dir, "pc_" + p.ip.Replace('.', '_'))) { loadSeconds = p.loadSeconds };
            Directory.CreateDirectory(p.pc.dir);
            return p.pc;
        }
        public Person Add(string callsign, string ip) { var p = new Person { callsign = callsign, ip = ip, rng = new Random(w.rng.Next()) }; people.Add(p); return p; }
        public Person HostHere(string callsign, string ip) { var p = Add(callsign, ip); Boot(p); server = p.pc; p.pc.Do(() => p.pc.s.Host(Port)); return p; }
        public void Dedicated() { server = new Pc("SERVER", "Server", "10.0.0.1", Path.Combine(dir, "server")); Directory.CreateDirectory(server.dir); server.Do(() => server.s.Host(Port, true)); }
        public void Join(Person p) { if (p.Dead) Boot(p); p.pc.welcome = false; p.pc.Do(() => p.pc.s.Join("10.0.0.1", Port)); }
        public Person JoinNew(string callsign, string ip) { var p = Add(callsign, ip); Join(p); if (!Until(() => In(p), 5)) Fault(callsign + " did not get in: " + p.pc.s.Status); return p; }
        public bool In(Person p) => !p.Dead && p.pc.s.Role != NetRole.Off && !p.pc.s.Connecting && (p.pc.welcome || p.pc == server) && p.pc.s.LocalPlayer != null;
        /// <summary>This person as the server sees them.</summary>
        public NetPlayer At(Person p) => p.Dead ? null : L.Find(p.pc.s.LocalId);
        public void Crash(Person p) { p.crashedAt = w.now; if (Phase == NetStudyPhase.Playing && server.game != null && server.game.running) crashesIn.Add((L.round, w.now)); p.pc.Crash(); }
        public void Remember() { foreach (var p in people) { var q = At(p); if (q == null) continue; p.role = q.role; p.name = q.name; p.admin = q.admin; } }

        public void Again() { _lastRound = 0; _stuck = -1; _was = NetStudyPhase.Off; }

        public void Tick()
        {
            w.now += 1.0 / 60.0;
            for (int i = 0; i < w.pcs.Count; i++)
                try { w.pcs[i].Frame(); } catch (Exception e) { Fault("EXCEPTION on " + w.pcs[i].tag + ": " + e.ToString().Split('\n').Take(4).Aggregate((a, b) => a + " | " + b.Trim())); w.pcs[i].alive = false; }
            w.pcs.RemoveAll(p => !p.alive);
            foreach (var p in people)
                try { p.Act(this); } catch (Exception e) { Fault("EXCEPTION at the hands of " + p.callsign + ": " + e.Message + e.StackTrace.Split('\n')[0]); }
            if (server != null && server.alive) Check();
        }
        public bool Until(Func<bool> c, double max) { double end = w.now + max; while (w.now < end) { if (c()) return true; Tick(); } return c(); }
        public void For(double seconds) => Until(() => false, seconds);

        private void Check()
        {
            var ps = L.players;
            for (int i = 0; i < ps.Count; i++) for (int j = i + 1; j < ps.Count; j++) if (ps[i].name == ps[j].name) Fault("two players are called " + ps[i].name);
            if (server.s.Dedicated)
            {
                int admins = ps.Count(p => p.admin), humans = ps.Count(p => p.kind == NetPlayerKind.Human);
                if (humans > 0 && admins != 1) Fault(admins + " admins for " + humans + " people");
            }
            if (!L.turing) return;
            if (Phase != NetStudyPhase.Off && L.round >= 1 && L.round <= Order.Count)
            {
                foreach (var p in ps) if (p.kind == NetPlayerKind.Human && p.role == NetRoles.Proctor && p.pilot != Order[L.round - 1]) Fault("round " + L.round + " (" + Phase + "): pilot flag of " + p.name + " is " + p.pilot);
                foreach (var p in ps) if (p.kind == NetPlayerKind.Human && p.role == NetRoles.Playtester && p.pilot) Fault("the AI plays for the playtester " + p.name);
            }
            // what a playtester's PC knows
            foreach (var pc in w.pcs)
            {
                if (pc.s.Role != NetRole.Client || pc.s.LocalPlayer == null || !pc.s.Lobby.turing || pc.s.LocalPlayer.role != NetRoles.Playtester) continue;
                if (pc.s.Lobby.players.Any(p => p.pilot)) Fault("a playtester's PC knows a pilot flag");
                if (pc.s.Lobby.order != 2 || pc.s.Lobby.orderText != "") Fault("a playtester's PC knows the order");
                if (pc.s.StudySummary != "") Fault("a playtester's PC has the answers");
            }
            // a pause must always lead somewhere: a countdown, a button or a text that says what it waits for
            string waits = null; server.Do(() => waits = server.s.StudyWaits());
            bool dead = Phase == NetStudyPhase.Break && !L.manualNext && L.phaseLeft == 0 && waits == null;
            if (!dead) _stuck = -1; else if (_stuck < 0) _stuck = w.now; else if (w.now - _stuck > 1.0) Fault("a pause without countdown, button or text");
            if (_was == NetStudyPhase.Asking && Phase != NetStudyPhase.Asking) closedAt[L.round] = w.now;
            _was = Phase;
            if (Phase == NetStudyPhase.Playing)
            {
                bool someone = people.Any(p => p.Dead && p.role != NetRoles.Player && !p.stranger);
                if (L.round != _lastRound) { _lastRound = L.round; if (!pairs && people.Any(p => p.Dead && !p.stranger && p.role != NetRoles.Player && w.now - p.crashedAt > 3.5)) startedWithout.Add(L.round); }
                if (someone) { deadIn.TryGetValue(L.round, out double d); deadIn[L.round] = d + 1.0 / 60.0; }
            }
        }

        public List<string[]> Rows(out string[] head)
        {
            head = null; var rows = new List<string[]>();
            string d = Path.Combine(server.dir, "NetLogs");
            if (!Directory.Exists(d)) return rows;
            string file = Directory.GetFiles(d, "study_*.csv").OrderBy(f => f).LastOrDefault();
            if (file == null) return rows;
            foreach (string l in File.ReadAllLines(file)) { var c = l.Split(','); if (head == null) head = c; else rows.Add(c); }
            return rows;
        }
        public string Tail(int n) => string.Join("\n", w.log.Skip(Math.Max(0, w.log.Count - n)));
        public void Close() { foreach (var pc in w.pcs.ToArray()) pc.Do(() => pc.s.Leave()); World.Of = null; try { Directory.Delete(dir, true); } catch { } }
    }

    public static class Program
    {
        private static string Temp;
        private static int _failed, _passed;
        private static readonly object Gate = new object();

        private static void Say(string s) { lock (Gate) Console.WriteLine(s); }

        private static void Test(string name, Action<Table> body, int seed = 1)
        {
            var t = new Table(seed, Path.Combine(Temp, "t" + Guid.NewGuid().ToString("N")));
            try { body(t); } catch (Exception e) { t.Fault("EXCEPTION " + e); }
            bool ok = t.faults.Count == 0 && t.w.errors == 0;
            lock (Gate) { if (ok) _passed++; else _failed++; }
            Say((ok ? "ok    " : "FAIL  ") + name + (ok ? "" : "\n        " + string.Join("\n        ", t.faults)));
            if (!ok && Environment.GetEnvironmentVariable("SHOWLOG") == "1") Say(t.Tail(60));
            t.Close();
        }

        private static void Expect(Table t, bool ok, string text) { if (!ok) t.Fault(text); }

        private static void SetUp(Table t, int rounds, string order, Person[] testers, Person[] proctors, double round = 8, float pause = 3f, bool byHand = false, float answer = 0f)
        {
            t.server.Do(() =>
            {
                var L = t.L; L.turing = true; L.rounds = rounds; L.order = (byte)NetStudyOrder.Custom; L.orderText = order; L.mode = 0;
                L.roundSeconds = (float)round; L.countdownSeconds = 1f; L.breakSeconds = pause; L.manualNext = byHand; L.answerSeconds = answer;
                foreach (var p in testers) t.At(p).role = NetRoles.Playtester;
                foreach (var p in proctors) t.At(p).role = NetRoles.Proctor;
                t.server.s.MarkLobby();
            });
            t.For(0.5);
            t.Remember();
            t.server.Do(() => t.server.s.StartMatch());
        }

        private static void Back(Table t, Person p, string what)
        {
            if (!p.Dead) t.Until(() => !p.pc.Cut, 40); // the cable first
            t.Join(p);
            p.comesBack = _more && p.pc != t.server;
            if (!t.Until(() => t.In(p), 6)) { t.Fault(what + ": did not get in (" + p.pc.s.Status + ")"); return; }
            var q = t.At(p);
            if (q == null) { t.Fault(what + ": not in the server's list"); return; }
            if (q.name != p.name) t.Fault(what + ": is called " + q.name + ", was " + p.name);
            if (q.role != p.role) t.Fault(what + ": role " + q.role + ", was " + p.role);
            if (q.admin != p.admin && !t.people.Any(x => x != p && (x.Dead || !t.In(x)))) t.Fault(what + ": admin " + q.admin + ", was " + p.admin);
        }

        private static void WholeFile(Table t, int rounds, string order, int testers)
        {
            var rows = t.Rows(out var head);
            if (head == null) { t.Fault("no result file"); return; }
            if (head[head.Length - 1] != "interrupted" || head[head.Length - 2] != "bot_subtype" || head[head.Length - 3] != "bot_archetype") t.Fault("columns of the result file");
            int cR = Array.IndexOf(head, "round"), cT = Array.IndexOf(head, "truth"), cP = Array.IndexOf(head, "playtester");
            foreach (var r in rows) if (r.Length != head.Length) t.Fault("a row with " + r.Length + " fields, " + head.Length + " columns");
            for (int i = 1; i <= rounds; i++)
            {
                var of = rows.Where(r => r[cR] == i.ToString()).ToList();
                if (of.Count < 1 || of.Count > testers) t.Fault("round " + i + " has " + of.Count + " rows");
                if (of.Select(r => r[cP]).Distinct().Count() != of.Count) t.Fault("round " + i + " has two rows for one playtester");
                foreach (var r in of) if (r[cT] != (order[(i - 1) % order.Length] == 'B' ? "bot" : "person")) t.Fault("round " + i + ": truth " + r[cT]);
            }
        }
        private static string Cell(Table t, int round, string column) { var rows = t.Rows(out var head); int c = Array.IndexOf(head, column), cR = Array.IndexOf(head, "round"); return string.Join("|", rows.Where(r => r[cR] == round.ToString()).Select(r => r[c])); }
        private static bool Done(Table t, double max) { if (t.Until(() => t.Phase == NetStudyPhase.Done, max)) return true; t.Fault("the test did not end: round " + t.L.round + " " + t.Phase + ", waits: " + t.server.s.StudyWaits()); return false; }

        private static void Fixed()
        {
            Test("a whole test, the host is the proctor", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                SetUp(t, 4, "PBBP", new[] { c }, new[] { h });
                if (!Done(t, 200)) return;
                WholeFile(t, 4, "PBBP", 1);
                for (int i = 1; i <= 4; i++) Expect(t, Cell(t, i, "interrupted") == "0", "interrupted in round " + i);
                Expect(t, Cell(t, 1, "bot_archetype") == "HumanFitted" && Cell(t, 1, "bot_subtype") == "TokeyFit", "bot of the test: " + Cell(t, 1, "bot_archetype") + " " + Cell(t, 1, "bot_subtype"));
                Expect(t, t.server.s.StudySummary.Contains("Round 4"), "the summary of the proctor");
                t.server.Do(() => t.server.s.ReturnToLobby()); t.For(3);
                Expect(t, t.Phase == NetStudyPhase.Off && !t.L.players.Any(p => p.pilot) && c.pc.scene == "Menu" && h.pc.scene == "Menu", "back in the lobby");
            });
            Test("a whole test, the host is the playtester", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                SetUp(t, 3, "PBB", new[] { h }, new[] { c });
                if (!Done(t, 200)) return;
                WholeFile(t, 3, "PBB", 1); t.For(1);
                Expect(t, c.pc.s.StudySummary.Contains("Round 3"), "the summary on the proctor's PC");
            });
            Test("a whole test on a server without a player", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a }, answer: 10f);
                if (!Done(t, 200)) return;
                WholeFile(t, 3, "BPB", 1); t.For(1);
                Expect(t, a.pc.s.StudySummary.Contains("Round 3"), "the summary on the proctor's PC");
                // a second test: the old answers leave the proctor's screen at once
                a.pc.Do(() => a.pc.s.ReturnToLobby()); t.For(3);
                a.pc.Do(() => a.pc.s.StartMatch()); t.For(1);
                Expect(t, a.pc.s.StudySummary == "", "the answers of the old test on the proctor's PC: " + a.pc.s.StudySummary);
                Done(t, 200);
            });
            foreach (double gone in new[] { 4.0, 12.0, 30.0 })
                Test("the playtester crashes in a round and is back after " + gone + " s", t =>
                {
                    var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                    SetUp(t, 3, "PBP", new[] { c }, new[] { h }, round: 12);
                    t.Until(() => t.L.round == 2 && t.Phase == NetStudyPhase.Playing && h.pc.game != null && h.pc.game.running, 100); t.For(3);
                    t.Crash(c); t.For(gone); Back(t, c, "playtester");
                    if (!Done(t, 200)) return;
                    WholeFile(t, 3, "PBP", 1);
                    Expect(t, Cell(t, 1, "interrupted") == "0" && Cell(t, 2, "interrupted") == "1", "interrupted: " + Cell(t, 1, "interrupted") + " " + Cell(t, 2, "interrupted"));
                    Expect(t, Cell(t, 2, "guess") != "", "no answer in round 2");
                });
            Test("the playtester crashes at the question; the time to answer starts when the map is there again", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2"); c.answers = false;
                SetUp(t, 2, "PB", new[] { c }, new[] { h }, answer: 6f);
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100); t.For(1);
                t.Crash(c); t.For(4); c.loadSeconds = 5; Back(t, c, "playtester");
                t.Until(() => t.At(c) != null && t.At(c).loaded, 20); double at = t.w.now;
                t.Until(() => t.Phase != NetStudyPhase.Asking, 60); double had = t.w.now - at;
                Expect(t, had > 5.5 && had < 6.5, "time to answer after the way back: " + had.ToString("F1") + " s of 6");
                Expect(t, Cell(t, 1, "guess") == "", "an answer from nobody"); c.answers = true;
                Done(t, 200);
            });
            Test("the playtester crashes at the question with little time to answer: the round waits", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2"); c.answers = false;
                SetUp(t, 2, "PB", new[] { c }, new[] { h }, answer: 8f);
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100); t.For(1);
                t.Crash(c); t.For(40); c.answers = true;
                Expect(t, t.L.round == 1 && t.Phase == NetStudyPhase.Asking, "went on without the playtester: round " + t.L.round + " " + t.Phase);
                Back(t, c, "playtester"); Done(t, 200);
                Expect(t, Cell(t, 1, "guess") != "", "no answer in round 1");
            });
            foreach (string who in new[] { "playtester", "proctor" })
                Test("the " + who + " crashes in the pause: the next round waits", t =>
                {
                    t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                    SetUp(t, 3, "BPB", new[] { b }, new[] { a }, pause: 5f);
                    t.Until(() => t.Phase == NetStudyPhase.Break, 100); t.For(1);
                    var x = who == "proctor" ? a : b;
                    t.Crash(x); t.For(40);
                    Expect(t, t.L.round == 1 && t.Phase == NetStudyPhase.Break, "went on without the " + who + ": round " + t.L.round + " " + t.Phase);
                    Back(t, x, who); Done(t, 200); WholeFile(t, 3, "BPB", 1); t.For(1);
                    Expect(t, Cell(t, 2, "interrupted") == "0", "round 2 is marked as interrupted");
                    Expect(t, a.pc.s.StudySummary.Contains("Round 3"), "the summary on the proctor's PC");
                });
            Test("the proctor crashes 6 s before the end of a round: the row says so", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 2, "PB", new[] { b }, new[] { a }, round: 12);
                t.Until(() => t.server.game != null && t.server.game.running, 100); t.For(8);
                t.Crash(a); t.Until(() => t.Phase == NetStudyPhase.Break, 60);
                Expect(t, Cell(t, 1, "interrupted") == "1", "round 1: interrupted " + Cell(t, 1, "interrupted"));
                t.For(10); Back(t, a, "proctor"); Done(t, 200);
            });
            Test("the proctor of a server without a player comes back at the question and sees the answers so far", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 3, "PBP", new[] { b }, new[] { a });
                t.Until(() => t.L.round == 2 && t.Phase == NetStudyPhase.Playing, 100); b.answers = false;
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100);
                t.Crash(a); t.For(8); Back(t, a, "proctor"); t.For(1);
                Expect(t, a.pc.s.StudySummary.Contains("Round 1"), "the answers so far on the proctor's PC: '" + a.pc.s.StudySummary + "'");
                b.answers = true; Done(t, 200); WholeFile(t, 3, "PBP", 1);
            });
            Test("both PCs of a server without a player crash at once", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 3, "PBP", new[] { b }, new[] { a });
                t.Until(() => t.L.round == 2 && t.Phase == NetStudyPhase.Asking, 100);
                t.Crash(a); t.Crash(b); t.For(25); t.Join(b); t.Until(() => t.In(b), 6); // runs the lobby until the proctor is back
                Expect(t, t.At(b).role == NetRoles.Playtester, "the playtester's place"); t.For(5);
                Back(t, a, "proctor"); Expect(t, !t.At(b).admin, "the playtester still runs the lobby");
                Done(t, 200); WholeFile(t, 3, "PBP", 1);
            });
            Test("two playtesters, one crashes at the question and comes back: both answer", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var b = t.JoinNew("Ben", "10.0.0.2"); var c = t.JoinNew("Cem", "10.0.0.3"); c.answers = false;
                SetUp(t, 2, "PB", new[] { b, c }, new[] { h });
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100); t.For(4.5);
                t.Crash(c); t.For(8); c.answers = true; Back(t, c, "playtester");
                if (!Done(t, 200)) return;
                Expect(t, t.Rows(out _).Count == 4, t.Rows(out _).Count + " rows, not 4");
            });
            Test("two playtesters, one has answered and is silent when the connection of the other one times out", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3"); var c = t.JoinNew("Cem", "10.0.0.4"); c.answers = false;
                SetUp(t, 2, "PB", new[] { b, c }, new[] { a });
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100); t.For(0.2); double at = t.w.now;
                t.Crash(c); t.For(14); b.pc.cutUntil = t.w.now + 9; t.For(14);
                Expect(t, t.closedAt.ContainsKey(1), "the question of round 1 is still open " + (t.w.now - at).ToString("F0") + " s after the crash");
                Expect(t, Cell(t, 1, "guess") != "", "no answer in round 1"); c.answers = true; Back(t, c, "playtester"); Done(t, 200);
            });
            Test("the time to answer changes to no limit while the playtester is away", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2"); c.answers = false;
                SetUp(t, 2, "PB", new[] { c }, new[] { h }, answer: 8f);
                t.Until(() => t.Phase == NetStudyPhase.Asking, 100); t.For(1); t.Crash(c); t.For(4);
                h.pc.Do(() => { t.L.answerSeconds = 0f; h.pc.s.MarkLobby(); }); t.For(1); Back(t, c, "playtester"); t.For(12);
                Expect(t, t.L.round == 1 && t.Phase == NetStudyPhase.Asking, "the question is gone: round " + t.L.round + " " + t.Phase);
                c.answers = true; Done(t, 200); Expect(t, Cell(t, 1, "guess") != "", "no answer in round 1");
            });
            Test("the playtester comes back in the last pause, when the test is over", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 1, "B", new[] { b }, new[] { a }); if (!Done(t, 100)) return;
                t.Crash(a); t.For(6); Back(t, a, "proctor"); t.Crash(b); t.For(30); Back(t, b, "playtester"); t.For(3);
                Expect(t, a.pc.s.StudySummary.Contains("Round 1"), "the results on the proctor's PC");
            });
            Test("the pause changes from by hand to seconds and back", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2"); h.presses = false;
                SetUp(t, 3, "PBP", new[] { c }, new[] { h }, byHand: true);
                t.Until(() => t.Phase == NetStudyPhase.Break, 100); t.For(10);
                Expect(t, t.L.round == 1, "by hand, and the round started by itself");
                h.pc.Do(() => { t.L.manualNext = false; h.pc.s.MarkLobby(); });
                double at = t.w.now; t.Until(() => t.L.round == 2, 20);
                Expect(t, Math.Abs(t.w.now - at - 3.0) < 0.3, "the pause of 3 s took " + (t.w.now - at).ToString("F1") + " s");
                t.Until(() => t.Phase == NetStudyPhase.Break, 100); t.For(1);
                h.pc.Do(() => { t.L.manualNext = true; h.pc.s.MarkLobby(); }); t.For(10);
                Expect(t, t.L.round == 2, "switched to by hand, and the round started by itself");
                h.presses = true; Done(t, 100); WholeFile(t, 3, "PBP", 1);
            });
            Test("two proctors, one comes back in a later round", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3"); var c = t.JoinNew("Cem", "10.0.0.4");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a, c });
                t.For(4); t.Crash(c); t.Until(() => t.L.round == 2 && t.Phase == NetStudyPhase.Playing, 100); t.For(2);
                Back(t, c, "second proctor"); Done(t, 200); WholeFile(t, 3, "BPB", 1);
            });
            Test("a full lobby: a PC that crashed gets in again, a stranger does not", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                h.pc.Do(() => { for (int i = 0; i < 10; i++) h.pc.s.AddServerBot(); }); t.For(1);
                t.Remember(); Expect(t, t.L.players.Count == 12, t.L.players.Count + " players");
                t.Crash(c); t.For(5); var x = t.Add("Xia", "10.0.0.9"); t.Join(x); t.For(3);
                Expect(t, x.pc.s.Role == NetRole.Off && x.pc.s.LastLeaveReason == "The game is full.", "the stranger: " + x.pc.s.LastLeaveReason);
                Back(t, c, "client");
                Expect(t, t.L.players.Count == 12, t.L.players.Count + " players");
            });
            Test("a second copy of the game with the same name while the first one lives", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2"); t.For(6); var d = t.JoinNew("Ben", "10.0.0.2");
                Expect(t, t.At(c)?.name == "Ben" && t.At(d)?.name == "Ben 2", "names " + t.At(c)?.name + ", " + t.At(d)?.name);
                t.For(30); Expect(t, t.In(c) && t.In(d), "one of them was thrown out");
            });
            Test("a test of one round for practice, then the real one", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                SetUp(t, 1, "B", new[] { c }, new[] { h }); if (!Done(t, 100)) return;
                h.pc.Do(() => h.pc.s.ReturnToLobby()); t.For(3);
                h.pc.Do(() => { t.L.rounds = 3; h.pc.s.MarkLobby(); h.pc.s.StartMatch(); }); t.For(1);
                if (!Done(t, 200)) return; WholeFile(t, 3, "B", 1);
            });
            Test("the first round is stopped after the answer, and the test begins again", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a });
                t.Until(() => t.Phase == NetStudyPhase.Break, 100); a.pc.Do(() => a.pc.s.ReturnToLobby()); t.For(3);
                a.pc.Do(() => a.pc.s.StartMatch()); t.For(1); if (!Done(t, 200)) return; WholeFile(t, 3, "BPB", 1);
            });
            Test("both PCs have the default name, are away at once and come back in the other order", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Operator", "10.0.0.2"); var b = t.JoinNew("Operator", "10.0.0.3");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a });
                t.For(6); t.Crash(a); t.Crash(b); t.For(25); t.Join(b); t.Until(() => t.In(b), 6);
                Expect(t, t.At(b).name == "Operator 2" && t.At(b).role == NetRoles.Playtester, "the playtester is " + t.At(b).name + " with role " + t.At(b).role);
                t.For(2); Back(t, a, "proctor"); Done(t, 200); WholeFile(t, 3, "BPB", 1);
            });
            Test("both PCs have the default name", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Operator", "10.0.0.2"); var b = t.JoinNew("Operator", "10.0.0.3");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a });
                t.For(6); t.Crash(b); t.For(6); Back(t, b, "playtester"); t.For(3); t.Crash(a); t.For(6); Back(t, a, "proctor");
                Done(t, 200); WholeFile(t, 3, "BPB", 1);
            });
            Test("someone leaves with the button and joins again", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                SetUp(t, 3, "BPB", new[] { b }, new[] { a });
                t.For(6); b.pc.Do(() => b.pc.s.Leave()); t.For(1); Expect(t, b.pc.scene == "Menu" || b.pc.loads.Count > 0, "the menu"); Back(t, b, "playtester"); t.For(3);
                a.pc.Do(() => a.pc.s.Leave()); t.For(0.5); Back(t, a, "proctor");
                Done(t, 200); WholeFile(t, 3, "BPB", 1);
            });
            Test("the server measures the pings itself", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); var c = t.JoinNew("Ben", "10.0.0.2");
                h.pc.Do(() => { var p = t.At(c); p.condition.up.delayMs = 60f; p.condition.down.delayMs = 40f; h.pc.s.MarkLobby(); }); t.For(12);
                int ping = t.At(c).pingMs; Expect(t, ping > 120 && ping < 190, "ping " + ping + " ms, the link has 140 ms and the frames of both games");
                // a client that lies: a ping of 0 in its status, broken numbers, and answers to questions nobody asked
                var ev = (INetTransportEvents)h.pc.s; int peer = t.At(c).peer; var rng = new Random(3);
                for (int i = 0; i < 600; i++)
                {
                    h.pc.Do(() =>
                    {
                        var s = new NetWriter(16); s.Byte(NetMsg.Status); s.U16(0); s.F32(i % 2 == 0 ? float.NaN : 9999f); ev.OnData(peer, s.Data, 0, s.Length, false);
                        var q = new NetWriter(16); q.Byte(NetMsg.Pong); q.U32((uint)rng.Next()); ev.OnData(peer, q.Data, 0, q.Length, false);
                        var z = new NetWriter(16); z.Byte(NetMsg.Pong); z.U32(0); ev.OnData(peer, z.Data, 0, z.Length, false);
                    });
                    t.Tick();
                }
                Expect(t, Math.Abs(t.At(c).pingMs - ping) < 25, "the lies moved the ping from " + ping + " to " + t.At(c).pingMs);
                Expect(t, t.At(c).lossPercent >= 0f && t.At(c).lossPercent <= 100f, "loss " + t.At(c).lossPercent);
            });
            Test("connect requests that never become a connection", t =>
            {
                var h = t.HostHere("Ana", "10.0.0.1"); t.For(1); var ev = (INetTransportEvents)h.pc.s; int busy = 0;
                var hello = new NetWriter(64); hello.I32(NetMsg.Protocol); hello.String("test"); hello.String("Eve"); hello.Byte(0);
                h.pc.Do(() => { for (int i = 0; i < 200; i++) if (ev.OnConnectRequest(hello.Data, 0, hello.Length, new IPEndPoint(IPAddress.Parse("10.1.0." + i), 1)) != null) busy++; });
                Expect(t, busy == 168, busy + " of 200 refused, not 168"); t.For(17); busy = 0;
                h.pc.Do(() => { if (ev.OnConnectRequest(hello.Data, 0, hello.Length, new IPEndPoint(IPAddress.Parse("10.2.0.1"), 1)) != null) busy++; });
                Expect(t, busy == 0, "still busy after 17 s"); t.JoinNew("Ben", "10.0.0.2");
                h.pc.Do(() => { foreach (var bad in new[] { new byte[0], new byte[3], new byte[] { 3, 0, 0, 0, 255, 255, 1 } }) if (ev.OnConnectRequest(bad, 0, bad.Length, new IPEndPoint(IPAddress.Loopback, 1)) == null) t.Fault("a broken request was accepted"); });
            });
        }

        private static float Bad(Random r)
        {
            switch (r.Next(8)) { case 0: return float.NaN; case 1: return float.PositiveInfinity; case 2: return float.NegativeInfinity; case 3: return -1e9f; case 4: return 1e9f; case 5: return 0f; default: return (float)(r.NextDouble() * 400 - 100); }
        }

        private static void Edits(int runs, int first)
        {
            Test(runs + " broken lobby edits from the admin's PC", t =>
            {
                t.Dedicated(); var a = t.JoinNew("Ana", "10.0.0.2"); var b = t.JoinNew("Ben", "10.0.0.3");
                var r = new Random(first); var ev = (INetTransportEvents)t.server.s;
                for (int n = 0; n < runs; n++)
                {
                    var L = new NetLobby { mapIndex = r.Next(256), mode = (byte)r.Next(256), scoreLimit = r.Next(65536), timeLimitSeconds = Bad(r), respawnDelay = Bad(r), countdownSeconds = Bad(r), turing = r.Next(2) == 0,
                        rounds = r.Next(256), roundSeconds = Bad(r), order = (byte)r.Next(256), orderText = new string('B', r.Next(80)), breakSeconds = Bad(r), manualNext = r.Next(2) == 0, answerSeconds = Bad(r), preset = new string('x', r.Next(80)) };
                    foreach (var o in NetSettings.Options)
                    {
                        if (r.Next(3) != 0) continue; var ft = o.Field.FieldType;
                        if (ft == typeof(float)) o.Field.SetValue(L.settings, Bad(r)); else if (ft == typeof(int)) o.Field.SetValue(L.settings, r.Next(-100000, 100000)); else if (ft.IsEnum) o.Field.SetValue(L.settings, Enum.ToObject(ft, r.Next(40)));
                    }
                    foreach (var q in t.L.players)
                    {
                        var p = new NetPlayer { id = q.id, kind = q.kind, name = "Hacker", team = (byte)r.Next(256), difficulty = r.Next(256), archetype = (byte)r.Next(256), subtype = (byte)r.Next(256), role = (byte)r.Next(4), pilot = true, admin = true };
                        foreach (var l in new[] { p.condition.up, p.condition.down }) { l.delayMs = Bad(r); l.jitterMs = Bad(r); l.lossPercent = Bad(r); l.rateKbps = Bad(r); l.spikeMs = Bad(r); l.burstLength = Bad(r); l.jitterCorrelation = Bad(r); l.jitterShape = (NetJitterShape)r.Next(9); }
                        p.condition.inputDelayMs = Bad(r); L.players.Add(p);
                    }
                    var w = new NetWriter(4096); w.Byte(NetMsg.LobbyEdit); L.Write(w);
                    var admin = t.L.players.First(p => p.admin);
                    int cut = r.Next(10) == 0 ? r.Next(1, w.Length) : w.Length; // some arrive cut short
                    t.server.Do(() => ev.OnData(admin.peer, w.Data, 0, cut, true));
                    var S = t.L;
                    bool Ok(float v, float lo, float hi) => v >= lo && v <= hi;
                    if (S.mapIndex < 0 || S.mapIndex > 3 || S.mode > 2 || S.scoreLimit < 1 || S.scoreLimit > 999 || S.rounds < 1 || S.rounds > 40 || S.order > 3 || S.orderText.Length > 40 || S.preset.Length > 32) t.Fault("numbers of the lobby");
                    if (!Ok(S.timeLimitSeconds, 30, 7200) || !Ok(S.respawnDelay, 0, 30) || !Ok(S.countdownSeconds, 0, 30) || !Ok(S.roundSeconds, 10, 3600) || !Ok(S.breakSeconds, 0, 600) || !Ok(S.answerSeconds, 0, 600)) t.Fault("times of the lobby");
                    foreach (var p in S.players)
                    {
                        if (p.name == "Hacker" || p.team > 2 || p.difficulty < 0 || p.difficulty > 5 || p.archetype > 3 || p.subtype > 2 || p.role > 2 || p.pilot) t.Fault("a player's values");
                        foreach (var l in new[] { p.condition.up, p.condition.down }) if (!Ok(l.delayMs, 0, 2000) || !Ok(l.jitterMs, 0, 500) || !Ok(l.lossPercent, 0, 90) || !Ok(l.rateKbps, 0, 10000) || !Ok(l.spikeMs, 0, 5000) || !Ok(l.burstLength, 1, 50) || !Ok(l.jitterCorrelation, 0, 0.99f) || !Enum.IsDefined(typeof(NetJitterShape), l.jitterShape)) t.Fault("a condition");
                    }
                    foreach (var o in NetSettings.Options)
                    {
                        object v = o.Field.GetValue(S.settings);
                        if (v is float f && !Ok(f, o.Info.Min, o.Info.Max)) t.Fault("setting " + o.Field.Name + " = " + f);
                        if (v is int i && (i < o.Info.Min || i > o.Info.Max)) t.Fault("setting " + o.Field.Name + " = " + i);
                        if (v is Enum && !Enum.IsDefined(o.Field.FieldType, v)) t.Fault("setting " + o.Field.Name + " = " + v);
                    }
                    if (n % 50 == 0) t.Tick();
                }
            });
        }

        private static int _rounds, _crashes, _without, _cutMissed, _cutRounds, _cuts, _stops, _strangers;
        /// <summary>Whoever runs the lobby presses a button, and again after 4 s when nothing happened: over a bad link the press can
        /// come before the news that somebody else runs the lobby now, or while the server still loads.</summary>
        private static void Press(Table t, Func<bool> done, Action<NetSession> button)
        {
            for (int k = 0; k < 5 && !done(); k++)
            {
                Person ed = null;
                t.Until(() => (ed = t.people.FirstOrDefault(p => t.In(p) && p.pc.s.CanEdit && !p.pc.s.Loading && !p.pc.Cut)) != null, 10);
                if (ed != null) ed.pc.Do(() => button(ed.pc.s));
                t.Until(done, 4);
            }
        }

        private static bool _more; // cables, bad links, a stopped test, a stranger

        /// <summary>One random test with random accidents. Whatever happens, it must come to its end with its rows.</summary>
        private static List<string> Chaos(int seed, out string tail)
        {
            var t = new Table(seed, Path.Combine(Temp, "c" + seed + "_" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            var r = new Random(seed * 7919 + 1); var extra = new Random(seed * 31 + 17); tail = "";
            try
            {
                int kind = r.Next(6); bool sameName = r.Next(4) == 0, sameIp = r.Next(5) == 0 && !sameName;
                string Name(string n) => sameName ? "Operator" : n; string Ip(int i) => sameIp ? "10.0.0.5" : "10.0.0." + (10 + i);
                var testers = new List<Person>(); var proctors = new List<Person>(); t.pairs = kind >= 3;
                t.w.latency = 0.001 + r.NextDouble() * 0.12;
                if (kind == 0) { proctors.Add(t.HostHere(Name("Ana"), "10.0.0.1")); testers.Add(t.JoinNew(Name("Ben"), Ip(1))); }
                else if (kind == 1) { testers.Add(t.HostHere(Name("Ana"), "10.0.0.1")); proctors.Add(t.JoinNew(Name("Ben"), Ip(1))); }
                else if (kind == 2) { t.Dedicated(); proctors.Add(t.JoinNew(Name("Ana"), Ip(1))); testers.Add(t.JoinNew(Name("Ben"), Ip(2))); }
                else if (kind == 3) { t.Dedicated(); testers.Add(t.JoinNew(Name("Ana"), Ip(1))); proctors.Add(t.JoinNew(Name("Ben"), Ip(2))); testers.Add(t.JoinNew(Name("Cem"), Ip(3))); }
                else if (kind == 4) { proctors.Add(t.HostHere(Name("Ana"), "10.0.0.1")); testers.Add(t.JoinNew(Name("Ben"), Ip(1))); testers.Add(t.JoinNew(Name("Cem"), Ip(2))); }
                else { t.Dedicated(); proctors.Add(t.JoinNew(Name("Ana"), Ip(1))); testers.Add(t.JoinNew(Name("Ben"), Ip(2))); proctors.Add(t.JoinNew(Name("Cem"), Ip(3))); }
                int rounds = 1 + r.Next(5); string order = new string(Enumerable.Range(0, rounds).Select(_ => r.Next(2) == 0 ? 'P' : 'B').ToArray());
                SetUp(t, rounds, order, testers.ToArray(), proctors.ToArray(), 4 + r.NextDouble() * 30, (float)(r.NextDouble() * 10), r.Next(3) == 0, r.Next(3) == 0 ? 4 + r.Next(12) : 0);
                int accidents = 1 + r.Next(5); var backAt = new Dictionary<Person, double>();
                double next = t.w.now + r.NextDouble() * 40, last = t.w.now; int strangers = 0; bool stopped = false; double cutEnd = 0;
                if (_more)
                {
                    foreach (var p in t.people) if (p.pc != t.server) p.comesBack = true;
                    if (r.Next(2) == 0) t.server.Do(() =>
                    {
                        foreach (var p in t.L.players)
                            foreach (var l in new[] { p.condition.up, p.condition.down }) { l.delayMs = (float)(r.NextDouble() * 150); l.jitterMs = (float)(r.NextDouble() * 40); l.lossPercent = (float)(r.NextDouble() * 15); l.spikeEverySeconds = r.Next(3) == 0 ? 5 : 0; l.spikeMs = 800; }
                        t.server.s.MarkLobby();
                    });
                }
                while (t.w.now - last < 400)
                {
                    t.Tick();
                    foreach (var kv in backAt.ToArray())
                        if (t.w.now >= kv.Value) { backAt.Remove(kv.Key); kv.Key.loadSeconds = 0.7 + r.NextDouble() * 6; Back(t, kv.Key, "seed " + seed); last = t.w.now; }
                    if (accidents > 0 && t.w.now >= next && t.Phase != NetStudyPhase.Off)
                    {
                        accidents--; next = t.w.now + r.NextDouble() * 40; last = t.w.now;
                        var clients = t.people.Where(p => !p.Dead && p.pc != t.server && t.In(p)).ToList();
                        int what = r.Next(_more ? 8 : 4);
                        if (what >= 6 && !_more) what = 3;
                        if (what == 4 || what == 5)
                        {
                            if (clients.Count == 0) continue;
                            var p = clients[r.Next(clients.Count)]; Interlocked.Increment(ref _cuts); p.pc.cutUntil = t.w.now + 1 + r.NextDouble() * 30; t.w.log.Add(t.w.now.ToString("F2") + " CABLE of " + p.pc.tag + " out until " + p.pc.cutUntil.ToString("F2")); cutEnd = Math.Max(cutEnd, p.pc.cutUntil + 60); last = p.pc.cutUntil; continue;
                        }
                        if (what == 6)
                        {
                            var ed = t.people.FirstOrDefault(p => t.In(p) && p.pc.s.CanEdit && !p.pc.s.Loading && !p.pc.Cut);
                            if (stopped || ed == null || backAt.Count > 0 || t.w.now < cutEnd || t.people.Any(p => p.Dead || !t.In(p))) continue;
                            stopped = true; Interlocked.Increment(ref _stops); Press(t, () => t.Phase == NetStudyPhase.Off, s => s.ReturnToLobby()); t.For(1.5 + r.NextDouble() * 3);
                            if (t.Phase != NetStudyPhase.Off || t.L.players.Any(p => p.pilot)) t.Fault("STOP THE TEST left phase " + t.Phase);
                            t.deadIn.Clear(); t.closedAt.Clear(); t.crashesIn.Clear(); t.startedWithout.Clear(); t.Again();
                            Press(t, () => t.Phase != NetStudyPhase.Off, s => s.StartMatch()); last = t.w.now;
                            if (t.Phase == NetStudyPhase.Off) t.Fault("the second start did nothing: " + t.server.s.Status);
                            continue;
                        }
                        if (what == 7)
                        {
                            if (strangers > 0 || sameName) continue;
                            strangers++; Interlocked.Increment(ref _strangers); var x = t.Add("Xia", "10.0.0.77"); t.Join(x); t.Until(() => t.In(x), 6);
                            var q = t.At(x); if (q == null) { t.Fault("the stranger is not in: " + x.pc.s.Status); continue; }
                            x.role = q.role; x.name = q.name; x.stranger = true; // nobody waits for this one
                            continue;
                        }
                        if (what <= 1 && clients.Count > 0) { var p = clients[r.Next(clients.Count)]; t.Crash(p); Interlocked.Increment(ref _crashes); backAt[p] = t.w.now + 3.6 + (r.Next(3) == 0 ? r.NextDouble() * 45 : r.NextDouble() * 14); }
                        else if (what == 2 && clients.Count > 0) { var p = clients[r.Next(clients.Count)]; p.comesBack = false; p.pc.Do(() => p.pc.s.Leave()); p.crashedAt = t.w.now; backAt[p] = t.w.now + (p.pc.Cut ? 3.6 : 0.3) + r.NextDouble() * 20; } // with the cable out nobody hears the goodbye
                        else
                        {
                            var ed = t.people.FirstOrDefault(p => t.In(p) && p.pc.s.CanEdit && !p.pc.s.Loading);
                            if (ed != null) ed.pc.Do(() => { ed.pc.s.Lobby.manualNext = !ed.pc.s.Lobby.manualNext; if (r.Next(2) == 0) ed.pc.s.Lobby.breakSeconds = (float)(r.NextDouble() * 10); if (_more && extra.Next(2) == 0) ed.pc.s.Lobby.answerSeconds = extra.Next(2) == 0 ? 0f : 4 + extra.Next(12); ed.pc.s.MarkLobby(); });
                        }
                    }
                    if (t.Phase == NetStudyPhase.Done && accidents <= 0 && backAt.Count == 0 && t.w.now >= cutEnd) break;
                }
                if (t.Phase != NetStudyPhase.Done)
                {
                    foreach (var p in t.L.players) t.w.log.Add("  server: " + p.id + " " + p.name + " role " + p.role + " peer " + p.peer + " loaded " + p.loaded);
                    foreach (var pc in t.w.pcs) t.w.log.Add("  " + pc.tag + ": " + pc.s.Role + " " + pc.scene + " loading " + pc.s.Loading + " match " + (pc.game != null && pc.game.running) + " id " + pc.s.LocalId + " role " + pc.s.LocalPlayer?.role + " round " + pc.s.Lobby.round + " phase " + (NetStudyPhase)pc.s.Lobby.phase + " answered " + pc.s.StudyAnsweredRound + " version " + pc.s.Lobby.version);
                }
                if (t.Phase != NetStudyPhase.Done) { string waits = null; t.server.Do(() => waits = t.server.s.StudyWaits()); t.Fault("the test hangs: kind " + kind + ", round " + t.L.round + " of " + rounds + ", " + t.Phase + ", by hand " + t.L.manualNext + ", waits: " + waits); }
                else
                {
                    WholeFile(t, rounds, order, testers.Count + strangers);
                    for (int i = 1; i <= rounds; i++)
                    {
                        if (!t.closedAt.TryGetValue(i, out double end)) { t.Fault("round " + i + " was never closed"); continue; }
                        // a crash less than 3 s before the answers were in cannot be seen
                        if (!t.crashesIn.Any(c => c.round == i && end - c.at > 3.1)) continue;
                        Interlocked.Increment(ref _cutRounds);
                        if (Cell(t, i, "interrupted").Contains("0")) { Interlocked.Increment(ref _cutMissed); t.Fault("a PC crashed in the round and its row says interrupted = 0"); }
                    }
                    Interlocked.Add(ref _rounds, rounds); Interlocked.Add(ref _without, t.startedWithout.Count); if (t.startedWithout.Count > 0 && strangers == 0) { t.w.log.Add("rounds " + string.Join(",", t.startedWithout)); t.Fault("a round began without one of the two"); } if (strangers > 0) Interlocked.Add(ref _without, -t.startedWithout.Count);
                    foreach (var p in t.people.Where(t.In)) if (p.admin && !t.At(p).admin) t.Fault("the one who ran the lobby does not run it any more");
                    foreach (var p in t.people.Where(t.In)) if (p.role == NetRoles.Proctor && p.pc != t.server) { var q = p; if (!t.Until(() => q.pc.s.StudySummary.Contains("Round " + rounds), 8)) t.Fault("the results are not on the screen of the proctor " + p.name); break; }
                }
            }
            catch (Exception e) { t.Fault("EXCEPTION " + e); }
            if (t.w.errors > 0) t.Fault("errors in the log");
            var f = new List<string>(t.faults);
            if (f.Count > 0) tail = t.Tail(70);
            t.Close();
            return f;
        }

        /// <summary>A plain game with random starts, returns to the lobby, people who join, leave and crash: in the end everybody stands where the server is.</summary>
        private static List<string> Plain(int seed, out string tail)
        {
            var t = new Table(seed, Path.Combine(Temp, "p" + seed + "_" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            var r = new Random(seed * 104729 + 5); tail = "";
            try
            {
                t.w.latency = 0.001 + r.NextDouble() * 0.15; bool dedicated = r.Next(2) == 0;
                if (dedicated) t.Dedicated(); else t.HostHere("Host", "10.0.0.1");
                for (int i = 0; i < 1 + r.Next(5); i++) t.JoinNew(r.Next(3) == 0 ? "Operator" : "P" + i, "10.0.0." + (20 + i)).loadSeconds = 0.7 + r.NextDouble() * 12;
                double end = t.w.now + 150;
                while (t.w.now < end)
                {
                    t.For(r.NextDouble() * r.NextDouble() * 12);
                    var clients = t.people.Where(p => p.pc != t.server).ToList(); var c = clients[r.Next(clients.Count)];
                    var ed = t.people.FirstOrDefault(p => t.In(p) && p.pc.s.CanEdit);
                    switch (r.Next(9))
                    {
                        case 0: case 1: if (ed != null) ed.pc.Do(() => ed.pc.s.StartMatch()); break;
                        case 2: case 3: if (ed != null) ed.pc.Do(() => ed.pc.s.ReturnToLobby()); break;
                        case 4: if (!c.Dead) t.Crash(c); break;
                        case 5: if (!c.Dead) c.pc.Do(() => c.pc.s.Leave()); break;
                        case 6: case 7: if (c.Dead || !t.In(c)) { c.loadSeconds = 0.7 + r.NextDouble() * 12; if (!c.Dead) c.pc.loadSeconds = c.loadSeconds; t.Join(c); } break;
                        case 8: if (ed != null) ed.pc.Do(() => { if (r.Next(2) == 0) ed.pc.s.AddServerBot(); else { var b = ed.pc.s.Lobby.players.FirstOrDefault(p => p.kind == NetPlayerKind.ServerBot); if (b != null) ed.pc.s.Remove(b.id); } ed.pc.s.Lobby.mapIndex = ed.pc.s.Lobby.inMatch ? ed.pc.s.Lobby.mapIndex : r.Next(4); ed.pc.s.MarkLobby(); }); break;
                    }
                }
                t.For(60); // everybody arrives
                var S = t.L; string map = S.inMatch ? LR2.Core.LR2Session.MapScenes[S.mapIndex] : "Menu";
                if (t.server.scene != map) t.Fault("the server is in " + t.server.scene + ", the lobby says " + map);
                if (t.server.s.Loading) t.Fault("the server still loads");
                foreach (var p in t.people)
                {
                    if (p.Dead || p.pc == t.server) continue;
                    var s = p.pc.s;
                    if (s.Role == NetRole.Off) { if (p.pc.scene != "Menu" || p.pc.game != null) t.Fault("someone without a game stands in " + p.pc.scene); continue; }
                    if (!t.In(p)) { t.Fault("a client hangs: " + s.Status); continue; }
                    if (p.pc.scene != map || s.Loading) t.Fault("a client is in " + p.pc.scene + " (loading " + s.Loading + "), the server in " + map);
                    if (s.Lobby.players.Count != S.players.Count || s.Lobby.inMatch != S.inMatch || s.Lobby.mapIndex != S.mapIndex) t.Fault("a client has another lobby than the server");
                    if ((p.pc.game != null && p.pc.game.running) != S.inMatch) t.Fault("a client's match runs: " + (p.pc.game != null) + ", the server's: " + S.inMatch);
                    var q = t.At(p); if (q == null) { t.Fault("the server does not know a client"); continue; }
                    if (S.inMatch && !q.loaded) t.Fault("the server never heard that a client has loaded");
                    if (S.inMatch && !t.server.game.Ents.Any(e => e.id == q.id)) t.Fault("a client has no soldier");
                }
                if (S.inMatch && t.server.game.Ents.Count != S.players.Count) t.Fault(t.server.game.Ents.Count + " soldiers for " + S.players.Count + " players");
            }
            catch (Exception e) { t.Fault("EXCEPTION " + e); }
            if (t.w.errors > 0) t.Fault("errors in the log");
            var f = new List<string>(t.faults); if (f.Count > 0) tail = t.Tail(70); t.Close(); return f;
        }

        /// <summary>Many random runs of one kind on two threads: Turing tests with crashes, the same with more accidents, or plain games.</summary>
        private static void Many(string kind, int runs, int first)
        {
            _more = kind == "more"; bool plain = kind == "plain";
            _rounds = _crashes = _without = _cutMissed = _cutRounds = _cuts = _stops = _strangers = 0;
            int next = first, bad = 0, firstSeed = 0; string firstTail = null;
            var kinds = new Dictionary<string, (int count, int seed)>(); var threads = new Thread[2];
            for (int k = 0; k < threads.Length; k++)
            {
                threads[k] = new Thread(() =>
                {
                    for (;;)
                    {
                        int seed = Interlocked.Increment(ref next) - 1; if (seed >= first + runs) return;
                        string tail; var f = plain ? Plain(seed, out tail) : Chaos(seed, out tail);
                        if (f.Count == 0) continue;
                        lock (Gate)
                        {
                            bad++;
                            foreach (string s in f)
                            {
                                string key = System.Text.RegularExpressions.Regex.Replace(s.Substring(s.IndexOf(' ') + 1), "[0-9]+", "#");
                                kinds[key] = kinds.TryGetValue(key, out var old) ? (old.count + 1, Math.Min(old.seed, seed)) : (1, seed);
                            }
                            if (firstTail == null || seed < firstSeed) { firstTail = "seed " + seed + "\n" + string.Join("\n", f) + "\n" + tail; firstSeed = seed; }
                        }
                    }
                }, 16 * 1024 * 1024);
                threads[k].Start();
            }
            foreach (var th in threads) th.Join();
            Say((bad == 0 ? "ok    " : "FAIL  ") + runs + " random runs (" + kind + ") from seed " + first + ": " + bad + " with a fault");
            if (!plain) Say("      " + _rounds + " rounds, " + _crashes + " crashes, " + _cuts + " cables out, " + _stops + " tests stopped and begun again, " + _strangers + " strangers; "
                + _without + " rounds began without one of the two PCs; a PC crashed in " + _cutRounds + " rounds, " + _cutMissed + " of them not marked");
            foreach (var kv in kinds.OrderByDescending(x => x.Value.count).Take(20)) Say("      " + kv.Value.count + " x " + kv.Key + "   (first seed " + kv.Value.seed + ")");
            if (bad > 0 && Environment.GetEnvironmentVariable("SHOWLOG") == "1") Say(firstTail);
            if (bad > 0) _failed++; else _passed++;
        }

        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; int warm = NetSettings.Options.Count;
            string what = args.Length > 0 ? args[0] : "all"; int runs = args.Length > 1 ? int.Parse(args[1]) : 1000, first = args.Length > 2 ? int.Parse(args[2]) : 1;
            Temp = Path.Combine(Path.GetTempPath(), "lr2netsession_" + Environment.ProcessId); Directory.CreateDirectory(Temp);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (what == "all" || what == "fixed") Fixed();
            if (what == "all" || what == "edit") Edits(4000, first);
            foreach (string kind in new[] { "chaos", "more", "plain" }) if (what == "all" || what == kind) Many(kind, runs, first);
            Say(_passed + " passed, " + _failed + " failed, " + watch.Elapsed.TotalSeconds.ToString("F1") + " s");
            try { Directory.Delete(Temp, true); } catch { }
            return _failed == 0 ? 0 : 1;
        }
    }
}
