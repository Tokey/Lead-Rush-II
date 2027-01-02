using System;
using UnityEngine;

namespace LR2.Characters
{
    // 01-01, owner: "Fingers are messed". All fingers were bent by one number: four glued together like a mannequin's, or a hooked claw.
    // Here every finger has its own bend at each of its three joints and its own small spread, as a real hand: at rest the bend grows from
    // the index to the little finger, the middle joint bends most, the tip follows about two thirds of it, the thumb lies beside the index.
    // Only the picture. Degrees; x index, y middle, z ring, w little.
    internal struct HandShape
    {
        public Vector4 mcp, pip, dip, spread;      // knuckle, middle joint, tip joint; spread: + towards the thumb
        public Vector3 thumb;                      // where the thumb's first bone points: x along the hand, y to the thumb side, z into the palm
        public Vector2 thumbBend;                  // its two joints, towards the little finger

        private static HandShape Of(Vector4 mcp, Vector4 pip, Vector4 spread, Vector3 thumb, float t1, float t2) =>
            new HandShape { mcp = mcp, pip = pip, dip = pip * 0.66f, spread = spread, thumb = thumb.normalized, thumbBend = new Vector2(t1, t2) };

        private static Vector4 V(float a, float b, float c, float d) => new Vector4(a, b, c, d);

        /// <summary>A hand at rest.</summary>
        public static readonly HandShape Rest = Of(V(16, 24, 31, 38), V(26, 36, 44, 50), V(4, 0, -4, -9), new Vector3(0.78f, 0.52f, 0.36f), 12, 16);
        /// <summary>The free hand of a knife fighter: half closed, ready to grab or to parry.</summary>
        public static readonly HandShape Ready = Of(V(24, 36, 47, 56), V(40, 55, 66, 74), V(8, 1, -5, -12), new Vector3(0.78f, 0.36f, 0.52f), 18, 26);
        /// <summary>The free hand of a knife guard (01-02: the half open one read as a claw): a loose fist, all four bent, the thumb by the index.</summary>
        public static readonly HandShape Guard = Of(V(52, 58, 64, 70), V(64, 74, 80, 84), V(2, 0, -2, -4), new Vector3(0.90f, 0.30f, 0.32f), 22, 34);
        /// <summary>Walking and running: a loose fist.</summary>
        public static readonly HandShape Loose = Of(V(50, 60, 68, 74), V(68, 80, 86, 88), V(3, 0, -2, -5), new Vector3(0.74f, 0.38f, 0.56f), 22, 32);
        /// <summary>Open to seize something.</summary>
        public static readonly HandShape Seize = Of(V(6, 12, 18, 24), V(20, 28, 34, 40), V(9, 1, -6, -14), new Vector3(0.62f, 0.72f, 0.30f), 8, 14);
        /// <summary>A man in fear: the fingers stiff and bent, each at its own.</summary>
        public static readonly HandShape Fear = Of(V(8, 16, 26, 34), V(42, 52, 60, 68), V(9, 2, -5, -12), new Vector3(0.66f, 0.66f, 0.36f), 14, 24);
        public static readonly HandShape Claw = Of(V(24, 36, 44, 54), V(70, 82, 86, 90), V(6, 1, -3, -8), new Vector3(0.66f, 0.54f, 0.52f), 26, 40);
        /// <summary>The blow goes in: the hand jerks open, but never like a star.</summary>
        public static readonly HandShape Shock = Of(V(2, 9, 18, 27), V(22, 34, 44, 52), V(8, 1, -5, -11), new Vector3(0.68f, 0.66f, 0.32f), 8, 14);
        /// <summary>Gone slack.</summary>
        public static readonly HandShape Slack = Of(V(20, 32, 40, 48), V(32, 46, 55, 58), V(3, 0, -3, -7), new Vector3(0.80f, 0.46f, 0.40f), 14, 18);

        public static HandShape Lerp(in HandShape a, in HandShape b, float w) => Lerp(a, b, new Vector4(w, w, w, w), w);

