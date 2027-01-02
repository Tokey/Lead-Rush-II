// B320: time warp (server-side rewind, "lag compensation"). No bone is ever moved: each hit box has a copy on its own
// layer, and a rewound shot is traced against the copies, posed where the hit boxes were at the shooter's view time.
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>The hit boxes of one soldier over the last second, and their rewound copies.</summary>
    public sealed class NetRewindBody
    {
        public const int Depth = 192;           // frames kept: 1.4 s at the highest record rate
        public const float KeepSeconds = 1.0f;
        public const double RecordInterval = 1.0 / 135.0; // a faster server does not shorten the history

        public Combatant owner;
        private readonly Transform[] _src;
        private readonly Transform[] _proxy;
        private readonly Collider[] _proxyCol;
        private readonly Vector3[] _baseScale;
        private readonly HitZone[] _zone;
        private readonly double[] _time = new double[Depth];
        private readonly Vector3[] _root = new Vector3[Depth];
        private readonly bool[] _alive = new bool[Depth];
        private readonly Vector3[][] _pos = new Vector3[Depth][];
        private readonly Quaternion[][] _rot = new Quaternion[Depth][];
        private int _head, _count;
        private bool _posed;
        private readonly GameObject _holder;

        public int Boxes => _src.Length;
        public double Oldest => _count > 0 ? _time[(_head - _count + Depth) % Depth] : double.MaxValue;
        public double Newest => _count > 0 ? _time[(_head - 1 + Depth) % Depth] : double.MinValue;

        public NetRewindBody(Combatant c)
        {
            owner = c;
            var boxes = c.GetComponentsInChildren<Hitbox>(true);
            _src = new Transform[boxes.Length];
            _proxy = new Transform[boxes.Length];
            _proxyCol = new Collider[boxes.Length];
            _baseScale = new Vector3[boxes.Length];
            _zone = new HitZone[boxes.Length];
            _holder = new GameObject("[Rewind] " + c.DisplayName);
            for (int i = 0; i < boxes.Length; i++)
            {
                var src = boxes[i].GetComponent<Collider>();
                _src[i] = boxes[i].transform;
                var go = new GameObject(boxes[i].name);
                go.transform.SetParent(_holder.transform, false);
                Collider copy = null;
                if (src is CapsuleCollider cc)
                {
                    var n = go.AddComponent<CapsuleCollider>();
                    n.center = cc.center; n.radius = cc.radius; n.height = cc.height; n.direction = cc.direction; copy = n;
                }
                else if (src is BoxCollider bc)
                {
                    var n = go.AddComponent<BoxCollider>();
                    n.center = bc.center; n.size = bc.size; copy = n;
                }
                else if (src is SphereCollider sc)
                {
                    var n = go.AddComponent<SphereCollider>();
                    n.center = sc.center; n.radius = sc.radius; copy = n;
                }
                else if (src != null)
                {
                    var n = go.AddComponent<BoxCollider>();
                    n.center = go.transform.InverseTransformPoint(src.bounds.center); n.size = src.bounds.size; copy = n;
                }
                var hb = go.AddComponent<Hitbox>();
                hb.Configure(boxes[i].Owner != null ? boxes[i].Owner : c.Health, boxes[i].Zone);
                go.layer = LR2Layers.Rewind;
                _zone[i] = boxes[i].Zone;
                _baseScale[i] = _src[i].lossyScale;
                go.transform.localScale = _baseScale[i];
                if (copy != null) copy.enabled = false;
                _proxy[i] = go.transform;
                _proxyCol[i] = copy;
            }
            for (int f = 0; f < Depth; f++) { _pos[f] = new Vector3[boxes.Length]; _rot[f] = new Quaternion[boxes.Length]; }
        }

        public void Destroy()
        {
            if (_holder != null) Object.Destroy(_holder);
        }

        /// <summary>Stores this frame's poses. Call after animation (late update).</summary>
        public void Record(double time)
        {
            if (owner == null) return;
            if (_count > 0 && time - Newest < RecordInterval && owner.IsAlive == _alive[(_head - 1 + Depth) % Depth]) return;
            int f = _head;
            _time[f] = time;
            _root[f] = owner.Position;
            _alive[f] = owner.IsAlive;
            var p = _pos[f]; var r = _rot[f];
            for (int i = 0; i < _src.Length; i++)
            {
                if (_src[i] == null) continue;
                _src[i].GetPositionAndRotation(out p[i], out r[i]);
            }
            _head = (_head + 1) % Depth;
            if (_count < Depth) _count++;
        }

        private int Index(int fromOldest) => (_head - _count + fromOldest + Depth * 2) % Depth;

        /// <summary>Where the soldier's root was at a time (for the broad test and for the view-time ghost).</summary>
        public bool RootAt(double time, out Vector3 root, out bool alive)
        {
            root = default; alive = false;
            if (!Find(time, out int a, out int b, out float t)) return false;
            root = Vector3.LerpUnclamped(_root[a], _root[b], t);
            alive = t < 0.5f ? _alive[a] : _alive[b];
            return true;
        }

        private bool Find(double time, out int a, out int b, out float t)
        {
            a = b = 0; t = 0f;
            if (_count == 0) return false;
            int lo = 0, hi = _count - 1;
            if (time <= _time[Index(lo)]) { a = b = Index(lo); return true; }
            if (time >= _time[Index(hi)]) { a = b = Index(hi); return true; }
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_time[Index(mid)] <= time) lo = mid; else hi = mid;
            }
            a = Index(lo); b = Index(hi);
            double span = _time[b] - _time[a];
            t = span > 1e-9 ? (float)((time - _time[a]) / span) : 0f;
            // no blend across a death, a respawn or any other jump: the nearer frame is used whole
            if (_alive[a] != _alive[b] || (_root[a] - _root[b]).sqrMagnitude > 4f)
            {
                if (t < 0.5f) b = a; else a = b;
                t = 0f;
            }
            return true;
        }

        /// <summary>Puts the copies where the hit boxes were at <paramref name="time"/> and switches them on.</summary>
        public bool Pose(double time)
        {
            if (!Find(time, out int a, out int b, out float t)) return false;
            bool alive = t < 0.5f ? _alive[a] : _alive[b];
            if (!alive) return false; // a body that was dead at that time is not a target
            var pa = _pos[a]; var pb = _pos[b]; var ra = _rot[a]; var rb = _rot[b];
            for (int i = 0; i < _proxy.Length; i++)
            {
                if (_proxyCol[i] == null) continue;
                _proxy[i].SetPositionAndRotation(Vector3.LerpUnclamped(pa[i], pb[i], t), Quaternion.SlerpUnclamped(ra[i], rb[i], t));
                _proxyCol[i].enabled = true;
            }
            _posed = true;
            return true;
        }

        /// <summary>Scales the copies (attribute scaling: larger hit boxes for a shooter with more lag).</summary>
        public void Scale(float factor)
        {
            for (int i = 0; i < _proxy.Length; i++)
                if (_proxy[i] != null) _proxy[i].localScale = _baseScale[i] * factor;
        }

        public bool IsPosed => _posed;

        /// <summary>The same place of the same hit box on the body as it stands now.</summary>
        public Vector3 ToLive(Vector3 point)
        {
            int best = -1; float near = float.MaxValue;
            for (int i = 0; i < _proxyCol.Length; i++)
            {
                if (_proxyCol[i] == null || !_proxyCol[i].enabled || _src[i] == null) continue;
                float d = (_proxyCol[i].ClosestPoint(point) - point).sqrMagnitude;
                if (d < near) { near = d; best = i; }
            }
            return best < 0 ? point : _src[best].TransformPoint(_proxy[best].InverseTransformPoint(point));
        }

        /// <summary>The middle of the first posed copy of a zone (bullet magnetism aims at the rewound head and chest).</summary>
        public bool PosedPoint(HitZone zone, out Vector3 point)
        {
            point = default;
            if (!_posed) return false;
            for (int i = 0; i < _proxyCol.Length; i++)
                if (_zone[i] == zone && _proxyCol[i] != null) { point = _proxyCol[i].bounds.center; return true; }
            return false;
        }

        public void Unpose()
        {
            if (!_posed) return;
            _posed = false;
            for (int i = 0; i < _proxyCol.Length; i++)
                if (_proxyCol[i] != null) _proxyCol[i].enabled = false;
        }
    }

    /// <summary>All soldiers' hit box history on the server, and the rewound trace.</summary>
    public sealed class NetRewind
    {
        private readonly Dictionary<Combatant, NetRewindBody> _bodies = new Dictionary<Combatant, NetRewindBody>();
        private readonly List<NetRewindBody> _posed = new List<NetRewindBody>();
        public static readonly int RewoundMask = (LR2Layers.BulletMask & ~(1 << LR2Layers.Hitbox)) | (1 << LR2Layers.Rewind);
        public int LastPosed { get; private set; }
        private static NetRewind s_inTrace;     // the one whose copies stand in the past just now

        /// <summary>A point of a hit found against the past, moved to where that part of the man is now; outside a rewound trace, as it is.</summary>
        public static Vector3 LivePoint(Combatant victim, Vector3 point)
        {
            var body = s_inTrace?.Body(victim);
            return body != null && body.IsPosed ? body.ToLive(point) : point;
        }

        public void Add(Combatant c) { if (c != null && !_bodies.ContainsKey(c)) _bodies[c] = new NetRewindBody(c); }
        public void Remove(Combatant c) { if (c != null && _bodies.TryGetValue(c, out var b)) { b.Destroy(); _bodies.Remove(c); } }
        public NetRewindBody Body(Combatant c) => c != null && _bodies.TryGetValue(c, out var b) ? b : null;

        public void Clear()
        {
            foreach (var b in _bodies.Values) b.Destroy();
            _bodies.Clear();
            _posed.Clear();
            s_inTrace = null;
            Ballistics.TraceMask = LR2Layers.BulletMask;
        }

        public void Record(double time)
        {
            foreach (var b in _bodies.Values) b.Record(time);
        }

        /// <summary>
        /// Before a trace: every other soldier near the line gets its copies posed at <paramref name="time"/>, and the
        /// bullet mask swaps the live hit boxes for the copies. Soldiers far from the line are left out; they cannot be hit.
        /// </summary>
        public void Begin(Combatant shooter, double time, Vector3 origin, Vector3 direction, float range, float boxScale)
        {
            // a trace that ended in an error must not leave its bodies in the world
            for (int i = 0; i < _posed.Count; i++) { _posed[i].Unpose(); _posed[i].Scale(1f); }
            _posed.Clear();
            foreach (var kv in _bodies)
            {
                var body = kv.Value;
                if (kv.Key == null || kv.Key == shooter) continue;
                if (!body.RootAt(time, out Vector3 root, out bool alive) || !alive) continue;
                Vector3 centre = root + Vector3.up * 0.9f;
                float along = Mathf.Clamp(Vector3.Dot(centre - origin, direction), 0f, range);
                if ((origin + direction * along - centre).sqrMagnitude > 3.0f * 3.0f) continue;
                if (!body.Pose(time)) continue;
                _posed.Add(body); // first: End puts the size back for those in the list only
                if (Mathf.Abs(boxScale - 1f) > 0.001f) body.Scale(boxScale);
            }
            LastPosed = _posed.Count;
            s_inTrace = this;
            Physics.SyncTransforms();
            Ballistics.TraceMask = RewoundMask;
        }

        public void End(float boxScale)
        {
            for (int i = 0; i < _posed.Count; i++)
            {
                _posed[i].Unpose();
                if (Mathf.Abs(boxScale - 1f) > 0.001f) _posed[i].Scale(1f);
            }
            _posed.Clear();
            s_inTrace = null;
            Ballistics.TraceMask = LR2Layers.BulletMask;
        }
    }
}
