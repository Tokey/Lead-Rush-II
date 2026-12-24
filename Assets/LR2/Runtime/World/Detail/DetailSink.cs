using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Takes the triangles of a family. A piece (<see cref="Begin"/> to <see cref="End"/>) is what comes off as a whole; it holds all its
    /// levels, in one or more materials. Points go in as host space metres, or in a space of the caller's choice (<see cref="At"/>).
    /// The normals decide which side a triangle faces, so the order of its corners does not matter; triangles without area are dropped.
    /// </summary>
    public sealed class DetailSink
    {
        public sealed class Piece
        {
            public DetailHost Host;
            public string Family;
            public bool Shadow, Indoor;
            public float EndsAt;
            /// <summary>Not 0: all pieces of one number (and one shadow setting) are one mesh of their own, not cut into cells.</summary>
            public int Group;
            /// <summary>Where it is held: rects on walls (x along, y up from the foot, in metres). Empty: it stays while its host stands.</summary>
            public readonly List<(DetailHost wall, Rect area)> Fixes = new List<(DetailHost, Rect)>(1);
            public readonly List<Part> Parts = new List<Part>(1);
            public Vector3 Min = new Vector3(1e9f, 1e9f, 1e9f), Max = new Vector3(-1e9f, -1e9f, -1e9f);
            public int Triangles(int level) { int n = 0; foreach (var p in Parts) n += p.Index[Math.Min(level, p.Index.Length - 1)].Count / 3; return n; }
        }

        /// <summary>The triangles of a piece in one material: one set of points for all levels, one index list per level.</summary>
        public sealed class Part
        {
            public DetailMat Mat;
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<Vector4> Tan = new List<Vector4>();
            public List<int>[] Index;
            internal readonly Dictionary<Key, int> Seen = new Dictionary<Key, int>();
        }

        internal readonly struct Key : IEquatable<Key>
        {
            private readonly Vector3 _p, _n; private readonly Vector2 _u;
            public Key(Vector3 p, Vector3 n, Vector2 u) { _p = p; _n = n; _u = u; }
            public bool Equals(Key o) => _p.x == o._p.x && _p.y == o._p.y && _p.z == o._p.z && _n.x == o._n.x && _n.y == o._n.y && _n.z == o._n.z && _u.x == o._u.x && _u.y == o._u.y;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() { unchecked { return ((_p.x.GetHashCode() * 397 ^ _p.y.GetHashCode()) * 397 ^ _p.z.GetHashCode()) * 397 ^ (_n.x.GetHashCode() * 31 + _n.y.GetHashCode()) * 31 + _n.z.GetHashCode() + _u.x.GetHashCode() * 7 + _u.y.GetHashCode() * 13; } }
        }

        public readonly List<Piece> Pieces = new List<Piece>();
        /// <summary>Number of levels of what is drawn now: 5, or 4 for things under 80 cm.</summary>
        public int Levels => _lod.Levels;
        public DetailHost Host { get; private set; }
        public int Now { get; private set; }

        private DetailLod _lod = DetailLod.Cell;
        private string _family = "";
        private Piece _piece;
        private Part _part;
        private Matrix4x4 _at = Matrix4x4.identity;
        private bool _plain = true;
        private Vector3 _u = new Vector3(1f, 0f, 0f), _v = new Vector3(0f, 1f, 0f);

        /// <summary>Texture coordinates come in metres; this says what is stored: u = scale.x * x + offset.x, v = scale.y * y + offset.y, or with
        /// <paramref name="turn"/> u from y and v from x. Only materials that are not mapped in world space need it (wood, crate boards,
        /// glass, hazard stripes). Holds until the next call or Begin.</summary>
        public void Uv(Vector2 scale, Vector2 offset, bool turn = false)
        {
            _u = turn ? new Vector3(0f, scale.x, offset.x) : new Vector3(scale.x, 0f, offset.x);
            _v = turn ? new Vector3(scale.y, 0f, offset.y) : new Vector3(0f, scale.y, offset.y);
        }

        public void Start(DetailHost h, string family, DetailLod lod)
        {
            if (_piece != null) End();
            Host = h; _family = family; _lod = lod; At = Matrix4x4.identity;
        }

        // ------------------------------------------------------------------------------------------------ levels

        /// <summary>Metres that are one pixel at the nearest place from which this level is seen. What is smaller may go.</summary>
        public float Error(int level) => _lod.Error[level];
        public float Near(int level) => _lod.Near[level];

        // ------------------------------------------------------------------------------------------------ pieces

        /// <summary>Begins a piece. <paramref name="endsAt"/>: gone past this distance in metres (0: never; things under 12 cm: 25).
        /// <paramref name="indoor"/>: inside a building (dry); left out: as the host. Keep pieces under 5 m.</summary>
        public void Begin(DetailMat mat, bool shadow = false, float endsAt = 0f, bool? indoor = null)
        {
            if (_piece != null) End();
            _piece = new Piece { Host = Host, Family = _family, Shadow = shadow, EndsAt = endsAt, Indoor = indoor ?? (Host != null && Host.Indoor) };
            Uv(new Vector2(1f, 1f), default);
            Now = 0;
            Mat(mat);
        }

        /// <summary>The piece goes into the mesh of this number (not 0) instead of the cell it lies in: things far off or large that would
        /// else make many renderers.</summary>
        public void Group(int number) => _piece.Group = number;

        /// <summary>What was written at level 0 is shown at every level: for things so simple that there is nothing to leave out.</summary>
        public void SameAllLevels()
        {
            foreach (var p in _piece.Parts)
                for (int i = 1; i < p.Index.Length; i++) { p.Index[i].Clear(); p.Index[i].AddRange(p.Index[0]); }
        }

        /// <summary>From here on in another material, still the same piece.</summary>
        public void Mat(DetailMat mat)
        {
            if (_piece == null) throw new InvalidOperationException("Mat without Begin");
            foreach (var p in _piece.Parts) if (p.Mat == mat) { _part = p; return; }
            _part = new Part { Mat = mat, Index = new List<int>[Levels] };
            for (int i = 0; i < Levels; i++) _part.Index[i] = new List<int>();
            _piece.Parts.Add(_part);
        }
        public DetailMat MatNow => _part.Mat;

        /// <summary>The piece is held here on the wall it is drawn for (wall metres). It goes when half of all its areas are gone.</summary>
        public void Fix(Rect wallMetres) => _piece.Fixes.Add((Host, wallMetres));
        /// <summary>The same on another wall.</summary>
        public void Fix(DetailHost wall, Rect wallMetres) => _piece.Fixes.Add((wall, wallMetres));

        public void End()
        {
            if (_piece == null) return;
            _piece.Parts.RemoveAll(p => p.P.Count == 0);
            if (_piece.Parts.Count > 0)
            {
                foreach (var p in _piece.Parts) Tangents(p);
                Pieces.Add(_piece);
            }
            _piece = null; _part = null;
        }

        // ------------------------------------------------------------------------------------------------ space

        /// <summary>Space of the points that come in, to host space. Rotation, place and mirror only, no scale.</summary>
        public Matrix4x4 At { get => _at; set { _at = value; _plain = value == Matrix4x4.identity; } }
        /// <summary>The same for a space given by its matrix to the world, such as that of a wall line or an opening.</summary>
        public void AtWorld(Matrix4x4 toWorld) => At = Inverse(Host.ToWorld) * toWorld;

        public static Matrix4x4 Matrix(Vector3 origin, Vector3 x, Vector3 y, Vector3 z)
        {
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(x.x, x.y, x.z, 0f)); m.SetColumn(1, new Vector4(y.x, y.y, y.z, 0f));
            m.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f)); m.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
            return m;
        }
        public static Matrix4x4 Matrix(Vector3 origin, Quaternion q) => Matrix(origin, q * Vector3.right, q * Vector3.up, q * Vector3.forward);
        /// <summary>Inverse of a matrix without scale.</summary>
        public static Matrix4x4 Inverse(Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2), o = m.GetColumn(3);
            return Matrix(new Vector3(-Vector3.Dot(o, x), -Vector3.Dot(o, y), -Vector3.Dot(o, z)), new Vector3(x.x, y.x, z.x), new Vector3(x.y, y.y, z.y), new Vector3(x.z, y.z, z.z));
        }

        // ------------------------------------------------------------------------------------------------ triangles

        /// <summary>Chooses the level that is written now. False: the piece is not shown there, write nothing.</summary>
        public bool Level(int level)
        {
            Now = level;
            return level < Levels && (_piece.EndsAt <= 0f || level == 0 || _lod.Near[level] < _piece.EndsAt);
        }

        /// <summary>A corner; the same corner given again is stored once, also across levels.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public int V(Vector3 p, Vector3 n, Vector2 uv)
        {
            if (!_plain) { p = _at.MultiplyPoint3x4(p); n = _at.MultiplyVector(n); }
            float m = n.magnitude;
            n = m > 1e-12f ? n / m : Vector3.up;
            uv = new Vector2(uv.x * _u.x + uv.y * _u.y + _u.z, uv.x * _v.x + uv.y * _v.y + _v.z);
            var k = new Key(p, n, uv);
            var t = _part;
            if (t.Seen.TryGetValue(k, out int i)) return i;
            i = t.P.Count;
            t.Seen[k] = i;
            t.P.Add(p); t.N.Add(n); t.Uv.Add(uv);
            _piece.Min = Vector3.Min(_piece.Min, p); _piece.Max = Vector3.Max(_piece.Max, p);
            return i;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public void T(int a, int b, int c)
        {
            if (a == b || b == c || a == c) return;
            var t = _part;
            Vector3 x = Vector3.Cross(t.P[b] - t.P[a], t.P[c] - t.P[a]);
            // thinner than a hundredth of a millimetre over its longest side: nothing to see
            float longest = Mathf.Max((t.P[b] - t.P[a]).sqrMagnitude, Mathf.Max((t.P[c] - t.P[a]).sqrMagnitude, (t.P[c] - t.P[b]).sqrMagnitude));
            if (x.sqrMagnitude < longest * 1e-10f || longest < 1e-10f) return;
            var l = t.Index[Now];
            l.Add(a);
            if (Vector3.Dot(x, t.N[a] + t.N[b] + t.N[c]) >= 0f) { l.Add(b); l.Add(c); } else { l.Add(c); l.Add(b); }
        }

        /// <summary>Corners round the outline.</summary>
        public void Q(int a, int b, int c, int d) { T(a, b, c); T(a, c, d); }

        /// <summary>A flat triangle facing <paramref name="n"/>; texture coordinates in metres along its first side.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            Vector3 u = (b - a).normalized, v = Vector3.Cross(n.normalized, u);
            Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v));
            T(V(a, n, Uv(a)), V(b, n, Uv(b)), V(c, n, Uv(c)));
        }

        /// <summary>A flat four-sided face facing <paramref name="n"/>, corners round the outline.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            Vector3 u = (b - a).normalized, v = Vector3.Cross(n.normalized, u);
            Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v));
            Q(V(a, n, Uv(a)), V(b, n, Uv(b)), V(c, n, Uv(c)), V(d, n, Uv(d)));
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static void Tangents(Part p)
        {
            int n = p.P.Count;
            var t = new Vector3[n]; var b = new Vector3[n];
            foreach (var l in p.Index)
                for (int i = 0; i < l.Count; i += 3)
                {
                    int x = l[i], y = l[i + 1], z = l[i + 2];
                    Vector3 e = p.P[y] - p.P[x], f = p.P[z] - p.P[x];
                    float u1 = p.Uv[y].x - p.Uv[x].x, v1 = p.Uv[y].y - p.Uv[x].y, u2 = p.Uv[z].x - p.Uv[x].x, v2 = p.Uv[z].y - p.Uv[x].y;
                    float d = u1 * v2 - u2 * v1;
                    if (Mathf.Abs(d) < 1e-14f) continue;
                    // weighted by the face, so a large face decides over a chamfer
                    float s = Mathf.Sign(d);
                    Vector3 tu = (e * v2 - f * v1) * s, tv = (f * u1 - e * u2) * s;
                    t[x] += tu; t[y] += tu; t[z] += tu; b[x] += tv; b[y] += tv; b[z] += tv;
                }
            for (int i = 0; i < n; i++)
            {
                Vector3 m = p.N[i], a = t[i] - m * Vector3.Dot(m, t[i]);
                if (a.sqrMagnitude < 1e-20f) a = Vector3.Cross(m, Mathf.Abs(m.y) < 0.9f ? Vector3.up : Vector3.right);
                a = a / a.magnitude;
                p.Tan.Add(new Vector4(a.x, a.y, a.z, Vector3.Dot(Vector3.Cross(m, a), b[i]) < 0f ? -1f : 1f));
            }
        }
    }
}
