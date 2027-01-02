using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.World;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B444: the motion of a knife execution. Both bodies move: the attacker lunges, his left hand grips with the fingers, he drags the man
    /// off his heels, the blade goes to a real point on the body (twice), he jerks, fights, clutches the arm, steps to keep his balance, his
    /// knees give way and he is thrown to the ground. The eye goes with every blow and follows him down.
    /// Everything is in the attacker's frame A: x right, y up, z away from him. <c>-lr2OldExecution</c>: the still poses of B442.
    /// </summary>
    public static partial class LR2Execution
    {
        private static readonly bool s_oldWay = LR2RunFlags.HasFlag("-lr2OldExecution");

        private sealed class MotionState
        {
            public Transform lFoot, rFoot, lHand, rHand;
            public Vector3 hips0, lFoot0, rFoot0, lPlant, rPlant, lFrom, rFrom, lTo, rTo;
            public Quaternion lFootRot, rFootRot;
            public float lStep = 1f, rStep = 1f, tall, legLen, floor;
            public Vector3 stuckLocal; public Transform stuckBone; public int stuckStroke = -1;
            public Vector3 look, move; public bool lookSet;
            public float blade;
            public Vector3 lAt, rAt; public bool lLaid, rLaid;
            public int cued; public float jet, keep, room = 1f, roomAhead = 1f, back = 1f;
            public float shortBy, reach; public bool tossed;
        }

        private static readonly MotionState[] s_motion = new MotionState[MaxActiveExecutions];

        private static MotionState MotionOf(ActiveExecution slot)
        {
            for (int i = 0; i < s_slots.Length; i++) if (s_slots[i] == slot) return s_motion[i] ??= new MotionState();
            return null;
        }

        private static void StartMotion(ActiveExecution slot)
        {
            var m = MotionOf(slot);
            if (m == null || slot.victim == null) return;
            var anim = slot.victim.Animator;
            m.lFoot = LR2Bones.Get(anim, HumanBodyBones.LeftFoot); m.rFoot = LR2Bones.Get(anim, HumanBodyBones.RightFoot);
            m.lHand = LR2Bones.Get(anim, HumanBodyBones.LeftHand); m.rHand = LR2Bones.Get(anim, HumanBodyBones.RightHand);
            m.floor = slot.victim.transform.position.y;
            m.hips0 = slot.vicHips != null ? slot.vicHips.position : slot.victim.transform.position + Vector3.up * 0.95f;
            m.tall = Mathf.Clamp((m.hips0.y - m.floor) / 0.95f, 0.15f, 1.1f);
            if (m.lFoot != null) { m.lFoot0 = m.lPlant = m.lFrom = m.lTo = m.lFoot.position; m.lFootRot = m.lFoot.rotation; }
            if (m.rFoot != null) { m.rFoot0 = m.rPlant = m.rFrom = m.rTo = m.rFoot.position; m.rFootRot = m.rFoot.rotation; }
            m.legLen = slot.vicLThigh != null && slot.vicLShin != null && m.lFoot != null
                ? Vector3.Distance(slot.vicLThigh.position, slot.vicLShin.position) + Vector3.Distance(slot.vicLShin.position, m.lFoot.position) : 0.85f;
            m.lStep = m.rStep = 1f; m.stuckStroke = -1; m.stuckBone = null; m.lookSet = false; m.look = m.move = Vector3.zero; m.blade = 0f; m.cued = 0; m.jet = m.keep = 0f; m.lLaid = m.rLaid = false; m.shortBy = m.reach = 0f; m.tossed = false;
            Vector3 end = LR2ExecutionMoves.Get(slot.def.id).hip.At(99f);
            m.room = RoomFor(m.hips0, slot.attackerBaseFacing * new Vector3(end.x, 0f, end.z));
            m.roomAhead = RoomFor(m.hips0, slot.attackerBaseFacing * new Vector3(0f, 0f, 0.45f));
            m.back = RoomFor(slot.attackerTargetPos + Vector3.up * 1.6f, slot.attackerBaseFacing * new Vector3(0f, 0f, -0.45f));
        }

        /// <summary>How much of the way <paramref name="go"/> his body has before a wall (1 all of it).</summary>
        private static float RoomFor(Vector3 from, Vector3 go)
        {
            float len = go.magnitude;
            if (len < 0.05f || !Physics.SphereCast(from, 0.18f, go / len, out var wall, len + 0.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return 1f;
            return Mathf.Clamp01((wall.distance - 0.1f) / len);
        }

        // ------------------------------------------------------------------ the man
        private static void MoveVictim(ActiveExecution slot, float dt)
        {
            for (int i = 0; i < slot.vicCapturedCount; i++)
            {
                var b = slot.vicCaptured[i];
                if (b != null) b.SetLocalPositionAndRotation(slot.vicRestPos[i], slot.vicRestRot[i]);
            }
            var m = MotionOf(slot);
            if (m == null || slot.vicHips == null) return;
            var w = LR2ExecutionMoves.Get(slot.def.id);
            Quaternion A = slot.attackerBaseFacing;
            float t = slot.elapsed;
            float fight = w.fight.At(t).x;
            Vector3 hip = w.hip.At(t), lean = w.lean.At(t), curl = w.curl.At(t), head = w.head.At(t);
            hip.y *= m.tall; hip.x *= m.room; hip.z *= m.room;
            if (slot.attacker != null && slot.attacker.IsViewedFirstPerson)
            {   // through the attacker's eyes his head does not come into the lens
                if (hip.z < 0f) hip.z *= 0.45f;
                if (lean.x < 0f) lean.x *= 0.45f;
                if (curl.x < 0f) curl.x *= 0.5f;
                if (head.x < 0f) head.x *= 0.45f;
            }
            if (slot.def.preferredStance == VictimStanceKind.Prone || m.tall < 0.4f) { hip.y = Mathf.Max(hip.y, -0.03f); hip.x *= 0.3f; hip.z *= 0.3f; lean *= 0.35f; }

            // a blow throws the body along the blade, then it swings back
            for (int k = 0; k < w.strokes.Length; k++)
            {
                float after = t - w.strokes[k].enter;
                if (after < 0f || after > 0.6f) continue;
                float jolt = Mathf.Exp(-after * 8f) * Mathf.Sin(Mathf.Min(after * 24f, 60f));
                Vector3 d = w.strokes[k].dir.normalized;
                hip += d * (0.055f * jolt);
                curl += new Vector3(-13f * d.z, 0f, 9f * d.x) * jolt;
                head += new Vector3(16f * d.z, 6f, 0f) * jolt;
            }
            // he fights: quick uneven pulls, weaker with every blow
            float n = slot.seed % 97;
            hip += new Vector3(Shake(t * 3.1f, n), 0.3f * Shake(t * 4.3f, n + 5f), Shake(t * 2.7f, n + 9f)) * (0.035f * fight);
            lean += new Vector3(Shake(t * 3.6f, n + 2f), 1.4f * Shake(t * 3.3f, n + 3f), Shake(t * 3.9f, n + 4f)) * (5f * fight);
            head += new Vector3(Shake(t * 5.2f, n + 6f), 1.5f * Shake(t * 4.4f, n + 7f), Shake(t * 4.9f, n + 8f)) * (9f * fight);

            // every blow takes something out of his knees; the feet stay, so the legs fold
            if (slot.def.preferredStance == VictimStanceKind.Standing && m.tall >= 0.4f)
                for (int k = 0; k < w.strokes.Length; k++)
                    hip.y -= (k == 0 ? 0.11f : 0.07f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.strokes[k].enter - 0.04f) / 0.22f));
            slot.vicHips.position = m.hips0 + A * hip;
            slot.vicHips.rotation = TurnInFrame(A, new Vector3(lean.x, 0f, lean.z)) * Quaternion.AngleAxis(lean.y, Vector3.up) * slot.vicHips.rotation;

            int chain = (slot.vicSpine != null ? 1 : 0) + (slot.vicChest != null && slot.vicChest != slot.vicSpine ? 1 : 0) + (slot.vicUpperChest != null && slot.vicUpperChest != slot.vicChest ? 1 : 0);
            if (chain > 0)
            {
                Quaternion part = Quaternion.Slerp(Quaternion.identity, TurnInFrame(A, curl), 1f / chain);
                if (slot.vicSpine != null) slot.vicSpine.rotation = part * slot.vicSpine.rotation;
                if (slot.vicChest != null && slot.vicChest != slot.vicSpine) slot.vicChest.rotation = part * slot.vicChest.rotation;
                if (slot.vicUpperChest != null && slot.vicUpperChest != slot.vicChest) slot.vicUpperChest.rotation = part * slot.vicUpperChest.rotation;
            }
            Quaternion nod = Quaternion.Slerp(Quaternion.identity, TurnInFrame(A, head), 0.5f);
            if (slot.vicNeck != null) slot.vicNeck.rotation = nod * slot.vicNeck.rotation;
            if (slot.vicHead != null) slot.vicHead.rotation = nod * slot.vicHead.rotation;

            if (slot.attacker != null && slot.attacker.IsViewedFirstPerson && slot.vicHead != null && slot.attacker.EyeTransform != null)
            {   // his head and shoulders never come closer to the lens than this, whatever pose he died in
                Vector3 eye = slot.attacker.EyeTransform.position + slot.lastCamWorld, ahead = A * Vector3.forward;
                float near = Mathf.Min(Vector3.Dot(slot.vicHead.position - eye, ahead), (slot.vicNeck != null ? Vector3.Dot(slot.vicNeck.position - eye, ahead) : 9f) + 0.06f);
                Vector3 h = slot.vicHead.position - eye;
                float below = Mathf.Clamp01((-h.y - 0.35f) / 0.3f);      // well under the lens he may be near
                m.keep = Mathf.Lerp(m.keep, Mathf.Clamp(0.52f - near, 0f, 0.36f) * (1f - below), 1f - Mathf.Exp(-dt * 22f));
                slot.vicHips.position += ahead * (m.keep * m.roomAhead);
            }
            Steps(slot, m, w, A, lean.y, dt);
            if (slot.def.preferredStance == VictimStanceKind.Prone || m.tall < 0.4f) ProneFight(slot, m, w, A, t, fight, n);
            else VictimArms(slot, m, w, A, t, fight, n);
            if (!m.tossed && t >= 0.05f) { m.tossed = true; TossRifle(slot); }
        }

        /// <summary>Sound and blood of every blow, at the place where the blade is: a burst as it goes in, more as it is torn out, and the
        /// wound pumps for a second. The cloth round it soaks.</summary>
        private static void StrokeCues(ActiveExecution slot, bool near, float dt)
        {
            var m = MotionOf(slot);
            if (m == null) return;
            var strokes = LR2ExecutionMoves.Get(slot.def.id).strokes;
            for (int k = 0; k < strokes.Length; k++)
            {
                if ((m.cued & 1 << k) != 0 || slot.elapsed < strokes[k].enter) continue;
                var bone = VictimBone(slot, strokes[k].part);
                if (bone != null) LR2Dismember.SoakWound(slot.victim, bone, bone.position + slot.attackerBaseFacing * strokes[k].at, ReachOf(strokes[k].part), slot.seed);
            }
            for (int i = 0; i < s_parts.Length; i++) s_parts[i] = VictimBone(slot, (LR2ExecutionMoves.Part)i);
            Blows(slot.def.id, slot.elapsed, dt, slot.attackerBaseFacing, s_parts, near, slot.seed, slot.attacker.Combatant, ref m.cued, ref m.jet);
        }

        internal const float StabReach = 0.17f;        // metres of cloth a stab soaks in the end
        // at the neck the soak stays off the face: over the mask it read as a bare skull
        internal static float ReachOf(LR2ExecutionMoves.Part part) => part == LR2ExecutionMoves.Part.Neck ? 0.09f : StabReach;
        private static readonly Transform[] s_parts = new Transform[4];
        private static bool s_inReplay;

        internal static void ReplayBlows(byte id, float t, float dt, Quaternion A, Transform[] parts, ref int cued, ref float jet)
        {
            if (s_oldWay) return;
            s_inReplay = true;
            try { Blows(id, t, dt, A, parts, true, 1u, null, ref cued, ref jet); }
            finally { s_inReplay = false; }
        }

        private static void Blows(byte id, float t, float dt, Quaternion A, Transform[] parts, bool near, uint seed, Combatant attacker, ref int cued, ref float jet)
        {
            var w = LR2ExecutionMoves.Get(id);
            for (int k = 0; k < w.strokes.Length; k++)
            {
                var s = w.strokes[k];
                if (t < s.enter) break;
                var bone = parts[(int)s.part];
                if (bone == null) continue;
                Vector3 at = bone.position + A * s.at, dir = A * s.dir.normalized;
                if ((cued & 1 << k) == 0)
                {
                    cued |= 1 << k;
                    PlayBladeAudio(at, dir, near, twist: false);
                }
                if (t < s.leave) continue;
                Vector3 outward = (-dir + Vector3.up * 0.25f).normalized;
                if ((cued & 16 << k) == 0)
                {
                    cued |= 16 << k;
                    PlayPullOutAudioAndBlood(at, dir, near, seed + (uint)k * 7919u, attacker);
                    jet = 1f;
                }
                if (k == w.strokes.Length - 1 || t < w.strokes[k + 1].from + 0.1f)
                {
                    float since = t - s.leave;
                    if (since < 1.1f && (s_inReplay || !KillcamDirector.IsPlaying))
                    {
                        float beat = 0.35f + 0.65f * Mathf.Pow(Mathf.Abs(Mathf.Cos(since * 8.5f)), 3f);
                        float strong = (s.part == LR2ExecutionMoves.Part.Neck ? 1.35f : 0.8f) * (1f - since / 1.3f) * beat;
                        jet += dt * 110f * strong;
                        int n = Mathf.Min(24, (int)jet);
                        if (n > 0) { jet -= n; ImpactSystem.EmitBloodJet(at, outward, 0.6f + 1.7f * strong, n); }
                    }
                }
            }
        }

        private static float Shake(float x, float seed) => (Mathf.PerlinNoise(x + seed * 1.37f, seed * 0.71f) - 0.5f) * 2f;

        /// <summary>His feet: planted, a step when the body has left them behind, dragged when the legs carry him no more.</summary>
        private static void Steps(ActiveExecution slot, MotionState m, LR2ExecutionMoves.Way w, Quaternion A, float yaw, float dt)
        {
            if (slot.def.preferredStance == VictimStanceKind.Prone || m.tall < 0.4f || m.lFoot == null || m.rFoot == null) return;
            float legs = w.legs.At(slot.elapsed).x;       // 1 they carry him, 0 they only trail
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 body = slot.vicHips.position; body.y = 0f;
            Vector3 h0 = m.hips0; h0.y = 0f;
            Vector3 WantOf(Vector3 foot0) { Vector3 f = foot0; f.y = 0f; Vector3 p = body + turn * (f - h0); p.y = foot0.y; return p; }
            Vector3 lw = WantOf(m.lFoot0), rw = WantOf(m.rFoot0);
            void One(ref Vector3 plant, ref Vector3 from, ref Vector3 to, ref float step, float other, Vector3 want)
            {
                if (step >= 1f)
                {
                    if (other >= 0.55f && (want - plant).sqrMagnitude > 0.15f * 0.15f && legs > 0.35f)
                    {
                        from = plant; to = want + (want - plant) * 0.25f; step = 0f;
                    }
                }
                else
                {
                    step = Mathf.Min(1f, step + dt / 0.17f);
                    float s = step * step * (3f - 2f * step);
                    plant = Vector3.Lerp(from, to, s) + Vector3.up * (0.09f * Mathf.Sin(step * Mathf.PI));
                }
                // no leg gets longer: the foot slides after him
                Vector3 hip = body; hip.y = slot.vicHips.position.y - 0.06f;
                Vector3 d = plant - hip;
                float most = m.legLen * 0.985f;
                if (d.sqrMagnitude > most * most) { d = d.normalized * most; float y = plant.y; plant = hip + d; plant.y = Mathf.Max(plant.y, y - 0.02f); }
            }
            One(ref m.lPlant, ref m.lFrom, ref m.lTo, ref m.lStep, m.rStep, lw);
            One(ref m.rPlant, ref m.rFrom, ref m.rTo, ref m.rStep, m.lStep, rw);
            Vector3 knee = turn * slot.victimBaseFacing * Vector3.forward;
            Quaternion footTurn = Quaternion.AngleAxis(yaw, Vector3.up);
            RetargetProxy.Solve(slot.vicLThigh, slot.vicLShin, m.lFoot, m.lPlant, footTurn * m.lFootRot, 1f);
            BendTo(slot.vicLThigh, slot.vicLShin, m.lFoot, knee);
            RetargetProxy.Solve(slot.vicRThigh, slot.vicRShin, m.rFoot, m.rPlant, footTurn * m.rFootRot, 1f);
            BendTo(slot.vicRThigh, slot.vicRShin, m.rFoot, knee);
        }

        /// <summary>His hands: one goes to the arm that holds him, the other to the wound.</summary>
        private static void VictimArms(ActiveExecution slot, MotionState m, LR2ExecutionMoves.Way w, Quaternion A, float t, float fight, float n)
        {
            Vector3 arms = w.arms.At(t);
            Vector3 chest = slot.vicUpperChest != null ? slot.vicUpperChest.position : slot.vicChest != null ? slot.vicChest.position : slot.vicHips.position + Vector3.up * 0.4f;
            Vector3 neck = slot.vicNeck != null ? slot.vicNeck.position : chest + Vector3.up * 0.18f;
            Quaternion V = slot.vicHips.rotation * Quaternion.Inverse(slot.victimBaseFacing);
            Quaternion facing = slot.attackerBaseFacing;
            Vector3 front = (Quaternion.AngleAxis(w.lean.At(t).y, Vector3.up) * slot.victimBaseFacing) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, front);
            Vector3 tug = new Vector3(Shake(t * 5.3f, n + 11f), Shake(t * 4.7f, n + 12f), Shake(t * 5.9f, n + 13f)) * (0.05f * fight);
            if (arms.x > 0.01f && slot.vicLUp != null && m.lHand != null)
            {
                Vector3 at = Vector3.Lerp(chest + front * 0.42f + right * -0.30f + Vector3.down * 0.05f, neck + front * 0.17f + right * -0.06f, arms.x) + tug;
                at = OffLens(slot, at);
                Quaternion hand = Quaternion.FromToRotation(m.lHand.position - slot.vicLLow.position, at - slot.vicLLow.position) * m.lHand.rotation;
                RetargetProxy.Solve(slot.vicLUp, slot.vicLLow, m.lHand, at, hand, Mathf.Clamp01(arms.x * 1.6f));
                BendTo(slot.vicLUp, slot.vicLLow, m.lHand, -right * 0.8f + Vector3.down * 0.7f + front * 0.2f);
            }
            if (arms.y > 0.01f && slot.vicRUp != null && m.rHand != null)
            {
                Vector3 at = Vector3.Lerp(neck + front * 0.17f + right * 0.05f, chest + front * 0.16f + right * 0.17f + Vector3.down * 0.30f, arms.z) - tug;
                at = OffLens(slot, at);
                Quaternion hand = Quaternion.FromToRotation(m.rHand.position - slot.vicRLow.position, at - slot.vicRLow.position) * m.rHand.rotation;
                RetargetProxy.Solve(slot.vicRUp, slot.vicRLow, m.rHand, at, hand, arms.y);
                BendTo(slot.vicRUp, slot.vicRLow, m.rHand, right * 0.8f + Vector3.down * 0.7f + front * 0.2f);
            }
            VictimHands(slot, w, t, fight, n);
        }

        /// <summary>A lying man: his hands leave the rifle, one goes back to his neck, one claws the ground, the chest jerks up at every
        /// blow and drops, his legs kick, his face turns out, and at the end he lies flat.</summary>
        private static void ProneFight(ActiveExecution slot, MotionState m, LR2ExecutionMoves.Way w, Quaternion A, float t, float fight, float n)
        {
            Vector3 front = slot.victimBaseFacing * Vector3.forward, right = slot.victimBaseFacing * Vector3.right;
            float first = w.strokes[0].enter;
            float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - first + 0.1f) / 0.22f));
            float flat = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.letGo + 0.1f) / 0.3f));
            float jerk = 0f, kick = 0f;
            for (int k = 0; k < w.strokes.Length; k++)
            {
                float a = t - w.strokes[k].enter;
                if (a < 0f) continue;
                jerk += Mathf.Exp(-a * 7f) * Mathf.Sin(Mathf.Min(a * 16f, Mathf.PI * 2f));
                kick += Mathf.Exp(-a * 3f) * Mathf.Sin(a * 17f);
            }
            var chest = slot.vicChest != null ? slot.vicChest : slot.vicSpine;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(-22f * jerk + 16f * flat, right) * Quaternion.AngleAxis(9f * fight * Shake(t * 4f, n + 41f), front) * chest.rotation;
            if (slot.vicHead != null) slot.vicHead.rotation = Quaternion.AngleAxis(55f * on, Vector3.up) * Quaternion.AngleAxis(-18f * jerk + 26f * flat, right) * slot.vicHead.rotation;
            void Leg(Transform thigh, Transform shin, float side, float phase)
            {
                if (thigh == null || shin == null) return;
                float go = (1f - flat) * (Mathf.Abs(kick) + 0.35f * fight * on);
                thigh.rotation = Quaternion.AngleAxis(side * 22f * go * (0.6f + 0.4f * Mathf.Sin(t * 13f + phase)), Vector3.up) * thigh.rotation;
                shin.rotation = Quaternion.AngleAxis(55f * go * Mathf.Abs(Mathf.Sin(t * 11f + phase)), right) * shin.rotation;
            }
            Leg(slot.vicLThigh, slot.vicLShin, -1f, 0f);
            Leg(slot.vicRThigh, slot.vicRShin, 1f, 2.1f);
            float scrape = Mathf.Sin(t * 9f) * (1f - flat);
            if (slot.vicLUp != null && m.lHand != null)
            {
                Vector3 at = slot.vicLUp.position + front * (0.30f + 0.14f * scrape) - right * 0.22f;
                at.y = m.floor + 0.05f + 0.06f * Mathf.Max(0f, scrape);
                RetargetProxy.Solve(slot.vicLUp, slot.vicLLow, m.lHand, at, m.lHand.rotation, on);
                BendTo(slot.vicLUp, slot.vicLLow, m.lHand, -right + Vector3.up * 0.5f);
            }
            if (slot.vicRUp != null && m.rHand != null)
            {
                Vector3 neck = slot.vicNeck != null ? slot.vicNeck.position : slot.vicRUp.position;
                Vector3 clutch = neck + right * 0.13f + Vector3.up * 0.05f;
                Vector3 slack = slot.vicRUp.position + right * 0.28f - front * 0.12f; slack.y = m.floor + 0.05f;
                RetargetProxy.Solve(slot.vicRUp, slot.vicRLow, m.rHand, Vector3.Lerp(clutch, slack, flat), m.rHand.rotation, on);
                BendTo(slot.vicRUp, slot.vicRLow, m.rHand, right + Vector3.up * 0.6f);
            }
            VictimHands(slot, w, t, fight, n);
        }

        /// <summary>His rifle is knocked out of his hands: down and to the side, turning, and free of both men's bodies.</summary>
        private static void TossRifle(ActiveExecution slot)
        {
            var gun = slot.victim.DroppedWeapon;
            if (gun == null || !gun.TryGetComponent(out Rigidbody rb)) return;
            var box = gun.GetComponent<Collider>();
            if (box != null)
            {
                foreach (var c in slot.victim.GetComponentsInChildren<Collider>()) if (c != box) Physics.IgnoreCollision(box, c);
                if (slot.attacker != null) foreach (var c in slot.attacker.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, c);
            }
            bool prone = slot.def.preferredStance == VictimStanceKind.Prone;
            Quaternion A = slot.attackerBaseFacing;
            rb.linearVelocity = A * (prone ? new Vector3(-1.2f, 0f, 1.4f) : new Vector3(-1.5f, -2.2f, 0.5f));
            rb.angularVelocity = A * new Vector3(4f, 2f, 5f);
        }

        /// <summary>Through the attacker's eyes the man's hands do not come up against the lens.</summary>
        private static Vector3 OffLens(ActiveExecution slot, Vector3 at)
        {
            if (slot.attacker == null || !slot.attacker.IsViewedFirstPerson || slot.attacker.EyeTransform == null) return at;
            Vector3 eye = slot.attacker.EyeTransform.position + slot.lastCamWorld, ahead = slot.attackerBaseFacing * Vector3.forward;
            float depth = Vector3.Dot(at - eye, ahead);
            if (depth < 0.5f) at += ahead * (0.5f - depth);
            at.y = Mathf.Min(at.y, eye.y - 0.32f);
            return at;
        }

        /// <summary>His fingers are never still and never the grip of his gun: spread wide as a blade goes in, then clawing, at the end slack.</summary>
        private static void VictimHands(ActiveExecution slot, LR2ExecutionMoves.Way w, float t, float fight, float n)
        {
            var anim = slot.victim.Animator;
            if (anim == null) return;
            float shock = 0f;
            for (int k = 0; k < w.strokes.Length; k++)
            {
                float a = t - w.strokes[k].enter;
                if (a >= 0f) shock = Mathf.Max(shock, Mathf.Exp(-a * 4.5f));
            }
            float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f));
            float slack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.letGo + 0.2f) / 0.3f));
            for (int side = 0; side < 2; side++)
            {
                float curl = 0.5f + 0.42f * Shake(t * 3.4f, n + 21f + side * 4f) * fight;
                curl = Mathf.Lerp(curl, 0.02f, shock);
                curl = Mathf.Lerp(curl, 0.34f, slack);
                var hand = LR2Bones.Get(anim, side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (hand == null) continue;
                // the wrist gives: bent back with the blow, loose at the end
                hand.rotation = Quaternion.AngleAxis(on * (-28f * shock + 22f * slack + 14f * fight * Shake(t * 4.6f, n + 31f + side)), hand.position == Vector3.zero ? Vector3.right : slot.attackerBaseFacing * Vector3.right) * hand.rotation;
                SetFingers(side == 0 ? LeftFingers : RightFingers, b => LR2Bones.Get(anim, b), hand, side == 0, Mathf.Clamp01(curl), on, shock, null);
            }
        }

        /// <summary>Turns the bend of a limb (elbow, knee) towards <paramref name="pole"/>; the end keeps its place and turn.</summary>
        private static void BendTo(Transform up, Transform mid, Transform end, Vector3 pole)
        {
            if (up == null || mid == null || end == null) return;
            Vector3 axis = end.position - up.position;
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            Vector3 now = Vector3.ProjectOnPlane(mid.position - up.position, axis), want = Vector3.ProjectOnPlane(pole, axis);
            if (now.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
            Quaternion keep = end.rotation;
            up.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, axis), axis) * up.rotation;
            end.rotation = keep;
        }

        // ------------------------------------------------------------------ the attacker
        private static void MoveAttacker(ActiveExecution slot, float dt)
        {
            var mir = slot.atkMirror;
            var m = MotionOf(slot);
            if (mir == null || m == null) return;
            Transform hips = mir.VisualHips, spine = mir.GetVisualBone(HumanBodyBones.Spine), chest = mir.GetVisualBone(HumanBodyBones.Chest);
            Transform upper = mir.GetVisualBone(HumanBodyBones.UpperChest), neck = mir.GetVisualBone(HumanBodyBones.Neck), head = mir.GetVisualBone(HumanBodyBones.Head);
            Transform lUp = mir.VisualLeftUpperArm, lLow = mir.VisualLeftLowerArm, lHand = mir.VisualLeftHand;
            Transform rUp = mir.VisualRightUpperArm, rLow = mir.VisualRightLowerArm, rHand = mir.VisualRightHand;
            if (lUp == null || lLow == null || lHand == null || rUp == null || rLow == null || rHand == null) return;
            Transform lt = mir.GetVisualBone(HumanBodyBones.LeftUpperLeg), ls = mir.GetVisualBone(HumanBodyBones.LeftLowerLeg), lf = mir.GetVisualBone(HumanBodyBones.LeftFoot);
            Transform rt = mir.GetVisualBone(HumanBodyBones.RightUpperLeg), rs = mir.GetVisualBone(HumanBodyBones.RightLowerLeg), rf = mir.GetVisualBone(HumanBodyBones.RightFoot);

            slot.atkHeldCount = 0;
            HoldBone(slot, hips); HoldBone(slot, spine); HoldBone(slot, chest); HoldBone(slot, upper); HoldBone(slot, neck); HoldBone(slot, head);
            HoldBone(slot, lUp.parent); HoldBone(slot, rUp.parent);
            HoldBone(slot, lUp); HoldBone(slot, lLow); HoldBone(slot, lHand); HoldBone(slot, rUp); HoldBone(slot, rLow); HoldBone(slot, rHand);
            HoldBone(slot, lt); HoldBone(slot, ls); HoldBone(slot, lf); HoldBone(slot, rt); HoldBone(slot, rs); HoldBone(slot, rf);

            var w = LR2ExecutionMoves.Get(slot.def.id);
            float t = slot.elapsed, over = slot.def.duration;
            Quaternion A = slot.attackerBaseFacing;
            bool eyes = slot.attacker.IsViewedFirstPerson;
            Vector3 body = w.body.At(t), trunk = w.trunk.At(t);
            float low = Mathf.Clamp01(1f - m.tall) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.2f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((over - t) / 0.3f));
            body.y -= 0.38f * low;
            Vector3 lfAt = lf != null ? lf.position : Vector3.zero, rfAt = rf != null ? rf.position : Vector3.zero;
            Quaternion lfTurn = lf != null ? lf.rotation : Quaternion.identity, rfTurn = rf != null ? rf.rotation : Quaternion.identity;

            // through the eyes the shoulders are placed after the trunk has its turn (SquareShoulders)
            if (!eyes && hips != null) hips.position += A * body;
            Quaternion bow = Quaternion.Slerp(Quaternion.identity, TurnInFrame(A, eyes ? new Vector3(0f, trunk.y * 0.35f, 0f) : trunk), 1f);
            int chain = (spine != null ? 1 : 0) + (chest != null && chest != spine ? 1 : 0) + (upper != null && upper != chest ? 1 : 0);
            if (chain > 0)
            {
                Quaternion part = Quaternion.Slerp(Quaternion.identity, bow, 1f / chain);
                if (spine != null) spine.rotation = part * spine.rotation;
                if (chest != null && chest != spine) chest.rotation = part * chest.rotation;
                if (upper != null && upper != chest) upper.rotation = part * upper.rotation;
            }
            if (!eyes && lt != null && ls != null && lf != null && rt != null && rs != null && rf != null)
            {
                // he steps in with the left foot and stands wide; the feet do not slide with the hips
                Vector3 stride = A * w.stride.At(t);
                RetargetProxy.Solve(lt, ls, lf, lfAt + stride, lfTurn, 1f); BendTo(lt, ls, lf, A * new Vector3(-0.25f, 0f, 1f));
                RetargetProxy.Solve(rt, rs, rf, rfAt - stride * 0.35f, rfTurn, 1f); BendTo(rt, rs, rf, A * new Vector3(0.25f, 0f, 1f));
            }

            var lensCam = eyes ? slot.attacker.ViewCamera : null;
            if (lensCam != null && spine != null && m.lLaid && m.rLaid)
            {
                float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.11f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((over - t) / 0.3f));
                m.shortBy = SquareShoulders(lensCam.transform.position, lensCam.transform.rotation, spine, lUp, lLow, lHand, rUp, rLow, rHand, m.lAt, m.rAt, on);
            }

            float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.11f)), blendOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (over - 0.30f)) / 0.30f));
            float hold = Mathf.Min(blendIn, blendOut);
            BladeHand(slot, m, w, A, t, hold, rUp, rLow, rHand, eyes);
            GripHand(slot, w, A, t, hold, lUp, lLow, lHand, eyes);
            slot.atkDirty = true;
            if (lensCam == null || !slot.attacker.KnifeGoesBack) return;
            // his gun comes back after this: both arms go down out of the picture with the knife, instead of coming up to hold it
            float away = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (over - 0.30f)) / 0.24f));
            if (away <= 0f) return;
            Vector3 down = lensCam.transform.rotation * new Vector3(0f, -0.55f, -0.05f) * away;
            lUp.position += down;
            rUp.position += down;
            if (slot.atkKnifeSaved && slot.atkKnife != null) slot.atkKnife.SetPositionAndRotation(rHand.position, rHand.rotation);
        }

        private static Transform VictimBone(ActiveExecution slot, LR2ExecutionMoves.Part part)
        {
            HumanBodyBones b = part switch
            {
                LR2ExecutionMoves.Part.Head => HumanBodyBones.Head,
                LR2ExecutionMoves.Part.Neck => HumanBodyBones.Neck,
                LR2ExecutionMoves.Part.Belly => HumanBodyBones.Spine,
                _ => HumanBodyBones.Chest,
            };
            Transform v = slot.vicMirror != null ? slot.vicMirror.GetVisualBone(b) : null;
            if (v != null) return v;
            return part switch { LR2ExecutionMoves.Part.Head => slot.vicHead, LR2ExecutionMoves.Part.Neck => slot.vicNeck ?? slot.vicHead, LR2ExecutionMoves.Part.Belly => slot.vicSpine, _ => slot.vicChest ?? slot.vicSpine };
        }

        private static float BladeLength(LR2Melee knife, Transform hand)
        {
            float most = 0.18f;
            foreach (var r in knife.GetComponentsInChildren<MeshFilter>())
            {
                if (r.sharedMesh == null) continue;
                Bounds b = r.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 p = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) * 2 - 1, (c >> 1 & 1) * 2 - 1, (c >> 2 & 1) * 2 - 1));
                    most = Mathf.Max(most, knife.transform.InverseTransformPoint(r.transform.TransformPoint(p)).y);
                }
            }
            return Mathf.Clamp(most, 0.18f, 0.32f);
        }

        private static readonly bool s_lowDraw = !LR2RunFlags.HasFlag("-lr2NoLowDraw");

        private static void BladeHand(ActiveExecution slot, MotionState m, LR2ExecutionMoves.Way w, Quaternion A, float t, float hold,
                                      Transform rUp, Transform rLow, Transform rHand, bool eyes)
        {
            var knife = slot.attacker.ActiveItem as LR2Melee;
            if (m.blade <= 0f && knife != null) m.blade = BladeLength(knife, rHand);
            float blade = m.blade > 0f ? m.blade : 0.24f;
            // which blow: the last one that has begun, passing from one to the next between them
            int k = 0;
            while (k + 1 < w.strokes.Length && t >= w.strokes[k + 1].from) k++;
            var s = w.strokes[k];
            Vector3 dir = A * s.dir.normalized;
            var bone = VictimBone(slot, s.part);
            if (bone == null) return;
            Vector3 mark = bone.position + A * s.at;
            if (t >= s.enter && t < s.leave + 0.10f)
            {
                if (m.stuckStroke != k) { m.stuckStroke = k; m.stuckBone = bone; m.stuckLocal = bone.InverseTransformPoint(mark); }
                mark = Vector3.Lerp(m.stuckBone.TransformPoint(m.stuckLocal), mark, Mathf.Clamp01((t - s.leave) / 0.10f));       // it sticks in him and goes with him, and comes free without a jump
            }
            // distance of the point from the skin: drawn back, thrown in, held, torn out
            float off;
            if (t < s.enter)
            {
                float u = Mathf.InverseLerp(s.from, s.enter, t);
                float back = Mathf.Sin(Mathf.Clamp01(u / 0.62f) * Mathf.PI * 0.5f), go = Mathf.Clamp01((u - 0.62f) / 0.38f);
                off = Mathf.Lerp(Mathf.Lerp(0.14f, s.draw, back), 0f, go * go);
            }
            else if (t < s.leave)
            {
                float u = Mathf.Clamp01((t - s.enter) / 0.055f), grind = Mathf.Sin((t - s.enter) * 31f) * 0.006f * Mathf.Clamp01((t - s.enter) / 0.1f);
                off = -s.depth * (1f - (1f - u) * (1f - u)) + grind;
            }
            else
            {
                float u = Mathf.Clamp01((t - s.leave) / 0.14f);
                off = Mathf.Lerp(-s.depth, s.draw * 0.8f, u * u * (3f - 2f * u));
            }
            Vector3 tip = mark - dir * off + A * s.wide * 0.6f * Mathf.Clamp01(Mathf.Abs(Mathf.Max(0f, off)) / Mathf.Max(0.05f, s.draw));
            float roll = s.roll + s.twist * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.enter + 0.07f, s.leave - 0.03f, t));
            if (k > 0)
            {
                // from the blow before into this one without a jump
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s.from) / 0.10f));
                if (u < 1f)
                {
                    var o = w.strokes[k - 1];
                    var ob = VictimBone(slot, o.part);
                    if (ob != null)
                    {
                        Vector3 od = A * o.dir.normalized;
                        // where the blow before is right now: its blade may still be on the way out
                        float pu = Mathf.Clamp01((t - o.leave) / 0.14f), po = Mathf.Lerp(-o.depth, o.draw * 0.8f, pu * pu * (3f - 2f * pu));
                        Vector3 pm = ob.position + A * o.at;
                        if (m.stuckStroke == k - 1 && m.stuckBone != null) pm = Vector3.Lerp(m.stuckBone.TransformPoint(m.stuckLocal), pm, Mathf.Clamp01((t - o.leave) / 0.10f));
                        Vector3 before = pm - od * po + A * o.wide * Mathf.Clamp01(Mathf.Max(0f, po) / Mathf.Max(0.05f, o.draw));
                        tip = Vector3.Lerp(before, tip, u);
                        dir = Vector3.Slerp(od, dir, u).normalized; roll = Mathf.Lerp(o.roll + o.twist, roll, u);
                    }
                }
            }
            Vector3 at = tip - dir * blade;
            Vector3 under = Vector3.ProjectOnPlane(A * new Vector3(0.18f, -0.35f, 0.35f), dir);
            if (under.sqrMagnitude < 1e-5f) under = A * Vector3.forward;
            Quaternion turn = Quaternion.AngleAxis(roll, dir) * Quaternion.LookRotation(under.normalized, dir);
            at += FollowThrough(w, A, t, 0.045f);
            if (eyes && s_lowDraw && off > 0f && slot.attacker.ViewCamera != null)
            {
                // drawn back for a blow from above, the fist went over his own head and the sleeve stood across a third of the picture: seen through
                // his eyes it is drawn back to the upper right of the picture, blade and fist in sight. The blow lands where and when it did
                var view = slot.attacker.ViewCamera.transform;
                Vector3 p = view.InverseTransformPoint(at);
                p.z = Mathf.Max(p.z, 0.42f);
                p.y = Mathf.Min(p.y, 0.24f * p.z);
                p.x = Mathf.Max(p.x, 0.30f * p.z);
                at = Vector3.Lerp(at, view.TransformPoint(p), Mathf.SmoothStep(0f, 1f, off / 0.16f));
            }
            float home = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.strokes[w.strokes.Length - 1].leave - 0.14f) / 0.26f));
            var lensNow = eyes ? slot.attacker.ViewCamera : null;
            // seen through his eyes the red blade stays low in the picture while the man goes down
            at = Vector3.Lerp(at, lensNow != null ? lensNow.transform.TransformPoint(new Vector3(0.23f, -0.23f, 0.38f)) : rUp.position + A * new Vector3(0.08f, -0.40f, 0.06f), home);
            at = Vector3.Lerp(rHand.position, at, hold);
            turn = Quaternion.Slerp(rHand.rotation, turn, hold);
            var lens = eyes ? slot.attacker.ViewCamera : null;
            m.rAt = at; m.rLaid = true;
            if (lens != null) LayArm(lens.transform.rotation, true, rUp, rLow, rHand, at, turn);
            else
            {
                Reach(rUp, rLow, rHand, at, turn, 0.07f);
                BendTo(rUp, rLow, rHand, A * new Vector3(0.75f, -0.75f, -0.15f));
            }
            if (knife == null) return;
            slot.atkKnife = knife.transform;
            knife.transform.GetLocalPositionAndRotation(out slot.atkKnifeLocalPos, out slot.atkKnifeLocalRot);
            slot.atkKnifeSaved = true;
            knife.transform.SetPositionAndRotation(rHand.position, rHand.rotation);
        }

        private static void GripHand(ActiveExecution slot, LR2ExecutionMoves.Way w, Quaternion A, float t, float hold, Transform lUp, Transform lLow, Transform lHand, bool eyes)
        {
            float grab = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, slot.def.grabAt))) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.letGo) / 0.16f)));
            float shove = Mathf.Clamp01((t - w.letGo) / 0.10f) * (1f - Mathf.Clamp01((t - w.letGo - 0.14f) / 0.22f));
            var bone = VictimBone(slot, w.grip);
            if (bone == null) return;
            Vector3 fingers = A * w.gripFingers.normalized, palm = A * w.gripPalm.normalized;
            Vector3 at = bone.position + A * w.gripAt - fingers * 0.075f - palm * 0.02f;     // the place is meant for the palm, the bone is the wrist
            Vector3 rest = lUp.position + A * new Vector3(-0.02f, -0.30f, 0.30f);        // open hand low and near when it holds nothing
            Vector3 want = Vector3.Lerp(rest, at, grab) + A * w.shove * shove;
            want += FollowThrough(w, A, t, 0.022f);
            Quaternion turn = HandTurn(slot, lHand, fingers, palm);
            // let go: the hand comes down to the hip, half closed, and does not stay held out at the falling man
            float back = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - w.letGo - 0.12f) / 0.18f));
            var view = eyes ? slot.attacker.ViewCamera : null;
            want = Vector3.Lerp(want, view != null ? view.transform.TransformPoint(new Vector3(-0.25f, -0.40f, 0.25f)) : lUp.position + A * new Vector3(-0.08f, -0.42f, 0.12f), back);
            want = Vector3.Lerp(lHand.position, want, hold);
            turn = Quaternion.Slerp(lHand.rotation, turn, hold);
            var lens = eyes ? slot.attacker.ViewCamera : null;
            var ms = MotionOf(slot);
            ms.lAt = want; ms.lLaid = true;
            if (lens != null) LayArm(lens.transform.rotation, false, lUp, lLow, lHand, want, turn);
            else
            {
                Reach(lUp, lLow, lHand, want, turn, 0.07f);
                BendTo(lUp, lLow, lHand, A * w.gripElbow);
            }
            Fingers(slot, lHand, Mathf.Clamp01(Mathf.Lerp(0.30f, w.gripCurl, grab) * (1f - 0.6f * shove) * (1f - back) + 0.5f * back + 0.11f * Shake(t * 5.5f, slot.seed % 83) * w.fight.At(t).x), hold);
            if (grab > 0.95f) LastAnchorError = Vector3.Distance(lHand.position, at);
        }

        /// <summary>Two-bone reach; the shoulder gives way by up to <paramref name="give"/> metres when the arm is too short.</summary>
        private static void Reach(Transform up, Transform low, Transform hand, Vector3 at, Quaternion turn, float give)
        {
            float arm = (Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position)) * 0.975f;
            Vector3 d = at - up.position;
            float far = d.magnitude;
            if (far > arm && far > 1e-4f) up.position += d / far * Mathf.Min(far - arm, give);
            RetargetProxy.Solve(up, low, hand, at, turn, 1f);
        }

        private static readonly HumanBodyBones[] LeftFingers =
        {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
        };

        private static bool HandAxes(ActiveExecution slot, Transform hand, out Vector3 along, out Vector3 palm)
        {
            along = palm = Vector3.zero;
            var i = slot.atkMirror.GetVisualBone(HumanBodyBones.LeftIndexProximal);
            var mid = slot.atkMirror.GetVisualBone(HumanBodyBones.LeftMiddleProximal);
            var l = slot.atkMirror.GetVisualBone(HumanBodyBones.LeftLittleProximal);
            if (i == null || mid == null || l == null) return false;
            along = (mid.position - hand.position).normalized;
            palm = -Vector3.Cross(along, i.position - l.position).normalized;       // left hand
            return palm.sqrMagnitude > 0.5f;
        }

        private static Quaternion HandTurn(ActiveExecution slot, Transform hand, Vector3 fingers, Vector3 palm)
        {
            if (!HandAxes(slot, hand, out Vector3 along, out Vector3 down)) return hand.rotation;
            palm = Vector3.ProjectOnPlane(palm, fingers).normalized;
            return Quaternion.LookRotation(fingers, -palm) * Quaternion.Inverse(Quaternion.LookRotation(along, -down)) * hand.rotation;
        }

        private static readonly HumanBodyBones[] RightFingers =
        {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
        };

        /// <summary>The fingers of the left hand closed by <paramref name="curl"/> (0 flat, 1 fist), whatever pose they had.</summary>
        private static void Fingers(ActiveExecution slot, Transform hand, float curl, float weight)
        {
            if (weight < 0.01f) return;
            SetFingers(LeftFingers, slot.atkMirror.GetVisualBone, hand, true, curl, weight, 0f, b => HoldBone(slot, b));
        }

        /// <summary>The same for a soldier who only holds the knife (LR2BodyLife.Knife).</summary>
        internal static void CloseLeft(System.Func<HumanBodyBones, Transform> get, Transform hand, float curl, float weight, float spread, System.Action<Transform> keep) =>
            SetFingers(LeftFingers, get, hand, true, curl, weight, spread, keep);

        internal static void BendArm(Transform up, Transform mid, Transform end, Vector3 pole) => BendTo(up, mid, end, pole);

        private static void SetFingers(HumanBodyBones[] ids, System.Func<HumanBodyBones, Transform> get, Transform hand, bool left, float curl, float weight, float spread, System.Action<Transform> keep)
        {
            var index = get(ids[0]); var middle = get(ids[3]); var little = get(ids[9]);
            if (index == null || middle == null || little == null) return;
            Vector3 along = (middle.position - hand.position).normalized, side = (index.position - little.position).normalized;
            Vector3 palm = Vector3.Cross(along, side).normalized * (left ? -1f : 1f);
            if (palm.sqrMagnitude < 0.5f) return;
            for (int f = 0; f < 5; f++)
            {
                float sum = 0f;
                for (int j = 0; j < 3; j++)
                {
                    var b = get(ids[f * 3 + j]);
                    if (b == null || b.childCount == 0) break;
                    keep?.Invoke(b);
                    var next = j < 2 ? get(ids[f * 3 + j + 1]) : b.GetChild(0);
                    if (next == null) break;
                    Vector3 now = next.position - b.position, want;
                    if (now.sqrMagnitude < 1e-8f) break;
                    if (f == 4) want = Vector3.Slerp((along * 0.6f + side * 0.8f).normalized, (along * 0.5f + palm * 0.85f).normalized, curl * (0.55f + 0.25f * j));
                    else
                    {
                        // each finger a little differently, so that a hand is never a comb
                        sum += ((j == 0 ? 58f : j == 1 ? 78f : 46f) * curl * (0.8f + 0.13f * f) + (j == 0 ? (f - 1.5f) * 3f : 0f));
                        want = Quaternion.AngleAxis(sum, Vector3.Cross(along, palm)) * Vector3.Slerp(along, side, (1.5f - f) * 0.16f * spread).normalized;
                    }
                    b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, want), weight) * b.rotation;
                }
            }
        }

        private static Vector3 FollowThrough(LR2ExecutionMoves.Way w, Quaternion A, float t, float far)
        {
            Vector3 sum = Vector3.zero;
            for (int k = 0; k < w.strokes.Length; k++)
            {
                float a = t - w.strokes[k].enter, b = t - w.strokes[k].leave;
                if (a >= 0f && a < 0.4f) sum += A * w.strokes[k].dir.normalized * (far * Mathf.Exp(-a * 11f) * Mathf.Sin(a * 38f));
                if (b >= 0f && b < 0.4f) sum += (A * -w.strokes[k].dir.normalized + Vector3.down * 0.5f) * (far * 1.4f * Mathf.Exp(-b * 10f) * Mathf.Sin(b * 24f));
            }
            return sum;
        }

        private static float ArmLength(Transform up, Transform low, Transform hand) => Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position);

        /// <summary>The attacker's chest under and behind the lens, square to it, as it stands when he holds a rifle: no arm bone is moved
        /// or scaled, so the sleeves keep their shape. Hands out of reach lean the chest in; what is still short is returned, and the
        /// eye goes that much nearer (MoveEye).</summary>
        internal static float SquareShoulders(Vector3 lens, Quaternion look, Transform body, Transform lUp, Transform lLow, Transform lHand,
                                              Transform rUp, Transform rLow, Transform rHand, Vector3 lAt, Vector3 rAt, float weight)
        {
            if (weight <= 0f || body == null) return 0f;
            body.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(rUp.position - lUp.position, look * Vector3.right), weight) * body.rotation;
            Vector3 mid = lens + look * new Vector3(0f, -0.35f, -0.09f), half = look * Vector3.right * (Vector3.Distance(lUp.position, rUp.position) * 0.5f);
            Vector3 ahead = look * Vector3.forward;
            float Over(Vector3 shoulder, Vector3 at, float arm) => Vector3.Distance(shoulder, at) - arm * 0.86f;
            float l = ArmLength(lUp, lLow, lHand), r = ArmLength(rUp, rLow, rHand);
            float over = Mathf.Max(0f, Mathf.Max(Over(mid - half, lAt, l), Over(mid + half, rAt, r)));
            float lean = Mathf.Min(over, 0.13f);
            body.position += (mid + ahead * lean - (lUp.position + rUp.position) * 0.5f) * weight;
            return over - lean;
        }

        /// <summary>An arm seen through the eyes: the elbow bent, low and out, so that the forearm comes in from a lower corner.</summary>
        internal static void LayArm(Quaternion look, bool right, Transform up, Transform low, Transform hand, Vector3 at, Quaternion turn)
        {
            RetargetProxy.Solve(up, low, hand, at, turn, 1f);
            BendTo(up, low, hand, look * new Vector3(right ? 0.75f : -0.75f, -0.65f, -0.1f));
        }

        // ------------------------------------------------------------------ the eye
        private static SoldierController s_easeOf; private static Vector3 s_easeMove, s_easeTurn; private static float s_easeAt = -9f;

        /// <summary>Before the camera is placed: how far the eye goes with him and where it looks.</summary>
        private static void MoveEye(ActiveExecution slot, float dt)
        {
            var m = MotionOf(slot);
            if (m == null) return;
            var w = LR2ExecutionMoves.Get(slot.def.id);
            float t = slot.elapsed, over = slot.def.duration;
            float inOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.16f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((over - t) / 0.34f));
            Vector3 move = w.eye.At(t), extra = w.eyeTurn.At(t);
            move.y -= 0.2f * Mathf.Clamp01(1f - m.tall) * inOut;
            if (move.z > 0f) move.z *= 0.3f;
            move.x *= 0.6f;
            move += m.tall < 0.4f ? new Vector3(0f, 0.08f, 0.10f) * inOut : new Vector3(0f, 0.13f, -0.08f * m.back) * inOut;     // over a lying man he leans out
            // he goes as near as his arms need
            m.reach = Mathf.Lerp(m.reach, Mathf.Clamp(m.reach + m.shortBy, 0f, 0.15f), 1f - Mathf.Exp(-dt * 14f));
            if (m.shortBy < 0.005f) m.reach = Mathf.MoveTowards(m.reach, 0f, dt * 0.25f);
            move.z += m.reach * inOut;
            // and at each blow he looks round the man, on the side the blade comes from, so that it is seen going in
            float round = 0f;
            for (int k = 0; k < w.strokes.Length; k++)
            {
                var s = w.strokes[k];
                float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s.enter + 0.28f) / 0.2f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s.leave) / 0.22f)));
                round = Mathf.Lerp(round, s.dir.x < 0f ? 1f : -1f, on);
            }
            move += new Vector3(0.17f * round, 0.07f * Mathf.Abs(round), 0f) * inOut;

            // it looks at the man, not past him: the neck while he stands, his chest when he falls
            Transform eye = slot.attacker.EyeTransform;
            Vector3 from = (eye != null ? eye.position : slot.attacker.AimOrigin) + slot.attackerBaseFacing * move;
            Vector3 to = slot.vicNeck != null ? slot.vicNeck.position : slot.victim.transform.position + Vector3.up * 1.4f;
            if (slot.vicChest != null) to = Vector3.Lerp(to, slot.vicChest.position, 0.35f);
            float see = 0f;
            for (int k = 0; k < w.strokes.Length; k++)
            {   // before and while the blade goes in he looks at the place
                var s = w.strokes[k];
                float on = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s.enter + 0.24f) / 0.16f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s.leave - 0.02f) / 0.16f)));
                var b = VictimBone(slot, s.part);
                if (b == null || on <= 0f) continue;
                to = Vector3.Lerp(to, b.position + slot.attackerBaseFacing * s.at, 0.6f * on);
                see = Mathf.Max(see, on);
            }
            if (m.rLaid) to = Vector3.Lerp(to, m.rAt, 0.62f * see);
            Vector3 d = Quaternion.Inverse(Quaternion.Euler(0f, slot.attacker.Yaw, 0f)) * (to - from);
            float yaw = Mathf.Clamp(Mathf.Atan2(d.x, Mathf.Max(0.12f, d.z)) * Mathf.Rad2Deg, -30f, 30f);
            float pitch = Mathf.Clamp(Mathf.Atan2(-d.y, Mathf.Max(0.12f, new Vector2(d.x, d.z).magnitude)) * Mathf.Rad2Deg, -12f, 52f);
            float share = Mathf.Max(Mathf.Max(w.follow.At(t).x, 0.8f), 0.9f * see) * inOut;
            Vector3 look = new Vector3((pitch - Mathf.Clamp(slot.attacker.Pitch, -40f, 40f)) * share, yaw * share, 0f);
            float ease = 1f - Mathf.Exp(-dt * 11f);
            m.look = m.lookSet ? Vector3.Lerp(m.look, look, ease) : Vector3.zero;
            m.lookSet = true;

            // blows, the grab and the throw go through the head; the struggle shakes it
            Vector3 jar = Vector3.zero, push = Vector3.zero;
            void Blow(float at, float hard, float side)
            {
                float a = t - at;
                if (a < 0f || a > 0.7f) return;
                float e = Mathf.Exp(-a * 10f), s = Mathf.Sin(a * 46f);
                jar += new Vector3(3.6f * s, 1.7f * side * s, 3.0f * side * Mathf.Sin(a * 37f)) * (e * hard);
                push += new Vector3(0.006f * side * s, -0.012f * s, 0.030f * Mathf.Sin(a * 30f)) * (e * hard);
            }
            Blow(slot.def.grabAt, 0.8f, -1f);
            for (int k = 0; k < w.strokes.Length; k++) { Blow(w.strokes[k].enter, 1f + 0.25f * k, 1f); Blow(w.strokes[k].leave, 0.55f, -1f); }
            Blow(w.letGo, 0.7f, 1f);
            float fight = w.fight.At(t).x, n = slot.seed % 89;
            jar += new Vector3(Shake(t * 4.1f, n), Shake(t * 3.7f, n + 3f), 0.8f * Shake(t * 3.3f, n + 6f)) * (1.8f * fight);
            push += new Vector3(Shake(t * 3.4f, n + 9f), Shake(t * 4.4f, n + 12f), 0f) * (0.012f * fight);

            slot.lastCamMove = Vector3.ClampMagnitude(move + push * inOut, 0.75f);
            if (eye != null)
            {   // not into a wall or a crate
                Vector3 go = Quaternion.Euler(0f, slot.attacker.Yaw, 0f) * slot.lastCamMove;
                float len = go.magnitude;
                if (len > 0.02f && Physics.SphereCast(eye.position, 0.12f, go / len, out var hit, len, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    slot.lastCamMove *= Mathf.Clamp01(hit.distance / len);
            }
            slot.lastCamTurn = m.look + (extra + jar) * inOut;
            slot.lastCamWorld = Quaternion.Euler(0f, slot.attacker.Yaw, 0f) * slot.lastCamMove;
            slot.hasCamOffset = true;
            s_easeOf = slot.attacker; s_easeMove = slot.lastCamMove; s_easeTurn = slot.lastCamTurn; s_easeAt = Time.time;
        }

        /// <summary>What is still owed of the camera's way back after a scene was broken off: rounds leave from where the eye belongs.</summary>
        public static Vector3 EyeOwed(SoldierController sc) => EaseBack(sc, out Vector3 move, out _) ? -(Quaternion.Euler(0f, sc.Yaw, 0f) * move) : Vector3.zero;

        /// <summary>Broken off in the middle: the eye goes back to its place in a quarter of a second, not in one frame.</summary>
        private static bool EaseBack(SoldierController sc, out Vector3 move, out Vector3 turn)
        {
            float a = Time.time - s_easeAt;
            if (s_oldWay || sc != s_easeOf || a > 0.26f || sc.IsDead) { move = turn = Vector3.zero; return false; }
            float k = 1f - Mathf.SmoothStep(0f, 1f, a / 0.26f);
            move = s_easeMove * k; turn = s_easeTurn * k;
            return true;
        }
    }
}
