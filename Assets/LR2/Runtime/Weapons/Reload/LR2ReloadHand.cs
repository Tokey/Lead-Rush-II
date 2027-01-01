using LR2.Characters;
using UnityEngine;

namespace LR2.Weapons.Reload
{
    /// <summary>
    /// One hand of the animated skeleton, measured once: where its palm looks, how long its fingers are. From that a grip that is written
    /// down as "the palm lies here, the fingers point there" becomes the place of the wrist and the bends of all finger joints. The
    /// fingers are closed joint by joint until they lie on the part, so the same words hold a thin magazine and a thick ammunition box.
    /// </summary>
    public sealed class LR2ReloadHand
    {
        public const int Joints = 15;                   // thumb, index, middle, ring, little; three each
        private const float Skin = 0.0095f, ThumbSkin = 0.0105f, PalmThick = 0.019f;    // metres from bone to skin, glove on

        private static readonly HumanBodyBones[] LeftFirst = { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal },
            RightFirst = { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };

        public readonly bool ok;
        private readonly Vector3 _ahead, _palm, _index;         // in the space of the hand bone: to the knuckles, out of the palm, to the index finger
        private readonly float _length;                         // wrist to the middle knuckle
        private readonly Vector3[] _from = new Vector3[5];      // first joints
        private readonly float[] _long = new float[Joints];
        private readonly Quaternion[] _was = new Quaternion[Joints], _parent = new Quaternion[5];
        private readonly Vector3[] _way = new Vector3[Joints];
        public readonly Quaternion[] open = new Quaternion[Joints];

        /// <summary>The bone of a joint (finger 0 the thumb to 4 the little one).</summary>
        public static Transform Bone(Animator animator, bool right, int finger, int joint) =>
            LR2Bones.Get(animator, (HumanBodyBones)((int)(right ? RightFirst : LeftFirst)[finger] + joint));

        public LR2ReloadHand(Animator animator, bool right)
        {
            Transform hand = LR2Bones.Get(animator, right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            if (hand == null) return;
            Quaternion back = Quaternion.Inverse(hand.rotation);
            Vector3 In(Vector3 p) => back * (p - hand.position);
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    var bone = Bone(animator, right, f, j);
                    if (bone == null) return;
                    var next = j < 2 ? Bone(animator, right, f, j + 1) : bone.childCount > 0 ? bone.GetChild(0) : null;
                    int i = f * 3 + j;
                    if (j == 0) { _from[f] = In(bone.position); _parent[f] = back * bone.parent.rotation; }
                    _was[i] = back * bone.rotation;
                    Vector3 way = next != null ? In(next.position) - In(bone.position) : Vector3.zero;
                    if (way.sqrMagnitude < 1e-6f) way = _way[i - 1] * (_long[i - 1] * 0.8f);
                    _long[i] = way.magnitude;
                    _way[i] = way.normalized;
                }
            _length = _from[2].magnitude;
            _ahead = _from[2].normalized;
            Vector3 little = _from[4] - _from[1], palm = Vector3.Cross(_ahead, little).normalized;
            _palm = right ? -palm : palm;
            _index = -Vector3.ProjectOnPlane(little, _ahead).normalized;
            Bends(open, new Vector3(12f, 20f, 12f), 0.15f, 12f);
            ok = true;
        }

        public string Describe() => $"hand {_length * 100f:0.0} cm, middle finger {_long[6] * 100f:0.0} {_long[7] * 100f:0.0} {_long[8] * 100f:0.0}, thumb {_long[0] * 100f:0.0} {_long[1] * 100f:0.0} {_long[2] * 100f:0.0}";

