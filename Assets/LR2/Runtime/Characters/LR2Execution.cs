using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.World;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B442: Knife executions triggered on behind or off-guard melee kills.
    /// Kill counts at first contact (0.154 s, unchanged). Both bodies then play a 0.96 - 1.18 s
    /// keyed two-body scene tied by a left-hand IK anchor on collar or helmet (error <= 3 cm).
    /// The attacker is never protected and can break off immediately by moving, firing, or taking damage.
    /// Host decides in network matches; deterministic seed ensures all peers, replays and killcams match.
    /// Off with <c>-lr2NoExecutions</c> or match setting <c>executions = false</c>.
    /// </summary>
    public static partial class LR2Execution
    {
        public const float BackConeFullDegrees = 140f;    // +/- 70 deg at victim's back -> angleFromFront >= 110 deg
        public const float SightConeHalfDegrees = 35f;    // victim view half-angle
        public const float UnseenSecondsRequired = 1.5f;  // must not have seen attacker within 35 deg clear sight
        public const float MaxAttackerStepMeters = 1.20f; // the knife reaches 2.2 m: with 0.4 m half of the hits from behind stayed a plain stab
        public const float MaxAnchorErrorMeters = 0.03f;  // IK anchor lock target <= 3 cm
        private const float SightCheckMaxDistSq = 16f * 16f;
        private const float CosSightCone = 0.81915204f;   // cos(35 deg)
        private const float AwarenessTickSeconds = 0.10f; // 10 Hz
        private const int MaxActiveExecutions = 6;

        /// <summary>Plain-value input to <see cref="ShouldExecute"/> so it can be unit-tested cleanly.</summary>
        public struct ExecutionCheckInput
        {
            public Vector3 attackerPos;
            public Vector3 victimPos;
            public Vector3 victimForward;
            public Vector3 victimVelocity;
            public bool victimReloading;
            public bool victimThrowing;
            public bool victimMantling;
            public bool victimGettingUpFromFall;
            public bool victimBlastDazed;
            public bool victimSprinting;
            public float secondsSinceVictimSawAttacker;
            public bool hasRoom;
        }

        private struct PendingExecution
        {
            public SoldierController attacker;
            public byte execId;
            public uint seed;
            public Vector3 atkTargetPos;
            public float atkTargetYaw;
            public int frame;
            public bool forcedFilm;
        }

        private struct DurationRecord
        {
            public SoldierController victim;
            public float duration;
            public byte way;
            public float expireAt;
        }

        // Own deterministic LCG dice (never UnityEngine.Random)
        private static uint NextU(ref uint state)
        {
            unchecked { state = state * 1664525u + 1013904223u; }
            return state;
        }

        private static uint ComputeSeed(int attackerId, int victimId, uint tick, Vector3 point)
        {
            unchecked
            {
                uint h = 2166136261u ^ ((uint)attackerId * 0x9E3779B9u);
                h = (h ^ ((uint)victimId * 0x85EBCA6Bu)) * 16777619u;
                h = (h ^ tick) * 16777619u;
                h = (h ^ (uint)Mathf.RoundToInt(point.x * 50f)) * 16777619u;
                h = (h ^ (uint)Mathf.RoundToInt(point.z * 50f)) * 16777619u;
                return h == 0u ? 0x6D2B79F5u : h;
            }
        }

        private static int StableActorId(Combatant c)
        {
            if (c == null) return 0;
            if (c.NetId > 0) return c.NetId;
            return c.GetEntityId().GetHashCode();
        }

        private static long SightKey(Combatant victim, Combatant attacker)
        {
            return ((long)victim.GetEntityId().GetHashCode() << 32) | (uint)attacker.GetEntityId().GetHashCode();
        }

        private static readonly Dictionary<long, float> s_lastSeen = new Dictionary<long, float>(128);
        private static readonly List<long> s_pruneKeys = new List<long>(16);
        private static readonly Dictionary<SoldierController, PendingExecution> s_pending = new Dictionary<SoldierController, PendingExecution>(8);
        private static readonly Dictionary<SoldierController, int> s_lastExecId = new Dictionary<SoldierController, int>(16);
        private static readonly DurationRecord[] s_durations = new DurationRecord[8];
        private static int s_durationWrite;
        private static float s_nextAwarenessAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnMap;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnMap;
            s_lastSeen.Clear();
            s_pruneKeys.Clear();
            s_pending.Clear();
            s_lastExecId.Clear();
            Array.Clear(s_durations, 0, s_durations.Length);
            s_durationWrite = 0;
            s_nextAwarenessAt = 0f;
            ResetRigStatics();
        }

        // ------------------------------------------------------------------ pure decision rule (Req 1)
        /// <summary>
        /// Decides whether a lethal melee strike upgrades to an execution based strictly on plain values.
        /// (a) From behind: attacker within the 140 deg cone at the victim's back (angleFromFront >= 110 deg).
        /// (b) Off guard: victim reloads, throws, mantles, gets up from a fall, is blast-dazed, or sprints past,
        ///     and has not had the attacker inside 35 deg clear view during the last 1.5 s.
        /// </summary>
        public static bool ShouldExecute(in ExecutionCheckInput input, out ExecutionApproach approach)
        {
            Vector3 toAtk = input.attackerPos - input.victimPos;
            toAtk.y = 0f;
            Vector3 vFwd = input.victimForward;
            vFwd.y = 0f;
            if (vFwd.sqrMagnitude < 1e-6f) vFwd = Vector3.forward;
            else vFwd.Normalize();
            if (toAtk.sqrMagnitude < 1e-6f) toAtk = -vFwd;
            else toAtk.Normalize();

            float angleFromFront = Vector3.Angle(vFwd, toAtk);
            Vector3 vRight = Vector3.Cross(Vector3.up, vFwd);
            float sideDot = Vector3.Dot(vRight, toAtk);

            if (angleFromFront >= 110f) approach = ExecutionApproach.Behind;
            else if (angleFromFront <= 50f) approach = ExecutionApproach.Front;
            else approach = sideDot < 0f ? ExecutionApproach.Left : ExecutionApproach.Right;

            bool fromBehind = angleFromFront >= (180f - BackConeFullDegrees * 0.5f);
            bool sprintingPast = input.victimSprinting && angleFromFront > SightConeHalfDegrees;
            bool offGuardState = input.victimReloading
                || input.victimThrowing
                || input.victimMantling
                || input.victimGettingUpFromFall
                || input.victimBlastDazed
                || sprintingPast;
            bool offGuard = offGuardState && input.secondsSinceVictimSawAttacker >= UnseenSecondsRequired;
            return input.hasRoom && (fromBehind || offGuard);
        }

        // ------------------------------------------------------------------ wall / edge room check
        /// <summary>
        /// Checks that moving the attacker up to 1.20 m toward <paramref name="idealDistance"/> from the victim
        /// does not pass through a wall or step off an edge.
        /// </summary>
        public static bool CheckExecutionRoom(Vector3 attackerPos, Vector3 victimPos, float idealDistance, out Vector3 targetPos, out float targetYaw)
        {
            targetPos = attackerPos;
            targetYaw = 0f;
            if (Mathf.Abs(attackerPos.y - victimPos.y) > 0.65f) return false;

            Vector3 fromVictim = attackerPos - victimPos;
            fromVictim.y = 0f;
            float curDist = fromVictim.magnitude;
            if (curDist < 0.05f) return false;
            Vector3 dir = fromVictim / curDist;

            Vector3 ideal = new Vector3(victimPos.x + dir.x * idealDistance, attackerPos.y, victimPos.z + dir.z * idealDistance);
            Vector3 delta = ideal - attackerPos;
            delta.y = 0f;
            if (delta.magnitude > MaxAttackerStepMeters) delta = delta.normalized * MaxAttackerStepMeters;
            targetPos = attackerPos + delta;

            float finalDist = Vector3.Distance(
                new Vector3(targetPos.x, 0f, targetPos.z),
                new Vector3(victimPos.x, 0f, victimPos.z));
            if (finalDist < 0.34f || finalDist > 1.35f) return false;

            int wallMask = LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip);
            float moveLen = delta.magnitude;
            if (moveLen > 0.01f)
            {
                if (Physics.SphereCast(attackerPos + Vector3.up * 0.9f, 0.26f, delta / moveLen, out _, moveLen + 0.06f, wallMask, QueryTriggerInteraction.Ignore))
                    return false;
            }
            if (Physics.Linecast(targetPos + Vector3.up * 1.1f, victimPos + Vector3.up * 1.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                return false;

            int groundMask = LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip);
            if (!Physics.Raycast(targetPos + Vector3.up * 0.5f, Vector3.down, out var groundHit, 1.15f, groundMask, QueryTriggerInteraction.Ignore))
                return false;
            if (Mathf.Abs(groundHit.point.y - attackerPos.y) > 0.45f) return false;

            if (moveLen > 0.15f)
            {
                Vector3 mid = attackerPos + delta * 0.5f;
                if (!Physics.Raycast(mid + Vector3.up * 0.5f, Vector3.down, out var midHit, 1.15f, groundMask, QueryTriggerInteraction.Ignore))
                    return false;
                if (Mathf.Abs(midHit.point.y - attackerPos.y) > 0.45f) return false;
            }

            targetPos.y = groundHit.point.y;
            targetYaw = Mathf.Atan2(victimPos.x - targetPos.x, victimPos.z - targetPos.z) * Mathf.Rad2Deg;
            return true;
        }

        // ------------------------------------------------------------------ 10 Hz awareness tracker
        // check only (-lr2ExecTest): every 2.5 s a bot is put 1.2 m behind an enemy bot and presses F; the rules decide what comes of it
        private static float s_nextTestAt, s_testUntil, s_testYaw;
        private static int s_testCount;
        private static SoldierController s_testMan;
        internal static bool TestPress(SoldierController sc, out float yaw) { yaw = s_testYaw; return s_testMan != null && s_testMan == sc && Time.time < s_testUntil; }

        private static void TickTest(float now)
        {
            if (now < s_nextTestAt || now < 8f) return;
            s_nextTestAt = now + 2.5f;
            var all = Combatant.All;
            for (int k = 0; k < all.Count * all.Count; k++)
            {
                int i = (k + s_testCount * 7) % (all.Count * all.Count);
                var v = all[i / all.Count]; var a = all[i % all.Count];
                if (v == null || a == null || !v.IsAlive || !a.IsAlive || !TeamUtil.AreHostile(v, a)) continue;
                var vs = v.GetComponent<SoldierController>(); var at = a.GetComponent<SoldierController>();
                if (vs == null || at == null || at.IsLocalPlayer || IsParticipant(vs) || IsParticipant(at)) continue;
                Vector3 back = v.transform.position - v.transform.forward * 1.2f;
                if (Physics.CheckCapsule(back + Vector3.up * 0.5f, back + Vector3.up * 1.5f, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(back + Vector3.up * 0.5f, Vector3.down, 0.7f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                s_testYaw = v.transform.eulerAngles.y;
                at.Teleport(back, s_testYaw);
                s_testMan = at; s_testUntil = now + 0.5f; s_testCount++;
                Debug.Log($"[LR2] EXEC TEST {s_testCount}: {a.DisplayName} behind {v.DisplayName}");
                return;
            }
        }

        private static void TickAwareness(float now)
        {
            if (LR2RunFlags.HasFlag("-lr2ExecTest") && !Health.NetClient) TickTest(now);
            if (now < s_nextAwarenessAt) return;
            s_nextAwarenessAt = now + AwarenessTickSeconds;
            if (!LR2ExecutionGate.Enabled || KillcamDirector.IsPlaying) return;

            var all = Combatant.All;
            int n = all.Count;
            for (int i = 0; i < n; i++)
            {
                var v = all[i];
                if (v == null || !v.IsAlive) continue;
                Vector3 vEye = v.EyePosition;
                Vector3 vLook = v.ViewDirection;
                vLook.y = 0f;
                if (vLook.sqrMagnitude < 1e-6f) continue;
                vLook.Normalize();

                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    var a = all[j];
                    if (a == null || !a.IsAlive || !TeamUtil.AreHostile(v, a)) continue;
                    Vector3 toA = a.Position - v.Position;
                    if (toA.sqrMagnitude > SightCheckMaxDistSq) continue;
                    if (CanSeeNow(vEye, vLook, a))
                        s_lastSeen[SightKey(v, a)] = now;
                }
            }
        }

        private static bool CanSeeNow(Vector3 vEye, Vector3 vLookFlat, Combatant attacker)
        {
            Vector3 to = attacker.Position - vEye;
            to.y = 0f;
            if (to.sqrMagnitude < 1e-5f) return false;
            if (Vector3.Dot(vLookFlat, to.normalized) < CosSightCone) return false;
            if (!Physics.Linecast(vEye, attacker.ChestPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore))
                return true;
            return !Physics.Linecast(vEye, attacker.HeadPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
        }

        public static float SecondsSinceSaw(Combatant victim, Combatant attacker)
        {
            if (victim == null || attacker == null) return 999f;
            Vector3 vLook = victim.ViewDirection;
            vLook.y = 0f;
            if (vLook.sqrMagnitude > 1e-6f && CanSeeNow(victim.EyePosition, vLook.normalized, attacker))
            {
                s_lastSeen[SightKey(victim, attacker)] = Time.time;
                return 0f;
            }
            return s_lastSeen.TryGetValue(SightKey(victim, attacker), out float last) ? Mathf.Max(0f, Time.time - last) : 999f;
        }

        public static void ClearAwareness(Combatant c)
        {
            if (c == null || s_lastSeen.Count == 0) return;
            int id = c.GetEntityId().GetHashCode();
            s_pruneKeys.Clear();
            foreach (var kv in s_lastSeen)
            {
                int vid = (int)(kv.Key >> 32);
                int aid = (int)(kv.Key & 0xFFFFFFFFL);
                if (vid == id || aid == id) s_pruneKeys.Add(kv.Key);
            }
            for (int i = 0; i < s_pruneKeys.Count; i++) s_lastSeen.Remove(s_pruneKeys[i]);
            s_pruneKeys.Clear();
        }

        // ------------------------------------------------------------------ decision / net / film handoff
        public static bool EvaluateStrike(SoldierController attacker, SoldierController victim, Vector3 hitPoint)
        {
            if (!LR2ExecutionGate.Enabled || Health.NetClient) return false;
            if (attacker == null || victim == null || attacker == victim) return false;
            if (attacker.IsDead || victim.IsDead) return false;
            if (KillcamDirector.IsPlaying || TelemetryMatchReplayer.IsPlaying) return false;
            if (IsParticipant(attacker) || IsParticipant(victim)) return false;

            // Keep an explicit film-stage execution if queued
            if (s_pending.TryGetValue(victim, out var forced) && forced.forcedFilm && Time.frameCount - forced.frame <= 3)
                return true;

            var mv = victim.Movement;
            var check = new ExecutionCheckInput
            {
                attackerPos = attacker.transform.position,
                victimPos = victim.transform.position,
                victimForward = victim.transform.forward,
                victimVelocity = mv != null ? mv.Velocity : Vector3.zero,
                victimReloading = victim.IsReloading,
                victimThrowing = victim.IsThrowingGrenade,
                victimMantling = mv != null && mv.State == SoldierMoveState.Mantling,
                victimGettingUpFromFall = mv != null && (mv.HeavyLanding || mv.State == SoldierMoveState.Rolling),
                victimBlastDazed = mv != null && mv.IsBlastDazed,
                victimSprinting = victim.IsSprinting,
                secondsSinceVictimSawAttacker = SecondsSinceSaw(victim.Combatant, attacker.Combatant),
                hasRoom = true
            };

            bool wanted = ShouldExecute(in check, out var approach);
            if (LR2RunFlags.HasFlag("-lr2ExecTest")) Debug.Log($"[LR2] STRIKE {approach} wanted {wanted}, {Vector3.Distance(check.attackerPos, check.victimPos):0.00} m, seen {check.secondsSinceVictimSawAttacker:0.0} s ago");
            if (!wanted) return false;

            var stance = victim.IsProning ? VictimStanceKind.Prone
                : victim.IsCrouching ? VictimStanceKind.Crouched
                : VictimStanceKind.Standing;

            uint seed = ComputeSeed(
                StableActorId(attacker.Combatant),
                StableActorId(victim.Combatant),
                (uint)Mathf.Max(0, Mathf.RoundToInt(Time.time * 1000f)),
                hitPoint);

            int lastId = s_lastExecId.TryGetValue(attacker, out int prev) ? prev : -1;
            byte execId = LR2ExecutionPoses.Pick(approach, stance, lastId, seed);
            var def = LR2ExecutionPoses.Get(execId);

            if (!CheckExecutionRoom(attacker.transform.position, victim.transform.position, def.idealDistance, out Vector3 atkPos, out float atkYaw))
            {
                if (LR2RunFlags.HasFlag("-lr2ExecTest")) Debug.Log("[LR2] STRIKE no room");
                return false;
            }

            s_lastExecId[attacker] = execId;
            s_pending[victim] = new PendingExecution
            {
                attacker = attacker,
                execId = execId,
                seed = seed,
                atkTargetPos = atkPos,
                atkTargetYaw = atkYaw,
                frame = Time.frameCount,
                forcedFilm = false
            };
            return true;
        }

        public static void DiscardPending(SoldierController victim)
        {
            if (victim != null) s_pending.Remove(victim);
        }

        /// <summary>Server: reads pending execution metadata for NetMsg.Hit without removing it (BeginOnVictimDied still runs locally).</summary>
        public static bool ConsumePendingForNet(SoldierController victim, out byte execId, out uint seed, out Vector3 atkPos, out float atkYaw)
        {
            execId = 0; seed = 0u; atkPos = Vector3.zero; atkYaw = 0f;
            if (victim == null || !s_pending.TryGetValue(victim, out var p) || Time.frameCount - p.frame > 2) return false;
            execId = p.execId;
            seed = p.seed;
            atkPos = p.atkTargetPos;
            atkYaw = p.atkTargetYaw;
            return true;
        }

        /// <summary>Client: queues host-decided execution right before Health.ApplyReplicated triggers OnDied.</summary>
        public static void QueueNetExecution(SoldierController attacker, SoldierController victim, byte execId, uint seed, Vector3 atkPos, float atkYaw)
        {
            if (!LR2ExecutionGate.Enabled || attacker == null || victim == null) return;
            s_pending[victim] = new PendingExecution
            {
                attacker = attacker,
                execId = execId,
                seed = seed,
                atkTargetPos = atkPos,
                atkTargetYaw = atkYaw,
                frame = Time.frameCount,
                forcedFilm = false
            };
        }

        /// <summary>Film stage: forces a specific execution id (0..6) on the next lethal melee hit on victim.</summary>
        public static void ForceNextForFilm(SoldierController attacker, SoldierController victim, byte execId, uint seed)
        {
            if (attacker == null || victim == null) return;
            var def = LR2ExecutionPoses.Get(execId);
            Vector3 atkPos = attacker.transform.position;
            float atkYaw = Mathf.Atan2(victim.transform.position.x - atkPos.x, victim.transform.position.z - atkPos.z) * Mathf.Rad2Deg;
            Vector3 fromV = atkPos - victim.transform.position;
            fromV.y = 0f;
            if (fromV.sqrMagnitude > 0.0025f)
            {
                Vector3 ideal = victim.transform.position + fromV.normalized * def.idealDistance;
                Vector3 delta = ideal - atkPos;
                delta.y = 0f;
                if (delta.magnitude > MaxAttackerStepMeters) delta = delta.normalized * MaxAttackerStepMeters;
                atkPos += delta;
                atkYaw = Mathf.Atan2(victim.transform.position.x - atkPos.x, victim.transform.position.z - atkPos.z) * Mathf.Rad2Deg;
            }
            s_pending[victim] = new PendingExecution
            {
                attacker = attacker,
                execId = def.id,
                seed = seed == 0u ? 1u : seed,
                atkTargetPos = atkPos,
                atkTargetYaw = atkYaw,
                frame = Time.frameCount,
                forcedFilm = true
            };
        }

        public static bool TryGetWayForVictim(SoldierController victim, out byte way)
        {
            way = 0;
            if (victim == null) return false;
            for (int i = 0; i < s_durations.Length; i++)
                if (s_durations[i].victim == victim && Time.time <= s_durations[i].expireAt) { way = s_durations[i].way; return true; }
            return false;
        }

        public static float DurationOf(byte way) => LR2ExecutionPoses.Get(way).duration;

        private static void RecordDuration(SoldierController victim, float duration, byte way)
        {
            s_durations[s_durationWrite] = new DurationRecord
            {
                victim = victim,
                duration = duration,
                way = way,
                expireAt = Time.time + 5f
            };
            s_durationWrite = (s_durationWrite + 1) % s_durations.Length;
        }

        public static bool TryGetDurationForVictim(SoldierController victim, out float duration)
        {
            duration = 0f;
            if (victim == null) return false;
            for (int i = 0; i < s_durations.Length; i++)
            {
                var d = s_durations[i];
                if (d.victim == victim && Time.time <= d.expireAt)
                {
                    duration = d.duration;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Called by SoldierController.OnDied. Returns true if the victim ragdoll should be held kinematic for the execution.</summary>
        public static bool BeginOnVictimDied(SoldierController victim, DamageInfo info)
        {
            if (!LR2ExecutionGate.Enabled || victim == null) return false;
            if (!s_pending.TryGetValue(victim, out var p)) return false;
            s_pending.Remove(victim);
            if (Time.frameCount - p.frame > 3) return false;
            var attacker = p.attacker;
            if (attacker == null || attacker.IsDead) return false;
            if (IsParticipant(attacker) || IsParticipant(victim)) return false;

            EnsureRunner();
            var def = LR2ExecutionPoses.Get(p.execId);
            RecordDuration(victim, def.duration, def.id);

            // Credit execution stat on server/offline (clients receive via NetMsg.Score)
            if (!Health.NetClient && !TelemetryMatchReplayer.IsPlaying && attacker.Combatant != null)
                attacker.Combatant.stats.executions++;

            if (GameEvents.WorldLogWanted && !TelemetryMatchReplayer.IsPlaying)
            {
                GameEvents.RaiseWorldLog(new WorldLogEvent
                {
                    type = "EXECUTION",
                    actor = attacker.Combatant,
                    target = victim.Combatant,
                    position = p.atkTargetPos,
                    size = p.atkTargetYaw,
                    item = "Knife",
                    extra = string.Format(CultureInfo.InvariantCulture, "id={0};seed={1:x}", def.id, p.seed)
                });
            }

            StartSlot(attacker, victim, def, p.seed, p.atkTargetPos, p.atkTargetYaw, info, isReplay: false);
            return true;
        }

        /// <summary>Match replay entry point (from TelemetryMatchReplayer.World.cs).</summary>
        public static void PlayReplay(SoldierController attacker, SoldierController victim, byte execId, uint seed, Vector3 atkPos, float atkYaw)
        {
            if (!LR2ExecutionGate.Enabled || attacker == null || victim == null) return;
            EnsureRunner();
            var def = LR2ExecutionPoses.Get(execId);
            if (attacker.Combatant != null) attacker.Combatant.stats.executions++;
            if (IsVictim(victim)) return; // already started by queued pending on kill
            var info = new DamageInfo
            {
                amount = 150f,
                type = DamageType.Melee,
                attacker = attacker.Combatant,
                victim = victim.Combatant,
                weaponName = "Knife",
                point = victim.transform.position + Vector3.up * 1.2f,
                direction = (victim.transform.position - atkPos).normalized,
                force = 40f
            };
            var rag = victim.GetComponent<SoldierRagdoll>();
            if (rag != null) rag.HoldForExecution();
            StartSlot(attacker, victim, def, seed, atkPos, atkYaw, info, isReplay: true);
        }

        // ------------------------------------------------------------------ audio & blood cues
        private static void PlayGrabAudio(Vector3 pos, bool fp)
        {
            var fl = FoleyLibrary.Instance;
            if (fl != null)
            {
                if (fl.gearSprint != null && fl.gearSprint.IsValid)
                    LR2QolAudio.PlaySet(fl.gearSprint, pos, fp ? 0.85f : 0.72f, 0f, fp, 0.96f, fp ? 0.25f : 1f, fp ? 48 : 115);
                if (fl.clothWalk != null && fl.clothWalk.IsValid)
                    LR2QolAudio.PlaySet(fl.clothWalk, pos, fp ? 0.90f : 0.75f, 0.02f, fp, 0.88f, fp ? 0.25f : 1f, fp ? 44 : 105);
            }
        }

        private static void PlayChokeAudio(Vector3 pos, bool victimFp, uint seed)
        {
            var fl = FoleyLibrary.Instance;
            uint s = seed;
            float pitch = 0.82f + (NextU(ref s) >> 8) / 16777216f * 0.14f;
            if (fl != null && fl.pain != null && fl.pain.IsValid)
                LR2QolAudio.PlaySet(fl.pain, pos, victimFp ? 0.95f : 0.78f, 0f, victimFp, pitch, victimFp ? 0.20f : 1f, victimFp ? 40 : 100);
            else if (fl != null && fl.breathLandHard != null && fl.breathLandHard.IsValid)
                LR2QolAudio.PlaySet(fl.breathLandHard, pos, victimFp ? 0.85f : 0.65f, 0f, victimFp, 0.78f, victimFp ? 0.20f : 1f, victimFp ? 40 : 100);
        }

        private static void PlayBladeAudio(Vector3 pos, Vector3 dir, bool fp, bool twist)
        {
            var sl = SurfaceLibrary.Instance;
            if (sl != null && sl.fleshImpact != null && sl.fleshImpact.IsValid)
                LR2Audio.PlayAt(sl.fleshImpact, pos, twist ? 1.1f : 1.35f, 0f, fp, twist ? 0.80f : 0.96f);
            var cs = LR2CommonSounds.Instance;
            if (cs != null && cs.weaponSwap != null && cs.weaponSwap.IsValid)
                LR2Audio.PlayAt(cs.weaponSwap, pos, twist ? 0.45f : 0.70f, 0f, fp, twist ? 0.75f : 1.25f);
            if (!twist && (s_inReplay || !KillcamDirector.IsPlaying))
                { if (s_oldWay) ImpactSystem.SpawnBloodClose(pos, -dir, 0.85f); else { ImpactSystem.SpawnBloodClose(pos, -dir, 0.30f); ImpactSystem.EmitBloodJet(pos, (Vector3.up * 0.4f - dir).normalized, 1.9f, 34); } }
        }

        private static void PlayPullOutAudioAndBlood(Vector3 pos, Vector3 dir, bool fp, uint seed, Combatant attacker)
        {
            var fl = FoleyLibrary.Instance;
            if (fl != null && fl.clothWalk != null && fl.clothWalk.IsValid)
                LR2QolAudio.PlaySet(fl.clothWalk, pos, fp ? 0.80f : 0.65f, 0f, fp, 1.12f, fp ? 0.25f : 1f, fp ? 48 : 110);
            var sl = SurfaceLibrary.Instance;
            if (sl != null && sl.fleshImpact != null && sl.fleshImpact.IsValid)
                LR2Audio.PlayAt(sl.fleshImpact, pos, 1.15f, 0f, fp, 1.16f);
            if (s_inReplay || !KillcamDirector.IsPlaying)
            {
                if (s_oldWay) ImpactSystem.SpawnBloodClose(pos, -dir, 1.0f); else { ImpactSystem.SpawnBloodClose(pos, -dir, 0.40f); ImpactSystem.EmitBloodJet(pos, (Vector3.up * 0.3f - dir).normalized, 2.4f, 60); }
                if (s_inReplay) return;
                if (LR2RealFx.Blood) LR2BloodStains.LayPoolAt(pos, 0.82f);
                GunBloodFX.SplashExecutionBlood(attacker, 0.95f, seed);
            }
        }
    }
}
