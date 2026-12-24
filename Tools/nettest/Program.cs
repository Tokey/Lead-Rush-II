// B320: tests of the network core. No test framework: each check prints one line and the exit code is the number of failures.
using System;
using System.Collections.Generic;
using LR2.Net;

static class Program
{
    static int _fail, _pass;

    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "pass  " : "FAIL  ") + name + (detail.Length > 0 ? "  [" + detail + "]" : ""));
    }

    static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    static int Main()
    {
        Buffers();
        Cells();
        Settings();
        ConditionerDelay();
        ConditionerLoss();
        ConditionerReliable();
        ConditionerRate();
        DelayLines();
        Commands();
        Playback();
        Ring();
        Adaptive();
        Warp();
        Console.WriteLine($"{_pass} passed, {_fail} failed");
        return _fail;
    }

    static void Buffers()
    {
        var w = new NetWriter(4);
        w.Byte(200); w.Bool(true); w.U16(65000); w.I16(-1234); w.U32(4000000000u); w.I32(-5); w.F32(3.25f); w.F64(-1e100);
        w.String("héllo"); w.String(""); w.Time(1234.5678); w.Angle(-90f); w.Ranged16(-45f, 90f); w.Unit8(0.5f); w.Frac8(0.25f);
        var r = new NetReader(w.Data, 0, w.Length);
        bool ok = r.Byte() == 200 && r.Bool() && r.U16() == 65000 && r.I16() == -1234 && r.U32() == 4000000000u && r.I32() == -5
                  && r.F32() == 3.25f && r.F64() == -1e100 && r.String() == "héllo" && r.String() == ""
                  && Near(r.Time(), 1234.5678, 0.0001) && Near(r.Angle(), 270.0, 0.01) && Near(r.Ranged16(90f), -45.0, 0.01)
                  && Near(r.Unit8(), 0.5, 0.01) && Near(r.Frac8(), 0.25, 0.01);
        Check("buffer round trip", ok && r.Ok && r.Remaining == 0);
        var bad = new NetReader(w.Data, 0, 3);
        bad.U32(); bad.String();
        Check("short packet reads zero and flags it", !bad.Ok);

        var c = new NetCommand { seq = 77, dt = 0.00694f, moveX = -1f, moveY = 0.5f, yaw = 359.5f, pitch = -88f, buttons = NetCommand.Fire | NetCommand.Jump,
            lean = -1, weaponSlot = 2, attachmentSlot = -1, viewTime = 100.1234, flags = NetCommand.HasAim, aimOx = 0.1f, aimOy = 1.6f, aimOz = -0.2f, aimYaw = 12f, aimPitch = -3f };
        w.Reset(); c.Write(w);
        r = new NetReader(w.Data, 0, w.Length);
        var d = NetCommand.Read(ref r);
        Check("command round trip", r.Ok && d.seq == 77 && Near(d.dt, c.dt, 0.00002) && Near(d.moveX, -1, 0.01) && Near(d.moveY, 0.5, 0.01)
              && Near(d.yaw, 359.5, 0.01) && Near(d.pitch, -88, 0.01) && d.buttons == c.buttons && d.lean == -1 && d.weaponSlot == 2
              && d.attachmentSlot == -1 && Near(d.viewTime, 100.1234, 0.0001) && Near(d.aimOy, 1.6, 0.001) && Near(d.aimYaw, 12, 0.01), w.Length + " bytes");
    }

    // B329: the cells of a wall as runs
    static void Cells()
    {
        var w = new NetWriter(4);
        uint[] numbers = { 0, 1, 127, 128, 16383, 16384, 2097151, 2097152, 268435455, 268435456, uint.MaxValue };
        foreach (uint n in numbers) w.Var(n);
        var r = new NetReader(w.Data, 0, w.Length);
        bool ok = true;
        foreach (uint n in numbers) ok &= r.Var() == n;
        ok &= r.Ok && r.Remaining == 0;
        r = new NetReader(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x01 }, 0, 6);
        r.Var();
        Check("numbers of 1 to 5 bytes", ok && !r.Ok, w.Length + " bytes for " + numbers.Length);

        var rnd = new Random(5);
        var got = new List<int>();
        long bytes = 0, all = 0;
        bool same = true, refused = true;
        for (int turn = 0; turn < 1000; turn++)
        {
            int size = rnd.Next(1, 20000);
            var set = new SortedSet<int>();
            for (int b = rnd.Next(0, 40); b > 0; b--) for (int k = rnd.Next(size), end = Math.Min(size, k + rnd.Next(1, 60)); k < end; k++) set.Add(k);
            if (turn % 7 == 0) { set.Add(0); set.Add(size - 1); }
            var cells = new List<int>(set);
            w.Reset(); NetCells.Write(w, cells); w.Byte(77);
            bytes += w.Length - 1; all += cells.Count;
            r = new NetReader(w.Data, 0, w.Length);
            same &= NetCells.Read(ref r, got, size) && r.Byte() == 77 && r.Ok && r.Remaining == 0 && got.Count == cells.Count;
            for (int i = 0; i < got.Count && same; i++) same = got[i] == cells[i];
            if (cells.Count == 0) continue;
            r = new NetReader(w.Data, 0, w.Length);
            refused &= !NetCells.Read(ref r, got, cells[cells.Count - 1]) && !r.Ok && got.Count == 0;     // the wall ends one cell too early
            r = new NetReader(w.Data, 0, w.Length - 2);
            refused &= !NetCells.Read(ref r, got, size) && got.Count == 0;                                // cut off
        }
        Check("cells of a wall round trip", same, all + " cells in " + bytes + " bytes");
        Check("cells past the wall or cut off are refused", refused);
    }

    static void Settings()
    {
        var s = new NetSettings();
        int n = NetSettings.Options.Count;
        Check("settings table is filled", n > 80, n + " settings");
        s.rewindCapMs = 123f; s.remoteMode = NetRemoteMode.Extrapolation; s.timeWarp = false; s.snapshotHz = 30; s.atdDetector = NetAtdDetector.ProximityAndSight;
        string text = s.Serialize();
        var t = new NetSettings();
        int applied = t.Apply(text);
        Check("settings round trip", applied == n && t.rewindCapMs == 123f && t.remoteMode == NetRemoteMode.Extrapolation && !t.timeWarp
              && t.snapshotHz == 30 && t.atdDetector == NetAtdDetector.ProximityAndSight && t.Hash() == s.Hash(), text.Length + " chars");
        var u = new NetSettings();
        u.Apply("timeWarp=off;nonsense=3;rewindShare=0.5;remoteMode=LatestState;;=");
        Check("settings accept names and skip unknown keys", !u.timeWarp && u.rewindShare == 0.5f && u.remoteMode == NetRemoteMode.LatestState);
        Check("hash changes with a setting", new NetSettings().Hash() != u.Hash());
        bool help = true;
        foreach (var o in NetSettings.Options) if (string.IsNullOrEmpty(o.Info.Help) || string.IsNullOrEmpty(o.Info.Label)) help = false;
        Check("every setting has a label and help", help);
        foreach (string p in NetSettings.PresetNames) NetSettings.Preset(p);
        Check("presets build", !NetSettings.Preset("Raw").predictMovement && NetSettings.Preset("Adaptive delay").incomingDelay == NetDelayMode.Adaptive);

        var c = NetCondition.Preset("Wi-Fi");
        var w = new NetWriter(); c.Write(w);
        var r = new NetReader(w.Data, 0, w.Length);
        var c2 = new NetCondition(); c2.Read(ref r);
        Check("condition round trip", r.Ok && c2.up.delayMs == c.up.delayMs && c2.down.lossModel == NetLossModel.Bursts && c2.preset == "Wi-Fi" && c2.Summary() == c.Summary(), c.Summary());
    }

    static List<(double sent, double got, int id)> Run(NetConditioner nc, double seconds, double rate, bool reliable, int size = 60)
    {
        var res = new List<(double, double, int)>();
        var sentAt = new Dictionary<int, double>();
        double step = 0.001, next = 0.0;
        int id = 0;
        var buf = new byte[size];
        for (double now = 0.0; now < seconds + 3.0; now += step)
        {
            while (now >= next && next < seconds)
            {
                buf[0] = (byte)id; buf[1] = (byte)(id >> 8); buf[2] = (byte)(id >> 16);
                sentAt[id] = next;
                nc.Send(next, buf, 0, size, reliable, id);
                id++;
                next += 1.0 / rate;
            }
            while (nc.TryReceive(now, out var p)) res.Add((sentAt[p.tag], now, p.tag));
        }
        return res;
    }

    static void ConditionerDelay()
    {
        var nc = new NetConditioner(1);
        nc.Link.delayMs = 80f;
        var a = Run(nc, 5.0, 60.0, false);
        double mean = 0; foreach (var x in a) mean += x.got - x.sent; mean /= a.Count;
        Check("fixed delay", a.Count >= 300 && a.Count <= 301 && Near(mean, 0.080, 0.002), $"{a.Count} packets, mean {mean * 1000:0.0} ms");

        nc = new NetConditioner(2);
        nc.Link.delayMs = 80f; nc.Link.jitterMs = 20f; nc.Link.jitterShape = NetJitterShape.Normal;
        a = Run(nc, 20.0, 60.0, false);
        mean = 0; foreach (var x in a) mean += x.got - x.sent; mean /= a.Count;
        double var = 0; foreach (var x in a) var += Math.Pow(x.got - x.sent - mean, 2); var = Math.Sqrt(var / a.Count);
        bool ordered = true; for (int i = 1; i < a.Count; i++) if (a[i].id < a[i - 1].id) ordered = false;
        Check("jitter keeps order and spreads delay", ordered && var > 0.008 && mean > 0.078, $"mean {mean * 1000:0.0} ms, deviation {var * 1000:0.0} ms");

        nc = new NetConditioner(3);
        nc.Link.delayMs = 50f; nc.Link.reorderPercent = 10f; nc.Link.reorderMs = 40f;
        a = Run(nc, 20.0, 60.0, false);
        int outOfOrder = 0; for (int i = 1; i < a.Count; i++) if (a[i].id < a[i - 1].id) outOfOrder++;
        Check("reordering", outOfOrder > 60 && outOfOrder < 200 && a.Count == 1200, outOfOrder + " of 1200 late");

        nc = new NetConditioner(4);
        nc.Link.delayMs = 10f; nc.Link.duplicatePercent = 5f;
        a = Run(nc, 20.0, 60.0, false);
        Check("duplication", a.Count > 1230 && a.Count < 1300, a.Count + " for 1200 sent");

        nc = new NetConditioner(5);
        nc.Link.delayMs = 20f; nc.Link.spikeEverySeconds = 5f; nc.Link.spikeMs = 300f;
        a = Run(nc, 30.0, 60.0, false);
        double worst = 0; foreach (var x in a) worst = Math.Max(worst, x.got - x.sent);
        Check("lag spike holds and releases", a.Count >= 1800 && a.Count <= 1801 && worst > 0.30 && worst < 0.325, $"worst {worst * 1000:0} ms");
    }

    static void ConditionerLoss()
    {
        var nc = new NetConditioner(7);
        nc.Link.lossPercent = 10f;
        var a = Run(nc, 100.0, 60.0, false);
        double loss = 1.0 - a.Count / 6000.0;
        Check("random loss rate", Near(loss, 0.10, 0.015), $"{loss * 100:0.0}%");

        nc = new NetConditioner(8);
        nc.Link.lossPercent = 10f; nc.Link.lossModel = NetLossModel.Bursts; nc.Link.burstLength = 5f;
        a = Run(nc, 400.0, 60.0, false);
        loss = 1.0 - a.Count / 24000.0;
        var got = new HashSet<int>(); foreach (var x in a) got.Add(x.id);
        int bursts = 0, lost = 0; bool inBurst = false;
        for (int i = 0; i < 24000; i++)
        {
            if (!got.Contains(i)) { lost++; if (!inBurst) { bursts++; inBurst = true; } }
            else inBurst = false;
        }
        double meanBurst = bursts > 0 ? (double)lost / bursts : 0;
        Check("burst loss rate and burst length", Near(loss, 0.10, 0.03) && Near(meanBurst, 5.0, 1.2), $"{loss * 100:0.0}%, mean burst {meanBurst:0.0}");
    }

    static void ConditionerReliable()
    {
        var nc = new NetConditioner(9);
        nc.Link.delayMs = 40f; nc.Link.lossPercent = 20f; nc.Link.jitterMs = 10f; nc.Link.reorderPercent = 20f; nc.Link.duplicatePercent = 10f;
        var a = Run(nc, 30.0, 30.0, true);
        bool ordered = true; for (int i = 0; i < a.Count; i++) if (a[i].id != i) ordered = false;
        double worst = 0, mean = 0; foreach (var x in a) { worst = Math.Max(worst, x.got - x.sent); mean += x.got - x.sent; }
        mean /= a.Count;
        Check("reliable: nothing lost, order kept, loss costs time", a.Count == 900 && ordered && worst > 0.15 && mean > 0.045, $"mean {mean * 1000:0} ms, worst {worst * 1000:0} ms");
    }

    static void ConditionerRate()
    {
        var nc = new NetConditioner(10);
        nc.Link.rateKbps = 64f; // 8000 bytes per second; 60 packets of 128 bytes with headers is 9360
        var a = Run(nc, 20.0, 60.0, false, 128);
        double share = a.Count / 1200.0;
        Check("rate limit drops the excess", share > 0.80 && share < 0.90, $"{share * 100:0}% passed");
    }

    static void DelayLines()
    {
        var d = new DelayLine<int>();
        var outOrder = new List<int>();
        double delay = 0.1;
        for (int i = 0; i < 200; i++)
        {
            double now = i * 0.01;
            if (i == 100) { delay = 0.02; d.Retime(delay); }
            d.Push(now, i, delay);
            while (d.TryPop(now, out int v)) outOrder.Add(v);
        }
        bool ordered = true; for (int i = 1; i < outOrder.Count; i++) if (outOrder[i] != outOrder[i - 1] + 1) ordered = false;
        Check("delay line keeps order when the delay falls", ordered && outOrder.Count >= 197, outOrder.Count + " out");
    }

    static void Commands()
    {
        // client at 144 fps, server at 60 fps: every command is stepped once, in order, and the queue stays short
        var q = new CommandQueue();
        var steps = new List<NetCommand>();
        double clientT = 0, serverT = 0; uint seq = 0; int stepped = 0; double steppedTime = 0; bool order = true; uint last = 0; double idleSum = 0;
        for (int frame = 0; frame < 600; frame++)
        {
            serverT += 1.0 / 60.0;
            while (clientT < serverT) { seq++; q.Enqueue(new NetCommand { seq = seq, dt = 1f / 144f }); clientT += 1.0 / 144.0; }
            q.Drain(1.0 / 60.0, 0.15, steps, out float idle);
            idleSum += idle;
            foreach (var c in steps) { if (c.seq != last + 1) order = false; last = c.seq; stepped++; steppedTime += c.dt; }
        }
        Check("144 fps commands on a 60 fps server", order && stepped >= seq - 3 && Near(steppedTime, 10.0, 0.05) && idleSum == 0 && q.DroppedCommands == 0, $"{stepped} of {seq}, queue {q.Count}");

        // client at 30 fps, server at 144 fps
        q = new CommandQueue(); clientT = 0; serverT = 0; seq = 0; stepped = 0; steppedTime = 0; idleSum = 0;
        for (int frame = 0; frame < 1440; frame++)
        {
            serverT += 1.0 / 144.0;
            while (clientT < serverT) { seq++; q.Enqueue(new NetCommand { seq = seq, dt = 1f / 30f }); clientT += 1.0 / 30.0; }
            q.Drain(1.0 / 144.0, 0.15, steps, out float idle);
            idleSum += idle; stepped += steps.Count; foreach (var c in steps) steppedTime += c.dt;
        }
        Check("30 fps commands on a 144 fps server", stepped >= seq - 2 && Near(steppedTime, 10.0, 0.1) && idleSum == 0, $"{stepped} of {seq}");

        // duplicates from redundancy are ignored
        q = new CommandQueue();
        for (uint i = 1; i <= 10; i++) { q.Enqueue(new NetCommand { seq = i, dt = 0.01f }); if (i > 2) q.Enqueue(new NetCommand { seq = i - 2, dt = 0.01f }); }
        Check("repeated commands are ignored", q.Count == 10 && q.Duplicates == 8);

        // a stall of 0.5 s, then the held commands arrive at once: the server idles, then drops what is beyond the slack and keeps one-shots
        q = new CommandQueue(); seq = 0; idleSum = 0; stepped = 0;
        for (int frame = 0; frame < 60; frame++) { seq++; q.Enqueue(new NetCommand { seq = seq, dt = 1f / 60f }); q.Drain(1.0 / 60.0, 0.1, steps, out float idle); idleSum += idle; }
        for (int frame = 0; frame < 30; frame++) { q.Drain(1.0 / 60.0, 0.1, steps, out float idle); idleSum += idle; }
        for (int i = 0; i < 30; i++) { seq++; q.Enqueue(new NetCommand { seq = seq, dt = 1f / 60f, buttons = i == 0 ? NetCommand.Jump : 0 }); }
        bool jumpSeen = false;
        for (int frame = 0; frame < 30; frame++)
        {
            seq++; q.Enqueue(new NetCommand { seq = seq, dt = 1f / 60f });
            q.Drain(1.0 / 60.0, 0.1, steps, out float idle);
            foreach (var c in steps) if (c.Has(NetCommand.Jump)) jumpSeen = true;
        }
        Check("stall: idle steps, late burst cut to the slack, one-shot kept", idleSum > 0.35 && q.DroppedCommands > 10 && jumpSeen && q.QueuedSeconds < 0.2,
              $"idle {idleSum:0.00} s, dropped {q.DroppedCommands}, queue {q.QueuedSeconds * 1000:0} ms");

        // a client that sends 20 percent more time than passes (speed hack or fast clock) gains nothing
        q = new CommandQueue(); seq = 0; steppedTime = 0;
        for (int frame = 0; frame < 600; frame++)
        {
            seq++; q.Enqueue(new NetCommand { seq = seq, dt = 0.02f });
            q.Drain(1.0 / 60.0, 0.15, steps, out _);
            foreach (var c in steps) steppedTime += c.dt;
        }
        Check("commands cannot run faster than real time", steppedTime < 10.2 && q.DroppedCommands > 50, $"{steppedTime:0.00} s stepped in 10 s");
    }

    static void Playback()
    {
        // snapshots at 60 Hz through 50 ms delay with jitter; the clock must sit one delay behind arrivals and run smoothly
        var clock = new PlaybackClock();
        var nc = new NetConditioner(21);
        nc.Link.delayMs = 50f; nc.Link.jitterMs = 8f;
        var rng = new NetRng(5);
        double delay = 0.05, maxRateErr = 0, sumErr = 0; int n = 0; double nextSnap = 0;
        var buf = new byte[8];
        for (double now = 0; now < 30.0; now += 1.0 / 144.0)
        {
            while (nextSnap <= now)
            {
                long ticks = (long)Math.Round(nextSnap * 1e6);
                for (int i = 0; i < 8; i++) buf[i] = (byte)(ticks >> (8 * i));
                nc.Send(nextSnap, buf, 0, 8, false);
                nextSnap += 1.0 / 60.0;
            }
            while (nc.TryReceive(now, out var p))
            {
                long ticks = 0; for (int i = 0; i < 8; i++) ticks |= (long)p.data[i] << (8 * i);
                clock.OnSnapshot(ticks / 1e6, now);
            }
            double t = clock.Advance(now, 1.0 / 144.0, delay);
            if (now > 3.0)
            {
                double err = (now - 0.05 - delay) - t; // server time shown should be now minus the trip minus the delay
                sumErr += Math.Abs(err); n++;
                maxRateErr = Math.Max(maxRateErr, Math.Abs(clock.LastRate - 1.0));
            }
        }
        Check("playback clock holds its delay", sumErr / n < 0.006 && maxRateErr < 0.05 && clock.Snaps == 0, $"mean error {sumErr / n * 1000:0.0} ms, rate within {maxRateErr * 100:0.0}%");
        double ad = clock.AdaptiveDelay(3.0, 0.015, 0.25);
        Check("adaptive interpolation delay follows jitter", ad > 0.025 && ad < 0.08, $"{ad * 1000:0} ms at 8 ms jitter");
    }

    static void Ring()
    {
        var ring = new TimedRing<int>(8);
        for (int i = 0; i < 12; i++) ring.Add(i * 0.1, i);
        bool ok = ring.Count == 8 && ring.ValueAt(0) == 4 && ring.Newest == 11;
        ring.Bracket(0.75, out int a, out int b, out double t);
        ok &= ring.ValueAt(a) == 7 && ring.ValueAt(b) == 8 && Near(t, 0.5, 1e-6);
        ring.Bracket(5.0, out a, out b, out t);
        ok &= ring.ValueAt(b) == 11 && t > 1.0;
        ring.Bracket(0.0, out a, out b, out t);
        ok &= ring.ValueAt(a) == 4 && t < 0.0;
        Check("ring keeps the newest and brackets a time", ok);
        ring = new TimedRing<int>(8);
        ring.Add(1.0, 10); ring.Add(3.0, 30); ring.Add(2.0, 20); ring.Add(2.0, 99);
        Check("ring sorts a late arrival and drops a double", ring.Count == 3 && ring.ValueAt(1) == 20 && ring.ValueAt(2) == 30);
    }

    static void Adaptive()
    {
        double dt = 1.0 / 100.0;
        // instant
        var c = new AdaptiveDelayController { RampUpMs = 0, RampDownMs = 0 };
        c.Update(dt, true, 100f);
        Check("adaptive delay: instant", c.CurrentMs == 100f);
        c.Update(dt, false, 0f);
        Check("adaptive delay: instant off", c.CurrentMs == 0f && c.Changes == 2);

        // smooth 1 s up, 2 s down
        c = new AdaptiveDelayController { RampUpMs = 1000, RampDownMs = 2000 };
        for (int i = 0; i < 50; i++) c.Update(dt, true, 100f);
        bool half = Near(c.CurrentMs, 50f, 2f);
        for (int i = 0; i < 60; i++) c.Update(dt, true, 100f);
        bool full = c.CurrentMs == 100f;
        for (int i = 0; i < 100; i++) c.Update(dt, false, 0f);
        bool down = Near(c.CurrentMs, 50f, 2f);
        Check("adaptive delay: ramps take their set time", half && full && down, $"at 0.5 s {(half ? "50" : "?")} ms, after 1 s down {c.CurrentMs:0} ms");

        // half-target start
        c = new AdaptiveDelayController { RampUpMs = 1000, StartFraction = 0.5f };
        c.Update(dt, true, 100f);
        Check("adaptive delay: start fraction", c.CurrentMs >= 50f && c.CurrentMs < 53f);

        // hold 2 s in both directions (the paper's keep on/off)
        c = new AdaptiveDelayController { RampUpMs = 0, RampDownMs = 0, HoldMs = 2000 };
        c.Update(dt, true, 100f);
        for (int i = 0; i < 100; i++) c.Update(dt, false, 0f); // 1 s of "no interaction": still on
        bool heldOn = c.CurrentMs == 100f;
        for (int i = 0; i < 110; i++) c.Update(dt, false, 0f); // hold over: off
        bool off = c.CurrentMs == 0f;
        for (int i = 0; i < 100; i++) c.Update(dt, true, 100f); // 1 s of interaction inside the off hold: still off
        bool heldOff = c.CurrentMs == 0f;
        for (int i = 0; i < 110; i++) c.Update(dt, true, 100f);
        Check("adaptive delay: hold applies to on and to off", heldOn && off && heldOff && c.CurrentMs == 100f);

        // latch
        c = new AdaptiveDelayController { RampUpMs = 0, RampDownMs = 0, Latch = true };
        c.Update(dt, true, 80f);
        for (int i = 0; i < 300; i++) c.Update(dt, false, 0f);
        Check("adaptive delay: latch stays on", c.CurrentMs == 80f);

        // share of time on
        c = new AdaptiveDelayController { RampUpMs = 0, RampDownMs = 0 };
        for (int i = 0; i < 1000; i++) c.Update(dt, i % 100 < 30, 100f);
        Check("adaptive delay: share of time on is logged", Near(c.ShareOn, 0.30, 0.01) && Near(c.MeanMs, 30.0, 1.0) && c.Changes == 20, $"{c.ShareOn * 100:0}% on, {c.Changes} changes");
    }

    static void Warp()
    {
        var s = new NetSettings();
        double r = TimeWarpRules.Rewind(s, 0.120, 0.08, out var why);
        bool ok = Near(r, 0.120, 1e-9) && why == TimeWarpRules.Reason.Applied;
        r = TimeWarpRules.Rewind(s, 0.400, 0.3, out why);
        ok &= Near(r, 0.250, 1e-9) && why == TimeWarpRules.Reason.OverCap;
        s.overCap = NetOverCap.NoRewind;
        ok &= TimeWarpRules.Rewind(s, 0.400, 0.3, out why) == 0.0;
        s.rewindShare = 0.5f;
        ok &= Near(TimeWarpRules.Rewind(s, 0.200, 0.15, out why), 0.100, 1e-9);
        s.rewindMinPingMs = 100f;
        ok &= TimeWarpRules.Rewind(s, 0.100, 0.05, out why) == 0.0 && why == TimeWarpRules.Reason.PingTooLow;
        s.timeWarp = false;
        ok &= TimeWarpRules.Rewind(s, 0.100, 0.2, out why) == 0.0 && why == TimeWarpRules.Reason.Off;
        Check("time warp rules: share, cap, ping range, off", ok);
    }
}