        /// <summary>Wrist (in the gun's axes) and finger bends of a grip. Boxes: what the fingers may not go into. Returns the widest gap between the
        /// finger tips and the thing in metres (-1 when there is nothing to measure).</summary>
        public float Take(LR2ReloadScript.Grip g, Bounds[] boxes, int count, Quaternion[] bends, out Pose wrist)
        {
            Vector3 fingers = g.fingers.normalized, palm = Vector3.ProjectOnPlane(g.palm, fingers).normalized;
            Quaternion turn = Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(_ahead, _palm));
            Vector3 touch = _ahead * (_length * 0.62f) + _palm * (PalmThick + g.gap);
            Vector3 curl = g.curl;
            switch (g.form)
            {
                case LR2ReloadScript.Form.Flat: Bends(bends, curl == Vector3.zero ? new Vector3(-4f, 12f, 8f) : curl, 0.1f, 6f); break;
                case LR2ReloadScript.Form.Relaxed: Bends(bends, curl == Vector3.zero ? new Vector3(22f, 34f, 18f) : curl, 0.35f, 12f); break;
                case LR2ReloadScript.Form.Fist:
                    Bends(bends, curl == Vector3.zero ? new Vector3(74f, 88f, 50f) : curl, 0.9f, 30f);
                    touch = _ahead * (_length * 0.95f) + _palm * 0.012f;      // it strikes with the heel of the closed hand, little finger side
                    touch -= _index * 0.045f;
                    break;
                case LR2ReloadScript.Form.Hook:
                    if (curl == Vector3.zero) curl = new Vector3(42f, 62f, 34f);
                    Bends(bends, curl, 0.35f, 18f);
                    touch = _from[2] + Along(curl.x) * _long[6] + Along(curl.x + curl.y * 0.5f) * (_long[7] * 0.3f) + _palm * (Skin + g.gap);    // in the bend of the fingers
                    break;
                case LR2ReloadScript.Form.Pinch:
                    if (curl == Vector3.zero) curl = new Vector3(46f, 40f, 18f);
                    Bends(bends, curl, 0.75f, 16f);
                    touch = Tip(1, curl) + (Along(curl.x + curl.y + curl.z + 90f)) * Skin;
                    Thumb(bends, touch + Along(curl.x + curl.y + curl.z + 90f) * ThumbSkin);
                    for (int f = 3; f < 5; f++) Finger(bends, f, curl.x + 8f * (f - 2), curl.y + 12f * (f - 2), curl.z + 10f);
                    break;
                case LR2ReloadScript.Form.Thumb:
                    Bends(bends, curl == Vector3.zero ? new Vector3(58f, 74f, 40f) : curl, 0f, 0f);
                    touch = _from[0] + (_ahead * 0.8f + _palm * 0.45f + _index * 0.3f).normalized * (_long[0] + _long[1] + _long[2]);
                    Thumb(bends, touch);
                    touch += _palm * 0.006f;
                    break;
            }
            wrist = new Pose(g.at - turn * touch, turn);
            float gap = -1f;
            if (g.form == LR2ReloadScript.Form.Wrap && count > 0) gap = Close(bends, wrist, boxes, count, curl);
            if (g.form == LR2ReloadScript.Form.Fist ? g.thumb.x < 0f || g.thumb.x >= 2f : g.thumb.x >= 2f) Tuck(bends, curl, g.form);
            else if (g.thumb.x >= 0f)
            {
                Vector3 a = ThumbWay(g.thumb.x), b = (a * Mathf.Cos(g.thumb.y * Mathf.Deg2Rad) + (_palm * 0.4f + _ahead * 0.6f).normalized * Mathf.Sin(g.thumb.y * Mathf.Deg2Rad)).normalized;
                SetThumb(bends, a, b, (b + (_palm * 0.4f + _ahead * 0.6f) * 0.4f).normalized);
            }
            return gap;
        }

        private Vector3 Along(float degrees) { float a = degrees * Mathf.Deg2Rad; return _ahead * Mathf.Cos(a) + _palm * Mathf.Sin(a); }

        private Vector3 Tip(int f, Vector3 curl) => _from[f] + Along(curl.x) * _long[f * 3] + Along(curl.x + curl.y) * _long[f * 3 + 1] + Along(curl.x + curl.y + curl.z) * _long[f * 3 + 2];

        private Vector3 Spread(int f) { float a = (2.2f - f) * 4f * Mathf.Deg2Rad; return (_ahead * Mathf.Cos(a) + _index * Mathf.Sin(a)).normalized; }

        /// <summary>A whole hand from three bends; the thumb from 0 (beside the index finger) to 1 (across the palm).</summary>
        private void Bends(Quaternion[] to, Vector3 curl, float across, float thumbBend)
        {
            for (int f = 1; f < 5; f++) Finger(to, f, curl.x + 2f * (f - 1), curl.y + 2f * (f - 1), curl.z);
            Vector3 a = ThumbWay(across), fold = Vector3.Cross(a, _index).normalized;
            if (Vector3.Dot(fold, _palm) < 0f) fold = -fold;
            Vector3 b = (a * Mathf.Cos(thumbBend * Mathf.Deg2Rad) + _ahead * Mathf.Sin(thumbBend * Mathf.Deg2Rad)).normalized;
            SetThumb(to, a, b, (b + _ahead * 0.15f).normalized);
        }

        private Vector3 ThumbWay(float across) => Vector3.Slerp((_ahead * 0.72f + _index * 0.62f + _palm * 0.25f).normalized, (_palm * 0.90f + _ahead * 0.38f + _index * 0.22f).normalized, across);

        private void SetThumb(Quaternion[] to, Vector3 a, Vector3 b, Vector3 c)
        {
            Quaternion r0 = Quaternion.FromToRotation(_way[0], a) * _was[0], r1 = Quaternion.FromToRotation(_way[1], b) * _was[1], r2 = Quaternion.FromToRotation(_way[2], c) * _was[2];
            to[0] = Quaternion.Inverse(_parent[0]) * r0;
            to[1] = Quaternion.Inverse(r0) * r1;
            to[2] = Quaternion.Inverse(r1) * r2;
        }

