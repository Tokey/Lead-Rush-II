using System;
using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using Script = LR2.Weapons.Reload.LR2ReloadScript;

namespace LR2.Weapons.Reload
{
    /// <summary>
    /// Plays the written reload (<see cref="LR2ReloadScript"/>) of one gun. Everything is worked out from the share of the reload that is
    /// over, so 30, 60 and 120 pictures a second show the same motion, and the clock of the reload is only read. The gun and the hands are
    /// laid onto the skeleton right behind Kinemation's sampler (<see cref="LR2ReloadPlayJob"/>), for the soldier's own view and for
    /// everybody else from the same numbers; the parts of the gun are moved after that. Start, end and every break-off are handed to
    /// <see cref="LR2ReloadReturn"/>, which lies behind this layer and remembers what was drawn.
    /// </summary>
    public sealed class LR2ReloadPlay
    {
        private sealed class Part
        {
            public Transform bone;
            public Vector3 localAt, localSize, pivot;
            public Quaternion localTurn;
            public Pose rest = Pose.identity, from;     // in the gun's axes
            public int on;
            public bool shown = true, moves;
            public Transform[] sights;
            public Vector3[] sightAt;
            public Quaternion[] sightTurn;
        }

        private struct Took { public Pose wrist; public Quaternion[] bends; }

        public readonly Script script;
        private readonly LR2Firearm _gun;
        private readonly Part[] _parts;
        private readonly Took[] _grips;
        private LR2ReloadHand _left, _right;
        private Animator _rig;

        private Script.Case _case;
        private Vector3 _cues;
        private float _t, _seconds, _big = 1f, _arc = 1f;
        private bool _homing;
        private float _homeAt, _homeSeconds;
        private LR2MagDrop _drops;              // of the last Advance, for what a broken-off reload lets go
        private Vector3 _carried;
        private bool _ownView;
        private Pose _toBone = Pose.identity, _ofBone = Pose.identity;      // gun in the space of the weapon bone, and back
        private Pose _shift = Pose.identity, _unshift = Pose.identity;      // what the script did to the gun in the last evaluation, in the gun's axes
        private Pose _lastLeft = Pose.identity;
        private Pose _ready, _readyLeft, _readyRight;       // as the reload found them
        private Vector3 _readyElbowL, _readyElbowR;
        private bool _readyTaken;
        private bool _known;
        private static string s_ask;                        // for films: -lr2ReloadVariation a, b, ... or all (one after the other)
        private readonly int[] _round = new int[2];

        private static string Ask()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-lr2ReloadVariation");
            return i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : "";
        }

        /// <summary>A written reload is running.</summary>
        public bool Running { get; private set; }
        /// <summary>Parts are still on their way home after a break-off.</summary>
        public bool Homing => _homing;
        public bool OverClip => script.overClip;
        /// <summary>Share of the reload that is over.</summary>
        public float Share => _t;
        /// <summary>Magazine out, magazine in, bolt (2 = none), as shares.</summary>
        public Vector3 Cues => _cues;
        /// <summary>Which of the variations this is.</summary>
        public int Variation { get; private set; }

        // ---- the fingers, read by the layer
        public LR2ReloadHand LeftHand => _left;
        public LR2ReloadHand RightHand => _right;

        public LR2ReloadPlay(LR2Firearm gun, Script script)
        {
            _gun = gun;
            this.script = script;
            _parts = new Part[script.parts.Count];
            _grips = new Took[script.grips.Count];
        }

