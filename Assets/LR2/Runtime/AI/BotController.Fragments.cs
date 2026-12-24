using LR2.Game;
using LR2.Characters;
using LR2.Core;
using LR2.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    // 12-22, model claude-opus-5-6. While no enemy is in view the look of the fitted bot and, with fragments >= 2, its keys are played from fragments of the player's own
    // recordings; with fragments >= 3 also the keys while an enemy is in view. The aim at an enemy, the trigger, the sights, throws and orders stay with BotController.cs.
    // He uses only what he knows: his planned way, the walls around him, the place where he last saw an enemy, his own state.
    public partial class BotController
    {
        private LookPlayer _fragWalk, _fragFight;
        private readonly float[] _fragWay = new float[2 * LookLibrary.WayN], _fragClear = new float[8], _fragSee = new float[16];
        private bool _fragTried, _fragWalks, _fragFights, _fragLostKnown, _fragAside;
        // a first life starts as a respawn does (ResetFragments): no best way yet, and FragmentsReady sets the spawn time
        private float _fragSpawnAt = float.NaN, _fragSeenAt = -99f, _fragContactAt = -99f, _fragOffUntil, _fragClearYaw, _fragGoesAt, _fragSteerUntil, _fragWayLeft, _fragWayBest = 1e9f, _fragWayBestAt, _fragTriggerAt = -99f;
        private Vector3 _fragLostAt;
        // where an enemy can appear: a fan of rays from his eyes, the map's places, the azimuth watched
        private readonly float[] _openFan = new float[LookPlaces.Az], _openSeen = new float[LookPlaces.Az], _openSpot = new float[LookPlaces.Az], _openWork = new float[LookPlaces.Az];
        private LookPlaces _openPlaces;
        private string _openMap;
        private Vector3 _openFrom;
        private float _openAz = float.NaN, _openTime = -99f;
        private int _openHalf;
        private Combatant _fragLostWho;
        private Vector2 _fragKeys;                       // the keys of the last frame
        private float _fragWalkAt = -99f, _fragFightAt = -99f;      // when each of the two recordings played last
        private int _fragSteerX, _fragSteerY, _fragSubX, _fragSubY; // fragWallKeep: the walled keys and what is pressed instead
        private LookDebounce _fragDebounce;
        private float _fragLastX, _fragLastXAt = -99f;   // the last strafe key

        // counts for the tests, one line per bot and life and one per question; only when the test asks for them
        private static readonly bool FragLog = System.Environment.GetEnvironmentVariable("LR2_FRAGLOG") == "1";
        private float _fragT, _fragTWalk, _fragTFight, _fragTKeys, _fragTStuck, _fragTWall, _fragTNone, _fragTSprint, _fragTSprints, _fragTNear, _fragTAside;
        private int _fragStalls, _fragNoWay, _fragCalls;
        private float _fragMs, _fragWorst;

        private void ResetFragments()
        {
            if (FragLog && _fragWalk != null && _fragT > 3f)
                Debug.Log($"[frag] {name} t {_fragT:F1} walk {_fragTWalk:F1} fight {_fragTFight:F1} keys {_fragTKeys:F1} wall {_fragTWall:F2} off-stuck {_fragTStuck:F1} stalls {_fragStalls} noway {_fragNoWay} searches {_fragWalk.searches}/{_fragFight.searches} fragments {_fragWalk.switches}/{_fragFight.switches} cost {_fragWalk.costSum / Mathf.Max(1, _fragWalk.switches):F2}/{_fragFight.costSum / Mathf.Max(1, _fragFight.switches):F2} none {_fragTNone:F1} sprint {_fragTSprint:F1} got {_fragTSprints:F1} near {_fragTNear:F1} drawn {_fragWalk.drawnSum / Mathf.Max(1, _fragWalk.searches):F2} taken {_fragWalk.takenSum / Mathf.Max(1, _fragWalk.searches):F2} worst ms {_fragWorst:F3} mean us {1000f * _fragMs / Mathf.Max(1, _fragCalls):F1} aside {_fragTAside:F2}");
            _fragT = _fragTWalk = _fragTFight = _fragTKeys = _fragTStuck = _fragTWall = _fragTNone = _fragTSprint = _fragTSprints = _fragTNear = _fragTAside = 0f; _fragAside = false; _fragStalls = _fragNoWay = 0; _fragMs = _fragWorst = 0f; _fragCalls = 0;
            if (_fragWalk != null) { _fragWalk.searches = _fragWalk.switches = _fragFight.searches = _fragFight.switches = 0; _fragWalk.costSum = _fragFight.costSum = _fragWalk.drawnSum = _fragWalk.takenSum = 0f; }
            _fragWalk?.NewLife(); _fragFight?.NewLife();
            _fragWalks = _fragFights = _fragLostKnown = false;
            _fragSpawnAt = Time.time;
            _fragSeenAt = _fragContactAt = -99f;
            _fragOffUntil = 0f;
            _fragGoesAt = Time.time;
            _fragSteerUntil = 0f;
            _fragWalkAt = _fragFightAt = -99f;
            _fragDebounce.Reset();
            _fragWayBest = 1e9f;
            _fragLostWho = null;
            _fragKeys = Vector2.zero;
            _fragLastXAt = -99f;
            _openAz = float.NaN; _openTime = -99f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ForgetFragments()
        {
            LookLibrary.Forget();      // LookFragments.cs knows nothing of Unity, so its statics are dropped from here
            LookPlaces.Forget();
            LookPlayer.Forget();
        }

        /// <summary>The recordings are read and the search compiled while the menu loads, not at the first bot.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FragmentsAhead()
        {
            var fit = HumanBehaviorProfileLoader.Current;
            if (fit != null && fit.fragments > 0f && fit.fittedPlaystyle) LookLibrary.ReadAhead(HumanBehaviorProfileLoader.FragmentsPath);
        }

        private bool FragmentsReady(HumanBehaviorProfile fit)
        {
            if (fit == null || fit.fragments <= 0f || !fit.fittedPlaystyle || Archetype != BotArchetype.HumanFitted) return false;
            if (_fragTried) return _fragWalk != null;
            _fragTried = true;
            if (!LookLibrary.Shared(HumanBehaviorProfileLoader.FragmentsPath, out var walk, out var fight)) return false;
            var kw = new LookKnobs { wRateY = 0.1f * fit.fragJoin, wRateP = 0.05f * fit.fragJoin, wSee = fit.fragSee, seeNear = fit.fragSeeNear, w0 = 0.6f * fit.fragWay, w1 = fit.fragWay, w2 = fit.fragWay, w3 = 0.7f * fit.fragWay, wAdv = fit.fragAdvance, wLost = fit.fragLost, wWall = fit.fragWalls, wLater = 3f, wReload = 3f, keepBelow = 0.6f, margin = 0.3f, rest = fit.fragRest, pace = fit.fragPace, wNow = 3f, wallBreak = 9f, ownPace = true,
                                     minPlay = fit.fragMinPlaySec, tries = fit.fragTries, oldFrom = fit.fragOldFrom, oldCost = fit.fragOldCost, wNear = fit.fragNear, wHome = fit.fragHome, wFlip = fit.fragFlip, wBack = fit.fragBack, wIdle = fit.fragIdle, wFast = fit.fragFast, wCalm = fit.fragCalm, breakRel = fit.fragBreakRel, wSights = fit.fragSights,
                                     wOpen = fit.fragOpen, openWide = fit.fragOpenWide, openFree = fit.fragOpenFree, keysHold = fit.fragJoinKeys };
            // with an enemy in view: slot pitch = his distance (8 per doubling), slot sinceSeen = how long he has been in view
            var kf = new LookKnobs { wRateY = 0f, wRateP = 0f, wPitch = 0.15f, wShot = 1f, wKeys = 0.4f, wLost = 0f, wDead = 0f, wWall = fit.fragWalls, rest = fit.fragRestFight, pace = fit.fragPaceFight, paceFire = 0f, gainPitch = 0f, wNow = 3f, ownPace = true,
                                     minPlay = fit.fragMinPlaySec, tries = fit.fragTries, oldFrom = fit.fragOldFrom, oldCost = fit.fragOldCost, wNear = fit.fragNear, wHome = fit.fragHome, wFlip = fit.fragFlip, wBack = fit.fragBackFight, wIdle = fit.fragIdleFight, breakRel = fit.fragBreakRel, wSights = fit.fragSights * fit.fragFightSights, paceSights = fit.fragPaceSights, stateSights = fit.fragStateSights,
                                     keysHold = fit.fragJoinKeys, wallBreak = fit.fragFightWallBreak, breakAt = fit.fragFightBreakAt, holdSec = fit.fragFightMinPlay };
            uint seed = (uint)Random.Range(1, int.MaxValue);
            _fragWalk = new LookPlayer(walk, kw, seed);
            _fragFight = new LookPlayer(fight, kf, seed ^ 0x9E3779B9u);
            _fragWalk.NewLife(); _fragFight.NewLife();
            // the first life: no respawn has set these, and it begins with the first step the bot takes
            if (float.IsNaN(_fragSpawnAt)) _fragSpawnAt = _fragGoesAt = Time.time;
            return true;
        }

        /// <summary>Once a frame, before the view moves: which recording plays, and its step of the view. True: the view is his recorded one this frame.</summary>
        private bool FragmentsStep(HumanBehaviorProfile fit, bool throwing, bool unnoticed, float now, float dt, out float yaw, out float pitch)
        {
            yaw = pitch = 0f;
            if (!FragmentsReady(fit)) return false;
            long t0 = FragLog ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
            bool r = FragmentsPlay(fit, throwing, unnoticed, now, dt, out yaw, out pitch);
            if (FragLog)
            {
                float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
                _fragMs += ms; _fragCalls++; if (ms > _fragWorst) _fragWorst = ms;
                _fragT += dt; if (_fragWalks) _fragTWalk += dt; if (_fragFights) _fragTFight += dt;
            }
            return r;
        }

        private bool FragmentsPlay(HumanBehaviorProfile fit, bool throwing, bool unnoticed, float now, float dt, out float yaw, out float pitch)
        {
            yaw = pitch = 0f;
            var bb = Blackboard;
            bool seen = bb.targetVisible && bb.target != null;
            if (seen)
            {
                if (now - _fragSeenAt > 0.25f) _fragContactAt = now;
                _fragSeenAt = now;
                _fragLostWho = bb.target;
                _fragLostAt = bb.target.Position;
                _fragLostKnown = true;
            }
            bool off = throwing || _intent.throwGrenade || now < _throwArcUntil || MatchManager.IsAimLabActive || (now < _spawnLookHoldUntil && fit.fragments < 2f) || TryGetActiveMicroStep(now, out _)
                       || (Agent != null && Agent.isOnOffMeshLink);
            bool trigger = now - _lastShotFiredAt < 0.12f || _debugFiringInput;
            // an enemy has just come into view: until his reaction time is over the hand goes on, look and keys
            if (fit.fragOnsetSec > 0f && seen && now < _aimReactUntil && bb.recentlyDamaged)
            {
                _aimReactUntil = now;                   // a hit wakes him
                _reactionReadyAt = Mathf.Min(_reactionReadyAt, now + 0.25f);
            }
            bool tail = seen && !unnoticed && _fragWalks && now < _aimReactUntil;
            bool leaves = _intent.goal == BotGoal.Retreat || _intent.goal == BotGoal.TakeCover || _intent.goal == BotGoal.Flank;
            // a reload with an enemy in view: the player's eyes are on the way out, not on the enemy (error 13 deg, with the old rule 4)
            bool aside = fit.fragReloadSec > 0f && seen && !trigger && Soldier.IsReloading && bb.targetDistance > 6f && ReloadTimeLeft > fit.fragReloadSec;
            bool walks = !off && (seen && !unnoticed ? tail || (aside && leaves) : !trigger);
            bool fights = !off && !walks && fit.fragments >= 3f && (seen || trigger || now - _fragSeenAt < 0.3f) && FlagZoneController.Instance == null
                          && !leaves && _intent.peekStyle == BotPeekStyle.Auto;
            if (walks && !_fragWalks && !(fit.fragResumeSec > 0f && now - _fragWalkAt <= fit.fragResumeSec && _fragWalk.Resume(now - _fragWalkAt, _yawVel, _pitchVel))) _fragWalk.Begin(_yawVel, _pitchVel);
            if (fights && !_fragFights && !(fit.fragResumeSec > 0f && now - _fragFightAt <= fit.fragResumeSec && _fragFight.Resume(now - _fragFightAt, 0f, 0f))) _fragFight.Begin(0f, 0f);
            else if (fights && trigger && now - _fragTriggerAt > 0.5f) _fragFight.blocked = true;      // the first round of a string: his feet change with it
            if (trigger) _fragTriggerAt = now;
            _fragWalks = walks;
            _fragFights = fights;
            if (walks) _fragWalkAt = now;
            if (fights) _fragFightAt = now;
            if (!fights) _fragAside = false;
            if (FragLog && aside && (walks || fights)) _fragTAside += dt;
            if (!walks && !fights) return false;

            if (Mathf.Abs(_fragKeys.x) > 0.35f) { _fragLastX = Mathf.Sign(_fragKeys.x); _fragLastXAt = now; }
            LookPlayer.Frame = Time.frameCount;
            var play = walks ? _fragWalk : _fragFight;
            if (play.AsksNow(dt)) { FreeGround(); if (walks && fit.fragSee > 0f) FreeView(); }
            Vector3 v = Soldier.Movement != null ? Soldier.Movement.Velocity : Vector3.zero, right = transform.right, fwd = transform.forward;
            var n = new LookNow
            {
                lastX = now - _fragLastXAt < 0.6f ? _fragLastX : 0f,
                clear = _fragClear, see = walks && fit.fragSee > 0f ? _fragSee : null, velR = Vector3.Dot(v, right), velF = Vector3.Dot(v, fwd),
                keyX = _fragKeys.x > 0.35f ? 1f : _fragKeys.x < -0.35f ? -1f : 0f, keyY = _fragKeys.y > 0.35f ? 1f : _fragKeys.y < -0.35f ? -1f : 0f,
                sinceShot = trigger ? Mathf.Min(0.05f, now - _lastShotFiredAt) : now - _lastShotFiredAt, sinceSpawn = now - _fragSpawnAt, sprint = Soldier.IsSprinting, sights = Soldier.IsAiming, reload = Soldier.IsReloading
            };
            if (fights)
            {
                n.pitch = 8f * Mathf.Log(Mathf.Clamp(bb.targetDistance, 1f, 64f) / 8f, 2f);
                n.sinceSeen = now - _fragContactAt;
                if (aside && !_fragAside) _fragFight.Begin(_yawVel, _pitchVel);
                _fragAside = aside;
                _fragFight.Step(n, dt, false, out yaw, out pitch);
                if (FragLog) LogAsk(_fragFight, false, now);
                if (!aside) yaw = pitch = 0f;
                return aside;
            }
            n.pitch = Soldier.Pitch;
            n.sinceSeen = now - _fragSeenAt;
            if (_fragLostKnown)
            {
                Vector3 to = _fragLostAt - transform.position;
                n.lostDeg = Mathf.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) * Mathf.Rad2Deg;
                n.lostDead = _fragLostWho == null || !_fragLostWho.IsAlive;
            }
            bool goes = FragmentWay(right, fwd);
            if (goes) _fragGoesAt = now;
            else if (now - _fragGoesAt < 0.6f)
            {
                // between two goals: straight on
                float sp = Mathf.Sqrt(n.velR * n.velR + n.velF * n.velF), dr = sp > 1f ? n.velR / sp : 0f, df = sp > 1f ? n.velF / sp : 1f;
                for (int k = 0; k < LookLibrary.WayN; k++) { _fragWay[2 * k] = dr * LookLibrary.WayAt[k]; _fragWay[2 * k + 1] = df * LookLibrary.WayAt[k]; }
                goes = true;
            }
            // no way at the moment, but no order to stay either: he goes where the recording goes, only the walls count
            bool free = !goes && fit.fragFree && _intent.goal != BotGoal.HoldPosition && _intent.goal != BotGoal.TakeCover && _intent.goal != BotGoal.Resupply;
            if (FragLog) { if (!goes) _fragTStuck += dt; else if (_fragWayLeft < 1.5f) _fragTNear += dt; }
            n.way = free ? null : _fragWay;
            n.hold = !goes && !free;
            if (n.hold && _intent.hasLookPoint && !_fragLostKnown)
            {
                // he stays at a place with something to watch
                Vector3 to = _intent.lookPoint - transform.position;
                n.lostDeg = Mathf.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) * Mathf.Rad2Deg;
                n.sinceSeen = 1f;
            }
            if (fit.fragOpen > 0f) WatchOpen(fit, ref n, goes, play.AsksNow(dt), now);
            _fragWalk.Step(n, dt, tail && now - _fragContactAt < 0.35f, out yaw, out pitch);      // later than that he has not noticed him yet: he goes his way
            if (FragLog) LogAsk(_fragWalk, true, now);
            return true;
        }

        /// <summary>The player's own time from the first sight of an enemy to the turn of the view: the same at every angle and with a long tail (after .2 s in half of the
        /// contacts, after more than .5 s in a quarter). Until then look and keys go on. The old rule was there within .06 to .3 s, fastest at small angles.</summary>
        private void AimOnset(HumanBehaviorProfile fit, float now)
        {
            if (fit.fragOnsetSec <= 0f || Blackboard.recentlyDamaged || Blackboard.targetDistance < 8f || !FragmentsReady(fit)) return;
            // the same time passes until he turns from a man who has fallen to the next one
            bool next = fit.fragOnsetNext && _lastTarget != null && Blackboard.target != _lastTarget && now - _lastShotFiredAt < 1.2f && !StillInView(_lastTarget);
            if (now - _outOfViewSince < 0.5f && !next) return;
            _aimReactUntil = now + LogN(fit.fragOnsetSec, fit.fragOnsetSigma, 0.05f, 2.5f);
            _reactionReadyAt = Mathf.Max(_reactionReadyAt, _aimReactUntil + LogN(fit.fragFirstRoundSec, 0.45f, 0.05f, 1f));
            _fastReactPreAim = false;
        }

        /// <summary>Test log: every question to the library and the answer (offline the same question can then be asked with other weights).</summary>
        private void LogAsk(LookPlayer p, bool walk, float now)
        {
            if (!p.asks) return;
            p.asks = false;
            var n = p.asked;
            var b = new System.Text.StringBuilder("[fq] ", 400);
            b.Append(name.Replace(' ', '_')).Append(walk ? " U " : " F ").Append(now.ToString("F2")).Append(' ').Append(p.Row).Append(' ').Append(p.Side > 0f ? 1 : -1).Append(' ').Append(Mathf.Min(p.askedCont, 999f).ToString("F2")).Append(' ').Append(p.lastCost.ToString("F2"));
            foreach (float v in new[] { n.hold ? 1f : 0f, n.sprint ? 1f : 0f, n.sights ? 1f : 0f, n.reload ? 1f : 0f, n.lostDead ? 1f : 0f, n.pitch, Mathf.Min(n.sinceSeen, 99f), Mathf.Min(n.sinceShot, 99f), Mathf.Min(n.sinceSpawn, 99f), n.lostDeg, n.velR, n.velF, n.keyX, n.keyY, p.askedRateY, p.askedRateP })
                b.Append(' ').Append(v.ToString("0.##"));
            for (int i = 0; i < 2 * LookLibrary.WayN; i++) b.Append(' ').Append(n.way != null ? n.way[i].ToString("0.##") : "0");
            for (int i = 0; i < 8; i++) b.Append(' ').Append(n.clear != null ? n.clear[i].ToString("0.##") : "3");
            Debug.Log(b.ToString());
        }

        /// <summary>A soft limit: slow movements stay as they are, fast ones approach it.</summary>
        private static void SlowWithSights(float most, ref float yaw, ref float pitch)
        {
            float x = Mathf.Sqrt(yaw * yaw + pitch * pitch) / Mathf.Max(1e-5f, most);
            if (x < 0.3f) return;
            float x2 = x * x, k = 1f / Mathf.Sqrt(Mathf.Sqrt(1f + x2 * x2));
            yaw *= k;
            pitch *= k;
        }

        /// <summary>Free ground in the eight directions of the keys, up to 3 m: walls and drops end it.</summary>
        private void FreeGround()
        {
            _fragClearYaw = Soldier.Yaw;
            if (!NavMesh.SamplePosition(transform.position, out var nh, 0.6f, NavMesh.AllAreas))
            {
                for (int i = 0; i < 8; i++) _fragClear[i] = 3f;
                return;
            }
            Vector3 fwd = transform.forward, right = transform.right;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 0.78539816f;
                Vector3 d = fwd * Mathf.Cos(a) + right * Mathf.Sin(a);
                d.y = 0f;
                _fragClear[i] = NavMesh.Raycast(nh.position, nh.position + d.normalized * 3f, out var hit, NavMesh.AllAreas) ? hit.distance : 3f;
            }
        }

        /// <summary>How far he can see in sixteen directions at the height of his eyes, forward first, up to 12 m.</summary>
        private void FreeView()
        {
            Vector3 eye = Soldier.AimOrigin;
            for (int i = 0; i < 16; i++)
            {
                Vector3 d = Quaternion.Euler(0f, _fragClearYaw + 22.5f * i, 0f) * Vector3.forward;
                _fragSee[i] = Physics.Raycast(eye, d, out var hit, 12f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore) ? hit.distance : 40f;
            }
        }

        /// <summary>Where an enemy can appear, for the choice of the fragment. Rays only when the choice is asked: every second ray of the fan each time (18), the whole fan after
        /// a jump or a pause. He uses the place of his eyes, his own way and the map; nothing about anybody else.</summary>
        private void WatchOpen(HumanBehaviorProfile fit, ref LookNow n, bool goes, bool asks, float now)
        {
            if (asks || float.IsNaN(_openAz))
            {
                var scene = Soldier.gameObject.scene;
                if (_openMap == null) { _openMap = scene.name; _openPlaces = LookPlaces.For(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(HumanBehaviorProfileLoader.FragmentsPath), "look_places.bin"), _openMap); }
                Vector3 eye = Soldier.AimOrigin;
                bool all = now - _openTime > 0.5f || (eye - _openFrom).sqrMagnitude > 4f;
                _openTime = now; _openFrom = eye; _openHalf ^= 1;
                if (all) _openAz = float.NaN;
                for (int i = all ? 0 : _openHalf; i < LookPlaces.Az; i += all ? 1 : 2)
                {
                    float a = i * LookPlaces.Step * Mathf.Deg2Rad;
                    _openFan[i] = Physics.Raycast(eye, new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), out var hit, LookPlaces.Far, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore) ? hit.distance : LookPlaces.Far;
                }
                LookPlaces.Seen(_openPlaces, eye.x, eye.z, _openFan, _openSeen);
                // the direction to his way 3 m on (given in the frame of the view); without a way the view itself
                float wr = _fragWay[8], wf = _fragWay[9], yawNow = Soldier.Yaw;
                bool way = goes && wr * wr + wf * wf > 0.64f;
                float wayDeg = way ? yawNow + Mathf.Atan2(wr, wf) * Mathf.Rad2Deg : yawNow;
                float sure = fit.fragOpenSpot > 0f ? LookPlaces.Spot(_openPlaces, eye.x, eye.z, _openSpot) : 0f;
                _openAz = LookPlaces.Best(_openSeen, _openSpot, fit.fragOpenSpot * sure, wayDeg, fit.fragOpenNear, fit.fragOpenKeep, _openAz, _openWork);
            }
            n.open = !float.IsNaN(_openAz);
            if (n.open) n.openDeg = Mathf.DeltaAngle(Soldier.Yaw, _openAz);
        }

        /// <summary>The planned way at fixed distances ahead, to the right and forward of the view. False: he has nowhere to go.</summary>
        private bool FragmentWay(Vector3 right, Vector3 fwd)
        {
            int n = NavCorners();
            _fragWayLeft = 0f;
            Vector3 me = transform.position, at = Vector3.zero, dir = Vector3.zero;
            bool on = _intent.goal != BotGoal.HoldPosition && _intent.goal != BotGoal.TakeCover && _intent.goal != BotGoal.Resupply;     // elsewhere the next way follows at once
            int i = 1;
            float done = 0f;
            for (int k = 0; k < LookLibrary.WayN; k++)
            {
                float want = LookLibrary.WayAt[k];
                Vector3 q = at;
                bool found = false;
                while (i < n)
                {
                    Vector3 c = _cornerBuf[i] - me;
                    c.y = 0f;
                    float leg = (c - at).magnitude;
                    if (leg > 0.01f) dir = (c - at) / leg;
                    if (done + leg >= want) { q = at + dir * (want - done); found = true; break; }
                    done += leg;
                    at = c;
                    i++;
                }
                if (!found) q = on ? at + dir * (want - done) : at;
                _fragWay[2 * k] = Vector3.Dot(q, right);
                _fragWay[2 * k + 1] = Vector3.Dot(q, fwd);
            }
            float left = done;
            for (Vector3 a = at; i < n; i++) { Vector3 c = _cornerBuf[i] - me; c.y = 0f; left += (c - a).magnitude; a = c; }
            _fragWayLeft = left;
            return n >= 2 && left > 0.5f && _lastSteer.sqrMagnitude > 0.01f;
        }

        /// <summary>The last word on W A S D (from the recordings or from the old rules): short blips out. Off without the knob.</summary>
        private void DebounceKeys(HumanBehaviorProfile fit, ref SoldierInput input, float now)
        {
            if (fit == null || fit.fragKeyDebounce <= 0f || !fit.quantizeWasdInput) return;
            if (_slideFrame) { _fragDebounce.Reset(); return; }
            int x = input.move.x > 0.35f ? 1 : input.move.x < -0.35f ? -1 : 0, y = input.move.y > 0.35f ? 1 : input.move.y < -0.35f ? -1 : 0;
            int code = 3 * (y + 1) + x + 1, send = _fragDebounce.Next(code, now, fit.fragKeyDebounce);
            if (send == code) return;
            x = send % 3 - 1; y = send / 3 - 1;
            input.move = x != 0 && y != 0 ? new Vector2(x * 0.7071f, y * 0.7071f) : new Vector2(x, y);
            if (y <= 0) { input.sprint = false; _debugSprintInput = false; }
        }

        /// <summary>The keys of the recording in place of the ones the way asks for. False: the old rules have them this frame.</summary>
        private bool FragmentKeys(HumanBehaviorProfile fit, ref SoldierInput input, float now, out bool sprint)
        {
            sprint = false;
            bool walks = _fragWalks && fit != null && fit.fragments >= 2f;
            if (fit == null || (!walks && !_fragFights) || _slideFrame || _fleeingDanger || now < _grenadeStopUntil || now < _fragOffUntil) return false;
            if (_stuckTimer > 0.35f) { _fragStalls++; _fragOffUntil = now + 0.8f; return false; }
            if (walks)
            {
                // the recordings must bring him on: 3 s without a metre less to go, and the way has the keys for a second
                if (_fragWayLeft > _fragWayBest + 4f || _fragWayLeft < _fragWayBest - 1f) { _fragWayBest = _fragWayLeft; _fragWayBestAt = now; }
                else if (now - _fragWayBestAt > 3f && _fragWayLeft > 1f) { _fragNoWay++; _fragWayBestAt = now; _fragOffUntil = now + 1f; return false; }
            }
            var play = walks ? _fragWalk : _fragFight;
            if (!play.Playing) return false;
            int m = play.Mask, x = ((m & LookLibrary.D) != 0 ? 1 : 0) - ((m & LookLibrary.A) != 0 ? 1 : 0), y = ((m & LookLibrary.W) != 0 ? 1 : 0) - ((m & LookLibrary.S) != 0 ? 1 : 0);
            if (FragLog) { if (x == 0 && y == 0) _fragTNone += Time.deltaTime; if ((m & LookLibrary.Sprint) != 0) { _fragTSprint += Time.deltaTime; if (Soldier.IsSprinting) _fragTSprints += Time.deltaTime; } }
            bool recSprint = (m & LookLibrary.Sprint) != 0 && !input.aim && !input.fire && !input.reload && !input.crouch && !input.prone;
            bool keep = fit.fragWallKeep > 0f;
            if (keep && (x != 0 || y != 0))
            {
                if (now < _fragSteerUntil && (x != _fragSteerX || y != _fragSteerY)) _fragSteerUntil = 0f;      // other keys: asked about afresh
                if (now >= _fragSteerUntil && WalledNow(x, y, fit.fragWallNear))
                {
                    _fragSteerUntil = now + 0.25f;
                    _fragSteerX = x; _fragSteerY = y;
                    bool xFree = x != 0 && y != 0 && !WalledNow(x, 0, fit.fragWallNear), yFree = x != 0 && y != 0 && !WalledNow(0, y, fit.fragWallNear);
                    LookWalls.Instead(x, y, xFree, yFree, input.move.x > 0.35f ? 1 : input.move.x < -0.35f ? -1 : 0, input.move.y > 0.35f ? 1 : input.move.y < -0.35f ? -1 : 0, out _fragSubX, out _fragSubY);
                }
                if (now < _fragSteerUntil) { x = _fragSubX; y = _fragSubY; _fragTWall += Time.deltaTime; }
            }
            if (!keep && (x != 0 || y != 0) && now >= _fragSteerUntil && Walled(x, y, fit.fragWallNear)) _fragSteerUntil = now + 0.25f;
            if (!keep && now < _fragSteerUntil && (x != 0 || y != 0))
            {
                // these keys end at a wall: he goes when the recording goes, but the way says where
                _fragTWall += Time.deltaTime;
                sprint = recSprint && input.move.y > 0.3f;
                _fragTKeys += Time.deltaTime;
                return true;
            }
            input.move = x != 0 && y != 0 ? new Vector2(x * 0.7071f, y * 0.7071f) : new Vector2(x, y);
            _fragTKeys += Time.deltaTime;
            sprint = recSprint && y > 0;
            return true;
        }

        private bool Walled(int x, int y, float near)
        {
            float a = Mathf.Atan2(x, y) * Mathf.Rad2Deg + Mathf.DeltaAngle(_fragClearYaw, Soldier.Yaw);
            int i = (Mathf.RoundToInt(a / 45f) + 16) & 7;
            return _fragClear[i] < near;
        }

        /// <summary>As Walled, and when that says yes, asked again from where he stands now: the eight rays are up to .1 s old.</summary>
        private bool WalledNow(int x, int y, float near)
        {
            if (!Walled(x, y, near)) return false;
            if (!NavMesh.SamplePosition(transform.position, out var nh, 0.6f, NavMesh.AllAreas)) return false;
            Vector3 d = transform.forward * y + transform.right * x;
            d.y = 0f;
            return NavMesh.Raycast(nh.position, nh.position + d.normalized * 3f, out var hit, NavMesh.AllAreas) && hit.distance < near;
        }
    }
}
