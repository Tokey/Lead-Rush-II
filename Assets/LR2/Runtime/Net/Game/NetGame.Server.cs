// B320: the server's half of a network match. It takes commands, steps remote players, decides shots (with time warp),
// applies the time-delay techniques and sends snapshots and events.
using System;
using System.Collections.Generic;
using System.Text;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Net
{
    public sealed partial class NetGame
    {
        private struct ShotFx
        {
            public int shooter;
            public byte no;
            public double time;
            public Vector3 end;
            public byte flags; // 1 suppressed, 2 aiming, 4 has an end point
            public uint tick;
        }

        private readonly NetRewind _rewind = new NetRewind();
        private readonly List<ShotFx> _fx = new List<ShotFx>(64);
        private readonly List<int> _fxPick = new List<int>(16);
        private readonly NetWriter _body = new NetWriter(1024);
        private readonly NetWriter _pkt = new NetWriter(1400);
        private double _snapAcc, _nextState, _nextScore, _nextAtdTest;
        private uint _tick;
        private bool _scoreDirty, _stateDirty;
        private bool _hooked;

        // the trace in progress (between the two bullet hooks)
        private bool _traceRewound;
        private float _traceScale = 1f;
        private float _traceAskedMs, _traceRewindMs;
        private TimeWarpRules.Reason _traceReason;
        private Ent _traceShooter;
        private bool _traceVeto;
        private int _tracePosed; // bodies whose hit boxes stood in the past

        // totals for the HUD and the log
        public int ShotsTraced { get; private set; }
        public int ShotsRewound { get; private set; }
        public int ShotsDenied { get; private set; }
        public float LastRewindMs => _traceRewindMs;

        private void ResetServer()
        {
            _fx.Clear();
            _snapAcc = 0.0; _tick = 0;
            _nextState = 0.0; _nextScore = 0.0; _nextAtdTest = 0.0;
            _scoreDirty = true; _stateDirty = true;
            if (_server && !_hooked)
            {
                _hooked = true;
                _s.PlayerLeft += OnPlayerLeft;
                _s.PlayerJoined += OnPlayerJoined;
            }
        }

        private void OnDisable()
        {
            if (_hooked && _s != null)
            {
                _s.PlayerLeft -= OnPlayerLeft;
                _s.PlayerJoined -= OnPlayerJoined;
                _hooked = false;
            }
        }

        // ================================================================ who is in the match
        private void ServerSpawn(NetPlayer p)
        {
            if (p == null || _byId.ContainsKey(p.id)) return;
            bool own = p.id == _s.LocalId;
            if (own && _s.Dedicated) return;
            if (!own && p.kind != NetPlayerKind.ServerBot && p.peer < 0) return; // not connected
            if (_s.Lobby.IsTeamMode && p.team == 0)
            {
                int a = 0, b = 0;
                foreach (var q in _s.Lobby.players) { if (q.team == 1) a++; else if (q.team == 2) b++; }
                p.team = (byte)(a <= b ? 1 : 2);
                _s.MarkLobby();
            }
            _mm.NetPickSpawn(TeamOf(p, _s.Lobby.IsTeamMode), null, out Vector3 pos, out float yaw);
            var e = MakeEnt(p, pos, yaw);
            if (e == null) return;
            foreach (var q in _s.Lobby.players)
                if (q.peer >= 0 && q.loaded) SendSpawn(q, e);
        }

        private void SendSpawn(NetPlayer to, Ent e)
        {
            var w = _s.Begin(NetMsg.Spawn);
            e.player.Write(w, hidePilot: _s.ShouldScrubFor(to));
            w.F32(e.c.Position.x); w.F32(e.c.Position.y); w.F32(e.c.Position.z);
            w.Angle(e.sc != null ? e.sc.Yaw : 0f);
            w.Bool(e.c.IsAlive);
            _s.SendTo(to, w, true);
        }

        private void OnPlayerLeft(NetPlayer p)
        {
            if (p == null || !_matchRunning || _mm == null) return;
            var gone = Find(p.id);
            if (gone == null) return;
            LogRefusals(gone);
            RemoveEnt(p.id);
            var w = _s.Begin(NetMsg.Despawn);
            w.Byte((byte)p.id);
            _s.SendAll(w, true);
            _scoreDirty = true;
        }

        private void OnPlayerJoined(NetPlayer p)
        {
            // a bot added from the lobby screen during a match walks in at once; a person appears when their map is loaded
            if (p != null && _matchRunning && _mm != null && p.kind == NetPlayerKind.ServerBot) ServerSpawn(p);
        }

        private bool ServerHoldCountdown()
        {
            if (NetTime.Now - _startedAt > 15.0) return false;
            foreach (var p in _s.Lobby.players)
                if (p.peer >= 0 && !p.loaded) return true;
            return false;
        }

        // ================================================================ messages from clients
        private void ServerMessage(NetPlayer from, byte msg, ref NetReader r)
        {
            if (from == null) return;
            switch (msg)
            {
                case NetMsg.Loaded:
                {
                    if (r.U16() != (ushort)_matchNo || !r.Ok) return; // said for a match that is over
                    if (from.loaded && _byId.ContainsKey(from.id)) return; // said before: nothing is sent twice
                    ServerWorld(false);           // the others get what broke in this frame, he gets the map with it, before any soldier
                    _s.MarkLoaded(from);
                    SendWorldState(from, false);
                    bool fresh = !_byId.ContainsKey(from.id);
                    if (fresh) ServerSpawn(from); // tells every loaded player, this one too
                    foreach (var e in _ents)
                        if (!(fresh && e.id == from.id)) SendSpawn(from, e);
                    SendState(from);
                    SendScores(from);
                    var pw = _s.Begin(NetMsg.PickupState);
                    pw.Byte(0); // full snapshot
                    LR2WeaponPickupManager.WriteAllStates(pw);
                    _s.SendTo(from, pw, true);
                    // and who holds a weapon from a case already
                    foreach (var other in _ents)
                        if (other.sc != null && other.sc.SpecialPickupItem is LR2Firearm held && held.Special != null)
                        {
                            var hw = _s.Begin(NetMsg.PickupState);
                            hw.Byte(1); hw.Byte(255); hw.F32(0f); hw.Byte((byte)other.id); hw.Byte((byte)held.Special.Kind);
                            hw.U16((ushort)(held.AmmoInMagazine + held.ReserveAmmo));
                            _s.SendTo(from, hw, true);
                        }
                    Debug.Log("[LR2] B320 net: " + from.name + " loaded the map.");
                    return;
                }
                case NetMsg.Commands:
                {
                    var e = Find(from.id);
                    if (e == null || !e.remoteHuman) return;
                    double now = NetTime.Now;
                    double delay = e.incomingDelayMs * 0.001;
                    int n = r.Byte();
                    if (n > MaxCommandsPerPacket) return; // this game never sends more in one packet
                    uint newest = 0;
                    for (int i = 0; i < n && r.Ok; i++)
                    {
                        var c = NetCommand.Read(ref r);
                        if (!r.Ok) break;
                        newest = c.seq;
                        if (e.recvAny && (int)(c.seq - e.recvSeq) <= 0) continue;
                        e.recvAny = true; e.recvSeq = c.seq;
                        if (e.intake.Count < 2 * CommandQueue.MaxQueued) e.intake.Push(now, c, delay);
                    }
                    int m = r.Byte();
                    if (!r.Ok || m > MaxShotsPerPacket) return;
                    // a packet full of commands carries no reports: they come with the last one of that frame (ClientLate)
                    bool room = n > 0 && n < CommandsPerPacket && m < ShotGate.ReportsPerPacket;
                    double since = e.gate.PacketCame(now, newest, room, _s.LastTrip(from));
                    for (int i = 0; i < m && r.Ok; i++)
                    {
                        var rep = ReadShot(ref r);
                        if (!r.Ok) break;
                        rep.since = since;
                        if ((int)(rep.seq - e.shotSeqSeen) <= 0) continue;
                        e.shotSeqSeen = rep.seq;
                        if (ShotTrace) Debug.Log($"[LR2] shot trace: came {rep.seq} of {e.id}, t {now:F3}");
                        if (e.shotIntake.Count < 128) e.shotIntake.Push(now, rep, delay);
                    }
                    return;
                }
                case NetMsg.Order:
                {
                    // B322: a squad order from a player: the server's bots on that player's team take it
                    var e = Find(from.id);
                    byte call = r.Byte();
                    double now = NetTime.Now;
                    if (!r.Ok || e == null || e.c == null || !e.c.IsAlive || call < 1 || call > 6 || now - e.lastOrderAt < 0.5) return;
                    e.lastOrderAt = now;
                    LR2.AI.SquadOrders.GiveHere(e.c, (LR2.AI.SquadCall)call);
                    return;
                }
                case NetMsg.WorldAsk: ServerWorldAsked(from, ref r); return;
                case NetMsg.PickupTake:
                {
                    int idx = r.Byte();
                    if (!r.Ok) return;
                    var e = Find(from.id);
                    var pk = LR2WeaponPickupManager.FindByIndex(idx);
                    if (e != null && e.sc != null && !e.sc.IsDead && pk != null && pk.IsReady)
                        if (Vector3.Distance(e.sc.transform.position, pk.transform.position) <= LR2WeaponPickup.InteractRadius + 1.5f)
                            pk.TryTake(e.sc);
                    return;
                }
            }
        }

        private void ServerPickupGranted(int pickupIdx, Combatant holder, float cooldown)
        {
            var e = Find(holder);
            var pk = LR2WeaponPickupManager.FindByIndex(pickupIdx);
            if (pk == null) return;
            var w = _s.Begin(NetMsg.PickupState);
            w.Byte(1); // take event
            w.Byte((byte)pickupIdx);
            w.F32(cooldown);
            w.Byte((byte)(e != null ? e.id : 255));
            w.Byte((byte)pk.WeaponKind);
            w.U16((ushort)pk.PickupAmmo);
            _s.SendAll(w, true);
        }

        private void ServerSpecialProj(Combatant thrower, Vector3 origin, Vector3 velocity)
        {
            var e = Find(thrower);
            Debug.Log($"[LR2] B429 shell of {(thrower != null ? thrower.DisplayName : "?")} told to the others");
            var w = _s.Begin(NetMsg.SpecialProj);
            w.Byte((byte)(e != null ? e.id : 255));
            w.F32(origin.x); w.F32(origin.y); w.F32(origin.z);
            w.F32(velocity.x); w.F32(velocity.y); w.F32(velocity.z);
            _s.SendAll(w, true);
        }

        /// <summary>B322: every PC hears about an order (the leader's team mates show it).</summary>
        private void ServerOrderBroadcast(Combatant leader, LR2.AI.SquadCall call, string ackName)
        {
            var e = Find(leader);
            if (e == null) return;
            var w = _s.Begin(NetMsg.Order);
            w.Byte((byte)e.id); w.Byte((byte)call); w.String(ackName ?? "");
            _s.SendAll(w, true);
        }

        public const int MaxCommandsPerPacket = 40;
        public const int MaxShotsPerPacket = 16;

        private static void WriteShot(NetWriter w, in ShotReport s)
        {
            w.U32(s.seq); w.Time(s.viewTime); w.Byte(s.flags);
            w.F32(s.origin.x); w.F32(s.origin.y); w.F32(s.origin.z);
            w.F32(s.direction.x); w.F32(s.direction.y); w.F32(s.direction.z);
            w.Byte((byte)(s.victim < 0 ? 255 : s.victim)); w.Byte(s.zone); w.Byte(s.pellet); w.Byte(s.pellets); w.Byte(s.slot);
        }

        private static ShotReport ReadShot(ref NetReader r)
        {
            var s = new ShotReport();
            s.seq = r.U32(); s.viewTime = r.Time(); s.flags = r.Byte();
            s.origin = new Vector3(r.F32(), r.F32(), r.F32());
            s.direction = new Vector3(r.F32(), r.F32(), r.F32());
            int v = r.Byte(); s.victim = v == 255 ? -1 : v;
            s.zone = r.Byte(); s.pellet = r.Byte(); s.pellets = r.Byte(); s.slot = r.Byte();
            return s;
        }

        /// <summary>After this long with no command from a player, nothing stays held for them.</summary>
        public const double StaleCommandSeconds = 0.25;

        // ================================================================ per frame
        private void ServerUpdate(double now)
        {
            FrameTime = now;
            float dt = Time.deltaTime;
            var st = S;
            UpdateDelays(now, dt);
            double slack = Mathf.Max(0f, st.commandSlackMs) * 0.001;
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                if (e.local) { UpdateLocalDelay(e, e.incomingDelayMs); continue; }
                if (!e.remoteHuman) continue;
                double delay = e.incomingDelayMs * 0.001;
                e.intake.Retime(delay);
                while (e.intake.TryPop(now, out var c)) e.queue.Enqueue(c);
                e.queue.Drain(dt, slack, e.steps, out e.idle);
                e.starved = e.steps.Count == 0;
                for (int k = 0; k < e.steps.Count; k++) e.cmdInput.Take(e.steps[k]);
                if (!e.starved) e.lastStepAt = now;
                else if (e.lastStepAt > 0.0 && now - e.lastStepAt > StaleCommandSeconds) e.cmdInput.Release();
                if (e.idle > 0f && e.c != null && e.c.IsAlive && _mm.State == MatchState.Playing) e.idlePlaying += e.idle;
                if (e.c == null || !e.c.IsAlive) { e.steps.Clear(); e.idle = 0f; e.gate.Dead(now); e.cmdInput.DropLate(); }
                if (!e.ready) continue;
                FollowGun(e);

                var gun = e.sc.ActiveFirearm;
                if (gun != null && !st.predictWeapon)
                {
                    if (e.cmdInput.any && (e.cmdInput.held.flags & NetCommand.HasAim) != 0)
                    {
                        // the server pulls the trigger, from the place and direction the player's own screen had
                        var h = e.cmdInput.held;
                        // the origin comes relative to the soldier: it is placed on the server's copy of them
                        var o = e.c.Position + new Vector3(h.aimOx, h.aimOy, h.aimOz);
                        bool near = (o - e.c.EyePosition).sqrMagnitude < 1.5f * 1.5f
                                    && !Physics.Linecast(e.c.EyePosition, o, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
                        gun.NetAimOverride = near;
                        gun.NetAimOrigin = o;
                        gun.NetAimDirection = Quaternion.Euler(-h.aimPitch, h.aimYaw, 0f) * Vector3.forward;
                    }
                    else gun.NetAimOverride = false;
                }

                e.shotIntake.Retime(delay);
                while (e.shotIntake.TryPop(now, out var rep)) TakeReport(e, rep, now);
                FireDue(e, now);
            }
            TellCharges();
        }

        // B429: a rail rifle's charge is not in the snapshot (its flags are full), so the others are told when one starts
        private void TellCharges()
        {
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                var gun = e.ready && e.sc != null && !e.sc.IsDead ? e.sc.ActiveFirearm : null;
                var special = gun != null ? gun.Special : null;
                bool charging = false;
                if (special != null && special.Kind == LR2.Weapons.Special.SpecialWeaponKind.RailRifle)
                {
                    // with weapon prediction a remote player's trigger is only in his commands, not on the copy here
                    bool held = e.remoteHuman && S.predictWeapon ? e.cmdInput.any && e.cmdInput.held.Has(NetCommand.Fire) : gun.TriggerHeld;
                    charging = held && gun.AmmoInMagazine > 0 && !gun.IsReloading && !special.RailCycling;
                }
                if (charging && !e.charging)
                {
                    var w = _s.Begin(NetMsg.PickupState);
                    w.Byte(2); w.Byte((byte)e.id);
                    _s.SendAll(w, true);
                    if (gun.NetMode == LR2.Weapons.LR2Firearm.NetGunMode.Puppet) special.ShowCharge();
                }
                e.charging = charging;
            }
        }

        /// <summary>
        /// The gun of the copy here follows the one in the hands on the player's own PC. A key press can be lost with its packet, a
        /// gun reloads by itself when it is empty, and R with a full magazine does nothing: each command also says which weapon
        /// is in the hand and whether it reloads.
        /// </summary>
        private void FollowGun(Ent e)
        {
            if (e.steps.Count == 0) return;
            var sc = e.sc;
            for (int k = 0; k < e.steps.Count; k++)
            {
                int slot = e.steps[k].Slot;
                bool other = slot >= 0 && slot < sc.Items.Count && slot != sc.ActiveSlot && !sc.IsSwitchingWeapon && !sc.IsQuickMelee;
                e.otherSlotFor = other ? e.otherSlotFor + e.steps[k].dt : 0f;
            }
            // after the key the two sides change at slightly different moments; longer than that, the key was lost
            var held = e.cmdInput.held;
            if (e.otherSlotFor > 0.15f && e.cmdInput.weaponSlot < 0 && !e.cmdInput.pressPending) e.cmdInput.weaponSlot = held.Slot;

            if (!S.predictWeapon) return; // the server's own gun: it reloads by the key and when it is empty
            if ((held.flags & NetCommand.Reloading) == 0)
            {
                e.cmdInput.DropReload();
                e.copyReloaded = false;
                return;
            }
            var gun = sc.ActiveFirearm;
            if (e.copyReloaded || gun == null || held.Slot != sc.ActiveSlot) return;
            gun.NetReload();
            e.copyReloaded = gun.IsReloading;
        }

        /// <summary>Called from the soldier's movement update: one whole step for each command to spend.</summary>
        internal static void StepCommands(Ent e)
        {
            var mv = e.mv;
            bool controls = e.sc != null && e.sc.ControlsEnabled;
            for (int i = 0; i < e.steps.Count; i++)
            {
                var c = e.steps[i];
                bool blocked = !controls || (c.flags & NetCommand.Blocked) != 0;
                e.sc.transform.rotation = Quaternion.Euler(0f, c.yaw, 0f);
                // the keys in the order and at the moment of the player's own PC (SoldierController)
                mv.SetMoveInput(blocked ? Vector2.zero : new Vector2(c.moveX, c.moveY));
                mv.SetSprintRequested(!blocked && c.Has(NetCommand.Sprint));
                bool crouch = !blocked && c.Has(NetCommand.Crouch), hold = !blocked && c.Has(NetCommand.CrouchHold);
                if (!blocked && c.Has(NetCommand.Jump)) mv.RequestJump();
                mv.NoteCrouch(crouch, hold);
                mv.RollIfJustAsked();
                if (crouch) mv.RequestCrouchToggle();
                if (!blocked && c.Has(NetCommand.Prone)) mv.RequestProneToggle();
                if (hold != mv.CrouchHeld) mv.SetCrouchHeld(hold);
                if (!blocked && c.Has(NetCommand.Slide)) mv.RequestSlide();
                bool sprint = !blocked && c.Has(NetCommand.Sprint);
                if (!blocked && (c.Has(NetCommand.Grenade) || c.Has(NetCommand.Melee)))
                {
                    bool ran = mv.State == SoldierMoveState.Sprinting;
                    e.sc.NetHandPresses(c.Has(NetCommand.Grenade), c.Has(NetCommand.Melee));
                    if (ran && mv.State != SoldierMoveState.Sprinting) sprint = false; // the throw took him out of the run on his PC too
                }
                mv.StepCommand(blocked ? Vector2.zero : new Vector2(c.moveX, c.moveY), sprint, c.dt);
            }
            if (e.cmdInput.pressPending)
            {
                e.cmdInput.TakeLate(out bool reload, out int slot, out bool next);
                if (controls) e.sc.NetHandLate(reload, slot, next);
            }
            // no command to read a held key from: a stalled PC keeps nothing pressed
            if (mv.CrouchHeld && (!controls || e.steps.Count == 0 && !e.cmdInput.held.Has(NetCommand.CrouchHold))) mv.SetCrouchHeld(false);
            if (e.idle > 0f) mv.StepCommand(Vector2.zero, false, e.idle); // the player's commands are late: gravity still acts
            e.steps.Clear();
            e.idle = 0f;
        }

        private void ServerLate()
        {
            double now = NetTime.Now;
            _rewind.Record(FrameTime);
            if (_scoreDirty || now >= _nextScore) { _scoreDirty = false; _nextScore = now + 2.0; SendScores(null); }
            if (_stateDirty || now >= _nextState) { _stateDirty = false; _nextState = now + 1.0; SendState(null); }
            ServerWorld(true);
            ServerFlight(now);

            double interval = 1.0 / Mathf.Clamp(S.snapshotHz, 5, 240);
            _snapAcc += Time.unscaledDeltaTime;
            if (_snapAcc >= interval - 1e-4)
            {
                _snapAcc = Math.Min(_snapAcc - interval, interval);
                _tick++;
                SendSnapshots(now);
                int old = 0;
                while (old < _fx.Count && _tick - _fx[old].tick >= 3) old++; // they lie in the order of their ticks
                if (old > 0) _fx.RemoveRange(0, old);
            }
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                if (e.outLine == null) continue;
                e.outLine.Retime(e.outgoingDelayMs * 0.001);
                while (e.outLine.TryPop(now, out var bytes)) _s.SendTo(e.player, bytes, bytes.Length, false);
            }
        }

        // ================================================================ time delay
        private void UpdateDelays(double now, float dt)
        {
            var st = S;
            float maxLag = 0f;
            for (int i = 0; i < _ents.Count; i++)
                if (_ents[i].player.kind != NetPlayerKind.ServerBot) maxLag = Mathf.Max(maxLag, _ents[i].lagMs);

            bool adaptive = st.incomingDelay == NetDelayMode.Adaptive;
            if (adaptive && now >= _nextAtdTest)
            {
                _nextAtdTest = now + 1.0 / Mathf.Clamp(st.atdTestsPerSecond, 1, 240);
                for (int i = 0; i < _ents.Count; i++) TestInteraction(_ents[i]);
            }

            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                if (e.player.kind == NetPlayerKind.ServerBot) { e.incomingDelayMs = 0f; e.outgoingDelayMs = 0f; continue; }
                if (e.atd == null) e.atd = new AdaptiveDelayController();
                float d = 0f;
                switch (st.incomingDelay)
                {
                    case NetDelayMode.Fixed: d = st.incomingDelayMs; break;
                    case NetDelayMode.EqualizeToHighest: d = maxLag - e.lagMs; break;
                    case NetDelayMode.EqualizeToTarget: d = st.incomingDelayMs - e.lagMs; break;
                    case NetDelayMode.Adaptive:
                        e.atd.RampUpMs = st.atdRampUpMs; e.atd.RampDownMs = st.atdRampDownMs;
                        e.atd.StartFraction = st.atdStartFraction; e.atd.HoldMs = st.atdHoldMs; e.atd.Latch = st.atdLatch;
                        d = e.atd.Update(dt, e.interacting, e.atdWanted);
                        break;
                }
                if (!adaptive && e.atd.CurrentMs > 0f) e.atd.Reset();
                d = Mathf.Clamp(d, 0f, Mathf.Max(0f, st.incomingDelayCapMs));
                if (st.bucketMs > 0.5f) d = Mathf.Round(d / st.bucketMs) * st.bucketMs;
                e.incomingDelayMs = d;

                float o = 0f;
                if (st.outgoingDelay == NetOutDelayMode.Fixed) o = st.outgoingDelayMs;
                else if (st.outgoingDelay == NetOutDelayMode.EqualizeToHighest) o = maxLag - e.lagMs;
                if (adaptive && st.atdStream == NetAtdStream.InputAndSnapshots) o += e.atd.CurrentMs;
                e.outgoingDelayMs = Mathf.Clamp(o, 0f, Mathf.Max(0f, st.outgoingDelayCapMs));
            }
        }

        /// <summary>
        /// Adaptive time delay: is this player in an interaction with someone who has more lag? If so, how much delay would
        /// level them. (Liu and Claypool's design: delay is added to the player with less lag, only while the two interact.)
        /// </summary>
        private void TestInteraction(Ent e)
        {
            e.interacting = false;
            e.atdWanted = 0f;
            if (e.player.kind == NetPlayerKind.ServerBot || e.c == null || !e.c.IsAlive) return;
            var st = S;
            float best = 0f, sum = 0f, nearest = float.MaxValue, nearestDiff = 0f;
            int count = 0;
            for (int i = 0; i < _ents.Count; i++)
            {
                var o = _ents[i];
                if (o == e || o.c == null || !o.c.IsAlive || o.player.kind == NetPlayerKind.ServerBot) continue;
                float diff = o.lagMs - e.lagMs;
                if (diff <= 0f || diff < st.atdMinDifferenceMs) continue;
                if (!TeamUtil.AreHostile(e.c, o.c)) continue;
                float dist = Vector3.Distance(e.c.Position, o.c.Position);
                bool near = dist <= st.atdProximityM;
                bool sight = false;
                if (st.atdDetector != NetAtdDetector.Proximity && (st.atdRangeM <= 0f || dist <= st.atdRangeM) && Facing(e, o))
                {
                    if (st.atdRayOrigin != NetAtdRayOrigin.Chest)
                        sight = !Physics.Linecast(e.c.HeadPosition, o.c.HeadPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
                    if (!sight && st.atdRayOrigin != NetAtdRayOrigin.Head)
                        sight = !Physics.Linecast(e.c.ChestPosition, o.c.ChestPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
                }
                bool hit = st.atdDetector switch
                {
                    NetAtdDetector.LineOfSight => sight,
                    NetAtdDetector.Proximity => near,
                    NetAtdDetector.ProximityAndSight => near && sight,
                    _ => near || sight
                };
                if (!hit) continue;
                count++;
                best = Mathf.Max(best, diff);
                sum += diff;
                if (dist < nearest) { nearest = dist; nearestDiff = diff; }
            }
            if (count == 0) return;
            e.interacting = true;
            if (st.atdLevel == NetAtdLevel.SetValue) e.atdWanted = st.atdSetMs;
            else e.atdWanted = st.atdAggregate == NetAtdAggregate.Highest ? best : st.atdAggregate == NetAtdAggregate.Nearest ? nearestDiff : sum / count;
        }

        private bool Facing(Ent a, Ent b)
        {
            var st = S;
            if (st.atdFacing == NetAtdFacing.Off) return true;
            float cos = Mathf.Cos(Mathf.Clamp(st.atdFacingHalfAngle, 1f, 180f) * Mathf.Deg2Rad);
            Vector3 ab = (b.c.Position - a.c.Position).normalized;
            bool af = Vector3.Dot(a.c.ViewDirection, ab) >= cos;
            bool bf = Vector3.Dot(b.c.ViewDirection, -ab) >= cos;
            return st.atdFacing == NetAtdFacing.Both ? af && bf : af || bf;
        }

        // ================================================================ shots
        /// <summary>Why a shot report was not accepted: the kinds of ShotGate in its order, then a weapon that is no gun of this
        /// soldier, and numbers that are no line. The shot log and the test report count each kind.</summary>
        private static readonly string[] RefusalNames = { "", "rate", "draw", "reload", "pellets", "slot", "broken" };
        private const int RefusedSlot = 5, RefusedBroken = 6;
        private readonly int[] _refusals = new int[RefusalNames.Length];

        /// <summary>A shot report of another PC: can the player have fired it? The soldier here is no judge of that, its hands and its
        /// magazine follow later; ShotGate is.</summary>
        private void TakeReport(Ent e, in ShotReport rep, double now)
        {
            if (ShotTrace) Debug.Log($"[LR2] shot trace: take {rep.seq} of {e.id}, state {_mm.State}, alive {e.c != null && e.c.IsAlive}, t {now:F3}");
            if (!S.predictWeapon || e.sc == null || _mm.State != MatchState.Playing) return;
            if (e.c == null || !e.c.IsAlive) { DenyDead(e, rep); return; }
            float length = rep.direction.sqrMagnitude; // 1 from this game; far too long, it would come out as no direction at all
            if (!Finite(rep.direction) || !Finite(rep.origin) || !(length >= 0.25f && length <= 4f)) { Refuse(e, RefusedBroken); return; }
            var gun = rep.slot < e.sc.Items.Count && rep.slot < ShotGate.Slots ? e.sc.Items[rep.slot] as LR2Firearm : null;
            if (gun == null) { Refuse(e, RefusedSlot); return; }
            var why = e.gate.Take(now, rep.since, GateOf(gun), rep.slot, rep.pellet);
            if (why != ShotGate.Refusal.None) { Refuse(e, (int)why); return; }
            if (e.due.Count == 0) e.dueSince = now;
            e.due.Enqueue(rep);
        }

        /// <summary>The shortest times a gun allows. A sprint can cut a reload short as soon as the magazine sits; that is more than a
        /// quarter of the reload clip, only 0.03 s less with the AK's clip (since 12-22). The gate's second of patience covers it.</summary>
        private static ShotGate.Gun GateOf(LR2Firearm gun)
        {
            var def = gun.Definition;
            return new ShotGate.Gun
            {
                interval = def != null ? Mathf.Max(0.02f, def.SecondsBetweenShots) : 0.1f,
                reload = FPSAnimationAsset.IsValid(gun.ReloadClip) ? 0.25f * gun.ReloadClip.clip.length : def != null ? 0.5f * def.reloadTime : 1f,
                draw = def != null ? 0.9f * def.equipTime : 0.45f,
                magazine = gun.MagazineSize,
                pellets = def != null ? def.pellets : 1
            };
        }

        /// <summary>Fires the accepted reports in their order. A gun that the copy here has never held has no owner yet, and its bullet
        /// would be nobody's: the copy draws it first (the key press was lost or is late).</summary>
        private void FireDue(Ent e, double now)
        {
            while (e.due.Count > 0)
            {
                if (_mm.State != MatchState.Playing) { e.due.Clear(); return; } // the round before may have ended the match
                var rep = e.due.Peek();
                // B429: the weapon from a case may be gone by now (empty, or a new life)
                if (rep.slot >= e.sc.Items.Count || !(e.sc.Items[rep.slot] is LR2Firearm gun)) { e.due.Dequeue(); continue; }
                bool alive = e.c != null && e.c.IsAlive;
                if (alive && gun.Owner == null && now - e.dueSince < 2.0)
                {
                    if (!e.sc.IsSwitchingWeapon) e.cmdInput.weaponSlot = rep.slot;
                    return;
                }
                e.due.Dequeue();
                if (!alive) DenyDead(e, rep);
                else if (gun.Owner == null) Refuse(e, RefusedSlot);
                else FireShot(e, gun, rep);
            }
        }

        private void DenyDead(Ent e, in ShotReport rep)
        {
            ShotsDenied++;
            LogShot(e, "dead", null, default, false, seq: rep.seq);
        }

        private void Refuse(Ent e, int kind)
        {
            ShotsDenied++;
            _refusals[kind]++;
            e.refusedAt[kind] = FrameTime;
            if (e.refused[kind]++ == 0)
                Debug.Log("[LR2] B320 net: a shot report of player " + e.id + " (" + e.player.name + ") was refused: " + RefusalNames[kind] + ". The shot log gets the number of them.");
        }

        /// <summary>How many shot reports were refused for each reason, for the report of a scripted test.</summary>
        public string RefusalText()
        {
            int dead = ShotsDenied;
            var sb = new StringBuilder();
            for (int k = 1; k < RefusalNames.Length; k++)
            {
                dead -= _refusals[k];
                sb.Append(", ").Append(RefusalNames[k]).Append(' ').Append(_refusals[k]);
            }
            return "dead " + dead + sb;
        }

        private void FireShot(Ent e, LR2Firearm gun, in ShotReport rep)
        {
            // the place the bullet starts: near the server's copy of the shooter and not on the far side of a wall
            Vector3 eye = e.c.EyePosition;
            Vector3 origin = rep.origin;
            if ((origin - eye).sqrMagnitude > 1.5f * 1.5f
                || Physics.Linecast(eye, origin, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) origin = eye;
            if (ShotTrace) Debug.Log($"[LR2] shot trace: fire {rep.seq} of {e.id}, slot {rep.slot}, mag {gun.AmmoInMagazine}, t {FrameTime:F3}");
            e.shotCtx = true;
            e.shotSeq = rep.seq;
            e.shotViewTime = rep.viewTime;
            e.shotExtrapolated = (rep.flags & 1) != 0;
            e.claimVictim = rep.victim;
            bool show = !_s.Dedicated;
            try
            {
                gun.NetShot(origin, rep.direction.normalized, (rep.flags & 2) != 0, (rep.flags & 4) != 0, show, show, rep.pellet == 0);
                if (show) ShownRound(e, gun);
            }
            finally
            {
                // whatever went wrong inside the trace, the world is the present again
                if (_traceRewound) { _rewind.End(_traceScale); _traceRewound = false; }
                Ballistics.TraceMask = LR2Layers.BulletMask;
                e.shotCtx = false;
                e.claimVictim = -1;
            }
            if (rep.pellet == 0) gun.NetSetAmmo(Mathf.Max(0, gun.AmmoInMagazine - 1), gun.ReserveAmmo);
        }

        private static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        /// <summary>Before every bullet on the server. A remote player's bullet is traced against the past.</summary>
        private void BeforeTrace(Combatant shooter, WeaponDefinition def, Vector3 origin, ref Vector3 direction)
        {
            if (_traceRewound) _rewind.End(_traceScale); // an earlier trace did not finish
            if (_strikeRewound) AfterStrike();           // nor a strike
            _traceRewound = false; _traceVeto = false; _tracePosed = 0;
            _traceScale = 1f;
            _traceAskedMs = 0f; _traceRewindMs = 0f;
            _traceReason = TimeWarpRules.Reason.NotNeeded;
            _traceShooter = Find(shooter);
            var e = _traceShooter;
            if (e == null) return;
            ShotsTraced++;
            var st = S;
            if (!e.remoteHuman) return; // the host's own player and the server's bots see the present
            float reach = def != null ? def.maxRange : 250f;
            if (!st.timeWarp) { _traceReason = TimeWarpRules.Reason.Off; Magnetize(e, origin, ref direction, reach, false); return; }

            double view = e.shotCtx ? e.shotViewTime : e.cmdInput.held.viewTime;
            double rtt = Mathf.Max(0f, e.player.pingMs) * 0.001;
            double asked = st.rewindSource == NetRewindSource.ClientViewTime && view > 0.0
                ? FrameTime - view
                : TimeWarpRules.EstimatedAge(rtt + e.incomingDelayMs * 0.001, InterpDelayGuess());
            // a view time further back than this player's lag can explain is not believed
            double plausible = rtt + e.incomingDelayMs * 0.001 + InterpDelayGuess() + 0.25;
            if (asked > plausible) asked = plausible;
            _traceAskedMs = (float)(asked * 1000.0);
            double rewind;
            bool claim = st.hitMode == NetHitMode.ClientClaim && e.shotCtx;
            if (claim)
            {
                // the shooter's own PC is believed: the past it saw, in full, with room for the claim tolerance
                rewind = Math.Max(0.0, Math.Min(asked, NetRewindBody.KeepSeconds));
                _traceReason = TimeWarpRules.Reason.Applied;
                _traceScale = 1f + Mathf.Max(0f, st.claimToleranceM) / 0.3f;
            }
            else rewind = TimeWarpRules.Rewind(st, asked, rtt, out _traceReason);
            if (st.hitboxPer100 > 0f)
                _traceScale *= Mathf.Min(Mathf.Max(1f, st.hitboxMax), 1f + TimeWarpRules.PerLag(st.hitboxPer100, e.lagMs, st.scalingFloorMs));
            if (rewind <= 0.0005 && Mathf.Abs(_traceScale - 1f) < 0.001f) { Magnetize(e, origin, ref direction, reach, false); return; }

            float range = def != null ? def.maxRange : 250f;
            double at = FrameTime - Math.Max(0.0, rewind);
            _rewind.Begin(shooter, at, origin, direction, range, _traceScale);
            _traceRewound = true;
            _traceRewindMs = (float)(rewind * 1000.0);
            _tracePosed = _rewind.LastPosed;
            Vector3 aimed = direction;
            bool bent = Magnetize(e, origin, ref direction, reach, true); // against the bodies the shooter saw

            // cover veto: a target that has since reached cover is not hit from the past (favours the target a little)
            if (st.coverVeto && rewind * 1000.0 > st.coverVetoMs &&
                Physics.Raycast(origin, direction, out var hit, range, NetRewind.RewoundMask, QueryTriggerInteraction.Ignore))
            {
                var hb = hit.collider.GetComponent<Hitbox>();
                var victim = hb != null ? hb.Combatant : null;
                if (victim != null && Physics.Linecast(origin, victim.ChestPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)
                    && Physics.Linecast(origin, victim.HeadPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                {
                    _rewind.End(_traceScale);
                    _traceRewound = false; _traceVeto = true; _traceRewindMs = 0f;
                    // the bullet flies in the present now, so not towards where the target was
                    direction = aimed;
                    if (bent) ShotsBent--;
                }
            }
            if (_traceRewound) ShotsRewound++;
        }

        // ---------------------------------------------------------------- knife
        private bool _strikeRewound;
        /// <summary>Knife strikes of remote players that were tested against the past.</summary>
        public int StrikesRewound { get; private set; }

        /// <summary>Before a knife strike on the server: a remote player's strike is tested against the bodies they saw.</summary>
        private void BeforeStrike(Combatant striker, Vector3 origin, Vector3 direction, float reach)
        {
            if (_traceRewound) { _rewind.End(_traceScale); _traceRewound = false; }
            if (_strikeRewound) AfterStrike();
            var e = Find(striker);
            var st = S;
            if (e == null || !e.remoteHuman || e.cmdInput == null || !st.timeWarp || !st.rewindMelee) return;
            double view = e.cmdInput.held.viewTime;
            double rtt = Mathf.Max(0f, e.player.pingMs) * 0.001;
            double asked = st.rewindSource == NetRewindSource.ClientViewTime && view > 0.0
                ? FrameTime - view
                : TimeWarpRules.EstimatedAge(rtt + e.incomingDelayMs * 0.001, InterpDelayGuess());
            double plausible = rtt + e.incomingDelayMs * 0.001 + InterpDelayGuess() + 0.25;
            if (asked > plausible) asked = plausible;
            double rewind = TimeWarpRules.Rewind(st, asked, rtt, out _);
            if (rewind <= 0.0005) return;
            _rewind.Begin(striker, FrameTime - rewind, origin, direction, reach, 1f);
            LR2Melee.NetStrikeMask = (1 << LR2Layers.Rewind) | LR2Layers.EnvironmentMask;
            _strikeRewound = true;
            StrikesRewound++;
        }

        private void AfterStrike()
        {
            if (!_strikeRewound) return;
            _strikeRewound = false;
            _rewind.End(1f);
            LR2Melee.NetStrikeMask = 0;
        }

        private void AfterTrace(Combatant shooter, ShotResult result)
        {
            if (_traceRewound) _rewind.End(_traceScale);
            _traceRewound = false;
            var e = _traceShooter;
            _traceShooter = null;
            if (e == null) return;
            LogShot(e, _traceVeto ? "CoverVeto" : _traceReason.ToString(), result.victim, result);
        }

        private float InterpDelayGuess()
        {
            var st = S;
            if (st.remoteMode != NetRemoteMode.Interpolation) return 0f;
            float snap = 1f / Mathf.Clamp(st.snapshotHz, 5, 240);
            return st.interpDelayMode == NetInterpDelayMode.Fixed ? st.interpDelayMs * 0.001f : Mathf.Max(1f, st.interpSnapshots) * snap;
        }

        /// <summary>Every shot that was fired on the server, by anyone: the other PCs show it.</summary>
        private void ServerShotFired(ShotEvent ev)
        {
            if (!_matchRunning) return;
            var e = Find(ev.shooter);
            if (e == null) return;
            e.shotNo++;
            _fx.Add(new ShotFx
            {
                shooter = e.id, no = (byte)e.shotNo, time = FrameTime, end = ev.endPoint,
                flags = (byte)((ev.suppressed ? 1 : 0) | (ev.aiming ? 2 : 0) | (ev.hasEndPoint ? 4 : 0)), tick = _tick
            });
        }

        private void ServerGrenade(GrenadeThrownEvent ev)
        {
            if (!_matchRunning) return;
            var e = Find(ev.thrower);
            if (e == null) return;
            byte number = NumberGrenade(ev.thrower);
            var w = _s.Begin(NetMsg.Blast);
            w.Byte((byte)e.id);
            w.F32(ev.origin.x); w.F32(ev.origin.y); w.F32(ev.origin.z);
            w.F32(ev.velocity.x); w.F32(ev.velocity.y); w.F32(ev.velocity.z);
            w.Byte((byte)Mathf.Clamp(ev.grenadesRemaining, 0, 255));
            w.Byte(number);
            _s.SendAll(w, true);
        }

        // ================================================================ damage, deaths, respawns
        private float ServerDamageScale(Health victim, DamageInfo info)
        {
            var st = S;
            if (st.damageDealtPer100 == 0f && st.damageTakenPer100 == 0f) return 1f;
            var a = Find(info.attacker);
            var v = victim != null ? Find(victim.Owner) : null;
            float scale = 1f;
            if (a != null) scale += TimeWarpRules.PerLag(st.damageDealtPer100, a.lagMs, st.scalingFloorMs);
            if (v != null) scale -= TimeWarpRules.PerLag(st.damageTakenPer100, v.lagMs, st.scalingFloorMs);
            return Mathf.Clamp(scale, 0.25f, 3f);
        }

        private void ServerDamage(Health health, DamageInfo info, float total, float toArmor, bool armorBroke, bool killed)
        {
            SendHit(health, info, total, toArmor, armorBroke, killed, false);
            if (killed) _scoreDirty = true;
        }

        private void ServerShield(Health health, DamageInfo info) => SendHit(health, info, 0f, 0f, false, false, true);

        /// <summary>12-23: what a fire took in the last second. The health itself is in every snapshot; this is for the match logs only (bit 16).</summary>
        private void ServerBurnt(Health health, float total)
        {
            var info = new DamageInfo { amount = total, type = DamageType.Environment, zone = HitZone.LowerTorso, weaponName = "Fire", direction = Vector3.up, point = health.transform.position };
            SendHit(health, info, total, 0f, false, false, false, true);
        }

        private void SendHit(Health health, DamageInfo info, float total, float toArmor, bool armorBroke, bool killed, bool shield, bool burnt = false)
        {
            var v = health != null ? Find(health.Owner) : null;
            if (v == null) return;
            var a = Find(info.attacker);
            ushort cutMask = 0;
            uint dismemberSeed = 0u;
            if (killed && !burnt && LR2.FX.LR2Dismember.DecisionEnabled)
            {
                cutMask = LR2.FX.LR2Dismember.DecideForHost(v.sc, info, _s.MatchSeed, v.id, a != null ? a.id : 255, FrameTime, out dismemberSeed);
                if (v.sc != null) LR2.FX.LR2Dismember.QueueNetDecision(v.sc, cutMask, dismemberSeed);
            }
            bool hasExec = false;
            byte execId = 0; uint execSeed = 0u; Vector3 execPos = default; float execYaw = 0f;
            if (killed && !burnt && info.type == DamageType.Melee && LR2.Core.LR2ExecutionGate.Enabled && v.sc != null)
                hasExec = LR2.Characters.LR2Execution.ConsumePendingForNet(v.sc, out execId, out execSeed, out execPos, out execYaw);
            var w = _s.Begin(NetMsg.Hit);
            w.Byte((byte)v.id);
            w.Byte((byte)(a != null ? a.id : 255));
            w.Byte((byte)info.type); w.Byte((byte)info.zone);
            w.Byte((byte)((armorBroke ? 1 : 0) | (killed ? 2 : 0) | (info.penetrated ? 4 : 0) | (shield ? 8 : 0) | (burnt ? 16 : 0) | (cutMask != 0 ? 32 : 0) | (hasExec ? 64 : 0) | (!burnt && v.sc != null ? 128 : 0)));
            w.F32(total); w.F32(toArmor);
            w.F32(killed ? 0f : Mathf.Max(0f, health.Current)); w.F32(health.Armor);
            w.F32(info.point.x); w.F32(info.point.y); w.F32(info.point.z);
            w.Unit8(info.direction.x); w.Unit8(info.direction.y); w.Unit8(info.direction.z);
            w.F32(info.distance); w.F32(info.force);
            w.String(info.weaponName ?? "");
            w.Time(FrameTime);
            w.U32(a != null && a.shotCtx ? a.shotSeq : 0u); // which of the shooter's reports this answers
            if (cutMask != 0) { w.U16(cutMask); w.U32(dismemberSeed); }
            if (hasExec) { w.Byte(execId); w.U32(execSeed); w.F32(execPos.x); w.F32(execPos.y); w.F32(execPos.z); w.Angle(execYaw); }
            if (!burnt && v.sc != null)
            {
                // for the stains: the place in the man's own frame (each PC has him a little elsewhere) and the hit's size. Added at the
                // end: an older client does not read it
                Vector3 off = Quaternion.Euler(0f, -v.sc.Yaw, 0f) * (LR2.FX.LR2Dismember.ClothPoint(v.sc, info) - v.sc.transform.position);
                w.F32(off.x); w.F32(off.y); w.F32(off.z); w.F32(info.amount);
            }
            _s.SendAll(w, true);
        }

        private void ServerKilled(KillEvent e) { _scoreDirty = true; }

        private void ServerRespawned(Combatant c, Vector3 at, float yaw)
        {
            var e = Find(c);
            if (e == null) return;
            if (e.remoteHuman)
            {
                e.gate.NewLife(NetTime.Now);
                e.due.Clear();
                e.otherSlotFor = 0f;
                e.copyReloaded = false;
            }
            var w = _s.Begin(NetMsg.Respawn);
            w.Byte((byte)e.id);
            w.F32(at.x); w.F32(at.y); w.F32(at.z);
            w.Angle(yaw);
            _s.SendAll(w, true);
        }

        private void ServerAwarded(Combatant c, int points, string reason) => SendAward(c, 0, points, reason, "");
        private void ServerMedalled(Combatant c, string id, string title, int points) => SendAward(c, 1, points, id, title);

        private void SendAward(Combatant c, byte kind, int points, string a, string b)
        {
            var e = Find(c);
            if (e == null) return;
            var w = _s.Begin(NetMsg.Award);
            w.Byte((byte)e.id); w.Byte(kind); w.I16((short)Mathf.Clamp(points, -32000, 32000));
            w.String(a ?? ""); w.String(b ?? "");
            _s.SendAll(w, true);
            _scoreDirty = true;
        }

        private void ServerStateChanged(MatchState state)
        {
            _stateDirty = true; _scoreDirty = true;
            if (state == MatchState.Playing) _log?.PlayBegan();
            if (state == MatchState.Ended && _s != null) _s.StudyMatchEnded(this);
        }

        private void SendState(NetPlayer to)
        {
            if (_mm == null) return;
            var w = _s.Begin(NetMsg.MatchState);
            w.Byte((byte)_mm.State);
            w.F32(_mm.CountdownRemaining); w.F32(_mm.TimeRemaining); w.F32(_mm.ElapsedPlayingSeconds);
            w.Bool(_mm.IsSuddenDeath);
            w.I16((short)_mm.GetTeamScore(TeamId.Alpha)); w.I16((short)_mm.GetTeamScore(TeamId.Bravo));
            w.I16((short)_mm.GetTeamScore(TeamId.Charlie)); w.I16((short)_mm.GetTeamScore(TeamId.Delta));
            w.Time(_log != null && _log.Started ? _log.ServerStart : 0.0); // the logs of all PCs count from here
            if (to != null) _s.SendTo(to, w, true); else _s.SendAll(w, true);
        }

        private void SendScores(NetPlayer to)
        {
            var w = _s.Begin(NetMsg.Score);
            w.Byte((byte)_ents.Count);
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                var s = e.c.stats;
                w.Byte((byte)e.id);
                w.I16((short)s.kills); w.I16((short)s.deaths); w.I16((short)s.assists); w.I32(s.score);
                w.I16((short)s.headshots); w.I16((short)s.currentStreak); w.I16((short)s.bestStreak); w.F32(s.damageDealt);
                w.U16((ushort)Mathf.Clamp(s.shotsFired, 0, 65535)); w.U16((ushort)Mathf.Clamp(s.shotsHit, 0, 65535));
            }
            if (LR2.Core.LR2ExecutionGate.Enabled)
                for (int i = 0; i < _ents.Count; i++) w.I16((short)_ents[i].c.stats.executions);
            if (to != null) _s.SendTo(to, w, true); else _s.SendAll(w, true);
        }

        // ================================================================ snapshots
        private void SendSnapshots(double now)
        {
            _body.Reset();
            _body.Byte((byte)_ents.Count);
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                Vector3 p = e.c.Position;
                Vector3 v = e.mv != null ? e.mv.Velocity : Vector3.zero;
                _body.Byte((byte)e.id);
                _body.U16(FlagsOf(e));
                _body.F32(p.x); _body.F32(p.y); _body.F32(p.z);
                _body.Angle(e.sc != null ? e.sc.Yaw : 0f);
                _body.Ranged16(e.sc != null ? e.sc.Pitch : 0f, 90f);
                _body.Ranged16(v.x, 60f); _body.Ranged16(v.y, 60f); _body.Ranged16(v.z, 60f);
                Vector2 mvIn = e.sc != null ? e.sc.LastMoveInput : Vector2.zero;
                _body.Unit8(mvIn.x); _body.Unit8(mvIn.y);
                _body.Frac8(e.hp != null ? e.hp.Current / Mathf.Max(1f, e.hp.MaxHealth) : 0f);
                _body.Frac8(e.hp != null ? e.hp.ArmorNormalized : 0f);
                _body.Byte((byte)e.shotNo);
                var inHands = e.sc != null ? ToldGun(e.sc) : null;   // the gun the slot bits name
                _body.Byte((byte)Mathf.Clamp(inHands != null ? inHands.AmmoInMagazine : 0, 0, 255));
            }

            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                if (!e.remoteHuman || e.player.peer < 0 || !e.player.loaded) continue;
                _pkt.Reset();
                _pkt.Byte(NetMsg.Snapshot);
                _pkt.Time(FrameTime);
                _pkt.U16((ushort)_tick);
                _pkt.U32(e.queue.LastStepped);
                _pkt.U32(e.shotSeqSeen);
                var gun = e.sc != null ? ToldGun(e.sc) : null;
                _pkt.Byte((byte)Mathf.Clamp(gun != null ? gun.AmmoInMagazine : 0, 0, 255));
                _pkt.U16((ushort)Mathf.Clamp(gun != null ? gun.ReserveAmmo : 0, 0, 65535));
                _pkt.Byte((byte)Mathf.Clamp(e.sc != null ? e.sc.GrenadesLeft : 0, 0, 255));
                _pkt.U16((ushort)Mathf.Clamp(e.incomingDelayMs + e.outgoingDelayMs, 0f, 65535f));
                _pkt.Byte((byte)((e.starved ? 1 : 0) | (e.interacting ? 2 : 0)));
                _pkt.Bytes(_body.Data, 0, _body.Length);
                int at = _pkt.Length, count = 0;
                _pkt.Byte(0);
                bool skipOwn = S.predictWeapon;
                // the newest 16, written oldest first (a client takes them in order)
                _fxPick.Clear();
                for (int k = _fx.Count - 1; k >= 0 && _fxPick.Count < 16; k--)
                    if (!(skipOwn && _fx[k].shooter == e.id)) _fxPick.Add(k);
                for (int k = _fxPick.Count - 1; k >= 0; k--)
                {
                    var f = _fx[_fxPick[k]];
                    _pkt.Byte((byte)f.shooter); _pkt.Byte(f.no); _pkt.Time(f.time);
                    _pkt.F32(f.end.x); _pkt.F32(f.end.y); _pkt.F32(f.end.z); _pkt.Byte(f.flags);
                    count++;
                }
                _pkt.Data[at] = (byte)count;
                if (e.outgoingDelayMs > 0.5f || e.outLine.Count > 0) e.outLine.Push(now, _pkt.ToArray(), e.outgoingDelayMs * 0.001);
                else _s.SendTo(e.player, _pkt, false);
            }
        }

        // ================================================================ the shot log
        // One row for each bullet the server traced and for each report of a dead player (count 1), and at the end of the match or when a
        // player leaves one row for each kind of refused reports of that player: rule names the kind, count is their number.
        internal void LogAllRefusals()
        {
            foreach (var e in _ents) LogRefusals(e);
        }

        private void LogRefusals(Ent e)
        {
            if (e.refused == null) return;
            for (int k = 1; k < RefusalNames.Length; k++)
            {
                if (e.refused[k] > 0) LogShot(e, RefusalNames[k], null, default, false, e.refused[k], e.refusedAt[k]);
                e.refused[k] = 0;
            }
        }

        private void LogShot(Ent e, string rule, Combatant victim, ShotResult result, bool traced = true, int count = 1, double at = -1.0, uint seq = 0)
        {
            if (_log == null || _log.Taken || !(S.logShots || _log.full)) return;
            var v = Find(victim);
            ref var row = ref _log.AddShot(e.id, at < 0.0 ? FrameTime : at);
            if (at >= 0.0) { row.matchTime = double.NaN; row.frame = NetLog.None; } // happened earlier: only the server's clock was kept
            row.lagMs = e.lagMs;
            row.delayInMs = e.incomingDelayMs;
            row.rule = rule;
            row.count = count;
            row.seq = seq;
            if (!traced) return;
            row.askedMs = _traceAskedMs;
            row.rewindMs = _traceRewindMs;
            row.posed = _tracePosed;
            row.victim = v != null ? v.id : -1;
            row.damage = result.damage;
            row.killed = result.killed ? 1 : 0;
            if (victim != null) row.zone = result.zone.ToString();
            if (!e.shotCtx)
            {
                // weapon prediction off: the bullet was aimed by a command, which says what its player saw
                if (e.remoteHuman) row.viewTime = _log.ServerTime(e.cmdInput.held.viewTime);
                return;
            }
            row.seq = e.shotSeq;
            row.viewTime = _log.ServerTime(e.shotViewTime);
            row.extrapolated = e.shotExtrapolated ? 1 : 0;
            row.claimed = e.claimVictim;
            row.agrees = row.claimed == row.victim ? 1 : 0; // the same soldier, also when it took no damage (just respawned, or a team mate)
        }
    }
}
