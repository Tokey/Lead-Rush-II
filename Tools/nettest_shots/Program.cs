// B320: does the server's check of shot reports (ShotGate) ever refuse an honest player? Whole games are played outside Unity: a
// client that fires, reloads, cuts reloads short, changes the weapon, dies and stalls sends its reports the way NetGame.Client
// does, through the simulated links of the game, to a server that checks them the way NetGame.Server does. One refused round of an
// honest client is a failure. Then changed clients try to fire faster than the gun or without reloading.
//   dotnet run -c Release --project Tools/nettest_shots [-- games [first seed]]      (1000 games in each group take about a minute)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LR2.Net;

static class Program
{
    // rounds per minute, magazine, length of the reload clip, seconds until the magazine sits (a sprint may cut the reload there)
    sealed class GunData
    {
        public string name; public double rpm, clip, seat; public int magazine;
        public ShotGate.Gun Gate => new ShotGate.Gun { interval = 60.0 / rpm, magazine = magazine, pellets = 1, reload = 0.25 * clip, draw = 0.9 * EquipTime };
    }
    const double EquipDelay = 0.3, EquipTime = 0.55;
    static GunData Gun(string name, double rpm, int magazine, double clip, double seat) =>
        new GunData { name = name, rpm = rpm, magazine = magazine, clip = clip, seat = seat };
    static readonly GunData[] Rifles =
    {
        Gun("AK12", 750, 30, 4.467, 1.09), Gun("AK74N", 650, 30, 4.467, 1.09), Gun("FAL", 450, 20, 3.667, 1.11),
        Gun("Mk18", 700, 30, 2.85, 0.74), Gun("SVD", 280, 10, 4.467, 1.09)
    };
    static readonly GunData Pistol = Gun("Mk23", 380, 12, 3.1, 0.80);   // all 12-22: LR2ReloadTiming; 1.24, 1.26, 0.86 and 0.91 before

    enum Player { Honest, DoubleRate, NoReload, DoubleRateNoReload, NoDrawTime }
    enum Line { Presets, Anything, RoundTrip, DeepQueue }

    struct Report { public uint seq; public byte slot; public double fired, since; }
    sealed class Commands { public uint newest; public bool room; public Report[] reports; }
    struct Answer { public uint seen; }          // server to client: the newest report it has
    struct Question { public uint number; }      // server to client and back: the round trip
    struct Life { public bool alive; }

    sealed class Result { public int fired, taken, late; public readonly int[] refused = new int[5]; public string first = ""; }