        /// <summary>The thumb's tip goes to this point, its joints bent a little outwards.</summary>
        private void Thumb(Quaternion[] to, Vector3 tip)
        {
            float a = _long[0], b = _long[1] + _long[2];
            Vector3 way = tip - _from[0];
            float far = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.002f, a + b - 0.0005f);
            way.Normalize();
            float c = Mathf.Acos(Mathf.Clamp((a * a + far * far - b * b) / (2f * a * far), -1f, 1f));
            Vector3 side = Vector3.ProjectOnPlane(_index, way).normalized, first = way * Mathf.Cos(c) + side * Mathf.Sin(c);
            Vector3 second = (way * far - first * a).normalized;
            SetThumb(to, first, second, second);
        }

        /// <summary>The thumb put away: in a fist over the middle bone of the index finger, otherwise along its first bone, so that it does not stick out.</summary>
        private void Tuck(Quaternion[] to, Vector3 curl, LR2ReloadScript.Form form)
        {
            if (curl == Vector3.zero) curl = form == LR2ReloadScript.Form.Fist ? new Vector3(74f, 88f, 50f) : form == LR2ReloadScript.Form.Relaxed ? new Vector3(22f, 34f, 18f) : new Vector3(-4f, 12f, 8f);
            if (form == LR2ReloadScript.Form.Fist)
                Thumb(to, _from[1] + Along(curl.x) * _long[3] + Along(curl.x + curl.y) * (_long[4] * 0.5f) + Along(curl.x + curl.y - 90f) * (Skin + ThumbSkin) - _index * 0.012f);
            else
                Thumb(to, _from[1] + Along(curl.x) * (_long[3] * 0.55f) + _index * 0.014f + _palm * 0.006f);
        }

        private void Finger(Quaternion[] to, int f, float a, float b, float c)
        {
            Vector3 ahead = Spread(f);
            Quaternion before = _parent[f];
            float sum = 0f;
            for (int j = 0; j < 3; j++)
            {
                sum += j == 0 ? a : j == 1 ? b : c;
                int i = f * 3 + j;
                Vector3 way = ahead * Mathf.Cos(sum * Mathf.Deg2Rad) + _palm * Mathf.Sin(sum * Mathf.Deg2Rad);
                Quaternion now = Quaternion.LookRotation(way, _index) * Quaternion.Inverse(Quaternion.LookRotation(_way[i], _index)) * _was[i];
                to[i] = Quaternion.Inverse(before) * now;
                before = now;
            }
        }

        // ---- closing the fingers on a thing

        private static float Far(Vector3 p, Bounds[] boxes, int count)
        {
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Vector3 c = p - boxes[i].center, e = boxes[i].extents, q = new Vector3(Mathf.Abs(c.x) - e.x, Mathf.Abs(c.y) - e.y, Mathf.Abs(c.z) - e.z);
                best = Mathf.Min(best, Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(0f, Mathf.Max(q.x, Mathf.Max(q.y, q.z))));
            }
            return best;
        }

        private float Close(Quaternion[] to, in Pose wrist, Bounds[] boxes, int count, Vector3 most)
        {
            if (most == Vector3.zero) most = new Vector3(88f, 96f, 62f);
            float widest = 0f;
            Pose w = wrist;
            bool Free(Vector3 from, Vector3 way, float len, float skin)
            {
                for (int s = 1; s <= 3; s++) if (Far(w.position + w.rotation * (from + way * (len * (0.34f + 0.22f * s))), boxes, count) < skin) return false;
                return true;
            }
            for (int f = 1; f < 5; f++)
            {
                Vector3 at = _from[f], ahead = Spread(f), bend = Vector3.zero;
                float sum = 0f;
                for (int j = 0; j < 3; j++)
                {
                    float len = _long[f * 3 + j], a = j == 0 ? -12f : 0f;
                    Vector3 Way(float d) => ahead * Mathf.Cos(d * Mathf.Deg2Rad) + _palm * Mathf.Sin(d * Mathf.Deg2Rad);
                    while (a < most[j] && Free(at, Way(sum + a + 2f), len, Skin)) a += 2f;
                    bend[j] = a;
                    sum += a;
                    at += Way(sum) * len;
                }
                Finger(to, f, bend.x, bend.y, bend.z);
                if (f < 4) widest = Mathf.Max(widest, Far(w.position + w.rotation * at, boxes, count) - Skin);
            }
            // the thumb goes over to the other side until it touches, then its tip folds on
            float across = 0f;
            while (across < 1f && Free(_from[0], ThumbWay(across + 0.04f), _long[0], ThumbSkin)) across += 0.04f;
            Vector3 first = ThumbWay(across), at1 = _from[0] + first * _long[0], goal = (_palm * 0.75f + _ahead * 0.65f).normalized;
            float fold = 0f;
            while (fold < 0.9f && Free(at1, Vector3.Slerp(first, goal, fold + 0.05f), _long[1], ThumbSkin)) fold += 0.05f;
            Vector3 second = Vector3.Slerp(first, goal, fold), at2 = at1 + second * _long[1], last = (_ahead * 0.8f + _palm * 0.5f - _index * 0.2f).normalized;
            float tip = 0f;
            while (tip < 0.9f && Free(at2, Vector3.Slerp(second, last, tip + 0.05f), _long[2], ThumbSkin)) tip += 0.05f;
            Vector3 third = Vector3.Slerp(second, last, tip);
            SetThumb(to, first, second, third);
            return Mathf.Max(widest, Far(w.position + w.rotation * (at2 + third * _long[2]), boxes, count) - ThumbSkin);
        }
    }
}