        /// <summary>Each finger its own share of the way: no two move in the same instant.</summary>
        public static HandShape Lerp(in HandShape a, in HandShape b, Vector4 w, float thumbShare)
        {
            HandShape s;
            for (int f = 0; f < 4; f++) w[f] = Mathf.Clamp01(w[f]);
            s.mcp = a.mcp + Vector4.Scale(b.mcp - a.mcp, w);
            s.pip = a.pip + Vector4.Scale(b.pip - a.pip, w);
            s.dip = a.dip + Vector4.Scale(b.dip - a.dip, w);
            s.spread = a.spread + Vector4.Scale(b.spread - a.spread, w);
            s.thumb = Vector3.Slerp(a.thumb, b.thumb, thumbShare);
            s.thumbBend = Vector2.Lerp(a.thumbBend, b.thumbBend, thumbShare);
            return s;
        }

        /// <summary>The same way for all, but the index ahead and the little finger behind.</summary>
        public static HandShape Staggered(in HandShape a, in HandShape b, float w) =>
            Lerp(a, b, new Vector4(Soft(w * 1.24f), Soft(w * 1.24f - 0.08f), Soft(w * 1.24f - 0.16f), Soft(w * 1.24f - 0.24f)), Soft(w * 1.24f - 0.12f));

        private static float Soft(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>The small movement of a living hand: every finger in its own time. <paramref name="much"/>: degrees.</summary>
        public HandShape Alive(float t, float much, int seed)
        {
            var s = this;
            for (int f = 0; f < 4; f++)
            {
                float p = seed * 0.73f + f * 1.93f;
                float a = (Mathf.Sin(t * (2.1f + 0.47f * f) + p) + 0.5f * Mathf.Sin(t * (5.3f + 0.71f * f) + p * 2.3f)) * much;
                s.mcp[f] += a * 0.7f; s.pip[f] += a; s.dip[f] += a * 0.66f;
            }
            float th = Mathf.Sin(t * 1.7f + seed * 1.31f + 4f) * much;
            s.thumbBend.x += th * 0.6f; s.thumbBend.y += th;
            return s;
        }
    }

    /// <summary>The fifteen bones of one hand, looked up once. Posing makes no garbage.</summary>
    internal sealed class LR2Hand
    {
        private static readonly HumanBodyBones[] Left =
        {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
        };
        private static readonly HumanBodyBones[] Right =
        {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
        };

        private readonly Transform _hand;
        private readonly Transform[] _b = new Transform[15];
        private readonly bool _left;

        public Transform Hand => _hand;

        private LR2Hand(Transform hand, bool left) { _hand = hand; _left = left; }

        public static LR2Hand Of(Func<HumanBodyBones, Transform> get, Transform hand, bool left)
        {
            if (hand == null) return null;
            var ids = left ? Left : Right;
            var h = new LR2Hand(hand, left);
            for (int i = 0; i < 15; i++) h._b[i] = get(ids[i]);
            return h._b[0] != null && h._b[3] != null && h._b[9] != null ? h : null;
        }

        /// <summary><paramref name="along"/>: wrist to middle knuckle; <paramref name="side"/>: to the thumb's side; <paramref name="palm"/>: out of the palm.</summary>
        public bool Axes(out Vector3 along, out Vector3 side, out Vector3 palm)
        {
            along = (_b[3].position - _hand.position).normalized;
            side = Vector3.ProjectOnPlane(_b[0].position - _b[9].position, along).normalized;
            palm = Vector3.Cross(along, side) * (_left ? -1f : 1f);
            return palm.sqrMagnitude > 0.5f;
        }

        public void Pose(in HandShape s, float weight, Action<Transform> keep = null)
        {
            if (weight < 0.005f || _hand == null || _b[0] == null || !Axes(out Vector3 along, out Vector3 side, out Vector3 palm)) return;
            for (int f = 0; f < 4; f++)
            {
                Vector3 root = Quaternion.AngleAxis(s.spread[f], Vector3.Cross(along, side)) * along;
                Vector3 axis = Vector3.Cross(root, palm);
                float sum = s.mcp[f];
                Turn(f * 3, Quaternion.AngleAxis(sum, axis) * root, weight, keep);
                sum += s.pip[f];
                Turn(f * 3 + 1, Quaternion.AngleAxis(sum, axis) * root, weight, keep);
                sum += s.dip[f];
                Turn(f * 3 + 2, Quaternion.AngleAxis(sum, axis) * root, weight, keep);
            }
            Vector3 thumb = (along * s.thumb.x + side * s.thumb.y + palm * s.thumb.z).normalized;
            Vector3 to = (palm * 0.55f - side * 0.80f + along * 0.15f).normalized;
            Turn(12, thumb, weight, keep);
            thumb = Vector3.RotateTowards(thumb, to, s.thumbBend.x * Mathf.Deg2Rad, 0f);
            Turn(13, thumb, weight, keep);
            Turn(14, Vector3.RotateTowards(thumb, to, s.thumbBend.y * Mathf.Deg2Rad, 0f), weight, keep);
        }