    static Result Play(int seed, double seconds, Player player, Line line, double roundTrip = 0.0)
    {
        var rng = new Random(seed);
        double U() => rng.NextDouble();
        double R(double a, double b) => a + (b - a) * rng.NextDouble();
        var result = new Result();
        bool wild = line == Line.Anything;
        bool fast = player == Player.DoubleRate || player == Player.DoubleRateNoReload, endless = player == Player.NoReload || player == Player.DoubleRateNoReload;

        // ---- the line between the two PCs
        var up = new NetConditioner((ulong)rng.Next()); var down = new NetConditioner((ulong)rng.Next());
        if (line == Line.DeepQueue) up.MaxQueueMs = down.MaxQueueMs = (float)R(500, 3000);
        NetCondition NewCondition()
        {
            var c = new NetCondition();
            if (line == Line.RoundTrip) c.up.delayMs = c.down.delayMs = (float)(roundTrip * 500.0);
            else if (line == Line.DeepQueue)
            {
                // a home line whose buffer fills and empties again: its rate changes around what the game needs
                c.up.delayMs = c.down.delayMs = (float)R(5, 60);
                c.up.rateKbps = (float)(U() < 0.5 ? R(40, 200) : R(200, 2000));
            }
            else if (!wild || U() < 0.4) return NetCondition.Preset(NetCondition.PresetNames[rng.Next(NetCondition.PresetNames.Length)]);
            else foreach (var l in new[] { c.up, c.down })
            {
                // the whole range of the CONDITIONS page
                l.delayMs = (float)(U() < 0.7 ? R(0, 200) : R(0, 2000)); l.jitterMs = (float)(U() < 0.6 ? R(0, 30) : R(0, 500));
                l.jitterShape = (NetJitterShape)rng.Next(3); l.jitterCorrelation = (float)(U() < 0.5 ? 0 : R(0, 0.99));
                l.lossPercent = (float)(U() < 0.5 ? R(0, 5) : R(0, 90)); l.lossModel = (NetLossModel)rng.Next(2); l.burstLength = (float)R(1, 50);
                l.duplicatePercent = (float)R(0, 50); l.reorderPercent = (float)R(0, 50); l.reorderMs = (float)R(0, 500);
                l.rateKbps = U() < 0.7 ? 0f : (float)R(16, 2000);
                l.spikeEverySeconds = U() < 0.6 ? 0f : (float)R(2, 60); l.spikeMs = (float)R(0, 5000);
            }
            c.Limit();
            return c;
        }
        var condition = NewCondition();
        bool changing = line == Line.DeepQueue || wild && U() < 0.3;
        double nextChange = R(5, 30);
        var sent = new Dictionary<int, object>(); int tag = 0;
        var bytes = new byte[2000];
        void Send(NetConditioner to, NetLink link, double now, object what, int length, bool reliable)
        {
            sent[++tag] = what; to.Link = link; to.Send(now, bytes, 0, length, reliable, tag);
        }

        // ---- the player's PC
        double clientFps = R(25, 240), clock = 1.0 + R(-0.02, 0.02), commandHz = rng.Next(3) == 0 ? R(10, 120) : 60;
        const int redundancy = 3, commandsPerPacket = 20;
        var guns = new[] { Rifles[rng.Next(Rifles.Length)], Pistol };
        var magazine = new[] { guns[0].magazine, guns[1].magazine };
        int slot = 0, pending = -1, mode = 0, newCommands = 0;
        double game = 0, switchAt = 0, ready = 0, nextShot = 0, reloadEnd = 0, reloadSeat = 0, modeUntil = 0, sendTime = 0, nextClient = 0;
        double reloads = U() < 0.5 ? 0.35 : 0.8, switches = U() < 0.5 ? 0.25 : 0.7; // how often this player does it
        bool alive = true, reloading = false, cut = false, wantReload = false, wantSwitch = false;
        var waiting = new List<Report>(); uint shot = 0, command = 0;
        var asked = new List<Question>();
        void Reload()
        {
            reloading = true;
            reloadEnd = game + (magazine[slot] == 0 ? guns[slot].clip * 0.64 : guns[slot].seat * 1.05);
            reloadSeat = game + guns[slot].seat;
        }

        // ---- the server
        double serverFps = R(20, 240), snapshotHz = rng.Next(3) == 0 ? R(5, 120) : 60, nextServer = 0, lastServer = 0, snapshotTime = 0;
        var gate = new ShotGate(0.0); uint seen = 0; bool there = true; // there: alive on the server
        double respawnAt = 0, killAt = U() < 0.7 ? R(3, 25) : 1e9, respawnDelay = U() < 0.2 ? 0.0 : R(0.5, 5);
        var intake = new DelayLine<Report>(); double delay = 0, wantedDelay = 0; // the time delay technique
        var trip = new RttEstimator(); double nextQuestion = 0; uint number = 0; var questionAt = new Dictionary<uint, double>();

        for (double t = 0; t < seconds;)
        {
            if (changing && t > nextChange) { condition = NewCondition(); nextChange = t + R(4, 20); }
            if (nextClient <= nextServer)
            {
                t = nextClient;
                double dt = R(0.8, 1.25) / clientFps;
                if (U() < 0.0015) dt += R(0.05, 0.8);
                if (wild && U() < 0.0002) dt += R(1, 6);
                nextClient = t + dt;
                game += Math.Min(dt, 0.333) * clock;
                while (down.TryReceive(t, out var p))
                    switch (sent[p.tag])
                    {
                        case Answer a: waiting.RemoveAll(r => (int)(r.seq - a.seen) <= 0); break;
                        case Question q: asked.Add(q); break;
                        case Life life:
                            alive = life.alive; reloading = false; pending = -1;
                            if (alive) { magazine[0] = guns[0].magazine; magazine[1] = guns[1].magazine; slot = 0; ready = game + EquipTime; }
                            break;
                    }
                foreach (var q in asked) Send(up, condition.up, t, q, 5, false);
                asked.Clear();
                if (alive)
                {
                    int parts = Math.Clamp((int)Math.Ceiling(Math.Min(dt, 1.0) / 0.1 - 1e-4), 1, 10);
                    newCommands += parts; command += (uint)parts;
                    if (game > modeUntil)
                    {
                        mode = Math.Min(rng.Next(4), 3) % 3; // 0 nothing, 1 the trigger held, 2 single presses
                        modeUntil = game + (mode == 0 ? (U() < 0.2 ? R(1, 12) : R(0.05, 1.0)) : R(0.1, 5));
                        wantReload |= U() < reloads; wantSwitch |= U() < switches; cut = U() < 0.5;
                    }
                    if (wantReload && pending < 0 && !reloading && game >= ready) { wantReload = false; if (magazine[slot] <= guns[slot].magazine) Reload(); }
                    if (wantSwitch && pending < 0) { wantSwitch = false; pending = 1 - slot; switchAt = game + (player == Player.NoDrawTime ? 0.0 : EquipDelay); reloading = false; }
                    if (pending >= 0 && game >= switchAt) { slot = pending; pending = -1; ready = game + (player == Player.NoDrawTime ? 0.0 : EquipTime); }
                    if (reloading && (game >= reloadEnd || cut && game >= reloadSeat)) { magazine[slot] = guns[slot].magazine + (magazine[slot] > 0 ? 1 : 0); reloading = false; }
                    bool trigger = mode == 1 || mode == 2 && U() < 0.3;
                    if (trigger && pending < 0 && !reloading && game >= nextShot && game >= ready)
                    {
                        if (magazine[slot] > 0 || endless)
                        {
                            magazine[slot]--;
                            nextShot = game + 60.0 / guns[slot].rpm * (fast ? 0.5 : 1.0);
                            waiting.Add(new Report { seq = ++shot, slot = (byte)slot, fired = t }); result.fired++;
                            if (waiting.Count > ShotGate.MaxWaiting) waiting.RemoveAt(0);
                        }
                        else Reload(); // an empty gun reloads by itself
                    }
                }
                sendTime += dt;
                if ((newCommands > 0 || waiting.Count > 0) && sendTime >= 1.0 / commandHz - 1e-4)
                {
                    sendTime = Math.Min(sendTime - 1.0 / commandHz, 1.0 / commandHz);
                    int total = (int)Math.Min(command, 128), start = Math.Max(0, total - Math.Min(newCommands, total) - redundancy);
                    do
                    {
                        int n = Math.Min(total - start, commandsPerPacket);
                        start += n;
                        int m = start >= total ? Math.Min(waiting.Count, ShotGate.ReportsPerPacket) : 0;
                        Send(up, condition.up, t, new Commands
                        {
                            newest = command - (uint)(total - start), room = n > 0 && n < commandsPerPacket && m < ShotGate.ReportsPerPacket,
                            reports = waiting.Take(m).ToArray()
                        }, 40 + n * 35 + m * 38, false);
                    } while (start < total);
                    newCommands = 0;
                }
            }
            else
            {
                t = nextServer;
                double dt = R(0.8, 1.25) / serverFps;
                if (U() < 0.001) dt += R(0.05, 1.0);
                if (wild && U() < 0.0002) dt += R(1, 6);
                nextServer = t + dt;
                double passed = t - lastServer; lastServer = t;
                while (up.TryReceive(t, out var p))
                    if (sent[p.tag] is Question q) { if (questionAt.TryGetValue(q.number, out double at)) { trip.Offer(t - at); questionAt.Remove(q.number); } }
                    else
                    {
                        var c = (Commands)sent[p.tag];
                        double since = gate.PacketCame(t, c.newest, c.room, trip.Last);
                        foreach (var r in c.reports)
                        {
                            if ((int)(r.seq - seen) <= 0) continue;
                            seen = r.seq;
                            var copy = r; copy.since = since;
                            intake.Push(t, copy, delay);
                        }
                    }
                trip.Take();
                if (t >= nextQuestion) { nextQuestion = t + 0.2; questionAt[++number] = t; Send(down, condition.down, t, new Question { number = number }, 5, false); }
                if (U() < 0.002) wantedDelay = U() < 0.5 ? 0 : R(0, 0.5);
                delay = delay < wantedDelay ? Math.Min(wantedDelay, delay + passed) : Math.Max(wantedDelay, delay - passed * 4);

                if (!there) gate.Dead(t);
                if (there && t >= killAt) { there = false; Send(down, condition.down, t, new Life { alive = false }, 40, true); respawnAt = t + respawnDelay; }
                if (!there && t >= respawnAt) { there = true; gate.NewLife(t); Send(down, condition.down, t, new Life { alive = true }, 40, true); killAt = t + R(2, 25); }

                intake.Retime(delay);
                while (intake.TryPop(t, out var r))
                {
                    if (!there) { result.late++; continue; }
                    var gun = guns[r.slot];
                    var why = gate.Take(t, r.since, gun.Gate, r.slot, 0);
                    if (why == ShotGate.Refusal.None) { result.taken++; continue; }
                    result.refused[(int)why]++;
                    if (result.first == "") result.first = $"seed {seed}: at {t:0.00} s a round of the {gun.name}, fired at {r.fired:0.00} s, was refused ({why}); {condition.Summary()}";
                }
                snapshotTime += passed;
                if (snapshotTime >= 1.0 / snapshotHz - 1e-4)
                {
                    snapshotTime = Math.Min(snapshotTime - 1.0 / snapshotHz, 1.0 / snapshotHz);
                    Send(down, condition.down, t, new Answer { seen = seen }, 300, false);
                }
            }
        }
        return result;
    }

