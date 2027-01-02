// B320: a client's half of a network match. It sends this PC's commands and shot reports, predicts its own soldier and
// corrects it from the server's answers, and shows everyone else from snapshots (interpolated, extrapolated or raw).
using System;
using System.Collections.Generic;
using LR2.Audio;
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
        private struct PendingFx
        {
            public int shooter;
            public double time, arrived;
            public Vector3 end;
            public byte flags;
        }

        private const int HistSize = 512;
        private readonly PlaybackClock _clock = new PlaybackClock();
        private double _viewTime;
        private bool _viewExtrap;
        private uint _seq;
        private readonly List<NetCommand> _window = new List<NetCommand>(WindowSize + 1);
        private int _lastTick = -1;
        private int _newCmds;
        private bool _cmdThisFrame;
        private double _cmdAcc;
        private readonly List<ShotReport> _shotsOut = new List<ShotReport>(32);
        private uint _shotSeq;
        // -lr2NetShotTrace: what becomes of every shot report, on both PCs
        private static readonly bool ShotTrace = LR2.Core.LR2Edition.Research && LR2.Core.LR2RunFlags.HasFlag("-lr2NetShotTrace");
        private uint _traceAck;
        private readonly uint[] _histSeq = new uint[HistSize];
        private readonly Vector3[] _histPos = new Vector3[HistSize];
        private readonly Vector3[] _histCorr = new Vector3[HistSize];
        private readonly bool[] _histOk = new bool[HistSize];
        private Vector3 _pending, _corrTotal;
        private float _pendingFull;
        private RepState _ownState;
        private uint _ownAck;
        private bool _ownFresh, _ownAny;
        private double _ownArrival;
        private readonly List<PendingFx> _fxPending = new List<PendingFx>(32);
        // bullets that hit somebody in this PC's own test and wait for the server's word; shot is the number of the report, marked says
        // that the hit mark was shown already
        private readonly List<(Combatant victim, double time, uint shot, bool marked)> _predHits = new List<(Combatant, double, uint, bool)>(8);
        // hits whose blood and body reaction this PC showed from its own test (instant hit reaction)
        private readonly List<(Combatant victim, double time, uint shot)> _predReact = new List<(Combatant, double, uint)>(8);
        /// <summary>Scripted checks (-lr2NetAssistAi): sticky aim also acts on a soldier the AI plays.</summary>
        public static bool AssistForAi;
        /// <summary>Frames in which sticky aim slowed the view.</summary>
        public int StickyFrames { get; private set; }
        private bool _playingFx;
        private int _lossFirstTick = -1, _lossLastTick, _lossCount;
        private double _lossWindowStart;
        private double _lastSnapTime;

        // ---- for the HUD
        public float InterpDelayMs { get; private set; }
        public bool ViewExtrapolated => _viewExtrap;
        public float LastErrorCm { get; private set; }
        public int Corrections { get; private set; }
        public int Snaps { get; private set; }
        public float PendingCm => _pending.magnitude * 100f;
        public float OwnDelayMs { get; private set; }
        public bool OwnStarved { get; private set; }
        public bool OwnInteracting { get; private set; }
        public float SnapshotHzMeasured => _clock.Interval > 1e-4 ? (float)(1.0 / _clock.Interval) : 0f;
        public float JitterMs => (float)(_clock.ArrivalJitter * 1000.0);
        public int PredictedHits { get; private set; }
        public int DeniedHits { get; private set; }
        public double LastDeniedAt { get; private set; } = -100.0;
        public double LastSnapshotArrival => _clock.NewestArrival;
        public bool HasServerGhost => _ownAny;
        public Vector3 ServerGhostPosition => _ownState.pos;
        public double ViewTime => _viewTime;

        private void ResetClient()
        {
            _clock.Reset();
            _viewTime = 0.0; _viewExtrap = false;
            _seq = 0; _window.Clear(); _newCmds = 0; _cmdThisFrame = false; _cmdAcc = 0.0; _lastTick = -1;
            _shotsOut.Clear(); _shotSeq = 0;
            _fxPending.Clear(); _predHits.Clear(); _predReact.Clear();
            _ownAny = false; _ownFresh = false;
            _lossFirstTick = -1; _lossCount = 0; _lastSnapTime = 0.0;
            ResetPrediction();
        }

        private void ResetPrediction()
        {
            Array.Clear(_histOk, 0, HistSize);
            _pending = Vector3.zero; _corrTotal = Vector3.zero; _pendingFull = 0f;
            _ownFresh = false;
        }

        /// <summary>Local lag and the input delay of this player's network condition: both hold this PC's own input back.</summary>
        private void UpdateLocalDelay(Ent e, float extraMs)
        {
            if (e == null || e.sc == null || !e.ready) return;
            float ms = Mathf.Max(0f, S.localLagMs) + (e.player.condition != null ? Mathf.Max(0f, e.player.condition.inputDelayMs) : 0f) + extraMs;
            bool wrap = ms > 0.5f || S.stickyAim; // sticky aim also goes through the wrapper
            if (!wrap && e.delayed != null) e.delayed.lookScale = 1f;
            if (wrap)
            {
                var src = e.sc.InputSource;
                if (src != null && !(src is NetDelayedInput))
                {
                    // also after the AI took the soldier over or gave it back: the wrapper goes around the new source
                    if (e.delayed == null) e.delayed = new NetDelayedInput();
                    e.delayed.inner = src;
                    e.sc.InputSource = e.delayed;
                }
                if (e.delayed != null) e.delayed.delaySeconds = ms > 0.5f ? ms * 0.001f : 0f;
            }
            else if (e.delayed != null) e.delayed.delaySeconds = 0f;
        }

        /// <summary>Sticky aim: while this PC's sight is on a hostile soldier the view turns slower, more so with more lag.</summary>
        private void UpdateSticky(Ent me)
        {
            float keep = 1f;
            var st = S;
            if (st.stickyAim && me.sc != null && me.c != null && me.c.IsAlive && (!me.c.IsAiPiloted || AssistForAi))
            {
                float cut = Mathf.Min(0.6f, TimeWarpRules.PerLag(st.stickyPer100, me.lagMs, st.scalingFloorMs));
                if (cut > 0.001f && FirstOnLine(me, me.sc.AimOrigin, me.sc.AimDirection, 150f, LR2Layers.BulletMask, out var box) &&
                    box != null && box.Owner != null && box.Owner.IsAlive)
                {
                    var t = Find(box.Combatant);
                    if (t != null && t.c != null && TeamUtil.AreHostile(me.c, t.c) && AssistAllowed(me, t)) { keep = 1f - cut; StickyFrames++; }
                }
            }
            if (me.delayed != null) me.delayed.lookScale = keep;
        }

        /// <summary>This PC's own bullet, before its local test: the same bend as the server gives it.</summary>
        private void ClientBeforeTrace(Combatant shooter, WeaponDefinition def, Vector3 origin, ref Vector3 direction)
        {
            if (_playingFx || !S.magnetism) return;
            var me = LocalEnt;
            if (me == null || shooter == null || shooter != me.c) return;
            Magnetize(me, origin, ref direction, def != null ? def.maxRange : 250f, false);
        }

        /// <summary>B429: this PC presses for the special weapon of a case; the server decides who gets it.</summary>
        private void ClientRequestPickup(int pickupIndex)
        {
            var w = _s.Begin(NetMsg.PickupTake);
            w.Byte((byte)pickupIndex);
            _s.SendToServer(w, true);
        }

        /// <summary>B322: this PC's squad order goes to the server, which runs the bots.</summary>
        private bool ClientSendOrder(LR2.AI.SquadCall call)
        {
            var w = _s.Begin(NetMsg.Order);
            w.Byte((byte)call);
            _s.SendToServer(w, true);
            return true;
        }

        /// <summary>Instant hit reaction off: the blood of this PC's own hits waits for the server's word.</summary>
        private bool ClientHoldBlood(Combatant shooter)
        {
            if (_playingFx || S.concealHitReaction) return false;
            var me = LocalEnt;
            return me != null && shooter != null && shooter == me.c;
        }

        // ================================================================ per frame
        private void ClientUpdate(double now)
        {
            ClientWorld();
            var st = S;
            float dt = Time.unscaledDeltaTime;
            double rtt = _s.Rtt.Rtt;

            // the time on the server's clock at which other players are shown this frame
            double delay = 0.0;
            switch (st.remoteMode)
            {
                case NetRemoteMode.Interpolation:
                    delay = st.interpDelayMode == NetInterpDelayMode.Fixed ? st.interpDelayMs * 0.001
                        : st.interpDelayMode == NetInterpDelayMode.SnapshotMultiple ? Math.Max(0.5, st.interpSnapshots) * _clock.Interval
                        : _clock.AdaptiveDelay(st.interpJitterFactor, st.interpMinMs * 0.001, st.interpMaxMs * 0.001);
                    // a phone on Wi-Fi gets late packets: it waits as long as its own jitter asks. Only where the host set no fixed
                    // delay and the server rewinds by the view time that travels with every shot: the estimate would not know of
                    // the extra wait
                    if (NetCross.Phone && st.interpDelayMode != NetInterpDelayMode.Fixed && st.rewindSource == NetRewindSource.ClientViewTime) delay = Math.Max(delay, _clock.AdaptiveDelay(st.interpJitterFactor, st.interpMinMs * 0.001, st.interpMaxMs * 0.001));
                    _viewTime = _clock.Advance(now, dt, delay);
                    _viewExtrap = _clock.Started && _viewTime > _clock.NewestSnapshotTime + 1e-4;
                    break;
                case NetRemoteMode.Extrapolation:
                    delay = st.extrapolateHalfRoundTrip ? -rtt * 0.5 : 0.0;
                    _viewTime = _clock.Advance(now, dt, delay);
                    _viewExtrap = true;
                    break;
                default:
                    _clock.Advance(now, dt, 0.0);
                    _viewTime = _clock.NewestSnapshotTime;
                    _viewExtrap = false;
                    break;
            }
            InterpDelayMs = (float)(delay * 1000.0);
            FrameTime = _clock.ArrivedNow(now) + rtt * 0.5;
            if (_clock.Started) _log?.ClockSeen(FrameTime);

            var me = LocalEnt;
            if (me != null && me.ready)
            {
                UpdateLocalDelay(me, 0f);
                UpdateSticky(me);
                if (me.mv != null && me.mv.DriveMode == SoldierMovement.Drive.External) PlaceOwnFromServer(me, now);
                else OwnCorrection(me, dt);
            }
            for (int i = 0; i < _ents.Count; i++)
                if (!_ents[i].local) PlaceReplica(_ents[i], dt);
            PlayFx(now);

            // how long the server's word on a hit can take: both trips, the delays that are set, and a margin
            double confirmWait = Math.Max(1.0, 2.0 * rtt + (OwnDelayMs + st.localLagMs + st.outgoingDelayCapMs) * 0.001 + 0.5);
            for (int i = _predReact.Count - 1; i >= 0; i--)
                if (now - _predReact[i].time > confirmWait) _predReact.RemoveAt(i);
            for (int i = _predHits.Count - 1; i >= 0; i--)
                if (now - _predHits[i].time > confirmWait)
                {
                    DeniedHits++;
                    if (_predHits[i].marked && st.deniedMark == NetDeniedMark.ShowDenied) LastDeniedAt = now;
                    _predHits.RemoveAt(i);
                }
            if (now - _lossWindowStart > 2.0)
            {
                int span = _lossFirstTick >= 0 ? (short)(_lossLastTick - _lossFirstTick) + 1 : 0;
                MeasuredLossPercent = span > 4 ? Mathf.Clamp01(1f - (float)_lossCount / span) * 100f : 0f;
                _lossWindowStart = now; _lossFirstTick = -1; _lossCount = 0;
            }
        }

        private void ClientLate()
        {
            var me = LocalEnt;
            if (_cmdThisFrame && me != null && me.c != null)
            {
                _cmdThisFrame = false;
                int i = (int)(_seq % HistSize);
                _histSeq[i] = _seq; _histPos[i] = me.c.Position; _histCorr[i] = _corrTotal; _histOk[i] = true;
                if (TraceCorrections) _histNote[i] = Note(me);
            }
            _cmdAcc += Time.unscaledDeltaTime;
            double interval = 1.0 / Mathf.Clamp(S.commandHz, 10, 1000);
            if (_newCmds == 0 && _shotsOut.Count == 0) return;
            if (_cmdAcc < interval - 1e-4) return;
            _cmdAcc = Math.Min(_cmdAcc - interval, interval);

            // every new command goes out, in as many packets as that takes; the first packet repeats a few older ones
            int total = _window.Count;
            int start = Mathf.Max(0, total - Mathf.Min(_newCmds, total) - Mathf.Clamp(S.commandRedundancy, 0, 8));
            do
            {
                var w = _s.Begin(NetMsg.Commands);
                int n = Mathf.Min(total - start, CommandsPerPacket);
                w.Byte((byte)n);
                for (int i = start; i < start + n; i++) _window[i].Write(w);
                start += n;
                int m = start >= total ? Mathf.Min(_shotsOut.Count, ShotGate.ReportsPerPacket) : 0;
                w.Byte((byte)m);
                for (int i = 0; i < m; i++) WriteShot(w, _shotsOut[i]);
                _s.SendToServer(w, false);
            } while (start < total);
            _newCmds = 0;
        }

        private const int CommandsPerPacket = 20; // 20 commands and 8 shot reports stay under 1000 bytes
        private const int WindowSize = 128;

        // ================================================================ this PC's own soldier
        private void OnLocalInput(SoldierController sc, SoldierInput input)
        {
            var me = LocalEnt;
            if (me == null || sc != me.sc || _server) return;
            // a frame longer than one command may last is sent as several commands, so the server moves as far as this PC did
            float frame = Mathf.Clamp(Time.deltaTime, 0.0002f, 1f);
            int parts = Mathf.Clamp(Mathf.CeilToInt(frame / 0.1f - 1e-4f), 1, 10);
            for (int part = 0; part < parts; part++) AddCommand(me, sc, input, frame / parts, part == 0);
            _cmdThisFrame = true;
        }

        private void AddCommand(Ent me, SoldierController sc, SoldierInput input, float seconds, bool first)
        {
            var c = new NetCommand
            {
                seq = ++_seq,
                dt = seconds,
                moveX = input.move.x, moveY = input.move.y,
                yaw = sc.Yaw, pitch = sc.Pitch,
                lean = (sbyte)Mathf.RoundToInt(Mathf.Clamp(input.lean, -1f, 1f) * 127f),
                weaponSlot = (sbyte)Mathf.Clamp(input.weaponSlot, -1, 100),
                attachmentSlot = (sbyte)Mathf.Clamp(input.attachmentSlot, -1, 100),
                viewTime = _viewTime
            };
            uint b = 0;
            if (input.fire) b |= NetCommand.Fire;
            if (input.aim) b |= NetCommand.Aim;
            // as this PC's own movement takes the key (SoldierController.UpdateActions); with the bare key the server ran on
            // while the player here walked and fired
            if (input.sprint && !input.fire && !input.aim && !sc.IsSwitchingWeapon && !sc.IsReloading && !sc.IsQuickMelee) b |= NetCommand.Sprint;
            if (input.crouchHold) b |= NetCommand.CrouchHold;
            uint heldButtons = b;
            if (input.reload) b |= NetCommand.Reload;
            if (input.jump) b |= NetCommand.Jump;
            if (input.crouch) b |= NetCommand.Crouch;
            if (input.prone) b |= NetCommand.Prone;
            if (input.slide) b |= NetCommand.Slide;
            if (input.interact) b |= NetCommand.Interact;
            if (input.grenade) b |= NetCommand.Grenade;
            if (input.melee) b |= NetCommand.Melee;
            if (input.cycleScope) b |= NetCommand.CycleScope;
            if (input.fireMode) b |= NetCommand.FireMode;
            if (input.inspect) b |= NetCommand.Inspect;
            if (input.nextWeapon) b |= NetCommand.NextWeapon;
            c.buttons = first ? b : heldButtons; // what is pressed once counts once
            if (!first) { c.weaponSlot = -1; c.attachmentSlot = -1; }
            byte f = NetCommand.HasAim;
            if (_viewExtrap) f |= NetCommand.ViewExtrapolated;
            if (!sc.ControlsEnabled) f |= NetCommand.Blocked;
            if (me.c != null && me.c.IsAlive)
            {
                f |= NetCommand.SlotFlags(sc.ActiveSlot);
                if (sc.IsReloading) f |= NetCommand.Reloading;
            }
            c.flags = f;
            Vector3 o = sc.AimOrigin - (me.c != null ? me.c.Position : sc.transform.position), d = sc.AimDirection;
            c.aimOx = o.x; c.aimOy = o.y; c.aimOz = o.z;
            c.aimYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            c.aimPitch = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
            _window.Add(c);
            if (_window.Count > WindowSize) _window.RemoveAt(0);
            _newCmds++;
        }

        /// <summary>Self-prediction: this PC moved at once; the server's answer for an earlier command says how far off it was.</summary>
        private void OwnCorrection(Ent e, float dt)
        {
            var st = S;
            if (e.c == null || e.mv == null) return;
            if (_ownFresh)
            {
                _ownFresh = false;
                bool serverAlive = (_ownState.flags & FAlive) != 0;
                if (serverAlive && e.c.IsAlive)
                {
                    // the server rolls and this PC did not: a command more or less at the touch-down
                    if ((SoldierMoveState)((_ownState.flags >> StateShift) & 7) == SoldierMoveState.Rolling) e.mv.CatchUpRoll();
                    int i = (int)(_ownAck % HistSize);
                    if (_histOk[i] && _histSeq[i] == _ownAck)
                    {
                        Vector3 err = _ownState.pos - _histPos[i] - (_corrTotal - _histCorr[i]);
                        float m = err.magnitude;
                        LastErrorCm = m * 100f;
                        if (TraceCorrections && m > 0.05f && _pending == Vector3.zero) TraceCorrection(e, i, err);
                        if (m <= st.correctionDeadzoneCm * 0.01f) _pending = Vector3.zero;
                        else if (m > st.snapDistanceM)
                        {
                            e.mv.PlaceKeepingState(e.c.Position + err, _ownState.vel);
                            _corrTotal += err;
                            _pending = Vector3.zero;
                            Snaps++;
                        }
                        else
                        {
                            if (_pending == Vector3.zero) Corrections++;
                            _pending = err;
                            _pendingFull = Mathf.Max(_pendingFull, m);
                        }
                    }
                    else if (_seq - _ownAck > 240 || _seq == 0)
                    {
                        // nothing to compare with (no command of ours is in flight): far off means the server moved us
                        Vector3 err = _ownState.pos - e.c.Position;
                        if (err.magnitude > st.snapDistanceM) { e.mv.PlaceKeepingState(_ownState.pos, _ownState.vel); Snaps++; }
                    }
                }
            }
            if (_pending == Vector3.zero) { _pendingFull = 0f; return; }
            float smooth = Mathf.Max(0.001f, st.correctionSmoothMs * 0.001f);
            Vector3 step;
            switch (st.correctionShape)
            {
                case NetSmoothShape.Abrupt: step = _pending; break;
                case NetSmoothShape.Linear: step = Vector3.ClampMagnitude(_pending, _pendingFull / smooth * dt); break;
                default: step = _pending * (1f - Mathf.Exp(-dt * 3f / smooth)); break;
            }
            if ((_pending - step).sqrMagnitude < 0.002f * 0.002f) step = _pending;
            e.mv.ShiftPosition(step);
            _corrTotal += step;
            _pending -= step;
        }

        /// <summary><c>-lr2NetTrace</c>: one line in the log for every correction above 5 cm, with what this PC's soldier did then.</summary>
        private static readonly bool TraceCorrections = LR2RunFlags.HasFlag("-lr2NetTrace");
        private readonly string[] _histNote = new string[HistSize];

        private string Note(Ent me)
        {
            float near = 99f, level = 0f;
            foreach (var o in _ents)
            {
                if (o == me || o.c == null || !o.c.IsAlive) continue;
                Vector3 d = o.c.Position - me.c.Position;
                float flat = new Vector2(d.x, d.z).magnitude;
                if (flat < near && Mathf.Abs(d.y) < 2.2f) { near = flat; level = d.y; }
            }
            Vector3 v = me.mv.SimVelocity;
            return me.mv.State + "/" + me.mv.Stance + " v " + v.x.ToString("F1") + "," + v.y.ToString("F1") + "," + v.z.ToString("F1")
                + " nearest " + near.ToString("F2") + " m (up " + level.ToString("F2") + ")";
        }

        private void TraceCorrection(Ent e, int i, Vector3 err)
        {
            Vector3 sv = _ownState.vel;
            Debug.Log("[LR2 NetTrace] off by " + (err.x * 100f).ToString("F0") + "," + (err.y * 100f).ToString("F0") + "," + (err.z * 100f).ToString("F0")
                + " cm; here " + _histNote[i] + "; server " + (SoldierMoveState)((_ownState.flags >> StateShift) & 7) + "/"
                + (SoldierStance)((_ownState.flags >> StanceShift) & 3) + " v " + sv.x.ToString("F1") + "," + sv.y.ToString("F1") + "," + sv.z.ToString("F1")
                + "; at " + _ownState.pos.ToString("F2") + " t " + Time.timeSinceLevelLoad.ToString("F2"));
        }

        /// <summary>Self-prediction off: the soldier stands where the server last said, carried on by its velocity.</summary>
        private void PlaceOwnFromServer(Ent e, double now)
        {
            if (!_ownAny || e.c == null || !e.c.IsAlive || (_ownState.flags & FAlive) == 0) return;
            float age = Mathf.Clamp((float)(now - _ownArrival), 0f, 0.1f);
            Vector3 pos = _ownState.pos + _ownState.vel * age;
            SetPosition(e, pos);
            e.mv.SetExternalState(_ownState.vel, (SoldierMoveState)((_ownState.flags >> StateShift) & 7),
                (SoldierStance)((_ownState.flags >> StanceShift) & 3), e.sc.LastMoveInput);
        }

        private static void SetPosition(Ent e, Vector3 pos)
        {
            var tr = e.c.transform;
            if ((tr.position - pos).sqrMagnitude < 1e-8f) return;
            if (e.cc != null && e.cc.enabled) { e.cc.enabled = false; tr.position = pos; e.cc.enabled = true; }
            else tr.position = pos;
        }

        private void ClientShotFired(LR2Firearm gun, int pellet, int pellets, Vector3 origin, Vector3 direction, ShotResult result)
        {
            var me = LocalEnt;
            if (me == null || gun == null || gun.Owner != me.sc || _playingFx) return;
            var v = Find(result.victim);
            _shotsOut.Add(new ShotReport
            {
                seq = ++_shotSeq, viewTime = _viewTime,
                flags = (byte)((_viewExtrap ? 1 : 0) | (gun.IsSuppressed ? 2 : 0) | (me.sc.IsAiming ? 4 : 0)),
                origin = origin, direction = direction, victim = v != null ? v.id : -1, zone = (byte)result.zone,
                pellet = (byte)pellet, pellets = (byte)pellets, slot = (byte)me.sc.ActiveSlot
            });
            if (ShotTrace) Debug.Log($"[LR2] shot trace: fired {_shotSeq} slot {me.sc.ActiveSlot} waiting {_shotsOut.Count} t {NetTime.Now:F3}");
            _log?.OwnShot(me.id, _shotSeq, _viewTime, _viewExtrap, v != null ? v.id : -1, me.lagMs, FrameTime);
            if (_shotsOut.Count > ShotGate.MaxWaiting) _shotsOut.RemoveAt(0);
        }

        private void ClientPredictedHit(Health health, DamageInfo info)
        {
            var me = LocalEnt;
            if (me == null || info.attacker != me.c || _playingFx || health == null) return;
            bool bullet = info.type == DamageType.Bullet;
            if (!bullet && info.type != DamageType.Melee) return;
            uint shot = bullet ? _shotSeq + 1 : 0u; // the report of this bullet is made right after this (ClientShotFired)
            if (S.concealHitReaction)
            {
                // latency concealment: the target's body answers at once (the blood was drawn by the local test already)
                var target = Find(health.Owner);
                if (target != null && target.sc != null) target.sc.NetShowHit(info);
                _predReact.Add((health.Owner, NetTime.Now, shot));
            }
            if (!bullet) return;
            PredictedHits++;
            bool mark = S.concealHitMark;
            _predHits.Add((health.Owner, NetTime.Now, shot, mark));
            if (!mark) return;
            // latency concealment: the hit mark shows at once; the server's verdict follows
            GameEvents.RaiseHit(new HitEvent
            {
                attacker = info.attacker, victim = health.Owner, damage = info.amount, zone = info.zone, type = info.type,
                killed = false, point = info.point, direction = info.direction
            });
        }

        // ================================================================ everyone else
        /// <summary>Someone else's soldier at a time on the server's clock, from the snapshots that are here now. True when the place is a
        /// guess beyond the newest one.</summary>
        private bool ReplicaAt(Ent e, double time, out RepState s, out Vector3 pos)
        {
            var st = S;
            s = e.ring.Newest;
            pos = s.pos;
            if (st.remoteMode == NetRemoteMode.LatestState || e.ring.Count == 1) return false;
            double past = time - e.ring.NewestTime;
            if (past > 0.0)
            {
                bool between = st.remoteMode == NetRemoteMode.Interpolation;
                if (between && !st.extrapolateWhenStarved) return false;
                float ahead = Mathf.Min((float)past, Mathf.Max(0f, st.extrapolationLimitMs) * 0.001f);
                pos = Extrapolate(e, ahead);
                return between || ahead > 0.001f;
            }
            e.ring.Bracket(time, out int a, out int b, out double t);
            float tt = Mathf.Clamp01((float)t);
            var A = e.ring.ValueAt(a); var B = e.ring.ValueAt(b);
            s = tt < 0.5f ? A : B;
            if ((B.pos - A.pos).sqrMagnitude > 36f || ((A.flags ^ B.flags) & FAlive) != 0) { pos = B.pos; return false; } // a respawn or a teleport is not a slide
            float span = (float)(e.ring.TimeAt(b) - e.ring.TimeAt(a));
            pos = st.interpMethod == NetInterpMethod.Hermite && span > 1e-4f
                ? Hermite(A.pos, A.vel * span, B.pos, B.vel * span, tt)
                : Vector3.LerpUnclamped(A.pos, B.pos, tt);
            s.yaw = Mathf.LerpAngle(A.yaw, B.yaw, tt);
            s.pitch = Mathf.Lerp(A.pitch, B.pitch, tt);
            s.vel = Vector3.Lerp(A.vel, B.vel, tt);
            s.move = Vector2.Lerp(A.move, B.move, tt);
            return false;
        }

        private void PlaceReplica(Ent e, float dt)
        {
            if (!e.ready || e.ring == null || e.ring.Count == 0 || e.c == null || e.mv == null) return;
            var st = S;
            bool extrap = ReplicaAt(e, _viewTime, out RepState s, out Vector3 pos);

            bool serverAlive = (s.flags & FAlive) != 0;
            if (!e.c.IsAlive || !serverAlive) { e.shownValid = false; e.lastFlags = s.flags; return; }

            // after a stretch of extrapolation the shown place is blended to the right one, not snapped. What fades is the distance
            // from the path as it is known now: a blend toward the soldier himself stays behind him for as long as he runs, and
            // the server looks for him where he was at the view time
            bool converge = (extrap || e.extrapolating || st.remoteMode == NetRemoteMode.Extrapolation) && st.convergenceMs > 1f && e.shownValid;
            e.extrapolating = extrap;
            if (converge)
            {
                ReplicaAt(e, e.shownAt, out _, out Vector3 was);
                Vector3 off = e.shownPos - was;
                if (off.sqrMagnitude < 9f)
                {
                    off *= Mathf.Exp(-dt * 3f / (st.convergenceMs * 0.001f));
                    pos += off;
                    if (off.sqrMagnitude > 0.01f * 0.01f) e.extrapolating = true;
                }
            }

            SetPosition(e, pos);
            e.mv.SetExternalState(s.vel, (SoldierMoveState)((s.flags >> StateShift) & 7), (SoldierStance)((s.flags >> StanceShift) & 3), s.move);
            var inp = e.repInput;
            inp.yaw = s.yaw; inp.pitch = s.pitch; inp.move = s.move;
            inp.aim = (s.flags & FAiming) != 0;
            inp.sprint = (s.flags & FSprint) != 0;
            inp.lean = OldCopy ? 0f : (s.flags & FLeanRight) != 0 ? 1f : (s.flags & FLeanLeft) != 0 ? -1f : 0f;
            int slot = (s.flags >> SlotShift) & 3;
            if (slot != e.sc.ActiveSlot && !e.sc.IsSwitchingWeapon && !e.sc.IsQuickMelee && slot < e.sc.Items.Count) inp.weaponSlot = slot;
            ushort rose = (ushort)(s.flags & ~e.lastFlags);
            if ((rose & FReloading) != 0)
            {
                var gun = e.sc.ActiveFirearm;
                if (gun != null)
                {
                    // B421: with his count the copy reloads as he does: from an empty gun longer, with the bolt
                    if (!OldCopy && !gun.IsReloading) gun.NetSetAmmo(s.magazine, gun.ReserveAmmo);
                    gun.NetReload();
                }
            }
            else if (!OldCopy && (e.lastFlags & ~s.flags & FReloading) != 0)
            {
                // B421: he broke it off early (a heavy landing, say): the copy does not reload on by itself
                var gun = e.sc.ActiveFirearm;
                if (gun != null && gun.IsReloading && gun.ReloadDisplayProgress < 0.85f) gun.InterruptReload();
            }
            if ((rose & FThrowing) != 0) { e.sc.SetGrenadesLeft(Mathf.Max(1, e.sc.GrenadesLeft)); inp.grenade = true; }
            if ((rose & FStabbing) != 0) { inp.melee = true; inp.weaponSlot = -1; }
            e.lastFlags = s.flags;
            e.shownPos = pos;
            e.shownAt = _viewTime;
            e.shownValid = true;
        }

        private Vector3 Extrapolate(Ent e, float ahead)
        {
            var n = e.ring.Newest;
            if (ahead <= 0f) return n.pos;
            Vector3 p = n.pos + n.vel * ahead;
            if (S.extrapolationModel == NetExtrapolationModel.VelocityAndAcceleration && e.ring.Count >= 2)
            {
                int last = e.ring.Count - 1;
                float span = (float)(e.ring.TimeAt(last) - e.ring.TimeAt(last - 1));
                if (span > 1e-4f)
                {
                    Vector3 acc = Vector3.ClampMagnitude((n.vel - e.ring.ValueAt(last - 1).vel) / span, 30f);
                    p += 0.5f * ahead * ahead * acc;
                }
            }
            return p;
        }

        private static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * m1;
        }

        private void PlayFx(double now)
        {
            if (_fxPending.Count == 0) return;
            bool wait = S.remoteMode == NetRemoteMode.Interpolation;
            for (int i = 0; i < _fxPending.Count; i++)
            {
                var f = _fxPending[i];
                var e = Find(f.shooter);
                bool due = e == null || e.local || !wait || _viewTime >= f.time || now - f.arrived > 0.5;
                if (!due) continue;
                _fxPending.RemoveAt(i--);
                PlayOneFx(e, f);
            }
        }

        private void PlayOneFx(Ent e, in PendingFx f)
        {
            if (e == null || e.sc == null || !e.ready || e.c == null || !e.c.IsAlive) return;
            var gun = e.sc.ActiveFirearm;
            if (gun == null) return;
            Vector3 origin = e.local ? e.sc.AimOrigin : e.c.EyePosition;
            Vector3 dir = (f.flags & 4) != 0 ? f.end - origin : e.sc.AimDirection;
            if (dir.sqrMagnitude < 1e-6f) dir = e.sc.transform.forward;
            dir.Normalize();
            _playingFx = true;
            try
            {
                // this PC's own gun fired by the server (weapon prediction off): flash and sound may have played already
                bool effects = !(e.local && S.concealGunEffects);
                gun.NetShot(origin, dir, (f.flags & 1) != 0, (f.flags & 2) != 0, effects, true, true);
                if (effects) ShownRound(e, gun);
            }
            finally { _playingFx = false; }
        }

        /// <summary>A soldier is about to die here: the shots they fired before it are shown first, not lost.</summary>
        private void FlushFx(Ent shooter)
        {
            if (shooter == null) return;
            for (int i = 0; i < _fxPending.Count; i++)
            {
                if (_fxPending[i].shooter != shooter.id) continue;
                var f = _fxPending[i];
                _fxPending.RemoveAt(i--);
                PlayOneFx(shooter, f);
            }
        }

        private void ClientStateChanged(MatchState state)
        {
            if (state == MatchState.Playing) _log?.PlayBegan();
        }

        // ================================================================ messages from the server
        private void ClientMessage(byte msg, ref NetReader r)
        {
            switch (msg)
            {
                case NetMsg.Snapshot: ReadSnapshot(ref r); return;
                case NetMsg.Spawn:
                {
                    var p = NetPlayer.Read(ref r);
                    var pos = new Vector3(r.F32(), r.F32(), r.F32());
                    float yaw = r.Angle();
                    r.Bool();
                    if (!r.Ok) return;
                    var known = _s.Lobby.Find(p.id);
                    if (known == null) { _s.Lobby.players.Add(p); known = p; }
                    else { known.team = p.team; known.weapon = p.weapon; known.scope = p.scope; known.kind = p.kind; known.name = p.name; }
                    MakeEnt(known, pos, yaw);
                    return;
                }
                case NetMsg.Despawn: RemoveEnt(r.Byte()); return;
                case NetMsg.World: ReadWorld(ref r); return;
                case NetMsg.Flight: ReadFlight(ref r); return;
                case NetMsg.GrenadeBlast: ReadGrenadeBlast(ref r); return;
                case NetMsg.PickupState:
                {
                    byte sub = r.Byte();
                    if (sub == 0) LR2WeaponPickupManager.ReadAllStates(ref r);
                    else if (sub == 2)
                    {
                        var charger = Find(r.Byte());
                        if (r.Ok && charger != null && !charger.local && charger.sc != null && charger.sc.ActiveFirearm != null)
                            charger.sc.ActiveFirearm.Special?.ShowCharge();
                    }
                    else if (sub == 1)
                    {
                        int idx = r.Byte();
                        float cd = r.F32();
                        int holderId = r.Byte();
                        var kind = (LR2.Weapons.Special.SpecialWeaponKind)r.Byte();
                        int ammo = r.U16();
                        if (!r.Ok) return;
                        var pk = LR2WeaponPickupManager.FindByIndex(idx);
                        if (pk != null) pk.ApplyNetTaken(cd);
                        var holder = Find(holderId);
                        if (holder != null && holder.sc != null && kind != LR2.Weapons.Special.SpecialWeaponKind.None)
                        {
                            bool got = holder.sc.GrantPickupWeapon(kind, ammo);
                            Debug.Log($"[LR2] B429 client: {holder.sc.name} holds {kind} ({got}) from case {idx}");
                            if (pk != null) pk.PlayPickupFeedback(holder.sc);
                        }
                    }
                    return;
                }
                case NetMsg.SpecialProj:
                {
                    int tid = r.Byte();
                    var o = new Vector3(r.F32(), r.F32(), r.F32());
                    var v = new Vector3(r.F32(), r.F32(), r.F32());
                    if (!r.Ok) return;
                    var e = Find(tid);
                    if (e != null && e.local && S.predictWeapon) return;    // this PC showed its own shell when it fired
                    Vector3 dir = v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
                    LR2.Weapons.Special.LR2LaunchedGrenade.Fire(e != null ? e.c : null, o, dir, cosmeticOnly: true);
                    return;
                }
                case NetMsg.Order:
                {
                    var e = Find(r.Byte());
                    byte call = r.Byte();
                    string ack = r.String();
                    if (!r.Ok || e == null || e.c == null) return;
                    LR2.AI.SquadOrders.RaiseCalled(e.c, (LR2.AI.SquadCall)call, string.IsNullOrEmpty(ack) ? null : ack);
                    return;
                }
                case NetMsg.Hit: ReadHit(ref r); return;
                case NetMsg.Respawn:
                {
                    var e = Find(r.Byte());
                    var pos = new Vector3(r.F32(), r.F32(), r.F32());
                    float yaw = r.Angle();
                    if (e == null || e.sc == null || !r.Ok) return;
                    e.sc.Respawn(pos, yaw);
                    e.sc.ControlsEnabled = _mm.State == MatchState.Playing;
                    _mm.NetClearRespawn(e.c);
                    if (e.local) ResetPrediction();
                    else
                    {
                        e.shownValid = false; e.extrapolating = false;
                        if (e.repInput != null) { e.repInput.yaw = yaw; e.repInput.pitch = 0f; }
                        if (e.cc != null) e.cc.enabled = true;
                    }
                    return;
                }
                case NetMsg.MatchState:
                {
                    var state = (MatchState)r.Byte();
                    float countdown = r.F32(), remaining = r.F32(), elapsed = r.F32();
                    bool sudden = r.Bool();
                    int a = r.I16(), b = r.I16(), c = r.I16(), d = r.I16();
                    double began = r.Time();
                    if (!r.Ok) return;
                    _log?.ServerBegan(began);
                    if (_s.Lobby.IsTeamMode)
                    {
                        _mm.NetSetTeamScore(TeamId.Alpha, a); _mm.NetSetTeamScore(TeamId.Bravo, b);
                        if (c != 0) _mm.NetSetTeamScore(TeamId.Charlie, c);
                        if (d != 0) _mm.NetSetTeamScore(TeamId.Delta, d);
                    }
                    _mm.NetApplyState(state, countdown, remaining, elapsed, sudden);
                    return;
                }
                case NetMsg.Score:
                {
                    int n = r.Byte();
                    var scoreEnts = n <= 32 ? new Ent[n] : null;
                    for (int i = 0; i < n && r.Ok; i++)
                    {
                        var e = Find(r.Byte());
                        if (scoreEnts != null) scoreEnts[i] = e;
                        int kills = r.I16(), deaths = r.I16(), assists = r.I16(), score = r.I32();
                        int heads = r.I16(), streak = r.I16(), best = r.I16();
                        float dmg = r.F32();
                        int fired = r.U16(), hit = r.U16();
                        if (e == null || e.c == null || !r.Ok) continue;
                        var s = e.c.stats;
                        s.kills = kills; s.deaths = deaths; s.assists = assists; s.score = score;
                        s.headshots = heads; s.currentStreak = streak; s.bestStreak = best; s.damageDealt = dmg;
                        s.shotsFired = fired; s.shotsHit = hit;
                    }
                    if (scoreEnts != null && r.Ok && r.Remaining >= n * 2)
                    {
                        for (int i = 0; i < n && r.Ok; i++)
                        {
                            int execs = r.I16();
                            if (scoreEnts[i] != null && scoreEnts[i].c != null) scoreEnts[i].c.stats.executions = execs;
                        }
                    }
                    return;
                }
                case NetMsg.Award:
                {
                    var e = Find(r.Byte());
                    byte kind = r.Byte();
                    int points = r.I16();
                    string a = r.String(), b = r.String();
                    if (e == null || e.c == null || !r.Ok) return;
                    if (kind == 0) GameEvents.RaiseScore(new ScoreEvent { combatant = e.c, points = points, reason = a });
                    else
                    {
                        GameEvents.RaiseMedal(new MedalEvent { combatant = e.c, id = a, title = b, points = points });
                        if (e.local)
                        {
                            var snd = LR2CommonSounds.Instance;
                            if (snd != null) LR2Audio.Play2D(snd.medal, 0.8f, 0.15f);
                        }
                    }
                    return;
                }
                case NetMsg.Blast:
                {
                    var e = Find(r.Byte());
                    var origin = new Vector3(r.F32(), r.F32(), r.F32());
                    var velocity = new Vector3(r.F32(), r.F32(), r.F32());
                    int left = r.Byte();
                    byte number = r.Byte();
                    if (e == null || e.sc == null || !r.Ok) return;
                    var thrown = e.sc.NetThrowGrenade(origin, velocity);
                    if (thrown != null) { thrown.NetNumber = number; _thrownHere[number] = true; }
                    LR2.World.ExperimentTelemetryRecorder.NetGrenade(new GrenadeThrownEvent
                    {
                        thrower = e.c, origin = origin, velocity = velocity, yaw = e.sc.Yaw, pitch = e.sc.Pitch, grenadesRemaining = left
                    });
                    if (e.local) e.sc.SetGrenadesLeft(left);
                    return;
                }
            }
        }

        private void ReadHit(ref NetReader r)
        {
            var v = Find(r.Byte());
            int attackerId = r.Byte();
            var type = (DamageType)r.Byte();
            var zone = (HitZone)r.Byte();
            byte f = r.Byte();
            float total = r.F32(), toArmor = r.F32(), health = r.F32(), armor = r.F32();
            var point = new Vector3(r.F32(), r.F32(), r.F32());
            var dir = new Vector3(r.Unit8(), r.Unit8(), r.Unit8());
            float distance = r.F32(), force = r.F32();
            string weapon = r.String();
            double at = r.Time();
            uint shot = r.U32();
            ushort cutMask = 0;
            uint dismemberSeed = 0u;
            if ((f & 32) != 0 && r.Remaining >= 6) { cutMask = r.U16(); dismemberSeed = r.U32(); }
            bool hasExec = false;
            byte execId = 0; uint execSeed = 0u; Vector3 execPos = default; float execYaw = 0f;
            if ((f & 64) != 0 && r.Remaining >= 19)
            {
                execId = r.Byte(); execSeed = r.U32();
                execPos = new Vector3(r.F32(), r.F32(), r.F32()); execYaw = r.Angle();
                hasExec = true;
            }
            Vector3 cloth = default; float clothAmount = 0f;
            if ((f & 128) != 0 && r.Remaining >= 16) { cloth = new Vector3(r.F32(), r.F32(), r.F32()); clothAmount = r.F32(); }
            if (v == null || v.hp == null || !r.Ok) return;
            if ((f & 16) != 0)
            {
                // a fire took a little (Health.Burn): a row in the match log, nothing on the screen
                LR2.World.ExperimentTelemetryRecorder.NetHit(new HitEvent { victim = v.c, damage = total, zone = zone, type = type, point = point, direction = dir, weaponName = weapon }, health);
                return;
            }
            if (at > v.lastHitTime) v.lastHitTime = at;
            if ((f & 2) != 0) FlushFx(v);
            var a = attackerId == 255 ? null : Find(attackerId);
            var info = new DamageInfo
            {
                amount = total, type = type, zone = zone, attacker = a != null ? a.c : null, victim = v.c, weaponName = weapon,
                point = point, normal = -dir, direction = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward,
                distance = distance, force = force, penetrated = (f & 4) != 0, clothAmount = clothAmount
            };
            if (clothAmount > 0f && v.sc != null) info.cloth = v.sc.transform.position + Quaternion.Euler(0f, v.sc.Yaw, 0f) * cloth;
            if (a != null && a.local) _log?.Answer(shot, v.id, zone, total, (f & 2) != 0);
            // this PC's own hit: blood and the body's answer were shown at once from the local test, or they come now
            if (a != null && a.local && (f & 8) == 0 && ((type == DamageType.Bullet && S.predictWeapon) || type == DamageType.Melee))
            {
                bool shown = false;
                for (int i = 0; i < _predReact.Count; i++)
                    if (_predReact[i].victim == v.c && _predReact[i].shot == shot) { _predReact.RemoveAt(i); shown = true; break; }
                if (shown) { if (v.sc != null) v.sc.NetReactionShownFrame = Time.frameCount; }
                else LR2.FX.ImpactSystem.SpawnBlood(point, -dir, dir, zone == HitZone.Head);
            }
            bool raise = true;
            if (a != null && a.local && (f & 8) == 0)
            {
                for (int i = 0; i < _predHits.Count; i++)
                    if (_predHits[i].victim == v.c && _predHits[i].shot == shot) { raise = !_predHits[i].marked; _predHits.RemoveAt(i); break; }
            }
            // the match log takes every hit from here: the marks shown from this PC's own test are not the server's word
            if (v.hp.IsAlive || (f & 8) != 0)
                LR2.World.ExperimentTelemetryRecorder.NetHit(new HitEvent
                {
                    attacker = info.attacker, victim = v.c, damage = total, armorDamage = toArmor, armorBroken = (f & 1) != 0,
                    blockedBySpawnShield = (f & 8) != 0, zone = zone, type = type, killed = (f & 2) != 0, point = point, direction = info.direction,
                    weaponName = weapon, distance = distance, penetrated = info.penetrated
                }, health);
            if ((f & 2) != 0 && v.sc != null) LR2.FX.LR2Dismember.QueueNetDecision(v.sc, cutMask, dismemberSeed);
            if ((f & 2) != 0 && hasExec && v.sc != null && a != null && a.sc != null)
                LR2.Characters.LR2Execution.QueueNetExecution(a.sc, v.sc, execId, execSeed, execPos, execYaw);
            v.hp.ApplyReplicated(info, health, armor, total, toArmor, (f & 1) != 0, (f & 2) != 0, (f & 8) != 0, raise);
        }

        private void ReadSnapshot(ref NetReader r)
        {
            double now = NetTime.Now;
            double t = r.Time();
            int tick = r.U16();
            uint ack = r.U32();
            uint ackShot = r.U32();
            int mag = r.Byte();
            int reserve = r.U16();
            int grenades = r.Byte();
            float delayMs = r.U16();
            byte own = r.Byte();
            int n = r.Byte();
            if (!r.Ok) return;
            bool newer = t > _lastSnapTime;
            if (newer)
            {
                _lastSnapTime = t;
                _clock.OnSnapshot(t, now, _lastTick >= 0 ? (tick - _lastTick) & 0xFFFF : 1);
                _lastTick = tick;
                OwnDelayMs = delayMs;
                OwnStarved = (own & 1) != 0;
                OwnInteracting = (own & 2) != 0;
            }
            // snapshots of this window; one from before it, or the same one twice, says nothing about loss
            if (_lossFirstTick < 0) { _lossFirstTick = _lossLastTick = tick; _lossCount = 1; }
            else if (tick != _lossLastTick && (short)(tick - _lossFirstTick) > 0)
            {
                _lossCount++;
                if ((short)(tick - _lossLastTick) > 0) _lossLastTick = tick;
            }

            for (int i = 0; i < n && r.Ok; i++)
            {
                int id = r.Byte();
                var s = new RepState();
                s.flags = r.U16();
                s.pos = new Vector3(r.F32(), r.F32(), r.F32());
                s.yaw = r.Angle();
                s.pitch = r.Ranged16(90f);
                s.vel = new Vector3(r.Ranged16(60f), r.Ranged16(60f), r.Ranged16(60f));
                s.move = new Vector2(r.Unit8(), r.Unit8());
                s.health = r.Frac8();
                s.armor = r.Frac8();
                byte shotNo = r.Byte(); // the shot list below carries the shots themselves
                s.magazine = r.Byte();
                if (!r.Ok) return;
                var e = Find(id);
                if (e == null) continue;
                // someone who joins late starts from the shooter's present count, not from zero
                if (!e.fxInit) { e.fxInit = true; if (!e.local) e.shotNo = shotNo; }
                if (e.local)
                {
                    if (!newer) continue;
                    _ownState = s; _ownAck = ack; _ownFresh = true; _ownAny = true; _ownArrival = now;
                }
                else e.ring.Add(t, s);
                // a snapshot made before the newest hit does not put the old health back
                if (newer && t >= e.lastHitTime && e.hp != null && e.c.IsAlive && (s.flags & FAlive) != 0)
                    e.hp.SetHealthAndArmorForReplay(Mathf.Max(0.01f, s.health * e.hp.MaxHealth), s.armor * e.hp.MaxArmor);
            }

            int shots = r.Byte();
            for (int i = 0; i < shots && r.Ok; i++)
            {
                int shooter = r.Byte();
                byte no = r.Byte();
                double time = r.Time();
                var end = new Vector3(r.F32(), r.F32(), r.F32());
                byte flags = r.Byte();
                if (!r.Ok) break;
                var e = Find(shooter);
                if (e == null) continue;
                if ((sbyte)(no - (byte)e.shotNo) <= 0) continue; // seen in an earlier snapshot
                e.shotNo = no;
                _fxPending.Add(new PendingFx { shooter = shooter, time = time, arrived = now, end = end, flags = flags });
            }

            for (int i = _shotsOut.Count - 1; i >= 0; i--)
                if ((int)(_shotsOut[i].seq - ackShot) <= 0) _shotsOut.RemoveAt(i);
            if (ShotTrace && ackShot != _traceAck) { _traceAck = ackShot; Debug.Log($"[LR2] shot trace: ack {ackShot} waiting {_shotsOut.Count} t {NetTime.Now:F3}"); }

            var me = LocalEnt;
            if (newer && me != null && me.sc != null && me.ready)
            {
                if (!S.predictWeapon)
                {
                    var gun = me.sc.ActiveFirearm;
                    // the numbers belong to the weapon in the hand on the server, which changes a little later than here
                    bool same = ((_ownState.flags >> SlotShift) & 3) == me.sc.ActiveSlot;
                    if (gun != null && same && !gun.IsReloading && !(S.concealGunEffects && me.sc.LastFireInput)) gun.NetSetAmmo(mag, reserve);
                }
                if (!me.sc.IsThrowingGrenade) me.sc.SetGrenadesLeft(grenades);
            }
        }
    }
}
