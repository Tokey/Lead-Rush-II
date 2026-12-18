using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B274 (user 12-16: "the killcam and players view should be identical", "the only diff in killcam vs player view should be the
    /// inputs"): what one soldier saw, frame by frame, up to 166 times a second: the eye, the field of view, the gun in front of it, the
    /// hands on the gun and every moving part of the gun (bolt, magazine, charging handle). The killcam took all of this 60 times a
    /// second together with the whole body, and the gun's parts not at all: a kick that rises within 25 ms fell between two pictures,
    /// and the bolt and the magazine stood still in the replay. The body is still kept at 60 per second by the director: behind the
    /// gun only the arms are seen, and those are led to the hands that are kept here.
    /// </summary>
    internal sealed class LR2ViewTrack
    {
        /// <summary>One rendered frame through the eyes of a soldier.</summary>
        internal struct Frame
        {
            public float time;
            public Vector3 eye;
            public Quaternion look;
            public float fov;
            public LR2Firearm gun;
            public Vector3 gunAt;
            public Quaternion gunTurn;
            public bool hands;
            public Vector3 leftAt, rightAt;         // hands in the space of the gun, metres
            public Quaternion leftTurn, rightTurn;
        }

        // 4.8 s at the fastest pace. The replay starts 1.7 s after the kill and shows from 2.0 s before it, so 3.7 s must still be here.
        private const int Frames = 800;
        private const float Shortest = 1f / 166f;   // s between two frames
        private const int MostParts = 14;
        private const float Gap = 0.25f;            // s without a frame: dead, or a long stall; nothing is drawn across it

        private static readonly Dictionary<LR2Firearm, Transform[]> Parts = new Dictionary<LR2Firearm, Transform[]>();

        private readonly SoldierController _who;
        private readonly GenericBoneMirror _mirror;
        private readonly Frame[] _ring = new Frame[Frames];
        private readonly Vector3[] _at = new Vector3[Frames * MostParts];
        private readonly Quaternion[] _turn = new Quaternion[Frames * MostParts];
        private int _head, _count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Parts.Clear();

        internal LR2ViewTrack(SoldierController who)
        {
            _who = who;
            who.TryGetComponent(out _mirror);
        }

        internal SoldierController Who => _who;
        internal int Count => _count;

        private int Slot(int k) => (_head - _count + k + 2 * Frames) % Frames;

        /// <summary>The moving parts of a gun: the bones of its skinned meshes and what these hang on, up to the gun itself.</summary>
        internal static Transform[] PartsOf(LR2Firearm gun)
        {
            if (gun == null) return System.Array.Empty<Transform>();
            if (Parts.TryGetValue(gun, out var known)) return known;
            if (Parts.Count > 128) Parts.Clear();                       // guns of matches long over
            var found = new List<Transform>(MostParts);
            foreach (var skin in gun.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var bone in skin.bones)
                    for (var t = bone; t != null && t != gun.transform && !found.Contains(t); t = t.parent) found.Add(t);
            if (found.Count > MostParts)
            {
                Debug.LogWarning($"[LR2] Replay: {gun.name} has {found.Count} moving parts, {MostParts} are kept");
                found.RemoveRange(MostParts, found.Count - MostParts);
            }
            return Parts[gun] = found.ToArray();
        }

        /// <summary>Takes down this frame. Runs after everything that moves the soldier, its gun and its eyes (the director's LateUpdate).</summary>
        internal void Record(float now)
        {
            if (_who == null || _who.IsDead) return;
            if (_count > 0 && now - _ring[Slot(_count - 1)].time < Shortest) return;
            var view = _who.ViewCamera;
            if (view == null || !view.gameObject.activeInHierarchy) return;

            ref var f = ref _ring[_head];
            f = default;
            f.time = now;
            view.transform.GetPositionAndRotation(out f.eye, out f.look);
            f.fov = view.fieldOfView;
            f.gunTurn = f.leftTurn = f.rightTurn = Quaternion.identity;
            var gun = _who.ActiveFirearm;
            if (gun != null)
            {
                f.gun = gun;
                gun.transform.GetPositionAndRotation(out f.gunAt, out f.gunTurn);
                var parts = PartsOf(gun);
                int first = _head * MostParts;
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null) parts[i].GetLocalPositionAndRotation(out _at[first + i], out _turn[first + i]);
                Transform left = _mirror != null ? _mirror.VisualLeftHand : null, right = _mirror != null ? _mirror.VisualRightHand : null;
                if (left != null && right != null)
                {
                    f.hands = true;
                    Quaternion back = Quaternion.Inverse(f.gunTurn);
                    left.GetPositionAndRotation(out var p, out var q);
                    f.leftAt = back * (p - f.gunAt);
                    f.leftTurn = back * q;
                    right.GetPositionAndRotation(out p, out q);
                    f.rightAt = back * (p - f.gunAt);
                    f.rightTurn = back * q;
                }
            }
            _head = (_head + 1) % Frames;
            if (_count < Frames) _count++;
        }

        /// <summary>The two frames around a moment and how far it lies between them. Outside the recording the nearest frame counts.</summary>
        internal bool Find(float time, out int a, out int b, out float t)
        {
            a = b = 0;
            t = 0f;
            if (_count == 0) return false;
            int low = 0, high = _count - 1;
            if (time <= _ring[Slot(0)].time) { a = b = Slot(0); return true; }
            if (time >= _ring[Slot(high)].time) { a = b = Slot(high); return true; }
            while (high - low > 1)
            {
                int mid = (low + high) >> 1;
                if (_ring[Slot(mid)].time <= time) low = mid; else high = mid;
            }
            a = Slot(low);
            b = Slot(high);
            float span = _ring[b].time - _ring[a].time;
            // a soldier that died and came back, or was put somewhere else: one of the two frames, never something between them
            if (span > Gap || (_ring[b].eye - _ring[a].eye).sqrMagnitude > 4f)
            {
                if (time - _ring[a].time <= _ring[b].time - time) b = a; else a = b;
                return true;
            }
            t = span > 1e-5f ? (time - _ring[a].time) / span : 0f;
            return true;
        }

        /// <summary>The first and the last moment kept.</summary>
        internal float First => _count > 0 ? _ring[Slot(0)].time : float.MaxValue;
        internal float Last => _count > 0 ? _ring[Slot(_count - 1)].time : float.MinValue;

        internal Frame Mix(int a, int b, float t)
        {
            var x = _ring[a];
            if (a == b || t <= 0f) return x;
            ref var y = ref _ring[b];
            x.time = Mathf.Lerp(x.time, y.time, t);
            x.eye = Vector3.LerpUnclamped(x.eye, y.eye, t);
            x.look = Quaternion.SlerpUnclamped(x.look, y.look, t);
            x.fov = Mathf.LerpUnclamped(x.fov, y.fov, t);
            if (!ReferenceEquals(x.gun, y.gun) || x.gun is null) return x;
            x.gunAt = Vector3.LerpUnclamped(x.gunAt, y.gunAt, t);
            x.gunTurn = Quaternion.SlerpUnclamped(x.gunTurn, y.gunTurn, t);
            if (!x.hands || !y.hands) return x;
            x.leftAt = Vector3.LerpUnclamped(x.leftAt, y.leftAt, t);
            x.leftTurn = Quaternion.SlerpUnclamped(x.leftTurn, y.leftTurn, t);
            x.rightAt = Vector3.LerpUnclamped(x.rightAt, y.rightAt, t);
            x.rightTurn = Quaternion.SlerpUnclamped(x.rightTurn, y.rightTurn, t);
            return x;
        }

        /// <summary>Puts the copies of a gun's parts where the parts were. The copies come in the order of <see cref="PartsOf"/>.</summary>
        internal void Pose(int a, int b, float t, Transform[] copies)
        {
            if (copies == null) return;
            if (!ReferenceEquals(_ring[a].gun, _ring[b].gun)) b = a;
            int from = a * MostParts, to = b * MostParts;
            for (int i = 0; i < copies.Length && i < MostParts; i++)
            {
                if (copies[i] == null) continue;
                if (from == to) copies[i].SetLocalPositionAndRotation(_at[from + i], _turn[from + i]);
                else copies[i].SetLocalPositionAndRotation(Vector3.LerpUnclamped(_at[from + i], _at[to + i], t), Quaternion.SlerpUnclamped(_turn[from + i], _turn[to + i], t));
            }
        }

        /// <summary>
        /// Check of B274: how far a replay built from pictures taken at most 60 times a second (the old recorder) strays from what was on
        /// the screen, between two moments. For every frame kept here, the old recorder's two neighbouring pictures are blended, as the
        /// old replay did, and compared with the frame: the view's direction, and the gun's turn against the view (the kick as seen).
        /// </summary>
        internal string Compare60(float from, float to)
        {
            var keep = new List<int>(256);
            float next = float.MinValue;
            int n = 0;
            for (int k = 0; k < _count; k++)
            {
                int s = Slot(k);
                float time = _ring[s].time;
                if (time < from || time > to) continue;
                n++;
                if (time >= next) { keep.Add(s); next = time + 1f / 60f; }
            }
            if (n < 4 || keep.Count < 2) return $"too few frames ({n})";
            float maxView = 0f, sumView = 0f, maxGun = 0f, sumGun = 0f, swing = 0f;
            Quaternion firstKick = Quaternion.identity;
            int counted = 0, j = 0;
            for (int k = 0; k < _count; k++)
            {
                int s = Slot(k);
                ref var f = ref _ring[s];
                if (f.time < _ring[keep[0]].time || f.time > _ring[keep[keep.Count - 1]].time || f.gun == null) continue;
                while (j < keep.Count - 2 && _ring[keep[j + 1]].time < f.time) j++;
                ref var a = ref _ring[keep[j]];
                ref var b = ref _ring[keep[j + 1]];
                if (!ReferenceEquals(a.gun, f.gun) || !ReferenceEquals(b.gun, f.gun)) continue;
                float t = b.time - a.time > 1e-5f ? Mathf.Clamp01((f.time - a.time) / (b.time - a.time)) : 0f;
                Quaternion look = Quaternion.Slerp(a.look, b.look, t), gun = Quaternion.Slerp(a.gunTurn, b.gunTurn, t);
                // Quaternion.Angle gives 0 below about 0.16 degrees (the first runs, build hud5, read 0.000 everywhere)
                float view = Degrees(look, f.look);
                Quaternion seen = Quaternion.Inverse(f.look) * f.gunTurn;
                float kick = Degrees(Quaternion.Inverse(look) * gun, seen);
                if (counted == 0) firstKick = seen;
                swing = Mathf.Max(swing, Degrees(firstKick, seen));
                maxView = Mathf.Max(maxView, view); sumView += view;
                maxGun = Mathf.Max(maxGun, kick); sumGun += kick;
                counted++;
            }
            if (counted == 0) return "no frames with a gun";
            float span = Mathf.Max(1e-3f, to - from);
            return FormattableString.Invariant($"{n} frames in {span:0.00} s ({n / span:0} per second, the old recorder kept {keep.Count}); old replay off by view max {maxView:0.000} mean {sumView / counted:0.000} deg, gun against the view max {maxGun:0.000} mean {sumGun / counted:0.000} deg; the gun turned against the view by up to {swing:0.00} deg");
        }

        /// <summary>The angle between two turns in degrees, exact also for very small ones.</summary>
        private static float Degrees(Quaternion a, Quaternion b)
        {
            Quaternion d = Quaternion.Inverse(a) * b;
            float v = Mathf.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
            return 2f * Mathf.Atan2(v, Mathf.Abs(d.w)) * Mathf.Rad2Deg;
        }

        /// <summary>The frames that lie between two moments (for checks).</summary>
        internal int FramesBetween(float from, float to)
        {
            int n = 0;
            for (int k = 0; k < _count; k++)
            {
                float time = _ring[Slot(k)].time;
                if (time >= from && time <= to) n++;
            }
            return n;
        }
    }
}