        // where the bone after this one is; a tip without an end bone goes on as it sits on its parent
        private Vector3 Next(int i)
        {
            var b = _b[i];
            if (i % 3 < 2 && _b[i + 1] != null) return _b[i + 1].position;
            if (b.childCount > 0) return b.GetChild(0).position;
            return b.position + b.rotation * b.localPosition.normalized * (Vector3.Distance(b.position, b.parent.position) * 0.85f);
        }

        private void Turn(int i, Vector3 want, float weight, Action<Transform> keep)
        {
            var b = _b[i];
            if (b == null) return;
            keep?.Invoke(b);
            Vector3 now = Next(i) - b.position;
            if (now.sqrMagnitude < 1e-9f) return;
            b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, want), weight) * b.rotation;
        }

        // ------------------------------------------------------------------ a grip that touches
        private static readonly float[] Thick = { 0.012f, 0.010f, 0.009f };
        private const float Step = 7f, McpMost = 88f, PipMost = 102f, DipMost = 68f;

        private HandShape _grip;
        private bool _gripped;
        private int _turnOf;
        private readonly float[] _len = new float[15];
        private bool _measured;

        private void Measure()
        {
            if (_measured) return;
            _measured = true;
            for (int i = 0; i < 15; i++) _len[i] = _b[i] != null ? Vector3.Distance(Next(i), _b[i].position) : 0.022f;
        }

        /// <summary>Every finger bends, knuckle first, until it lies on <paramref name="on"/>; one that finds nothing closes as a grip does.
        /// Two fingers a frame are looked at again, and each moves at its own pace.</summary>
        public HandShape Wrap(LR2Surface on, in HandShape open, float dt)
        {
            if (_hand == null || _b[0] == null || !Axes(out Vector3 along, out Vector3 side, out Vector3 palm)) return open;
            Measure();
            if (!_gripped) _grip = open;
            for (int k = 0; k < (_gripped ? 2 : 5); k++)
            {
                int f = _gripped ? _turnOf++ % 5 : k;
                if (f == 4) { WrapThumb(on, open, along, side, palm, dt); continue; }
                int at = f * 3;
                if (_b[at] == null) continue;
                Vector3 knuckle = _b[at].position, root = Quaternion.AngleAxis(open.spread[f], Vector3.Cross(along, side)) * along, axis = Vector3.Cross(root, palm);
                on.Around(knuckle, _len[at] + _len[at + 1] + _len[at + 2] + 0.03f);
                float mcp = open.mcp[f], pip = open.pip[f], dip = open.dip[f];
                // in it from the start: the knuckle lifts and the finger stays arched, as a hand that digs in; only then it stretches
                pip = Mathf.Max(pip, 34f); dip = pip * 0.66f;
                while (mcp > -28f && !Free(on, at, knuckle, root, axis, mcp, pip, dip)) mcp -= Step;
                while (pip > 6f && !Free(on, at, knuckle, root, axis, mcp, pip, dip)) { pip -= Step; dip = pip * 0.66f; }
                while (mcp + Step <= McpMost && Free(on, at, knuckle, root, axis, mcp + Step, pip, dip)) mcp += Step;
                while (pip + Step <= PipMost && Free(on, at, knuckle, root, axis, mcp, pip + Step, Mathf.Max(dip, (pip + Step) * 0.66f))) { pip += Step; dip = Mathf.Max(dip, pip * 0.66f); }
                while (dip + Step <= DipMost && Free(on, at, knuckle, root, axis, mcp, pip, dip + Step)) dip += Step;
                float pace = (420f - 45f * f) * (_gripped ? dt * 2.5f : 10f);
                _grip.mcp[f] = Mathf.MoveTowards(_grip.mcp[f], mcp, pace);
                _grip.pip[f] = Mathf.MoveTowards(_grip.pip[f], pip, pace);
                _grip.dip[f] = Mathf.MoveTowards(_grip.dip[f], dip, pace);
                _grip.spread[f] = open.spread[f] * 0.6f;
            }
            _gripped = true;
            return _grip;
        }