    static readonly ParallelOptions TwoCores = new ParallelOptions { MaxDegreeOfParallelism = 2 };
    static int _fail;

    static void Check(string name, bool ok, string detail)
    {
        if (!ok) _fail++;
        Console.WriteLine((ok ? "pass  " : "FAIL  ") + name + "  [" + detail + "]");
    }

    static void Honest(string name, int games, int firstSeed, Line line, double roundTrip = 0.0)
    {
        long fired = 0, taken = 0, late = 0, refused = 0;
        var bad = new List<string>();
        Parallel.For(0, games, TwoCores, i =>
        {
            var r = Play(firstSeed + i, 120.0, Player.Honest, line, roundTrip);
            lock (bad) { fired += r.fired; taken += r.taken; late += r.late; refused += r.refused.Sum(); if (r.first != "") bad.Add(r.first); }
        });
        Check("no honest round refused, " + name, refused == 0, $"{games} games, {fired} rounds fired, {taken} taken, {late} came after the death, {refused} refused");
        foreach (string s in bad.Take(5)) Console.WriteLine("        " + s);
    }

    /// <summary>Rounds that come out at once when a changed client has fired nothing for a while. Its packets say all the time that more
    /// reports wait (banked), or are those of an honest client.</summary>
    static int AtOnce(double quiet, bool banked)
    {
        var gate = new ShotGate(0.0);
        double since = 0.0, t = 0.0; uint n = 0;
        for (; t < quiet; t += 1.0 / 60.0) since = gate.PacketCame(t, ++n, !banked, 0.03);
        int rounds = 0;
        while (rounds < 5000 && gate.Take(t, since, Rifles[0].Gate, 0, 0) == ShotGate.Refusal.None) rounds++;
        return rounds;
    }