        private static Transform Find(Transform root, string name)
        {
            if (!root.gameObject.activeSelf) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++) { var f = Find(root.GetChild(i), name); if (f != null) return f; }
            return null;
        }

        /// <summary>Once for each gun and soldier: finds the parts, measures them and closes the hands on them.</summary>
        private bool Bind(Animator rig)
        {
            if (_rig == rig && _known) return true;
            _rig = rig;
            _known = false;
            if (rig == null) return false;
            _left = new LR2ReloadHand(rig, false);
            _right = new LR2ReloadHand(rig, true);
            if (!_left.ok || !_right.ok) { Debug.LogWarning($"[LR2] RELOAD PLAY {script.gun}: the hands were not found"); return false; }
            Transform gun = _gun.transform;
            for (int i = 0; i < _parts.Length; i++)
            {
                var s = script.parts[i];
                var bone = Find(gun, s.bone);
                if (bone == null) { Debug.LogWarning($"[LR2] RELOAD PLAY {script.gun}: no part {s.bone}"); return false; }
                var p = _parts[i] = new Part { bone = bone, pivot = s.pivot, on = s.on, localAt = bone.localPosition, localTurn = bone.localRotation, localSize = bone.localScale };
                p.rest = OnGun(bone);
                if (s.sights)
                {
                    var found = gun.GetComponentsInChildren<Demo.Scripts.Runtime.AttachmentSystem.ScopeAttachment>(true);
                    p.sights = new Transform[found.Length]; p.sightAt = new Vector3[found.Length]; p.sightTurn = new Quaternion[found.Length];
                    for (int k = 0; k < found.Length; k++) { p.sights[k] = found[k].transform; p.sightAt[k] = found[k].transform.localPosition; p.sightTurn[k] = found[k].transform.localRotation; }
                }
            }
            var points = new List<Vector3>[_parts.Length];
            var boxes = new Bounds[8];
            string said = "";
            for (int i = 0; i < _grips.Length; i++)
            {
                var g = script.grips[i];
                int count = 0;
                if (g.form == Script.Form.Wrap && g.part >= 0)
                {
                    var own = script.parts[g.part].boxes;
                    for (; count < own.Count && count < boxes.Length; count++) boxes[count] = own[count];
                    if (count == 0)
                    {
                        points[g.part] ??= Points(_parts[g.part].bone);
                        if (Slice(points[g.part], g, out boxes[0])) count = 1;
                    }
                }
                var bends = new Quaternion[LR2ReloadHand.Joints];
                float gap = (g.right ? _right : _left).Take(g, boxes, count, bends, out Pose wrist);
                _grips[i] = new Took { wrist = wrist, bends = bends };
                if (gap >= 0f) said += FormattableString.Invariant($" {g.name} {gap * 100f:0.0}");
            }
            if (LR2RunFlags.IsAutomatedRun)
            {
                for (int i = 0; i < _parts.Length; i++)
                {
                    var b = BoxOf(points[i] ?? Points(_parts[i].bone));
                    said += $"; {script.parts[i].name} from {(b.min * 100f).ToString("F1")} to {(b.max * 100f).ToString("F1")}";
                }
                Debug.Log($"[LR2] RELOAD PLAY {script.gun}: {_left.Describe()}; widest gap of a finger cm:{said}");
            }
            return _known = true;
        }

        private Pose OnGun(Transform t)
        {
            Transform g = _gun.transform;
            Quaternion back = Quaternion.Inverse(g.rotation);
            return new Pose(back * (t.position - g.position), back * t.rotation);
        }

        /// <summary>The corners of a part in the gun's axes.</summary>
        private List<Vector3> Points(Transform bone)
        {
            var all = new List<Vector3>(2048);
            Transform g = _gun.transform;
            Quaternion back = Quaternion.Inverse(g.rotation);
            foreach (var f in bone.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.isReadable && (!f.TryGetComponent(out MeshRenderer r) || !r.forceRenderingOff))
                    foreach (var v in f.sharedMesh.vertices) all.Add(back * (f.transform.TransformPoint(v) - g.position));
            if (all.Count > 0) return all;
            foreach (var skin in g.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || !mesh.isReadable || !skin.enabled || skin.forceRenderingOff) continue;
                var bones = skin.bones;
                var weights = mesh.boneWeights;
                var bind = mesh.bindposes;
                var mine = Array.ConvertAll(bones, b => b != null && b.IsChildOf(bone));
                if (Array.IndexOf(mine, true) < 0) continue;
                var v = mesh.vertices;
                for (int i = 0; i < weights.Length; i++)
                    if (mine[weights[i].boneIndex0]) all.Add(back * (bones[weights[i].boneIndex0].TransformPoint(bind[weights[i].boneIndex0].MultiplyPoint3x4(v[i])) - g.position));
            }
            return all;
        }

        private static Bounds BoxOf(List<Vector3> points)
        {
            if (points.Count == 0) return default;
            var b = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) b.Encapsulate(p);
            return b;
        }

        /// <summary>What of the part lies under the breadth of this hand: a curved magazine is thin where it is held, not as long as its bow.</summary>
        private static bool Slice(List<Vector3> points, Script.Grip g, out Bounds box)
        {
            Vector3 f = g.fingers.normalized, across = Vector3.Cross(f, Vector3.ProjectOnPlane(g.palm, f).normalized).normalized;
            box = default;
            for (float half = 0.045f; half < 0.2f; half *= 1.6f)
            {
                bool any = false;
                int n = 0;
                foreach (var p in points)
                {
                    if (Mathf.Abs(Vector3.Dot(p - g.at, across)) > half) continue;
                    if (any) box.Encapsulate(p); else box = new Bounds(p, Vector3.zero);
                    any = true;
                    n++;
                }
                if (n > 11) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the clock

        /// <summary>A reload begins. <paramref name="seconds"/>: until the rounds count; <paramref name="dice"/>: the same number on every PC.</summary>
        public bool Begin(Animator rig, bool empty, float seconds, int dice)
        {
            Snap();
            var all = empty ? script.empty : script.tactical;
            if (all == null || all.Length == 0 || !Bind(rig)) return false;
            foreach (var p in _parts)
            {
                p.localAt = p.bone.localPosition; p.localTurn = p.bone.localRotation;
                p.rest = OnGun(p.bone);
                p.shown = true;
            }
            uint h = (uint)dice * 2654435761u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            Variation = (int)(h % (uint)all.Length);
            s_ask ??= Ask();
            if (s_ask.Length > 0) Variation = s_ask == "all" ? _round[empty ? 1 : 0]++ % all.Length : Mathf.Clamp(s_ask[0] - 'a', 0, all.Length - 1);
            _case = all[Variation];
            _big = 0.94f + 0.12f * ((h >> 8 & 255) / 255f);
            _arc = 0.8f + 0.4f * ((h >> 16 & 255) / 255f);
            for (int i = 0; i < _parts.Length; i++) _parts[i].moves = _case.parts[i].Length > 0 || _parts[i].on >= 0;
            foreach (var e in _case.events) if (e.act != Script.Act.Jolt) _parts[e.part].moves = true;
            _seconds = seconds;
            _t = 0f;
            _homing = false;
            _shift = _unshift = Pose.identity;
            _readyTaken = false;
            Transform g = _gun.transform, bone = g.parent;
            _toBone = new Pose(Quaternion.Inverse(bone.rotation) * (g.position - bone.position), Quaternion.Inverse(bone.rotation) * g.rotation);
            _ofBone = Back(_toBone);
            Running = true;
            return true;
        }

        /// <summary>When the sounds come, as shares of the time until the rounds count.</summary>
        public void Start(float magOut, float magIn, float bolt)
        {
            _cues = new Vector3(magOut, magIn, bolt);
            // lines of one variation stand between those of all: the time says which comes first, not the line
            InOrder(_case.gun); InOrder(_case.clip); InOrder(_case.elbowL); InOrder(_case.elbowR);
            foreach (var part in _case.parts) InOrder(part);
            InOrder(_case.left); InOrder(_case.right);
        }

        private void InOrder(Script.Key[] k)
        {
            for (int i = 1; i < k.Length; i++)
                for (int n = i; n > 0 && k[n - 1].when.At(_cues) > k[n].when.At(_cues); n--) (k[n - 1], k[n]) = (k[n], k[n - 1]);
        }

        private void InOrder(Script.Hold[] k)
        {
            for (int i = 1; i < k.Length; i++)
                for (int n = i; n > 0 && k[n - 1].from.At(_cues) > k[n].from.At(_cues); n--) (k[n - 1], k[n]) = (k[n], k[n - 1]);
        }

        /// <summary>Main thread, before the skeleton is worked out: the clock has moved on. What falls, falls here; the blow of a contact is given back.</summary>
        public float Advance(float share, LR2MagDrop drops, Vector3 carried, bool ownView)
        {
            float before = _t, jolt = 0f;
            _drops = drops; _carried = carried; _ownView = ownView;
            _t = Mathf.Clamp01(share);
            foreach (var e in _case.events)
            {
                float at = e.when.At(_cues);
                if (at > _t) continue;
                bool now = at > before || before == 0f;
                switch (e.act)
                {
                    case Script.Act.Show: if (now) _parts[e.part].shown = true; break;
                    case Script.Act.Hide: if (now) _parts[e.part].shown = false; break;
                    case Script.Act.Jolt: if (now) jolt = Mathf.Max(jolt, e.speed.x); break;
                    default:
                        if (!now || !_parts[e.part].shown) break;
                        var p = _parts[e.part];
                        Pose place = Where(e.part, at - 1e-4f);
                        drops?.Let(p.bone, _gun.transform, place, e.speed, carried, ownView);
                        p.shown = false;
                        break;
                }
            }
            return jolt;
        }

        // ------------------------------------------------------------------ the skeleton (may run in an animation thread)

        public struct Fingers
        {
            public Quaternion[] from, to, open;      // null = the fingers of the clip or the ready pose
            public float share, opened;
        }

        /// <summary>The pose the animation has goes in, the one of the script comes out. Gun in the soldier's space, hands and elbows in the
        /// space of the weapon bone.</summary>
        public void Solve(ref Pose bone, ref Pose left, ref Pose right, ref Vector3 elbowL, ref Vector3 elbowR, out Fingers leftFingers, out Fingers rightFingers)
        {
            Pose left0 = Join(_ofBone, left), right0 = Join(_ofBone, right);
            if (!_readyTaken) { _readyTaken = true; _ready = bone; _readyLeft = left0; _readyRight = right0; _readyElbowL = At(_ofBone, elbowL); _readyElbowR = At(_ofBone, elbowR); }
            float mine = 0f;            // how much of the clip's own motion is taken away
            if (_case.clip.Length > 0)
            {
                Track(_case.clip, _t, out Vector3 away, out _, out _);
                mine = away.x;
                bone = new Pose(Vector3.LerpUnclamped(bone.position, _ready.position, away.x), LR2ReloadReturn.Turn(bone.rotation, _ready.rotation, away.x));
            }
            Pose gun0 = Join(bone, _toBone);
            Track(_case.gun, _t, out Vector3 move, out Vector3 turn, out _);
            turn *= _big;
            foreach (var k in _case.knocks)
            {
                float age = (_t - k.when.At(_cues)) * _seconds;
                if (age <= 0f) continue;
                float w = 2f * Mathf.PI * k.hz, wd = w * Mathf.Sqrt(1f - k.damping * k.damping), x = LR2Spring.Speed(k.hz, k.damping) / wd * Mathf.Exp(-k.damping * w * age) * Mathf.Sin(wd * age);
                move += k.move * x;
                turn += k.turn * x;
            }
            // the gun turns about a point in its own axes and is moved in the soldier's
            Quaternion by = Turned(turn);
            Pose gun;
            gun.rotation = (gun0.rotation * by).normalized;
            gun.position = gun0.position + gun0.rotation * (script.pivot - by * script.pivot) + move;
            Quaternion back = Quaternion.Inverse(gun0.rotation);
            _shift = new Pose(back * (gun.position - gun0.position), by);
            _unshift = Back(_shift);

            Pose l = Hand(_case.left, left0, _readyLeft, out leftFingers, _left), r = Hand(_case.right, right0, _readyRight, out rightFingers, _right);
            _lastLeft = l;

            // the elbows hang on the body: they go a part of the way the hand goes, not with the gun
            Vector3 eL = Vector3.LerpUnclamped(At(_ofBone, elbowL), _readyElbowL, mine), eR = Vector3.LerpUnclamped(At(_ofBone, elbowR), _readyElbowR, mine);
            Vector3 wasL = Vector3.LerpUnclamped(left0.position, _readyLeft.position, mine), wasR = Vector3.LerpUnclamped(right0.position, _readyRight.position, mine);
            Track(_case.elbowL, _t, out Vector3 aimL, out _, out _);
            Track(_case.elbowR, _t, out Vector3 aimR, out _, out _);
            eL = At(_unshift, eL + (At(_shift, l.position) - wasL) * 0.45f + aimL);
            eR = At(_unshift, eR + (At(_shift, r.position) - wasR) * 0.45f + aimR);

            bone = Join(gun, _ofBone);
            left = Join(_toBone, l);
            right = Join(_toBone, r);
            elbowL = At(_toBone, eL);
            elbowR = At(_toBone, eR);
        }

        private Pose Hand(Script.Hold[] keys, in Pose clip, in Pose ready, out Fingers fingers, LR2ReloadHand hand)
        {
            fingers = default;
            if (keys.Length == 0) return clip;
            int i = 0;
            while (i + 1 < keys.Length && _t >= keys[i + 1].from.At(_cues)) i++;
            float leaves = keys[i].to.At(_cues);
            if (i + 1 >= keys.Length || _t <= leaves)
            {
                fingers.to = fingers.from = Bends(keys[i].grip);
                fingers.share = 1f;
                return Place(keys[i], clip, ready);
            }
            ref readonly Script.Hold a = ref keys[i], b = ref keys[i + 1];
            float there = b.from.At(_cues), time = Mathf.Max(1e-4f, there - leaves), u = Mathf.Clamp01((_t - leaves) / time);
            Pose from = Place(a, clip, ready), to = Place(b, clip, ready);
            Vector3 way = to.position - from.position;
            // a place it only passes keeps its speed; at a contact it comes to rest, a blow arrives at its fastest
            Vector3 m0 = a.via && i > 0 ? Through(keys[i - 1], b, clip, ready) * time : Vector3.zero;
            Vector3 m1 = b.via && i + 2 < keys.Length ? Through(a, keys[i + 2], clip, ready) * time : b.hit ? way * 2.1f : Vector3.zero;
            float v = 1f - u, arc = 16f * u * u * v * v;
            var place = new Pose(
                from.position * ((1f + 2f * u) * v * v) + m0 * (u * v * v) + to.position * (u * u * (3f - 2f * u)) - m1 * (u * u * v) + b.arc * (_arc * arc),
                LR2ReloadReturn.Turn(from.rotation, to.rotation, u * v * v * (a.via ? 1f : 0f) + u * u * (3f - 2f * u) - u * u * v * (b.via ? 1f : b.hit ? 1.6f : 0f)));
            fingers.from = Bends(a.grip);
            fingers.to = Bends(b.grip);
            fingers.open = hand.open;
            fingers.share = a.via || b.via ? LR2ReloadReturn.Reach(u) : LR2ReloadReturn.Reach((u - 0.45f) / 0.55f);
            // a hand that goes somewhere closes on the way: the further it goes, the more it leaves the shape it had, which was often flat
            float travels = 0.75f * Mathf.Clamp01((way.magnitude + Mathf.Abs(b.arc.y)) / 0.09f);
            fingers.opened = Mathf.Max(b.open, travels) * LR2ReloadReturn.Reach(a.via ? 1f : u / 0.3f) * (b.via ? 1f : 1f - LR2ReloadReturn.Reach((u - 0.72f) / 0.28f));
            return place;
        }

        private Vector3 Through(in Script.Hold a, in Script.Hold b, in Pose clip, in Pose ready) =>
            (Place(b, clip, ready).position - Place(a, clip, ready).position) / Mathf.Max(0.02f, b.from.At(_cues) - a.to.At(_cues));

        private Quaternion[] Bends(int grip) => grip < 0 ? null : _grips[grip].bends;

        /// <summary>Where a hand is that holds this, in the gun's axes. A part that moves on after the hand has left it does not take it along.</summary>
        private Pose Place(in Script.Hold k, in Pose clip, in Pose ready)
        {
            if (k.grip < 0) return k.grip == -2 && script.overClip ? ready : clip;
            var g = script.grips[k.grip];
            Pose wrist = _grips[k.grip].wrist;
            if (g.body) return Join(_unshift, wrist);
            return g.part < 0 ? wrist : Join(Motion(g.part, Mathf.Clamp(_t, k.from.At(_cues), k.to.At(_cues))), wrist);
        }

        /// <summary>What has happened to a part since it was in its place.</summary>
        private Pose Motion(int part, float t)
        {
            var p = _parts[part];
            Track(_case.parts[part], t, out Vector3 move, out Vector3 turn, out float body);
            Quaternion by = Turned(turn);
            var m = new Pose(p.pivot - by * p.pivot + move, by);
            if (body > 0f)
            {
                Pose b = Join(_unshift, m);
                m = body >= 1f ? b : new Pose(Vector3.LerpUnclamped(m.position, b.position, body), LR2ReloadReturn.Turn(m.rotation, b.rotation, body));
            }
            return p.on >= 0 ? Join(Motion(p.on, t), m) : m;
        }

        private Pose Where(int part, float t) => Join(Motion(part, t), _parts[part].rest);

        // ------------------------------------------------------------------ the parts of the gun

        /// <summary>LateUpdate, after the gun's own Animator.</summary>
        public void Apply()
        {
            if (!Running && !_homing) return;
            float u = _homing ? LR2ReloadReturn.Reach((Time.time - _homeAt) / _homeSeconds) : 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (!p.moves || p.bone == null) continue;
                Pose to = Running ? Where(i, _t) : new Pose(Vector3.LerpUnclamped(p.from.position, p.rest.position, u), LR2ReloadReturn.Turn(p.from.rotation, p.rest.rotation, u));
                Set(p, to);
                p.bone.localScale = p.shown || _homing ? p.localSize : p.localSize * 0.0005f;
            }
            if (_homing && u >= 1f) Snap();
        }

        private void Set(Part p, in Pose to)
        {
            Transform g = _gun.transform;
            p.bone.SetPositionAndRotation(g.position + g.rotation * to.position, g.rotation * to.rotation);
            if (p.sights == null) return;
            Pose went = Join(to, Back(p.rest));
            for (int k = 0; k < p.sights.Length; k++)
            {
                var s = p.sights[k];
                if (s == null) continue;
                s.SetLocalPositionAndRotation(p.sightAt[k], p.sightTurn[k]);
                Pose at = Join(went, OnGun(s));
                s.SetPositionAndRotation(g.position + g.rotation * at.position, g.rotation * at.rotation);
            }
        }

        /// <summary>The reload is over or was broken off: the parts go home from where they are. Gives the seconds in which the left hand first
        /// brings the magazine back (0: it may go to the grip at once) and how it holds it then.</summary>
        public float End(out Pose hold)
        {
            hold = Pose.identity;
            if (!Running) return 0f;
            float home = 0f;
            _homeSeconds = 0.13f;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                p.from = Where(i, _t);
                bool carried = script.hold >= 0 && script.grips[script.hold].part == i;
                // a thing that only the reload brings (loader, spent case) and that is in the hand or in the air when it is broken off: let go
                if (p.moves && !carried && p.shown && (p.from.position - p.rest.position).sqrMagnitude > 1e-4f && OnlyForReload(i))
                {
                    _drops?.Let(p.bone, _gun.transform, p.from, new Vector3(-0.5f, 0.1f, -0.2f), _carried, _ownView);
                    p.shown = false;
                }
                if (!p.moves || !carried) continue;
                // it has fallen and no other one is there yet: one comes up with the hand
                if (!p.shown) p.from = Join(Join(_lastLeft, Back(_grips[script.hold].wrist)), p.rest);
                float metres = (p.from.position - p.rest.position).magnitude;
                if (metres < 0.004f) continue;
                home = Mathf.Clamp(0.10f + 0.28f * metres, 0.10f, 0.24f);
                hold = Join(_toBone, _grips[script.hold].wrist);
            }
            if (home > 0f) _homeSeconds = home;
            Running = false;
            _homing = true;
            _homeAt = Time.time;
            return home;
        }

        private bool OnlyForReload(int part)
        {
            foreach (var e in _case.events) if (e.part == part && e.act == Script.Act.Hide && e.when.At(_cues) <= 0f) return true;
            return false;
        }

        /// <summary>Everything in its place at once: the gun is put away, its holder is dead, or the next reload begins.</summary>
        public void Snap()
        {
            if (!Running && !_homing) return;
            Running = _homing = false;
            foreach (var p in _parts)
            {
                if (p == null || p.bone == null || !p.moves) continue;
                p.bone.SetLocalPositionAndRotation(p.localAt, p.localTurn);
                p.bone.localScale = p.localSize;
                p.shown = true;
                for (int k = 0; p.sights != null && k < p.sights.Length; k++) if (p.sights[k] != null) p.sights[k].SetLocalPositionAndRotation(p.sightAt[k], p.sightTurn[k]);
            }
        }

        // ------------------------------------------------------------------ numbers

        private void Track(Script.Key[] k, float t, out Vector3 move, out Vector3 turn, out float body)
        {
            move = turn = Vector3.zero; body = 0f;
            int n = k.Length;
            if (n == 0) return;
            int i = -1;
            while (i + 1 < n && t >= k[i + 1].when.At(_cues)) i++;
            if (i < 0)
            {
                // before the first key: from its place
                float first = k[0].when.At(_cues);
                if (k[0].jump || first <= 0f) return;
                float s = Ease(t / first);
                move = k[0].move * s; turn = k[0].turn * s; body = k[0].body * s;
                return;
            }
            if (i == n - 1 || k[i + 1].jump) { move = k[i].move; turn = k[i].turn; body = k[i].body; return; }
            float a = k[i].when.At(_cues), h = Mathf.Max(1e-4f, k[i + 1].when.At(_cues) - a), u = Mathf.Clamp01((t - a) / h), v = 1f - u;
            float h00 = (1f + 2f * u) * v * v, h10 = u * v * v * h, h01 = u * u * (3f - 2f * u), h11 = -u * u * v * h;
            bool hit = k[i + 1].hit;
            for (int c = 0; c < 3; c++)
            {
                move[c] = h00 * k[i].move[c] + h10 * Slope(k, i, c, false) + h01 * k[i + 1].move[c] + h11 * (hit ? 2.2f * (k[i + 1].move[c] - k[i].move[c]) / h : Slope(k, i + 1, c, false));
                turn[c] = h00 * k[i].turn[c] + h10 * Slope(k, i, c, true) + h01 * k[i + 1].turn[c] + h11 * (hit ? 2.2f * (k[i + 1].turn[c] - k[i].turn[c]) / h : Slope(k, i + 1, c, true));
            }
            body = Mathf.Lerp(k[i].body, k[i + 1].body, h01);
        }

        /// <summary>How fast a value passes a key: smooth through it, at rest where it turns round, never past it.</summary>
        private float Slope(Script.Key[] k, int i, int c, bool turn)
        {
            if (k[i].stop || k[i].hit || i + 1 >= k.Length || k[i + 1].jump || k[i].jump) return 0f;
            float V(int n) => turn ? k[n].turn[c] : k[n].move[c];
            float at = k[i].when.At(_cues), before = i > 0 ? k[i - 1].when.At(_cues) : 0f, was = i > 0 ? V(i - 1) : 0f;
            float a = at - before, b = k[i + 1].when.At(_cues) - at;
            if (a <= 1e-4f || b <= 1e-4f) return 0f;
            float d0 = (V(i) - was) / a, d1 = (V(i + 1) - V(i)) / b;
            return d0 * d1 <= 0f ? 0f : 3f * (a + b) / ((2f * b + a) / d0 + (b + 2f * a) / d1);
        }

        private static float Ease(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>Muzzle up, muzzle right, top to the left.</summary>
        private static Quaternion Turned(Vector3 d) => Spin(new Vector3(0f, d.y, 0f)) * Spin(new Vector3(-d.x, 0f, 0f)) * Spin(new Vector3(0f, 0f, d.z));

        private static Quaternion Spin(Vector3 degrees)
        {
            float a = degrees.magnitude;
            if (a < 1e-5f) return Quaternion.identity;
            float s = Mathf.Sin(a * 0.5f * Mathf.Deg2Rad) / a;
            return new Quaternion(degrees.x * s, degrees.y * s, degrees.z * s, Mathf.Cos(a * 0.5f * Mathf.Deg2Rad));
        }

        private static Pose Join(in Pose a, in Pose b) => new Pose(a.position + a.rotation * b.position, (a.rotation * b.rotation).normalized);
        private static Pose Back(in Pose a) { Quaternion q = new Quaternion(-a.rotation.x, -a.rotation.y, -a.rotation.z, a.rotation.w); return new Pose(q * -a.position, q); }
        private static Vector3 At(in Pose a, Vector3 p) => a.position + a.rotation * p;
    }
}
