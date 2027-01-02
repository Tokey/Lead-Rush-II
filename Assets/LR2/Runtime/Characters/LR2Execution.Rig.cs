using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    public static partial class LR2Execution
    {
        private const int MaxHeldBones = 40;
        private const int MaxVictimBones = 24;
        private const float AttackerGlideSeconds = 0.18f;
        private const float TurnedAwayDegrees = 70f;       // looks away from him: hands and knife can not stay at the man
        private const float ForwardMoveGraceSeconds = 0.14f;
        private const float ReplicaBreakDistanceSq = 0.55f * 0.55f;

        private struct HeldBone
        {
            public Transform t;
            public Vector3 localPos;
            public Quaternion localRot;
            public Vector3 localScale;
        }

        private sealed class ActiveExecution
        {
            public bool active;
            public bool isReplay;
            public bool victimReleased;
            public bool moveReleasedAtStart;
            public bool grabbedPlayed, chokePlayed, entryPlayed, twistPlayed, pullOutPlayed;

            public SoldierController attacker, victim;
            public GenericBoneMirror atkMirror, vicMirror;
            public SoldierRagdoll vicRagdoll;
            public LR2ExecutionPoses.ExecutionDef def;
            public uint seed;
            public DamageInfo deathInfo;

            public float elapsed;
            public Vector3 attackerStartPos, attackerTargetPos;
            public float attackerStartYaw, attackerTargetYaw;
            public Quaternion attackerBaseFacing;
            public Quaternion victimBaseFacing;

            // Victim captured bone transforms at t = 0
            public Transform vicHips, vicNeck, vicHead;
            public Transform vicSpine, vicChest, vicUpperChest;
            public Transform vicLUp, vicLLow, vicRUp, vicRLow;
            public Transform vicLThigh, vicLShin, vicRThigh, vicRShin;
            public readonly Transform[] vicCaptured = new Transform[MaxVictimBones];
            public readonly Vector3[] vicRestPos = new Vector3[MaxVictimBones];
            public readonly Quaternion[] vicRestRot = new Quaternion[MaxVictimBones];
            public int vicCapturedCount;

            // Victim ragdoll finite-difference velocity buffers
            public Vector3[] ragPrevPos, ragLinVel, ragAngVel;
            public Quaternion[] ragPrevRot;
            public bool ragHasPrev;

            // Attacker held visual bone transforms (restored at FrameStart -200)
            public readonly HeldBone[] atkHeld = new HeldBone[MaxHeldBones];
            public int atkHeldCount;
            public bool atkDirty;
            public Transform atkKnife;
            public Vector3 atkKnifeLocalPos;
            public Quaternion atkKnifeLocalRot;
            public bool atkKnifeSaved;
            public Vector3 lastCamMove, lastCamTurn, lastCamWorld;
            public bool sprintFree, fireFree, aimFree, keysSeen, lowAtStart;
            public Vector2Int moveKeys;
            public bool hasCamOffset;
            public Action frameStartRestore;
        }

        private static readonly ActiveExecution[] s_slots = new ActiveExecution[MaxActiveExecutions];
        private static GameObject s_runnerGo;
        private static int s_activeCount;

        /// <summary>Checks: count of executions currently playing.</summary>
        public static int ActiveCount => s_activeCount;
        /// <summary>Checks: last left-hand IK anchor error in metres.</summary>
        public static float LastAnchorError { get; private set; }

        private static void ResetRigStatics()
        {
            CancelAll();
            if (s_runnerGo != null) UnityEngine.Object.Destroy(s_runnerGo);
            s_runnerGo = null;
            LastAnchorError = 0f;
        }

        // from the start of every map: who saw whom is needed at the first strike already
        private static void OnMap(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
        {
            EnsureRunner();
            if (m != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
            // the soldiers of the map before are gone: nothing of them stays
            s_lastSeen.Clear();
            s_pending.Clear();
            s_lastExecId.Clear();
            Array.Clear(s_durations, 0, s_durations.Length);
        }

        private static void EnsureRunner()
        {
            if (s_runnerGo != null) return;
            for (int i = 0; i < s_slots.Length; i++)
                if (s_slots[i] == null) s_slots[i] = new ActiveExecution();
            s_runnerGo = new GameObject("[LR2 Execution]");
            UnityEngine.Object.DontDestroyOnLoad(s_runnerGo);
            s_runnerGo.AddComponent<LR2ExecutionVictimPass>();
            s_runnerGo.AddComponent<LR2ExecutionAttackerPass>();
        }

        private static ActiveExecution FindByAttacker(SoldierController sc)
        {
            if (sc == null || s_activeCount == 0) return null;
            for (int i = 0; i < s_slots.Length; i++)
                if (s_slots[i] != null && s_slots[i].active && s_slots[i].attacker == sc) return s_slots[i];
            return null;
        }

        private static ActiveExecution FindByVictim(SoldierController sc)
        {
            if (sc == null || s_activeCount == 0) return null;
            for (int i = 0; i < s_slots.Length; i++)
                if (s_slots[i] != null && s_slots[i].active && s_slots[i].victim == sc) return s_slots[i];
            return null;
        }

        public static bool IsAttacker(SoldierController sc) => FindByAttacker(sc) != null;
        public static bool IsVictim(SoldierController sc) => FindByVictim(sc) != null;
        public static bool IsParticipant(SoldierController sc) => FindByAttacker(sc) != null || FindByVictim(sc) != null;

        public static Combatant VictimOf(SoldierController attacker)
        {
            var slot = FindByAttacker(attacker);
            return slot != null && slot.victim != null ? slot.victim.Combatant : null;
        }

        public static bool TryGetVictimProgress(SoldierController victim, out float progress)
        {
            var slot = FindByVictim(victim);
            if (slot == null || slot.def == null) { progress = 0f; return false; }
            progress = Mathf.Clamp01(slot.elapsed / Mathf.Max(0.01f, slot.def.duration));
            return true;
        }

        public static bool GetAttackerCameraOffset(SoldierController attacker, out Vector3 move, out Vector3 turn)
        {
            var slot = FindByAttacker(attacker);
            if (slot == null) return EaseBack(attacker, out move, out turn);
            if (!s_oldWay) MoveEye(slot, Time.deltaTime);
            if (!slot.hasCamOffset) { move = Vector3.zero; turn = Vector3.zero; return false; }
            move = slot.lastCamMove;
            turn = slot.lastCamTurn;
            return true;
        }

        // ------------------------------------------------------------------ lifecycle
        private static void StartSlot(
            SoldierController attacker, SoldierController victim, LR2ExecutionPoses.ExecutionDef def,
            uint seed, Vector3 atkTargetPos, float atkTargetYaw, DamageInfo deathInfo, bool isReplay)
        {
            ActiveExecution slot = null;
            for (int i = 0; i < s_slots.Length; i++)
            {
                if (!s_slots[i].active) { slot = s_slots[i]; break; }
            }
            if (slot == null)
            {
                // Recycle the oldest slot cleanly
                float best = -1f;
                for (int i = 0; i < s_slots.Length; i++)
                    if (s_slots[i].elapsed > best) { best = s_slots[i].elapsed; slot = s_slots[i]; }
                FinishSlot(slot, breakOff: true);
            }

            slot.active = true;
            Debug.Log($"[LR2] EXECUTION {def.id} {def.name} seed {seed:x}");
            slot.isReplay = isReplay;
            slot.victimReleased = false;
            slot.moveReleasedAtStart = false;
            slot.grabbedPlayed = slot.chokePlayed = slot.entryPlayed = slot.twistPlayed = slot.pullOutPlayed = false;
            slot.attacker = attacker;
            slot.victim = victim;
            slot.atkMirror = attacker.GetComponent<GenericBoneMirror>();
            slot.vicMirror = victim.GetComponent<GenericBoneMirror>();
            slot.vicRagdoll = victim.GetComponent<SoldierRagdoll>();
            slot.def = def;
            slot.seed = seed;
            slot.deathInfo = deathInfo;
            slot.elapsed = 0f;
            slot.attackerStartPos = attacker.transform.position;
            slot.attackerTargetPos = atkTargetPos;
            slot.attackerStartYaw = attacker.Yaw;
            slot.attackerTargetYaw = atkTargetYaw;
            slot.attackerBaseFacing = Quaternion.Euler(0f, atkTargetYaw, 0f);
            slot.victimBaseFacing = Quaternion.Euler(0f, victim.Yaw, 0f);
            slot.atkHeldCount = 0;
            slot.atkDirty = false;
            slot.atkKnife = null;
            slot.atkKnifeSaved = false;
            slot.hasCamOffset = false;
            slot.lastCamMove = slot.lastCamTurn = Vector3.zero;
            slot.ragHasPrev = false;

            slot.lastCamWorld = Vector3.zero;
            slot.sprintFree = slot.fireFree = slot.aimFree = slot.keysSeen = false;
            slot.lowAtStart = attacker.IsCrouching || attacker.IsProning;
            CaptureVictimBones(slot);
            if (!s_oldWay) { StartMotion(slot); LR2.World.LR2SoldierLook.PlainFace(victim); }
            EnsureRagdollBuffers(slot);
            attacker.EnsureExecutionKnife();

            if (attacker.Combatant != null)
            {
                if (slot.frameStartRestore == null)
                    slot.frameStartRestore = () => RestoreAttackerBones(slot);
                attacker.Combatant.FrameStart += slot.frameStartRestore;
            }

            s_activeCount++;
        }

        private static readonly List<SoldierController> s_knifeBack = new List<SoldierController>(4);

        private static void ReturnKnives()
        {
            for (int i = s_knifeBack.Count - 1; i >= 0; i--)
                if (s_knifeBack[i] != null && FindByAttacker(s_knifeBack[i]) == null) s_knifeBack[i].EndExecutionKnife();
            s_knifeBack.Clear();
            for (int i = 0; i < s_putBack.Count; i++)
            {
                s_putBack[i].restore();
                if (s_putBack[i].man != null) s_putBack[i].man.FrameStart -= s_putBack[i].restore;
            }
            s_putBack.Clear();
        }

        // The picture of the last frame keeps the pose of the kill; the bones go back at the start of the next one, as after every other frame of it
        private static readonly List<(Combatant man, System.Action restore)> s_putBack = new List<(Combatant, System.Action)>(4);

        private static void FinishSlot(ActiveExecution slot, bool breakOff)
        {
            if (slot == null || !slot.active) return;
            slot.active = false;
            s_activeCount = Mathf.Max(0, s_activeCount - 1);
            if (breakOff && slot.victim != null && slot.def != null && slot.elapsed < slot.def.duration) LR2.World.KillcamDirector.ExecutionBroken(slot.victim, slot.elapsed);

            if (!slot.victimReleased) ReleaseVictimToRagdoll(slot, breakOff);
            bool later = !breakOff && slot.atkDirty && slot.attacker != null && slot.attacker.Combatant != null && slot.frameStartRestore != null;
            if (later) s_putBack.Add((slot.attacker.Combatant, slot.frameStartRestore));
            else RestoreAttackerBones(slot);

            if (slot.attacker != null)
            {
                if (!later && slot.attacker.Combatant != null && slot.frameStartRestore != null)
                    slot.attacker.Combatant.FrameStart -= slot.frameStartRestore;
                s_knifeBack.Add(slot.attacker);     // in the next Update: in LateUpdate the arms had their pose already, and the eyes jumped for a frame
            }

            slot.attacker = null;
            slot.victim = null;
            slot.atkMirror = null;
            slot.vicMirror = null;
            slot.vicRagdoll = null;
            slot.def = null;
            slot.hasCamOffset = false;
            slot.ragHasPrev = false;
        }

        public static void CancelAll()
        {
            if (s_slots == null) return;
            for (int i = 0; i < s_slots.Length; i++)
                if (s_slots[i] != null && s_slots[i].active) FinishSlot(s_slots[i], breakOff: true);
            s_pending.Clear();
        }

        public static void OnSoldierReset(SoldierController sc)
        {
            if (sc == null) return;
            s_pending.Remove(sc);
            LR2.World.LR2SoldierLook.OwnFaceBack(sc);
            s_lastExecId.Remove(sc);
            for (int i = 0; i < s_durations.Length; i++) if (s_durations[i].victim == sc) s_durations[i] = default;     // his next death is another one
            var asAtk = FindByAttacker(sc);
            if (asAtk != null) FinishSlot(asAtk, breakOff: true);
            var asVic = FindByVictim(sc);
            if (asVic != null) FinishSlot(asVic, breakOff: true);
        }

        public static void NotifyAttackerDamaged(SoldierController sc)
        {
            var slot = FindByAttacker(sc);
            if (slot != null) FinishSlot(slot, breakOff: true);
        }

        // ------------------------------------------------------------------ fairness break-off & attacker glide
        /// <summary>Called inside SoldierController.Update while this soldier is executing someone.</summary>
        public static void TickAttackerInput(SoldierController sc, ref SoldierInput input)
        {
            var slot = FindByAttacker(sc);
            if (slot == null || !slot.active) return;

            if (sc.IsDead || slot.victim == null)
            {
                FinishSlot(slot, breakOff: true);
                return;
            }

            // Network replicas: break off if the remote player moved away or changed weapons
            if (sc.InputSource is LR2.Net.NetReplicaInput)
            {
                Vector3 d = sc.transform.position - slot.attackerTargetPos;
                d.y = 0f;
                if (d.sqrMagnitude > (slot.elapsed < 0.6f ? 1.7f * 1.7f : ReplicaBreakDistanceSq) ||     // he hears of it late and lunges in up to 1.2 m
                     (sc.ActiveItem != null && !(sc.ActiveItem is LR2Melee)) ||
                     (sc.IsCrouching || sc.IsProning) != slot.lowAtStart ||
                     (slot.elapsed > 0.6f && Mathf.Abs(Mathf.DeltaAngle(sc.Yaw, slot.attackerTargetYaw)) > TurnedAwayDegrees + 10f))
                    FinishSlot(slot, breakOff: true);
                return;
            }

            bool moving = input.move.sqrMagnitude > 0.16f;
            if (!moving) slot.moveReleasedAtStart = true;

            // B444: keys still held from the run-up do not end it (with forward and sprint down it was over after a fifth of a second);
            // a new press does, and from the last pull of the blade on every step
            if (!input.sprint) slot.sprintFree = true;
            if (!input.fire) slot.fireFree = true;
            if (!input.aim) slot.aimFree = true;
            if (!s_oldWay)
            {
                // forward still held from the run-up and now a step to the side: that is a new key
                var keys = new Vector2Int(input.move.x > 0.4f ? 1 : input.move.x < -0.4f ? -1 : 0, input.move.y > 0.4f ? 1 : input.move.y < -0.4f ? -1 : 0);
                if (!slot.keysSeen) { slot.keysSeen = true; slot.moveKeys = keys; }
                bool newKey = (keys.x != 0 && keys.x != slot.moveKeys.x) || (keys.y != 0 && keys.y != slot.moveKeys.y);
                if (keys.x == 0) slot.moveKeys.x = 0;
                if (keys.y == 0) slot.moveKeys.y = 0;
                if (sc.Combatant == null || sc.Combatant.IsBot) newKey = false;       // a bot steers in small steps all the time
                bool away = slot.elapsed > AttackerGlideSeconds + 0.05f && Mathf.Abs(Mathf.DeltaAngle(sc.Yaw, slot.attackerTargetYaw)) > TurnedAwayDegrees;
                bool stop = newKey || away || (input.aim && slot.aimFree) || input.reload || input.grenade || input.jump || input.crouch || input.prone || input.slide ||
                            input.weaponSlot >= 0 || input.nextWeapon || (input.fire && slot.fireFree) || (input.sprint && slot.sprintFree) ||
                            (moving && (slot.moveReleasedAtStart || input.move.y < -0.2f || slot.elapsed > slot.def.pullOutAt + 0.45f));
                if (stop && !slot.isReplay) { FinishSlot(slot, breakOff: true); return; }
                input.move = Vector2.zero; input.sprint = false; input.fire = false; input.aim = false;
            }

            bool breakOff = s_oldWay && (
                input.aim || input.reload || input.grenade || input.jump ||
                input.crouch || input.prone || input.slide || input.sprint ||
                input.weaponSlot >= 0 || input.nextWeapon ||
                (input.fire && slot.elapsed > 0.06f) ||
                (moving && (input.move.y < 0.2f || Mathf.Abs(input.move.x) > 0.35f || slot.moveReleasedAtStart || slot.elapsed > ForwardMoveGraceSeconds)));

            if (breakOff && !slot.isReplay)
            {
                FinishSlot(slot, breakOff: true);
                return;
            }

            // recorded match: nobody else places him while the scene runs, and the log holds only where he went
            if (slot.isReplay && slot.elapsed < AttackerGlideSeconds + 0.1f)
            {
                float g = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(slot.elapsed / AttackerGlideSeconds));
                sc.SyncPositionImmediate(Vector3.Lerp(slot.attackerStartPos, slot.attackerTargetPos, g), Mathf.LerpAngle(slot.attackerStartYaw, slot.attackerTargetYaw, g), sc.Pitch);
            }

            // Smoothly glide attacker root up to <= 0.40 m toward ideal anchor point
            if (slot.elapsed < AttackerGlideSeconds && sc.Movement != null && !slot.isReplay)
            {
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(slot.elapsed / AttackerGlideSeconds));
                Vector3 wantPos = Vector3.Lerp(slot.attackerStartPos, slot.attackerTargetPos, u);
                Vector3 step = wantPos - sc.transform.position;
                step.y = 0f;
                if (step.sqrMagnitude > 1e-6f && step.sqrMagnitude < 0.5f * 0.5f)
                    sc.Movement.ShiftPosition(step);

                float yaw = Mathf.LerpAngle(slot.attackerStartYaw, slot.attackerTargetYaw, u);
                input.absoluteLook = true;
                input.snapLook = true;
                input.aimYaw = yaw;
                input.aimPitch = Mathf.Lerp(sc.Pitch, 0f, u * 0.35f);
            }
        }

        // ------------------------------------------------------------------ victim bone capture & posing (order 540)
        private static void CaptureVictimBones(ActiveExecution slot)
        {
            slot.vicCapturedCount = 0;
            var anim = slot.victim != null ? slot.victim.Animator : null;
            Transform B(HumanBodyBones bone)
            {
                Transform t = anim != null ? LR2Bones.Get(anim, bone) : null;
                if (t == null) return null;
                for (int i = 0; i < slot.vicCapturedCount; i++)
                    if (slot.vicCaptured[i] == t) return t;
                if (slot.vicCapturedCount < MaxVictimBones)
                {
                    int idx = slot.vicCapturedCount++;
                    slot.vicCaptured[idx] = t;
                    slot.vicRestPos[idx] = t.localPosition;
                    slot.vicRestRot[idx] = t.localRotation;
                }
                return t;
            }

            slot.vicHips = B(HumanBodyBones.Hips);
            slot.vicSpine = B(HumanBodyBones.Spine);
            slot.vicChest = B(HumanBodyBones.Chest);
            slot.vicUpperChest = B(HumanBodyBones.UpperChest);
            slot.vicNeck = B(HumanBodyBones.Neck);
            slot.vicHead = B(HumanBodyBones.Head);
            slot.vicLUp = B(HumanBodyBones.LeftUpperArm);
            slot.vicLLow = B(HumanBodyBones.LeftLowerArm);
            slot.vicRUp = B(HumanBodyBones.RightUpperArm);
            slot.vicRLow = B(HumanBodyBones.RightLowerArm);
            slot.vicLThigh = B(HumanBodyBones.LeftUpperLeg);
            slot.vicLShin = B(HumanBodyBones.LeftLowerLeg);
            slot.vicRThigh = B(HumanBodyBones.RightUpperLeg);
            slot.vicRShin = B(HumanBodyBones.RightLowerLeg);
            B(HumanBodyBones.LeftHand); B(HumanBodyBones.RightHand);      // set back before every pass like the rest: their turn is built on the turn they have
        }

        private static void EnsureRagdollBuffers(ActiveExecution slot)
        {
            var rag = slot.vicRagdoll;
            if (rag == null || rag.Bones == null) return;
            int n = rag.Bones.Count;
            if (slot.ragPrevPos == null || slot.ragPrevPos.Length != n)
            {
                slot.ragPrevPos = new Vector3[n];
                slot.ragPrevRot = new Quaternion[n];
                slot.ragLinVel = new Vector3[n];
                slot.ragAngVel = new Vector3[n];
            }
        }

        private static void TickVictimPass(float dt)
        {
            if (s_activeCount == 0) return;
            for (int i = 0; i < s_slots.Length; i++)
            {
                var slot = s_slots[i];
                if (slot == null || !slot.active) continue;
                if (slot.attacker == null || slot.victim == null || slot.attacker.IsDead)
                {
                    FinishSlot(slot, breakOff: true);
                    continue;
                }

                slot.elapsed += dt;
                var def = slot.def;
                def.Evaluate(slot.elapsed, out var s);

                // Audio & blood cues at named timestamps
                bool atkFp = slot.attacker.IsHeardFirstPerson;
                bool vicFp = slot.victim.IsHeardFirstPerson;
                Vector3 contactPos = slot.vicUpperChest != null ? slot.vicUpperChest.position : slot.victim.transform.position + Vector3.up * 1.25f;
                Vector3 hitDir = slot.attackerBaseFacing * Vector3.forward;

                if (!slot.grabbedPlayed && slot.elapsed >= def.grabAt)
                {
                    slot.grabbedPlayed = true;
                    PlayGrabAudio(contactPos, atkFp || vicFp);
                }
                if (!slot.chokePlayed && slot.elapsed >= def.chokeAt)
                {
                    slot.chokePlayed = true;
                    PlayChokeAudio(slot.vicHead != null ? slot.vicHead.position : contactPos + Vector3.up * 0.3f, vicFp, slot.seed);
                }
                if (!s_oldWay) StrokeCues(slot, atkFp || vicFp, dt);
                if (s_oldWay && !slot.entryPlayed && slot.elapsed >= def.entryAt)
                {
                    slot.entryPlayed = true;
                    PlayBladeAudio(contactPos, hitDir, atkFp || vicFp, twist: false);
                }
                if (!slot.twistPlayed && slot.elapsed >= def.twistAt)
                {
                    slot.twistPlayed = true;
                    PlayBladeAudio(contactPos, hitDir, atkFp || vicFp, twist: true);
                }
                if (s_oldWay && !slot.pullOutPlayed && slot.elapsed >= def.pullOutAt)
                {
                    slot.pullOutPlayed = true;
                    PlayPullOutAudioAndBlood(contactPos, hitDir, atkFp || vicFp, slot.seed, slot.attacker.Combatant);
                }

                if (!slot.victimReleased)
                {
                    if (s_oldWay) ApplyVictimPose(slot, in s); else MoveVictim(slot, dt);
                    SampleRagdollVelocities(slot, dt);
                    if (slot.elapsed >= def.releaseAt)
                        ReleaseVictimToRagdoll(slot, breakOff: false);
                }
            }
        }

        private static void ApplyVictimPose(ActiveExecution slot, in LR2ExecutionPoses.PoseSample s)
        {
            for (int i = 0; i < slot.vicCapturedCount; i++)
            {
                var t = slot.vicCaptured[i];
                if (t != null) t.SetLocalPositionAndRotation(slot.vicRestPos[i], slot.vicRestRot[i]);
            }

            Quaternion aFrame = slot.attackerBaseFacing;
            Quaternion vFrame = slot.victimBaseFacing;
            // seen through the attacker's eyes from behind: the head and the back do not lean into the view
            bool intoView = slot.attacker != null && slot.attacker.IsViewedFirstPerson && slot.def.preferredApproach != ExecutionApproach.Front;
            Vector3 Lean(Vector3 e) { if (intoView && e.x < 0f) e.x *= 0.35f; return e; }

            if (slot.vicHips != null)
            {
                slot.vicHips.position += aFrame * (intoView ? s.victimHipsPull * 0.15f : s.victimHipsPull) + Vector3.down * (slot.def.preferredStance == VictimStanceKind.Standing ? s.victimHipsDrop : 0f);     // crouched or prone he is on the ground already
                if (Mathf.Abs(s.victimYawTurn) > 0.01f)
                    slot.vicHips.rotation = Quaternion.AngleAxis(s.victimYawTurn, Vector3.up) * slot.vicHips.rotation;
            }

            int chain = 0;
            if (slot.vicSpine != null) chain++;
            if (slot.vicChest != null && slot.vicChest != slot.vicSpine) chain++;
            if (slot.vicUpperChest != null && slot.vicUpperChest != slot.vicChest) chain++;
            if (chain > 0)
            {
                Quaternion spineRot = TurnInFrame(vFrame, Lean(s.victimSpineEuler));
                float share = 1f / chain;
                Quaternion part = Quaternion.Slerp(Quaternion.identity, spineRot, share);
                if (slot.vicSpine != null) slot.vicSpine.rotation = part * slot.vicSpine.rotation;
                if (slot.vicChest != null && slot.vicChest != slot.vicSpine) slot.vicChest.rotation = part * slot.vicChest.rotation;
                if (slot.vicUpperChest != null && slot.vicUpperChest != slot.vicChest) slot.vicUpperChest.rotation = part * slot.vicUpperChest.rotation;
            }

            if (slot.vicNeck != null)
                slot.vicNeck.rotation = TurnInFrame(vFrame, Lean(s.victimNeckEuler)) * slot.vicNeck.rotation;
            if (slot.vicHead != null)
                slot.vicHead.rotation = TurnInFrame(vFrame, Lean(s.victimHeadEuler)) * slot.vicHead.rotation;

            // Reflexive hands reaching toward collar/throat
            if (s.victimLeftArmUp > 0.01f)
            {
                if (slot.vicLUp != null) slot.vicLUp.rotation = TurnInFrame(vFrame, new Vector3(-52f * s.victimLeftArmUp, 22f * s.victimLeftArmUp, -14f * s.victimLeftArmUp)) * slot.vicLUp.rotation;
                if (slot.vicLLow != null) slot.vicLLow.rotation = TurnInFrame(vFrame, new Vector3(-48f * s.victimLeftArmUp, 12f * s.victimLeftArmUp, 0f)) * slot.vicLLow.rotation;
            }
            if (s.victimRightArmUp > 0.01f)
            {
                if (slot.vicRUp != null) slot.vicRUp.rotation = TurnInFrame(vFrame, new Vector3(-42f * s.victimRightArmUp, -18f * s.victimRightArmUp, 16f * s.victimRightArmUp)) * slot.vicRUp.rotation;
                if (slot.vicRLow != null) slot.vicRLow.rotation = TurnInFrame(vFrame, new Vector3(-38f * s.victimRightArmUp, -10f * s.victimRightArmUp, 0f)) * slot.vicRLow.rotation;
            }

            // Knees buckling as weight drops out
            if (s.victimKneeBend > 0.01f && slot.def.preferredStance == VictimStanceKind.Standing)      // knees folded already: past their limits they threw him up
            {
                float thighDeg = -28f * s.victimKneeBend;
                float shinDeg = 54f * s.victimKneeBend;
                if (slot.vicLThigh != null) slot.vicLThigh.rotation = TurnInFrame(vFrame, new Vector3(thighDeg, 0f, 0f)) * slot.vicLThigh.rotation;
                if (slot.vicRThigh != null) slot.vicRThigh.rotation = TurnInFrame(vFrame, new Vector3(thighDeg * 0.85f, 0f, 0f)) * slot.vicRThigh.rotation;
                if (slot.vicLShin != null) slot.vicLShin.rotation = TurnInFrame(vFrame, new Vector3(shinDeg, 0f, 0f)) * slot.vicLShin.rotation;
                if (slot.vicRShin != null) slot.vicRShin.rotation = TurnInFrame(vFrame, new Vector3(shinDeg * 0.85f, 0f, 0f)) * slot.vicRShin.rotation;
            }
        }

        private static void SampleRagdollVelocities(ActiveExecution slot, float dt)
        {
            var rag = slot.vicRagdoll;
            if (rag == null || rag.Bones == null || slot.ragPrevPos == null || dt < 1e-4f) return;
            var bones = rag.Bones;
            int n = Mathf.Min(bones.Count, slot.ragPrevPos.Length);
            for (int i = 0; i < n; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                b.body.transform.GetPositionAndRotation(out Vector3 p, out Quaternion r);
                if (slot.ragHasPrev)
                {
                    slot.ragLinVel[i] = Vector3.ClampMagnitude((p - slot.ragPrevPos[i]) / dt, 5f);
                    Quaternion dq = r * Quaternion.Inverse(slot.ragPrevRot[i]);
                    if (dq.w < 0f) dq = new Quaternion(-dq.x, -dq.y, -dq.z, -dq.w);
                    Vector3 v = new Vector3(dq.x, dq.y, dq.z);
                    float s = v.magnitude;
                    Vector3 axisAngle = s < 1e-5f ? v * 2f : v * (2f * Mathf.Atan2(s, dq.w) / s);
                    slot.ragAngVel[i] = Vector3.ClampMagnitude(axisAngle / dt, 10f);
                }
                else
                {
                    slot.ragLinVel[i] = Vector3.zero;
                    slot.ragAngVel[i] = Vector3.zero;
                }
                slot.ragPrevPos[i] = p;
                slot.ragPrevRot[i] = r;
            }
            slot.ragHasPrev = true;
        }

        private static void ReleaseVictimToRagdoll(ActiveExecution slot, bool breakOff)
        {
            if (slot.victimReleased) return;
            slot.victimReleased = true;
            if (slot.vicRagdoll != null)
            {
                Vector3 push = breakOff ? Vector3.zero : slot.attackerBaseFacing * slot.def.releasePushLocal;
                slot.vicRagdoll.ActivateFromExecution(slot.deathInfo, slot.ragLinVel, slot.ragAngVel, push);
            }
            else if (slot.victim != null && slot.victim.Animator != null)
            {
                slot.victim.Animator.enabled = false;
            }
        }

        // ------------------------------------------------------------------ attacker posing & anchor IK (order 555)
        private static void TickAttackerPass()
        {
            if (s_activeCount == 0) return;
            for (int i = 0; i < s_slots.Length; i++)
            {
                var slot = s_slots[i];
                if (slot == null || !slot.active) continue;
                if (slot.attacker == null || slot.victim == null || slot.attacker.IsDead)
                {
                    FinishSlot(slot, breakOff: true);
                    continue;
                }

                var def = slot.def;
                def.Evaluate(slot.elapsed, out var s);

                if (!s_oldWay)
                {
                    MoveAttacker(slot, Time.deltaTime);
                    if (slot.elapsed >= def.duration) FinishSlot(slot, breakOff: false);
                    continue;
                }

                // Keep camera offset calm (no sickness, no roll past 5 deg, no pitch past 8 deg)
                slot.lastCamMove = Vector3.ClampMagnitude(s.camMove, 0.04f);
                slot.lastCamTurn = new Vector3(
                    Mathf.Clamp(s.camTurn.x, -8f, 8f),
                    Mathf.Clamp(s.camTurn.y, -6f, 6f),
                    Mathf.Clamp(s.camTurn.z, -5f, 5f));
                slot.hasCamOffset = true;

                ApplyAttackerPose(slot, in s);

                if (slot.elapsed >= def.duration)
                    FinishSlot(slot, breakOff: false);
            }
        }

        private static void HoldBone(ActiveExecution slot, Transform t)
        {
            if (t == null || slot.atkHeldCount >= MaxHeldBones) return;
            t.GetLocalPositionAndRotation(out Vector3 lp, out Quaternion lr);
            slot.atkHeld[slot.atkHeldCount++] = new HeldBone { t = t, localPos = lp, localRot = lr, localScale = t.localScale };
        }

        private static void RestoreAttackerBones(ActiveExecution slot)
        {
            if (slot == null || !slot.atkDirty) return;
            slot.atkDirty = false;
            for (int i = 0; i < slot.atkHeldCount; i++)
            {
                var hb = slot.atkHeld[i];
                if (hb.t != null) { hb.t.SetLocalPositionAndRotation(hb.localPos, hb.localRot); hb.t.localScale = hb.localScale; }
            }
            slot.atkHeldCount = 0;
            if (slot.atkKnifeSaved && slot.atkKnife != null)
            {
                slot.atkKnife.SetLocalPositionAndRotation(slot.atkKnifeLocalPos, slot.atkKnifeLocalRot);
                slot.atkKnifeSaved = false;
            }
        }

        private static void ApplyAttackerPose(ActiveExecution slot, in LR2ExecutionPoses.PoseSample s)
        {
            var m = slot.atkMirror;
            if (m == null) return;
            Transform hips = m.VisualHips;
            Transform spine = m.GetVisualBone(HumanBodyBones.Spine);
            Transform chest = m.GetVisualBone(HumanBodyBones.Chest);
            Transform upper = m.GetVisualBone(HumanBodyBones.UpperChest);
            Transform neck = m.GetVisualBone(HumanBodyBones.Neck);
            Transform head = m.GetVisualBone(HumanBodyBones.Head);
            Transform lUp = m.VisualLeftUpperArm, lLow = m.VisualLeftLowerArm, lHand = m.VisualLeftHand;
            Transform rUp = m.VisualRightUpperArm, rLow = m.VisualRightLowerArm, rHand = m.VisualRightHand;
            if (lUp == null || lLow == null || lHand == null || rUp == null || rLow == null || rHand == null) return;

            slot.atkHeldCount = 0;
            HoldBone(slot, hips);
            HoldBone(slot, spine);
            HoldBone(slot, chest);
            HoldBone(slot, upper);
            HoldBone(slot, neck);
            HoldBone(slot, head);
            HoldBone(slot, lUp); HoldBone(slot, lLow); HoldBone(slot, lHand);
            HoldBone(slot, rUp); HoldBone(slot, rLow); HoldBone(slot, rHand);

            Quaternion frame = Quaternion.Euler(0f, slot.attacker.Yaw, 0f);
            bool firstPerson = slot.attacker.IsViewedFirstPerson;

            if (!firstPerson && hips != null)
                hips.position += frame * s.attackerHipsShift;

            float trunkWeight = firstPerson ? 0.35f : 1f;
            Quaternion trunkRot = Quaternion.Slerp(Quaternion.identity, TurnInFrame(frame, s.attackerTrunkEuler), trunkWeight);
            int chain = (spine != null ? 1 : 0) + (chest != null && chest != spine ? 1 : 0) + (upper != null && upper != chest ? 1 : 0);
            if (chain > 0)
            {
                Quaternion part = Quaternion.Slerp(Quaternion.identity, trunkRot, 1f / chain);
                if (spine != null) spine.rotation = part * spine.rotation;
                if (chest != null && chest != spine) chest.rotation = part * chest.rotation;
                if (upper != null && upper != chest) upper.rotation = part * upper.rotation;
            }
            if (!firstPerson)
            {
                Quaternion headRot = TurnInFrame(frame, s.attackerHeadEuler);
                if (neck != null) neck.rotation = Quaternion.Slerp(Quaternion.identity, headRot, 0.45f) * neck.rotation;
                if (head != null) head.rotation = Quaternion.Slerp(Quaternion.identity, headRot, neck != null ? 0.55f : 1f) * head.rotation;
            }

            // Right hand + knife pose in attacker eye space
            Transform eyeTf = slot.attacker.ViewCamera != null ? slot.attacker.ViewCamera.transform : slot.attacker.EyeTransform;
            Vector3 eyePos = eyeTf != null ? eyeTf.position : slot.attacker.AimOrigin;
            Quaternion eyeRot = Quaternion.Euler(Mathf.Clamp(slot.attacker.Pitch, -25f, 35f), slot.attacker.Yaw, 0f);

            Vector3 knifeTargetPos = eyePos + eyeRot * s.knifePos;
            Vector3 bladeDirWorld = (eyeRot * s.knifeBlade).normalized;
            Vector3 armDownHint = Vector3.ProjectOnPlane(eyeRot * new Vector3(0.18f, -0.35f, 0.35f), bladeDirWorld);
            if (armDownHint.sqrMagnitude < 1e-5f) armDownHint = eyeRot * Vector3.forward;
            Quaternion knifeTargetRot = Quaternion.AngleAxis(s.knifeRoll, bladeDirWorld) * Quaternion.LookRotation(armDownHint.normalized, bladeDirWorld);

            Vector3 rHandRestPos = rHand.position;
            Quaternion rHandRestRot = rHand.rotation;
            float rBlend = slot.elapsed < 0.08f ? Mathf.SmoothStep(0f, 1f, slot.elapsed / 0.08f)
                : slot.elapsed > slot.def.releaseAt ? 1f - Mathf.SmoothStep(0f, 1f, (slot.elapsed - slot.def.releaseAt) / Mathf.Max(0.06f, slot.def.duration - slot.def.releaseAt))
                : 1f;
            Vector3 rTargetPos = Vector3.Lerp(rHandRestPos, knifeTargetPos, rBlend);
            Quaternion rTargetRot = Quaternion.Slerp(rHandRestRot, knifeTargetRot, rBlend);
            RetargetProxy.Solve(rUp, rLow, rHand, rTargetPos, rTargetRot, 1f);

            var knife = slot.attacker.ActiveItem as LR2Melee;
            if (knife != null)
            {
                slot.atkKnife = knife.transform;
                knife.transform.GetLocalPositionAndRotation(out slot.atkKnifeLocalPos, out slot.atkKnifeLocalRot);
                slot.atkKnifeSaved = true;
                knife.transform.SetPositionAndRotation(rHand.position, rHand.rotation);
            }

            // Left hand IK anchor lock onto victim collar or helmet (error <= 3 cm)
            Transform anchor = ResolveVictimAnchor(slot);
            if (anchor != null && s.grabWeight > 0.005f)
            {
                Vector3 anchorWorld = anchor.TransformPoint(s.grabLocalOffset);
                Vector3 lTargetPos = Vector3.Lerp(lHand.position, anchorWorld, s.grabWeight);
                Quaternion grabRot = Quaternion.LookRotation((anchorWorld - lUp.position).normalized, Vector3.up);
                Quaternion lTargetRot = Quaternion.Slerp(lHand.rotation, grabRot, s.grabWeight);

                // Shoulder lean-in allowance so left hand reliably reaches within 3 cm (same idea as GenericBoneMirror.SlideReach)
                float armLen = Vector3.Distance(lUp.position, lLow.position) + Vector3.Distance(lLow.position, lHand.position);
                float maxReach = armLen * 0.985f;
                Vector3 toTarget = lTargetPos - lUp.position;
                float dist = toTarget.magnitude;
                if (dist > maxReach && dist > 1e-4f)
                {
                    float pull = Mathf.Min(dist - maxReach, 0.14f) * s.grabWeight;
                    lUp.position += (toTarget / dist) * pull;
                }

                RetargetProxy.Solve(lUp, lLow, lHand, lTargetPos, lTargetRot, 1f);
                if (s.grabWeight > 0.9f)
                    LastAnchorError = Vector3.Distance(lHand.position, anchorWorld);
            }

            slot.atkDirty = true;
        }

        private static Transform ResolveVictimAnchor(ActiveExecution slot)
        {
            bool helmet = slot.def.anchorBone == ExecutionAnchorBone.Helmet;
            if (slot.vicMirror != null)
            {
                var vis = helmet
                    ? slot.vicMirror.GetVisualBone(HumanBodyBones.Head)
                    : (slot.vicMirror.GetVisualBone(HumanBodyBones.UpperChest) ?? slot.vicMirror.GetVisualBone(HumanBodyBones.Chest));
                if (vis != null) return vis;
            }
            return helmet ? slot.vicHead : (slot.vicUpperChest != null ? slot.vicUpperChest : slot.vicChest);
        }

        private static Quaternion TurnInFrame(Quaternion frame, Vector3 degrees)
        {
            float mag = degrees.magnitude;
            return mag < 1e-4f ? Quaternion.identity : Quaternion.AngleAxis(mag, frame * (degrees / mag));
        }

        // ------------------------------------------------------------------ execution-ordered runners
        [DefaultExecutionOrder(540)]
        private sealed class LR2ExecutionVictimPass : MonoBehaviour
        {
            private void Update() { ReturnKnives(); TickAwareness(Time.time); }
            private void LateUpdate() => TickVictimPass(Time.deltaTime);
        }

        [DefaultExecutionOrder(555)]
        private sealed class LR2ExecutionAttackerPass : MonoBehaviour
        {
            private void LateUpdate() => TickAttackerPass();
        }
    }
}