    static int Main(string[] args)
    {
        int games = args.Length > 0 ? int.Parse(args[0]) : 300, first = args.Length > 1 ? int.Parse(args[1]) : 0;
        Honest("the presets of the CONDITIONS page", games, first + 1000, Line.Presets);
        Honest("any condition that page allows, changed while playing", games, first + 10000000, Line.Anything);
        Honest("round trip 1 s", games, first + 20000000, Line.RoundTrip, 1.0);
        Honest("round trip 2 s", games, first + 30000000, Line.RoundTrip, 2.0);
        Honest("round trip 4 s", games, first + 40000000, Line.RoundTrip, 4.0);
        Honest("a home line whose queue fills and empties", games, first + 50000000, Line.DeepQueue);

        foreach (Player player in Enum.GetValues(typeof(Player)))
        {
            long fired = 0, taken = 0; var refused = new long[5];
            Parallel.For(0, Math.Min(games, 200), TwoCores, i =>
            {
                var r = Play(7000 + i, 120.0, player, Line.RoundTrip, 0.03);
                lock (refused) { fired += r.fired; taken += r.taken; for (int k = 0; k < 5; k++) refused[k] += r.refused[k]; }
            });
            Console.WriteLine($"      {player,-20} fired {fired,8}  taken {taken,8}  refused: rate {refused[1]}, draw {refused[2]}, reload {refused[3]}");
        }
        int calm = AtOnce(60.0, false), saved = AtOnce(600.0, true);
        double perSecond = Rifles[0].rpm / 60.0;     // the gate saves up time, so the limits are seconds of fire (1.3 and 26)
        Check("rounds at once after a pause", calm <= 1.3 * perSecond, calm + $" rounds of the AK-12, which fires {perSecond:0.0} in a second");
        Check("time saved up behind packets that claim to be full", saved <= 26.0 * perSecond, saved + " rounds after ten minutes, no more than 26 s of fire");

        var gate = new ShotGate(0.0); var shotgun = Rifles[0].Gate; shotgun.pellets = 8;
        bool ok = gate.Take(1.0, 0.0, shotgun, 0, 0) == ShotGate.Refusal.None;
        for (int i = 1; i < 8; i++) ok &= gate.Take(1.0, 0.0, shotgun, 0, i) == ShotGate.Refusal.None;
        ok &= gate.Take(1.0, 0.0, shotgun, 0, 8) == ShotGate.Refusal.Pellets;
        ok &= gate.Take(1.2, 0.0, shotgun, 0, 0) == ShotGate.Refusal.None && gate.Take(1.2, 0.0, shotgun, 1, 1) == ShotGate.Refusal.Pellets;
        Check("pellets belong to a round of the same gun", ok, "8 pellets");
        Console.WriteLine(_fail == 0 ? "all passed" : _fail + " failed");
        return _fail;
    }
}
