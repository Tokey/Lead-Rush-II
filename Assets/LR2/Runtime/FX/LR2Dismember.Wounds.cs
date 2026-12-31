using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-31 (owner: "when players are shot, blood areas need to show up in the cloths too, specially on heavy damage, if hit multiple
    /// times in one place, dismemberment should happen (if they run out of health). Blood spots should decrease (but still be there) when
    /// fully healed"): every hit that costs health soaks into the cloth at the real place (rounds, blades, splinters of a blast), grows and
    /// runs down, and dries and shrinks as the health comes back. The host also remembers where a man was hit: a part hit again and again
    /// comes off when he dies of a round (<see cref="WoundCuts"/>). Only drawn: damage, hit boxes, timing and bots know nothing of it.
    /// Stains off: <c>-lr2NoWoundStains</c> and with GORE on OFF. <c>-lr2WoundLog</c> says what it does and costs.
    /// </summary>
    public static partial class LR2Dismember
    {
        public const string NoWoundStainsFlag = "-lr2NoWoundStains";
        private const float MergeDistance = 0.08f, StainRange = 45f, MostReach = 0.18f;
        private const int Places = 6, PlaceLeftArm = 0, PlaceRightArm = 1, PlaceLeftLeg = 2, PlaceRightLeg = 3, PlaceHead = 4, PlaceTrunk = 5;
        private const int Segments = 14;

        private static bool? s_stainsOff, s_woundLogOn;
        private static bool WoundLog => s_woundLogOn ??= LR2RunFlags.HasFlag("-lr2WoundLog");
        /// <summary>Stains from hits are wanted on this PC.</summary>
        public static bool WoundStains => !(s_stainsOff ??= LR2RunFlags.HasFlag(NoWoundStainsFlag)) && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && LR2Settings.Gore > 0 && SoakMaterial() != null;

        private static readonly List<SoldierWounds> s_wounded = new List<SoldierWounds>(16);
        private static Mesh s_posedCloth;
        private static readonly List<Vector3> s_posedPoints = new List<Vector3>(32768);
        private static int s_woundTurn;
        private static readonly System.Diagnostics.Stopwatch s_woundClock = new System.Diagnostics.Stopwatch();

        private static void ResetWoundStatics() { s_wounded.Clear(); s_posedCloth = null; s_clothWarm = false; s_stainsOff = s_woundLogOn = null; }

        // ------------------------------------------------------------------ what the game tells

        /// <summary>Where a hit lies on the man as he stands now.</summary>
        public static Vector3 ClothPoint(SoldierController soldier, in DamageInfo info) =>
            info.cloth != Vector3.zero || soldier == null ? info.cloth : LR2.Net.NetRewind.LivePoint(soldier.Combatant, info.point);

        /// <summary>A hit that the health took (on a client: the server's word of it).</summary>
        public static void NoteHit(SoldierController soldier, in DamageInfo info)
        {
            var type = info.type;
            if (type != DamageType.Bullet && type != DamageType.Melee && type != DamageType.Explosion) return;
            var health = soldier != null ? soldier.Health : null;
            if (health == null || info.amount <= 0f || info.point == Vector3.zero) return;
            // the memory of places is the host's alone (a headless server too); a client is told the cuts
            bool remember = type == DamageType.Bullet && DecisionEnabled && !Health.NetClient && health.Current > 0.001f;
            bool stain = WoundStains && !health.LastHitArmorOnly;
            if (!remember && !stain) return;
            var w = WoundsOf(soldier);
            if (w == null) return;
            Vector3 at = ClothPoint(soldier, info);
            if (remember) w.Remember(info, at);
            if (stain) w.Stain(at, info.direction, info.zone, info.clothAmount > 0f ? info.clothAmount : info.amount, type, health.Normalized);
            if (WoundLog) Debug.Log(FormattableString.Invariant($"[LR2] WOUND hit {soldier.name}: {type} {info.zone} {info.amount:0}, health {health.Normalized:0.00}, {(stain ? "stain" : "armour only")}, frame {Time.frameCount}"));
        }

        /// <summary>A hit of a recorded match (its HIT row); <paramref name="health"/> as the row's damage leaves it at most.</summary>
        public static void ReplayHit(SoldierController soldier, Vector3 point, Vector3 dir, HitZone zone, float damage, DamageType type, float age = 0f)
        {
            if (!WoundStains || soldier == null || soldier.Health == null || damage <= 0f) return;
            if (type != DamageType.Bullet && type != DamageType.Melee && type != DamageType.Explosion) return;
            var w = WoundsOf(soldier);
            if (w == null) return;
            w.age = age;
            w.Stain(point, dir, zone, damage, type, Mathf.Min(soldier.Health.Normalized, 1f - Mathf.Min(damage, 90f) / 100f));
            w.age = 0f;
        }

        /// <summary>Clean clothes and nothing remembered (a jump in a recorded match; a new life does it by itself).</summary>
        public static void ClearWounds(SoldierController soldier)
        {
            if (soldier != null && soldier.TryGetComponent<SoldierWounds>(out var w)) w.Clear();
        }

        private static SoldierWounds WoundsOf(SoldierController soldier)
        {
            if (!soldier.TryGetComponent<SoldierWounds>(out var w))
            {
                var root = VisualRootOf(soldier);
                if (root == null) return null;
                var rig = BuildRig(root);
                if (rig.hips == null) return null;
                w = soldier.gameObject.AddComponent<SoldierWounds>();
                w.Init(soldier, root, rig);
            }
            EnsureRunner();
            return w;
        }

        // ------------------------------------------------------------------ places on the body

        /// <summary>A piece of a limb or the trunk: from one joint to the next, how thick, which place, and where on the limb (0 top, 1 end).</summary>
        private static bool Segment(BoneRig rig, int i, out Transform bone, out Vector3 a, out Vector3 b, out float thick, out int place, out float from, out float to)
        {
            Transform top = null, end = null;
            thick = 0.1f; place = PlaceTrunk; from = to = 0f;
            switch (i)
            {
                case 0: top = rig.lUpperArm; end = rig.lLowerArm; thick = 0.06f; place = PlaceLeftArm; to = 0.5f; break;
                case 1: top = rig.lLowerArm; end = rig.lHand; thick = 0.045f; place = PlaceLeftArm; from = 0.5f; to = 1f; break;
                case 2: top = rig.lHand; thick = 0.045f; place = PlaceLeftArm; from = to = 1f; break;
                case 3: top = rig.rUpperArm; end = rig.rLowerArm; thick = 0.06f; place = PlaceRightArm; to = 0.5f; break;
                case 4: top = rig.rLowerArm; end = rig.rHand; thick = 0.045f; place = PlaceRightArm; from = 0.5f; to = 1f; break;
                case 5: top = rig.rHand; thick = 0.045f; place = PlaceRightArm; from = to = 1f; break;
                case 6: top = rig.lUpperLeg; end = rig.lLowerLeg; thick = 0.085f; place = PlaceLeftLeg; to = 0.5f; break;
                case 7: top = rig.lLowerLeg; end = rig.lFoot; thick = 0.065f; place = PlaceLeftLeg; from = 0.5f; to = 1f; break;
                case 8: top = rig.rUpperLeg; end = rig.rLowerLeg; thick = 0.085f; place = PlaceRightLeg; to = 0.5f; break;
                case 9: top = rig.rLowerLeg; end = rig.rFoot; thick = 0.065f; place = PlaceRightLeg; from = 0.5f; to = 1f; break;
                case 10: top = rig.head; thick = 0.11f; place = PlaceHead; break;
                case 11: top = rig.neck; end = rig.head; thick = 0.07f; place = PlaceHead; break;
                case 12: top = rig.chest; end = rig.neck != null ? rig.neck : rig.head; thick = 0.16f; break;
                case 13: top = rig.hips; end = rig.chest; thick = 0.17f; break;
            }
            bone = top;
            a = b = default;
            if (top == null) return false;
            a = top.position;
            if (end != null) b = end.position;
            // a hand and the head go on a little from their joint, the way the limb before them points
            else b = a + (top.parent != null ? (a - top.parent.position).normalized : Vector3.up) * (i == 10 ? 0.14f : 0.09f);
            return true;
        }

        private static bool ZoneHas(HitZone zone, int segment) => zone switch
        {
            HitZone.Head or HitZone.Neck => segment == 10 || segment == 11,
            HitZone.UpperTorso or HitZone.LowerTorso => segment >= 12,
            HitZone.Arm => segment <= 5,
            HitZone.Leg => segment >= 6 && segment <= 9,
            _ => true,
        };

        /// <summary>The piece of the body a hit at <paramref name="point"/> belongs to; the zone of the hit box keeps arms from the chest.</summary>
        private static bool Locate(BoneRig rig, Vector3 point, HitZone zone, out Transform bone, out int place, out float along, out int segment)
        {
            bone = null; place = PlaceTrunk; along = 0f; segment = 0;
            float best = float.MaxValue;
            for (int i = 0; i < Segments; i++)
            {
                if (!ZoneHas(zone, i) || !Segment(rig, i, out var top, out var a, out var b, out float thick, out int p, out float from, out float to)) continue;
                Vector3 ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
                float d = Vector3.Distance(point, a + ab * t) - thick;
                if (d < best) { best = d; bone = top; place = p; along = Mathf.Lerp(from, to, t); segment = i; }
            }
            return bone != null;
        }

        private static CutSite SiteFor(int place, float along)
        {
            bool left = place == PlaceLeftArm || place == PlaceLeftLeg;
            if (place == PlaceLeftLeg || place == PlaceRightLeg)
                return along < 0.25f ? (left ? CutSite.LeftHip : CutSite.RightHip) : (left ? CutSite.LeftKnee : CutSite.RightKnee);
            if (along < 0.25f) return left ? CutSite.LeftShoulder : CutSite.RightShoulder;
            if (along < 0.75f) return left ? CutSite.LeftElbow : CutSite.RightElbow;
            return left ? CutSite.LeftWrist : CutSite.RightWrist;
        }

        // ------------------------------------------------------------------ the limb rule (host, inside DecideForHost)

        private static ushort LimbBit(int place, float along) =>
            place == PlaceHead ? (ushort)(MaskHeadBurst | MaskHelmetOff) : Bit(SiteFor(place, along));

        /// <summary>
        /// What a round's kill takes off because of the hits before it. The place of the killing hit with 3 hits, or 2 and 60 damage: that
        /// part, for certain; 2 lighter ones: half the time. Another arm or leg with 3 hits: 7 in 10. The trunk from 5 hits: the waist,
        /// 35 in 100. Own dice from the same seed, so the older rules draw as before.
        /// </summary>
        private static ushort WoundCuts(SoldierController victim, in DamageInfo info, uint seed)
        {
            if (info.type != DamageType.Bullet || !victim.TryGetComponent<SoldierWounds>(out var w)) return 0;
            if (!Locate(w.rig, ClothPoint(victim, info), info.zone, out _, out int killed, out float at, out _)) return 0;
            float k = w.Weight();
            var dice = new Dice(Mix(seed, 0x57A1Du));
            float second = dice.Next01(), other = dice.Next01(), waist = dice.Next01();
            ushort mask = 0;
            if (killed != PlaceTrunk)
            {
                float n = w.hits[killed] * k + 1f, damage = w.damage[killed] * k + info.amount;
                if (n > 2.99f || (n > 1.99f && damage >= 60f) || (n > 1.99f && second < 0.5f))
                    mask |= LimbBit(killed, (w.along[killed] * k + at) / n);
            }
            int limb = -1;
            for (int p = PlaceLeftArm; p <= PlaceRightLeg; p++)
                if (p != killed && w.hits[p] * k > 2.99f && (limb < 0 || w.hits[p] > w.hits[limb])) limb = p;
            if (limb >= 0 && other < 0.7f) mask |= LimbBit(limb, w.along[limb] / w.hits[limb]);
            if (w.hits[PlaceTrunk] * k + (killed == PlaceTrunk ? 1f : 0f) > 4.99f && waist < 0.35f) mask |= Bit(CutSite.Waist);
            if (mask != 0 || WoundLog)
                Debug.Log(FormattableString.Invariant($"[LR2] WOUND rule {victim.name}: killed in place {killed}, weight {k:0.00}, hits {w.hits[0]:0.#}/{w.hits[1]:0.#}/{w.hits[2]:0.#}/{w.hits[3]:0.#}/{w.hits[4]:0.#}/{w.hits[5]:0.#} -> {mask:x}"));
            return mask;
        }

        /// <summary>Bakes a soldier's pose once, so the buffers of the search for the cloth at a hit are there before the first one.</summary>
        private static void WarmPose(SkinnedMeshRenderer smr)
        {
            if (s_posedCloth == null) s_posedCloth = new Mesh { name = "LR2 wound pose", hideFlags = HideFlags.HideAndDontSave };
            smr.BakeMesh(s_posedCloth, false);
            s_posedCloth.GetVertices(s_posedPoints);
        }

        private static bool s_clothWarm;

        /// <summary>The whole search for the cloth, run once when the first soldier of the game is made: done for the first time in a
        /// fight it cost over 10 ms (seen), though baking the pose was half a millisecond of it.</summary>
        private static void WarmCloth(SoldierController soldier)
        {
            if (s_clothWarm || !WoundStains) return;
            var w = WoundsOf(soldier);
            if (w == null) return;
            s_clothWarm = true;
            w.Warm();
        }

        // ------------------------------------------------------------------ one man's wounds

        /// <summary>A hit that waits for the next frame to find its place on the cloth (the hit frame has enough to do).</summary>
        private struct PendingHit { public Transform bone; public Vector3 local, dir; public float reach, health, age; public int frame, segment; }

        private sealed class SoldierWounds : MonoBehaviour
        {
            public SoldierController sc;
            public Transform root;
            public BoneRig rig;
            public uint seed;
            public float age;      // seconds ago, for a hit of a recorded match told after a jump
            public readonly float[] hits = new float[Places], damage = new float[Places], along = new float[Places];
            private readonly List<Wound> _wounds = new List<Wound>(MaxWounds);
            private readonly List<PendingHit> _pending = new List<PendingHit>(8);
            private SkinnedMeshRenderer[] _skins;
            private List<Vector3>[] _posed;          // the pose as baked a moment ago, for the other hits of a burst
            private float[] _posedAt;
            private SkinnedMeshRenderer _eye;
            private SoldierDismemberState _state;
            private SoakSet _set;
            private float _fade = 1f, _missAfter, _lastHit = -999f, _lastHealth = 1f, _nextBake, _seenAt = -99f, _nextTry;
            private bool _dirty;

            public List<Wound> Wounds => _wounds;

            public void Init(SoldierController soldier, Transform visual, BoneRig bones)
            {
                sc = soldier; root = visual; rig = bones;
                seed = HashText(soldier.name) & 0xFFFFu;
                if (sc.Health != null) sc.Health.Revived += Clear;
                s_wounded.Add(this);
            }

            private void OnDestroy()
            {
                if (sc != null && sc.Health != null) sc.Health.Revived -= Clear;
                s_wounded.Remove(this);
            }

            public void Warm()
            {
                if (rig.chest == null) return;
                if (Locate(rig, rig.chest.position, HitZone.UpperTorso, out _, out _, out _, out int segment))
                    OnCloth(segment, rig.chest.position, sc.transform.forward);
                if (_posedAt != null) for (int i = 0; i < _posedAt.Length; i++) _posedAt[i] = -9f;
            }

            public void Clear()
            {
                _wounds.Clear(); _pending.Clear();
                Array.Clear(hits, 0, Places); Array.Clear(damage, 0, Places); Array.Clear(along, 0, Places);
                _fade = 1f; _missAfter = 0f; _lastHit = -999f; _lastHealth = 1f;
                if (_set != null && s_soaks.Contains(_set)) _set.Release();
                _set = null;
            }

            /// <summary>How much the hits remembered still count: half once the health is back, and with time at full health less and less.</summary>
            public float Weight()
            {
                float since = Time.time - _lastHit;
                bool whole = _lastHealth >= 0.999f && since > 12f;
                return _fade * (whole ? Mathf.Pow(0.5f, (since - 12f) / 20f) : 1f);
            }

            public void Remember(in DamageInfo info, Vector3 point)
            {
                if (!Locate(rig, point, info.zone, out _, out int place, out float at, out _)) return;
                float k = Weight();
                for (int i = 0; i < Places; i++) { hits[i] *= k; damage[i] *= k; along[i] *= k; }
                hits[place] += 1f;
                damage[place] += Mathf.Min(info.amount, 200f);
                along[place] += at;
                _fade = 1f;
                _lastHit = Time.time;
                _lastHealth = sc.Health.Normalized;
                _missAfter = 1f - _lastHealth;
            }

            public void Stain(Vector3 point, Vector3 dir, HitZone zone, float amount, DamageType type, float health)
            {
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -sc.transform.forward;
                if (type == DamageType.Explosion) { Splinters(point, dir, amount, health); return; }
                if (!Locate(rig, point, zone, out var bone, out _, out _, out int segment)) return;
                // about 5 cm for 10 damage, 11 for 35, up to 18 for heavy hits
                float reach = amount < 35f ? Mathf.Lerp(0.05f, 0.11f, (amount - 10f) / 25f) : Mathf.Lerp(0.11f, MostReach, (amount - 35f) / 35f);
                if (amount < 10f) reach = Mathf.Lerp(0.035f, 0.05f, amount / 10f);
                Wait(segment, bone, point, dir, reach, health);
            }

            private void Wait(int segment, Transform bone, Vector3 point, Vector3 dir, float reach, float health)
            {
                if (_pending.Count >= 24) _pending.RemoveAt(0);
                _pending.Add(new PendingHit { bone = bone, local = bone.InverseTransformPoint(point), dir = bone.InverseTransformDirection(dir), reach = reach, health = health, age = age, frame = Time.frameCount, segment = segment });
            }

            /// <summary>A blast: several small ones on the side towards it.</summary>
            private void Splinters(Vector3 point, Vector3 dir, float amount, float health)
            {
                var dice = new Dice(Mix(seed, (uint)Mathf.RoundToInt(point.x * 97f + point.z * 89f + amount * 31f)));
                int count = Mathf.Clamp(2 + (int)(amount / 20f), 3, 6);
                for (int n = 0; n < count; n++)
                {
                    int[] from = s_splinterSegments;
                    int segment = from[dice.NextInt(from.Length)];
                    if (!Segment(rig, segment, out var bone, out var a, out var b, out float thick, out _, out _, out _)) continue;
                    Vector3 side = Vector3.Cross(dir, b - a).normalized;
                    Wait(segment, bone, Vector3.Lerp(a, b, dice.Range(0.15f, 0.85f)) + side * (thick * dice.Range(-0.8f, 0.8f)), dir, dice.Range(0.032f, 0.06f), health);
                }
            }

            /// <summary>The cloth at the hit: the point of the posed mesh on the round's way nearest to the hit point, rather the side it
            /// came in from (the hit point lies on a hit box, some way off the cloth); on the trunk the outermost one, so it shows on the vest
            /// and not only on the shirt under it. Elsewhere not simply the first one: an upper arm
            /// that points at the shooter would take the blood at its elbow. The meshes are not readable, so the pose is baked, in the frame
            /// after the hit.</summary>
            private Vector3 OnCloth(int segment, Vector3 point, Vector3 dir)
            {
                // only the cloth round that piece of the body: the arms holding the gun are in front of the chest
                if (!Segment(rig, segment, out _, out var from, out var to, out float thick, out int place, out _, out _)) return point;
                float round = place == PlaceTrunk ? 0.27f : thick + 0.07f;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), baked = 0, baking = 0;
                if (_skins == null || (_skins.Length > 0 && _skins[0] == null)) FindSkins();
                if (s_posedCloth == null) s_posedCloth = new Mesh { name = "LR2 wound pose", hideFlags = HideFlags.HideAndDontSave };
                const float Far = 0.34f, Line = 0.045f;
                float first = float.MaxValue, nearest = Line + 0.2f;
                Vector3 found = point, near = point;
                for (int k = 0; k < _skins.Length; k++)
                {
                    var r = _skins[k];
                    if (r == null || !(r.enabled || LR2.World.KillcamDirector.HidesLive(r)) || r.bounds.SqrDistance(point) > Far * Far) continue;
                    var points = _posed[k] ??= new List<Vector3>(8192);
                    if (Time.time - _posedAt[k] > 0.15f)
                    {
                        _posedAt[k] = Time.time;
                        long b0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        r.BakeMesh(s_posedCloth, false);
                        s_posedCloth.GetVertices(points);
                        baking += System.Diagnostics.Stopwatch.GetTimestamp() - b0;
                        baked += points.Count;
                    }
                    var t = r.transform;
                    Quaternion back = Quaternion.Inverse(t.rotation);
                    Vector3 p = back * (point - t.position), d = back * dir;
                    Vector3 a = back * (from - t.position), ab = back * (to - from);
                    float length2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
                    int hit = -1, close = -1;
                    for (int i = 0; i < points.Count; i++)
                    {
                        Vector3 v = points[i] - p;
                        float on = v.x * d.x + v.y * d.y + v.z * d.z;
                        if (on > Far || on < -Far) continue;
                        Vector3 q = points[i] - a;
                        q -= ab * Mathf.Clamp01((q.x * ab.x + q.y * ab.y + q.z * ab.z) / length2);
                        if (q.x * q.x + q.y * q.y + q.z * q.z > round * round) continue;
                        float off = v.x * v.x + v.y * v.y + v.z * v.z - on * on;
                        // beyond the hit point (the way on) counts double: that may be the far side
                        float cost = on < 0f ? -on : on * 2f;
                        // the trunk wears a vest over the shirt: the blood shows on what lies outermost on the side the round came in
                        if (place == PlaceTrunk) cost = on < -0.12f ? Far * 2f - on : on + Far;     // further out than a vest: the arms and the gun
                        if (off < Line * Line) { if (cost < first) { first = cost; hit = i; } }
                        else if (off < nearest * nearest) { nearest = Mathf.Sqrt(off); close = i; }
                    }
                    if (hit >= 0) found = t.position + t.rotation * points[hit];
                    if (close >= 0) near = t.position + t.rotation * points[close];
                }
                if (WoundLog)
                {
                    double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Debug.Log(FormattableString.Invariant($"[LR2] WOUND cloth: {(System.Diagnostics.Stopwatch.GetTimestamp() - t0) * ms:0.00} ms, of that baking {baking * ms:0.00} ms for {baked} points, {_skins.Length} skins"));
                }
                return first < float.MaxValue ? found : near;
            }

            private void FindSkins()
            {
                var found = new List<SkinnedMeshRenderer>(8);
                foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    if (IsSoldierBodySkin(r)) found.Add(r);
                _skins = found.ToArray();
                _posed = new List<Vector3>[_skins.Length];
                _posedAt = new float[_skins.Length];
                for (int i = 0; i < _skins.Length; i++) _posedAt[i] = -9f;
            }

            private void Resolve(in PendingHit p)
            {
                if (p.bone == null) return;
                s_woundClock.Restart();
                Vector3 hit = p.bone.TransformPoint(p.local), way = p.bone.TransformDirection(p.dir).normalized;
                // the own arms: the blood has come through to the side the player sees, whichever side the round took
                var eye = sc.IsLocalPlayer && p.segment <= 5 ? Camera.main : null;
                if (eye != null && Segment(rig, p.segment, out _, out var a0, out var b0, out float limb, out _, out _, out _))
                {   // from the middle of the arm out to the eye's side: the hit box point can lie beyond the arm, and the far side was taken
                    Vector3 ab = b0 - a0;
                    Vector3 axis = a0 + ab * Mathf.Clamp01(Vector3.Dot(hit - a0, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    way = (axis - eye.transform.position).normalized;
                    hit = axis - way * limb;
                }
                Vector3 at = OnCloth(p.segment, hit, way);
                int side = p.segment <= 2 || (p.segment >= 6 && p.segment <= 7) ? 0 : p.segment <= 9 ? 1 : -1;
                // a stain far wider than the limb swallows it as one flat panel: at most about three times its thickness
                float cap = Segment(rig, p.segment, out _, out _, out _, out float thick, out _, out _, out _) && p.segment < 10 ? Mathf.Min(MostReach, thick * 3f) : MostReach;
                Add(new Wound { bone = p.bone, local = p.bone.InverseTransformPoint(at), reach = p.reach * (eye != null ? 1.15f : 1f), born = Time.time - p.age, healthAt = p.health, side = side, cap = cap }, merge: true);
                if (WoundLog) Debug.Log(FormattableString.Invariant($"[LR2] WOUND place {name} {p.bone.name}: {p.reach * 100f:0.0} cm, {_wounds.Count} wounds, {Vector3.Distance(hit, at) * 100f:0.0} cm from the hit box point, {s_woundClock.Elapsed.TotalMilliseconds:0.00} ms"));
            }

            /// <summary>A new wound, or the old one in the same place made bigger and fresh again (<paramref name="merge"/>).</summary>
            public void Add(Wound w, bool merge)
            {
                w.first = w.born;
                if (merge)
                {   // a hit (a blade's wound of an execution comes with its own sizes)
                    w.reach = Mathf.Min(w.reach, w.cap);
                    w.from = w.reach * 0.22f; w.run = w.reach * 0.9f;
                }
                Vector3 at = w.bone.TransformPoint(w.local);
                for (int i = 0; merge && i < _wounds.Count; i++)
                {
                    var o = _wounds[i];
                    if (o.bone == null || o.side != w.side || (o.bone.TransformPoint(o.local) - at).sqrMagnitude > MergeDistance * MergeDistance) continue;
                    // from what is seen now, so it does not shrink before it grows
                    o.from = RadiusNow(o);
                    o.runFrom = Mathf.Lerp(o.runFrom, o.run, Grown(o));
                    o.hits++;
                    o.reach = o.hits >= 3 ? o.cap : Mathf.Min(o.cap, Mathf.Max(o.reach, w.reach) * 1.35f);
                    o.run = Mathf.Max(o.run, o.reach * (o.hits >= 3 ? 1.3f : 0.9f));
                    o.born = w.born; o.healed = 0f; o.healthAt = w.healthAt;
                    Keep(o);
                    Changed();
                    return;
                }
                if (_wounds.Count >= MaxWounds)
                {   // no room: the most healed one, the oldest of these, gives its place
                    int go = 0;
                    for (int i = 1; i < _wounds.Count; i++) if (_wounds[i].healed > _wounds[go].healed) go = i;
                    _wounds.RemoveAt(go);
                }
                Keep(w);
                _wounds.Add(w);
                Changed();
            }

            private static void Keep(Wound w)
            {
                w.past ??= new List<(float, float, float, float, float, int)>(4);
                if (w.past.Count >= 8) w.past.RemoveAt(1);
                w.past.Add((w.born, w.from, w.reach, w.runFrom, w.run, w.hits));
            }

            private void Changed()
            {
                _dirty = true;
                _nextBake = 0f;
                if (_set != null) _set.version++;
            }

            /// <summary>Every frame: the health that came back fades the memory and dries the stains.</summary>
            public void Heal(float dt)
            {
                var h = sc.Health;
                if (h == null || !h.IsAlive) return;
                float now = h.Normalized;
                if (now > _lastHealth + 0.0001f && _missAfter > 0.001f) _fade = Mathf.Min(_fade, 0.5f + 0.5f * Mathf.Clamp01((1f - now) / _missAfter));
                _lastHealth = now;
                for (int i = 0; i < _wounds.Count; i++)
                {
                    var w = _wounds[i];
                    float target = w.healthAt >= 0.999f ? 1f : Mathf.Clamp01((now - w.healthAt) / (1f - w.healthAt));
                    if (target <= w.healed) continue;
                    w.healed = Mathf.MoveTowards(w.healed, target, dt * 0.4f);       // health is back in a second, blood takes longer to dry
                    _dirty = true;
                }
            }

            /// <summary>One heavy step (a place found, a copy made or a picture drawn); false when there was nothing to do.</summary>
            public bool Work(float now, Camera cam)
            {
                if (_state == null) TryGetComponent(out _state);
                if (_state != null && _state.mask != 0) { _pending.Clear(); return false; }      // torn apart: the drenched picture has it
                if (_pending.Count > 0)
                {
                    if (_pending[0].frame >= Time.frameCount) return false;
                    var p = _pending[0];
                    _pending.RemoveAt(0);
                    Resolve(p);
                    return true;
                }
                if (_wounds.Count == 0) return false;
                float far = cam != null ? (sc.transform.position - cam.transform.position).sqrMagnitude : 0f;
                if (_eye == null) _eye = root.GetComponentInChildren<SkinnedMeshRenderer>();
                if (_eye != null && _eye.isVisible) _seenAt = now;
                if (far > StainRange * StainRange && now - _seenAt > 2f) return false;
                // the own body and men close by get the sharper picture
                bool close = sc.IsLocalPlayer || sc.IsViewedFirstPerson || far < 8f * 8f;
                if (_set != null && !s_soaks.Contains(_set)) _set = null;
                if (_set != null && close && _set.cap < 1024) { _set.Release(); _set = null; }
                if (_set == null) return now >= _nextTry && !LR2.World.KillcamDirector.IsPlaying && Prepare(close || far < 10f * 10f ? 1024 : 512);
                if (now < _nextBake || (!_dirty && !Growing(_set, now))) return false;
                _nextBake = now + (Growing(_set, now) ? 0.12f : 0.25f);
                _dirty = false;
                s_woundClock.Restart();
                Bake(_set, 1f);
                if (WoundLog && s_woundBakes++ % 40 == 0) Debug.Log(FormattableString.Invariant($"[LR2] WOUND bake {name}: {s_woundClock.Elapsed.TotalMilliseconds:0.00} ms (processor), {_wounds.Count} wounds, bake {s_woundBakes}"));
                return true;
            }

            private bool Prepare(int cap)
            {
                if (_state == null) _state = gameObject.AddComponent<SoldierDismemberState>();
                if (_state.soak != null && s_soaks.Contains(_state.soak)) _state.soak.Release();
                s_woundClock.Restart();
                _set = SoakBody(root, rig, 0, seed, killcam: false, _wounds, living: true, cap);
                _state.soak = _set;
                if (_set != null) _set.own = sc.IsLocalPlayer;
                // nothing to soak on him (or no shader): not again every frame
                if (_set == null) { _nextTry = Time.time + 3f; return false; }
                if (!s_liveStates.Contains(_state)) s_liveStates.Add(_state);
                _dirty = false;
                _nextBake = Time.time + 0.12f;
                if (WoundLog) Debug.Log(FormattableString.Invariant($"[LR2] WOUND copy {name}: {s_woundClock.Elapsed.TotalMilliseconds:0.00} ms, cap {cap}, {s_soaks.Count} soaked bodies, pictures {SoakMegabytes():0} MB"));
                return true;
            }
        }

        private static int s_woundBakes;
        private static readonly int[] s_splinterSegments = { 0, 1, 3, 4, 6, 7, 8, 9, 12, 12, 13, 13 };

        /// <summary>Memory of the soaked pictures, worn and spare, with their mips.</summary>
        private static float SoakMegabytes()
        {
            long bytes = 0;
            foreach (var set in s_soaks) foreach (var s in set.skins) if (s.map != null) bytes += (long)s.map.width * s.map.height * 4 * 4 / 3;
            foreach (var spare in s_spareMaps) if (spare.map != null) bytes += (long)spare.map.width * spare.map.height * 4 * 4 / 3;
            return bytes / 1048576f;
        }

        /// <summary>From the runner, every frame: the health that came back.</summary>
        private static void HealWounds()
        {
            float dt = Time.deltaTime;
            for (int i = s_wounded.Count - 1; i >= 0; i--)
            {
                if (s_wounded[i] == null) { s_wounded.RemoveAt(i); continue; }
                s_wounded[i].Heal(dt);
            }
        }

        /// <summary>One heavy step for one man.</summary>
        private static bool TickWounds(float now)
        {
            int count = s_wounded.Count;
            if (count == 0 || LR2Settings.Gore == 0 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
            var cam = Camera.main;
            s_woundTurn = (s_woundTurn + 1) % count;
            for (int k = 0; k < count; k++)
                if (s_wounded[(s_woundTurn + k) % count].Work(now, cam)) return true;
            return false;
        }

        // ------------------------------------------------------------------ the replay of a kill

        /// <summary>The copies of the replay get the stains their men had at that moment (hits before it, not after).</summary>
        private static void ReplayWounds(float sampleTime, Func<SoldierController, GameObject> resolvePuppet)
        {
            if (!WoundStains) return;
            for (int i = 0; i < s_wounded.Count; i++)
            {
                var w = s_wounded[i];
                if (w == null || w.Wounds.Count == 0) continue;
                var puppet = resolvePuppet(w.sc);
                if (puppet == null) continue;
                var copy = puppet.transform;
                SoakSet set = null;
                bool torn = false;
                for (int s = 0; s < s_soaks.Count; s++)
                    if (s_soaks[s].killcam && s_soaks[s].root == copy) { if (s_soaks[s].stab) set = s_soaks[s]; else torn = true; }
                if (torn) continue;
                List<Wound> fresh = null;
                for (int n = 0; n < w.Wounds.Count; n++)
                {
                    var o = w.Wounds[n];
                    // the wound as the last hit before this moment left it; none: not there yet
                    int k = o.past != null ? o.past.Count - 1 : -1;
                    while (k >= 0 && o.past[k].t > sampleTime) k--;
                    if (k < 0) continue;
                    var then = o.past[k];
                    var c = Copy(set, fresh, o);
                    if (c != null && c.at == then.t) continue;
                    // the replay may copy another root of the man than the one that is seen live: then the bone is found by its name
                    var bone = c != null ? c.bone : SameBone(o.bone, w.root, copy) ?? Named(copy, o.bone);
                    if (bone == null) continue;
                    bool add = c == null;
                    c ??= new Wound { bone = bone, local = o.local, side = o.side, cap = o.cap, of = o };
                    c.at = then.t; c.hits = then.hits;
                    c.from = then.from; c.reach = then.reach; c.runFrom = then.runFrom; c.run = then.run;
                    c.born = c.first = Time.time - (sampleTime - then.t);
                    c.healed = k == o.past.Count - 1 ? o.healed : 0f;      // older hits were fresh when the next one came
                    if (!add) { if (set != null) { set.version++; set.nextBake = 0f; } }
                    else if (set != null) AddTo(set, c);
                    else (fresh ??= new List<Wound>(MaxWounds)).Add(c);
                }
                if (fresh == null) continue;
                var rig = BuildRig(copy);
                if (rig.hips == null) continue;
                EnsureRunner();
                var made = SoakBody(copy, rig, 0, w.seed, killcam: true, fresh);
                if (WoundLog) Debug.Log(FormattableString.Invariant($"[LR2] WOUND replay copy {puppet.name}: {fresh.Count} wounds, {(made != null ? made.worn.Count : 0)} renderers stained, from {w.root.name}/{fresh[0].bone.name}"));
                return;     // one new copy a frame
            }

            static Wound Copy(SoakSet set, List<Wound> fresh, Wound of)
            {
                if (set != null) for (int i = 0; i < set.wounds.Count; i++) if (set.wounds[i].of == of) return set.wounds[i];
                if (fresh != null) for (int i = 0; i < fresh.Count; i++) if (fresh[i].of == of) return fresh[i];
                return null;
            }
        }

        private static Transform Named(Transform copy, Transform bone)
        {
            if (bone == null) return null;
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) if (t.name == bone.name) return t;
            return null;
        }

        private static Transform SameBone(Transform bone, Transform root, Transform copy)
        {
            if (bone == null) return null;
            if (bone == root) return copy;
            var up = SameBone(bone.parent, root, copy);
            if (up == null) return null;
            int at = bone.GetSiblingIndex();
            return at < up.childCount && up.GetChild(at).name == bone.name ? up.GetChild(at) : up.Find(bone.name);
        }
    }
}