        private static bool Free(LR2Surface on, int at, Vector3 p, Vector3 root, Vector3 axis, float a, float b, float c, float[] len)
        {
            for (int j = 0; j < 3; j++)
            {
                Vector3 d = Quaternion.AngleAxis(j == 0 ? a : j == 1 ? a + b : a + b + c, axis) * root * len[at + j];
                if (on.Hits(p + d * 0.55f, Thick[j]) || on.Hits(p + d, Thick[j])) return false;
                p += d;
            }
            return true;
        }

        private bool Free(LR2Surface on, int at, Vector3 p, Vector3 root, Vector3 axis, float a, float b, float c) => Free(on, at, p, root, axis, a, b, c, _len);

        // the thumb comes round from beside the hand to meet the fingers, and stops where it touches
        private void WrapThumb(LR2Surface on, in HandShape open, Vector3 along, Vector3 side, Vector3 palm, float dt)
        {
            if (_b[12] == null) return;
            Vector3 root = _b[12].position, to = (palm * 0.55f - side * 0.80f + along * 0.15f).normalized;
            on.Around(root, _len[12] + _len[13] + _len[14] + 0.03f);
            Vector3 across = new Vector3(0.66f, 0.18f, 0.73f).normalized;
            Vector3 best = open.thumb;
            Vector2 bend = open.thumbBend;
            bool Clear(Vector3 first, Vector2 two)
            {
                Vector3 p = root, d = (along * first.x + side * first.y + palm * first.z).normalized;
                for (int j = 0; j < 3; j++)
                {
                    if (j > 0) d = Vector3.RotateTowards(d, to, (j == 1 ? two.x : two.y) * Mathf.Deg2Rad, 0f);
                    Vector3 step = d * _len[12 + j];
                    if (j > 0 && (on.Hits(p + step * 0.55f, Thick[j]) || on.Hits(p + step, Thick[j]))) return false;
                    p += step;
                }
                return true;
            }
            Vector3 start = open.thumb;
            for (int i = 0; i < 5 && !Clear(start, bend); i++) start = new Vector3(start.x, start.y, start.z - 0.14f).normalized;     // not into him
            best = start;
            for (int i = 1; i <= 6; i++)
            {
                Vector3 next = Vector3.Slerp(start, across, i / 6f);
                if (!Clear(next, bend)) break;
                best = next;
            }
            while (bend.x < 45f && Clear(best, new Vector2(bend.x + Step, bend.y))) bend.x += Step;
            while (bend.y < 60f && Clear(best, new Vector2(bend.x, bend.y + Step))) bend.y += Step;
            float pace = _gripped ? dt * 2.5f : 10f;
            _grip.thumb = Vector3.RotateTowards(_grip.thumb, best, 5f * pace, 0f);
            _grip.thumbBend = Vector2.MoveTowards(_grip.thumbBend, bend, 300f * pace);
        }
    }

    /// <summary>The skin and gear of a man near one place, taken once and carried by the bone there.</summary>
    internal sealed class LR2Surface
    {
        private static readonly System.Collections.Generic.List<Vector3> s_verts = new System.Collections.Generic.List<Vector3>(40000);
        private static readonly System.Collections.Generic.List<int> s_tris = new System.Collections.Generic.List<int>(120000);
        private static Mesh s_bake;

        private const int Most = 1200;
        private readonly Vector3[] _local = new Vector3[Most * 3], _world = new Vector3[Most * 3];
        private readonly int[] _near = new int[Most];
        private int _count, _nearCount, _worldFrame = -1;
        private Transform _bone;

        public bool Ready => _count > 0;
        public bool Taken => _bone != null;

        public void Take(Component man, Transform bone, Vector3 at, float radius)
        {
            _bone = bone; _count = 0; _worldFrame = -1;
            foreach (var skin in man.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.sharedMesh == null || skin.GetComponentInParent<LR2.Weapons.LR2Item>() != null) continue;
                if (skin.bounds.SqrDistance(at) > radius * radius) continue;
                if (s_bake == null) s_bake = new Mesh { name = "LR2 grip surface", hideFlags = HideFlags.HideAndDontSave };
                skin.BakeMesh(s_bake, true);
                Add(s_bake, skin.transform.localToWorldMatrix, at, radius);
            }
            foreach (var filter in man.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || !filter.TryGetComponent(out MeshRenderer r) || !r.enabled) continue;
                if (filter.GetComponentInParent<LR2.Weapons.LR2Item>() != null || r.bounds.SqrDistance(at) > radius * radius) continue;
                Add(filter.sharedMesh, filter.transform.localToWorldMatrix, at, radius);
            }
        }

        private void Add(Mesh mesh, Matrix4x4 m, Vector3 at, float radius)
        {
            mesh.GetVertices(s_verts);
            Vector3 centre = m.inverse.MultiplyPoint3x4(at);
            float r = radius / Mathf.Max(1e-4f, m.lossyScale.x);
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(s_tris, sub);
                for (int i = 0; i + 2 < s_tris.Count && _count < Most; i += 3)
                {
                    Vector3 a = s_verts[s_tris[i]], b = s_verts[s_tris[i + 1]], c = s_verts[s_tris[i + 2]];
                    if ((a - centre).sqrMagnitude > r * r && (b - centre).sqrMagnitude > r * r && (c - centre).sqrMagnitude > r * r) continue;
                    _local[_count * 3] = _bone.InverseTransformPoint(m.MultiplyPoint3x4(a));
                    _local[_count * 3 + 1] = _bone.InverseTransformPoint(m.MultiplyPoint3x4(b));
                    _local[_count * 3 + 2] = _bone.InverseTransformPoint(m.MultiplyPoint3x4(c));
                    _count++;
                }
            }
        }

        private void Carry()
        {
            if (_worldFrame == Time.frameCount) return;
            _worldFrame = Time.frameCount;
            var m = _bone.localToWorldMatrix;
            for (int i = 0; i < _count * 3; i++) _world[i] = m.MultiplyPoint3x4(_local[i]);
        }

        /// <summary>Only what is within <paramref name="radius"/> of <paramref name="at"/> is asked until the next call.</summary>
        public void Around(Vector3 at, float radius)
        {
            Carry();
            _nearCount = 0;
            for (int i = 0; i < _count; i++)
            {
                Vector3 a = _world[i * 3], b = _world[i * 3 + 1], c = _world[i * 3 + 2], mid = (a + b + c) / 3f;
                float size = Mathf.Max((a - mid).sqrMagnitude, Mathf.Max((b - mid).sqrMagnitude, (c - mid).sqrMagnitude));
                float reach = radius + Mathf.Sqrt(size);
                if ((mid - at).sqrMagnitude < reach * reach) _near[_nearCount++] = i * 3;
            }
        }

        public bool Hits(Vector3 p, float thick)
        {
            float t2 = thick * thick;
            for (int k = 0; k < _nearCount; k++)
            {
                int i = _near[k];
                if ((Closest(p, _world[i], _world[i + 1], _world[i + 2]) - p).sqrMagnitude < t2) return true;
            }
            return false;
        }

        /// <summary>The first thing met going <paramref name="dir"/> from <paramref name="from"/>.</summary>
        public bool Ray(Vector3 from, Vector3 dir, float most, out float far)
        {
            far = most;
            Around(from + dir * (most * 0.5f), most * 0.5f);
            for (int k = 0; k < _nearCount; k++)
            {
                int i = _near[k];
                Vector3 a = _world[i], e1 = _world[i + 1] - a, e2 = _world[i + 2] - a, pv = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, pv);
                if (det > -1e-12f && det < 1e-12f) continue;
                float inv = 1f / det;
                Vector3 tv = from - a;
                float u = Vector3.Dot(tv, pv) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 qv = Vector3.Cross(tv, e1);
                float v = Vector3.Dot(dir, qv) * inv;
                if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, qv) * inv;
                if (t >= 0f && t < far) far = t;
            }
            return far < most;
        }

        private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }
    }
}
