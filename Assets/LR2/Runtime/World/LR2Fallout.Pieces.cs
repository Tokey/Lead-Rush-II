using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// The pieces that fly and stay. One mesh for each material holds all of them: it is written again while any of them moves (about two
    /// and a half seconds after a blow) and not touched afterwards. They fly on real paths, bounce off what they meet and come to rest on a
    /// flat side; walls stop them, so nobody is hit behind one. They are no obstacle.
    /// </summary>
    internal sealed partial class LR2Fallout
    {
        private const float Tick = 1f / 30f, LongestFlight = 6f, OneHitIn = 0.3f;

        private struct Form { public Vector3[] v, n; public Vector2[] uv; public int[] tri; public Vector3 half; public float kg; public bool strewn; }

        private struct Bit
        {
            public Vector3 at, was, speed, spin;
            public Quaternion turn, before;
            public Form form;
            public int first;                    // its first corner in the mesh
            public float mass, wide;
            public byte state;                   // 0 waits, 1 flies, 2 lies, 3 lies and is written, 4 is strewn soon
            public float due;                    // strewn at this time, when the dust has come so far
        }

        private sealed class Heap
        {
            public GameObject go;
            public Mesh mesh;
            public Bit[] bits;
            public Vector3[] v, n;
            public int next;                     // the first that waits
            public bool dirty;
        }

        private readonly List<Heap> _heaps = new List<Heap>();
        private float _clock, _flightEnds = -1f;
        private bool _hurts;
        private Combatant _by;
        private readonly Dictionary<Combatant, float> _hitAt = new Dictionary<Combatant, float>();

        /// <summary>Soldiers hit by a flying piece in this map.</summary>
        public static int Hits { get; private set; }
        public static int Flying { get { int k = 0; if (s_it != null) foreach (var h in s_it._heaps) foreach (var b in h.bits) if (b.state == 1) k++; return k; } }
        public static int Thrown { get { int k = 0; if (s_it != null) foreach (var h in s_it._heaps) k += h.next; return k; } }

        /// <summary>What a piece does to a soldier. A brick hurts (10 to 35), a lump of 15 kg at 6 m/s can kill, crumbs do nothing.</summary>
        public static float Harm(float mass, float speed)
        {
            if (mass < 0.8f || speed < 3f) return 0f;
            float joule = 0.5f * mass * speed * speed;
            if (mass >= 15f && speed >= 6f) return Mathf.Min(160f, 70f + (joule - 270f) * 0.14f);
            return Mathf.Clamp(6f + 29f * Mathf.Sqrt(joule / 230f), 10f, mass < 5f ? 35f : 60f);
        }

        private void MakePieces(Kind kind, Material brick, Material core, Material steel, Material dark)
        {
            // how many of each for a whole fall: large and small lumps, long steel, sheets, cables, crumbs
            if (kind == Kind.Brick)
            {
                AddHeap("bricks", brick, (330, Bricks), (130, HalfBricks));
                AddHeap("broken brick", core, (230, HalfBricks), (60, Lumps), (14, Slabs));
                // what lies all over the place afterwards; it is not seen flying, the dust comes first
                AddHeap("bricks that lie about", brick, (260, Lies(Bricks)), (240, Lies(HalfBricks)));
                AddHeap("rubble that lies about", core, (330, Lies(HalfBricks)), (110, Lies(Lumps)), (260, Lies(Small)), (620, Crumbs));
            }
            else
            {
                AddHeap("concrete", core, (kind == Kind.Concrete ? 130 : 115, Lumps), (kind == Kind.Concrete ? 22 : 18, Slabs), (kind == Kind.Concrete ? 260 : 240, Small));
                AddHeap("steel", steel, (95, Braces), (34, Sheets));
                AddHeap("dark steel", dark, (80, Rods), (26, Cables), (40, Bolts));
                AddHeap("rubble that lies about", core, (kind == Kind.Concrete ? 210 : 140, Lies(Lumps)), (kind == Kind.Concrete ? 420 : 300, Lies(Small)), (640, Crumbs));
                AddHeap("steel that lies about", steel, (70, Lies(Braces)), (24, Lies(Sheets)));
                AddHeap("dark steel that lies about", dark, (90, Lies(Rods)), (18, Lies(Cables)), (120, Lies(Bolts)));
            }
        }

        private delegate Form Maker(int k);
        private static Maker Lies(Maker of) => k => { var f = of(k + 1777); f.strewn = true; return f; };

        private void AddHeap(string name, Material mat, params (int count, Maker maker)[] what)
        {
            if (mat == null) return;
            int all = 0;
            foreach (var w in what) all += w.count;
            var h = new Heap { bits = new Bit[all] };
            // one of each kind in turn, so that every blow gets a mixture
            var left = new int[what.Length];
            var order = new List<Form>(all);
            for (int i = 0; i < all; i++)
            {
                int best = 0;
                float most = -1f;
                for (int q = 0; q < what.Length; q++)
                {
                    float share = 1f - left[q] / (float)what[q].count;
                    if (left[q] < what[q].count && share > most) { most = share; best = q; }
                }
                order.Add(what[best].maker(left[best]++ * 13 + best * 4001));
            }
            int corners = 0, tris = 0;
            foreach (var f in order) { corners += f.v.Length; tris += f.tri.Length; }
            h.v = new Vector3[corners];
            h.n = new Vector3[corners];
            var uv = new Vector2[corners];
            var tan = new Vector4[corners];
            var tri = new int[tris];
            if (corners > 65000) Debug.LogWarning($"[LR2] Levolution: too many corners in the heap of {name}");
            int c = 0, t = 0;
            for (int i = 0; i < all; i++)
            {
                var f = order[i];
                h.bits[i] = new Bit { form = f, first = c };
                for (int k = 0; k < f.v.Length; k++) { uv[c + k] = f.uv[k]; tan[c + k] = new Vector4(1f, 0f, 0f, 1f); h.n[c + k] = Vector3.up; }
                for (int k = 0; k < f.tri.Length; k++) tri[t++] = c + f.tri[k];
                c += f.v.Length;
            }
            h.mesh = new Mesh { name = "LR2 fallout " + name, hideFlags = HideFlags.DontSave };
            h.mesh.MarkDynamic();
            h.mesh.SetVertices(h.v);
            h.mesh.SetNormals(h.n);
            h.mesh.SetTangents(tan);
            h.mesh.SetUVs(0, uv);
            h.mesh.SetTriangles(tri, 0);
            h.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
            h.go = new GameObject("Fallout " + name) { layer = LR2Layers.Debris };
            h.go.SetActive(false);
            h.go.transform.SetParent(transform, false);
            h.go.AddComponent<MeshFilter>().sharedMesh = h.mesh;
            var r = h.go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            _heaps.Add(h);
        }

        private void FreePieces() { foreach (var h in _heaps) if (h.mesh != null) Destroy(h.mesh); }

        private void TakeBackPieces()
        {
            foreach (var h in _heaps)
            {
                for (int i = 0; i < h.next; i++) h.bits[i].state = 0;
                System.Array.Clear(h.v, 0, h.v.Length);
                h.next = 0;
                h.go.SetActive(false);
            }
            _flightEnds = -1f;
            _hitAt.Clear();
        }

        private void Throw(in Blow b, float since, bool hurts, Combatant by)
        {
            _hurts = hurts;
            _by = by;
            if (_flightEnds < 0f) _clock = Time.time - since;
            // the share of the whole that this blow gets: a fall has about 2.8 full blows
            float share = b.power / 2.8f;
            Vector3 line = b.along.sqrMagnitude > 0.01f ? b.along.normalized : b.push, beside = Vector3.Cross(Vector3.up, line).normalized;
            float side = Mathf.Max(0.4f, b.along.magnitude * 0.25f);
            for (int q = 0; q < _heaps.Count; q++)
            {
                var h = _heaps[q];
                int n = Mathf.Min(h.bits.Length - h.next, Mathf.RoundToInt(h.bits.Length * share));
                for (int i = 0; i < n; i++)
                {
                    int id = h.next++, s = b.seed * 17 + q * 5003 + i;
                    ref var p = ref h.bits[id];
                    float size = p.form.half.magnitude;
                    p.wide = Mathf.Min(0.3f, size * 0.6f);
                    float volume = 8f * p.form.half.x * p.form.half.y * p.form.half.z;
                    p.mass = p.form.kg > 0f ? p.form.kg : Mathf.Clamp(volume * (b.kind == Kind.Brick ? 1900f : 2300f) * 0.8f, 0.02f, 60f);
                    // most stay near; the light and the lucky go far
                    float a = R(s, 1, 0f, Mathf.PI * 2f), reach = Mathf.Pow(R(s, 2, 0f, 1f), 1.7f), light = Mathf.Clamp01(1.25f - size * 1.6f);
                    var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    float fast = (1.9f + 6.6f * reach * light + 2.6f * reach) * Mathf.Lerp(0.75f, 1.1f, b.power) * (1f + 0.35f * Vector3.Dot(dir, b.push));
                    float up = R(s, 3, 0.18f, 0.95f);
                    p.at = b.at + b.along * R(s, 4, -1f, 1f) + new Vector3(dir.x, 0f, dir.z) * R(s, 5, 0.1f, side + 0.6f) + Vector3.up * (0.12f + R(s, 6, 0f, 0.9f)) + beside * (Vector3.Dot(dir, beside) < 0f ? -b.wide : b.wide);
                    if (p.form.strewn)
                    {
                        // small ones, too many to fly: they lie there when the dust opens, thinner further out, the smallest furthest
                        float far = Mathf.Lerp(8f, 15f, b.power) * Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(size * 1.6f)) * Mathf.Pow(R(s, 13, 0.004f, 1f), 0.8f);
                        p.speed = dir * far;
                        p.due = Time.time - since + 0.12f + far * 0.055f;
                        p.turn = Quaternion.Euler(0f, R(s, 7, 0f, 360f), 0f);
                        p.at.y = b.at.y + 0.9f;
                        p.state = 4;
                        continue;
                    }
                    p.was = p.at;
                    p.speed = dir * (fast * Mathf.Cos(up)) + Vector3.up * (fast * Mathf.Sin(up) + 0.6f);
                    p.turn = p.before = Quaternion.Euler(R(s, 7, 0f, 360f), R(s, 8, 0f, 360f), R(s, 9, 0f, 360f));
                    p.spin = new Vector3(R(s, 10, -1f, 1f), R(s, 11, -1f, 1f), R(s, 12, -1f, 1f)) * Mathf.Min(900f, 90f + fast * 70f);
                    p.state = 1;
                }
                if (n > 0) { h.go.SetActive(true); h.dirty = true; }
            }
            _flightEnds = Mathf.Max(_flightEnds, Time.time - since + LongestFlight);
        }

        private void Fly()
        {
            if (_flightEnds < 0f) return;
            float now = Time.time;
            bool any = true, strews = false;
            int still = now - _clock > 1f ? 9000 : 45;       // so many in a frame (two rays each), all at once when a replay jumps
            foreach (var h in _heaps)
                for (int i = 0; i < h.next; i++)
                    if (h.bits[i].state == 4)
                    {
                        if (h.bits[i].due > now) { strews = true; continue; }
                        if (still-- <= 0) { strews = true; break; }
                        Strew(ref h.bits[i]);
                    }
            for (int guard = 0; _clock + Tick <= now && any && guard < 400; guard++)
            {
                _clock += Tick;
                any = false;
                bool last = _clock > _flightEnds;
                foreach (var h in _heaps)
                    for (int i = 0; i < h.next; i++)
                    {
                        if (h.bits[i].state != 1) continue;
                        any = true;
                        Move(ref h.bits[i], last);
                    }
            }
            float k = Mathf.Clamp01((now - _clock) / Tick);
            long from = LR2LevoClock.Begin;
            foreach (var h in _heaps) Write(h, k);
            LR2LevoClock.Took("meshes of the pieces", from);
            if (!any) { _clock = now; if (!strews) _flightEnds = -1f; }
        }

        /// <summary>What is strewn goes to its place at once: as far as nothing stands in the way, and down to the floor.</summary>
        private static void Strew(ref Bit p)
        {
            Vector3 way = p.speed;
            float l = way.magnitude;
            way /= Mathf.Max(0.01f, l);
            if (Physics.Raycast(p.at, way, out var wall, l, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) l = Mathf.Max(0f, wall.distance - 0.08f - 0.25f * (l - wall.distance) / (1f + l - wall.distance));
            Vector3 from = p.at + way * l;
            p.at = Vector3.down * 50f;
            p.state = 2;
            if (!Physics.Raycast(from, Vector3.down, out var floor, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || floor.normal.y < 0.6f || Goes(floor.collider)) return;
            // sunk a little into the dirt: a brick rests on its face, bent steel on its lowest edge
            p.at = floor.point + floor.normal * (p.form.half.y * (p.form.half.y > 0.03f ? 0.86f : 0.7f));
            p.turn = Quaternion.FromToRotation(Vector3.up, floor.normal) * p.turn;
        }

        /// <summary>Something that can break or roll away: what lay on it would hang in the air then.</summary>
        private static bool Goes(Collider c) => c != null && (c.attachedRigidbody != null || c.GetComponentInParent<DestructibleProp>() != null);

        private void Move(ref Bit p, bool last)
        {
            p.was = p.at;
            p.before = p.turn;
            p.speed += Physics.gravity * Tick;
            p.speed *= 1f - 0.12f * Tick;
            Vector3 step = p.speed * Tick;
            float l = step.magnitude;
            if (_hurts) Meets(p, step, l);
            if (l > 1e-4f && Physics.Raycast(p.at, step / l, out var hit, l + 0.03f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                float into = Vector3.Dot(p.speed, hit.normal), thin = Mathf.Min(p.form.half.x, Mathf.Min(p.form.half.y, p.form.half.z));
                Vector3 along = p.speed - hit.normal * into;
                p.at = hit.point + hit.normal * (thin + 0.004f);
                p.speed = along * 0.52f - hit.normal * (into * 0.24f);
                p.spin *= 0.55f;
                if (hit.normal.y > 0.6f && p.speed.sqrMagnitude < 0.9f && Goes(hit.collider))
                {
                    // it slides off a crate
                    Vector3 off = hit.point - hit.collider.bounds.center;
                    off.y = 0f;
                    p.speed = (off.sqrMagnitude > 1e-4f ? off.normalized : Vector3.right) * 1.5f + Vector3.up * 0.7f;
                    if (last) { p.at = Vector3.down * 50f; p.state = 2; }
                }
                else if (hit.normal.y > 0.6f && p.speed.sqrMagnitude < 0.9f)
                {
                    // on its flattest side, turned as it came
                    Vector3 flat = p.form.half.y <= p.form.half.x && p.form.half.y <= p.form.half.z ? Vector3.up : p.form.half.x <= p.form.half.z ? Vector3.right : Vector3.forward;
                    Vector3 now = p.turn * flat;
                    p.turn = Quaternion.FromToRotation(Vector3.Dot(now, hit.normal) < 0f ? -now : now, hit.normal) * p.turn;
                    p.state = 2;
                }
                return;
            }
            p.at += step;
            p.turn = Quaternion.Euler(p.spin * Tick) * p.turn;
            if (last || p.at.y < -12f) { p.state = 2; if (p.at.y < -12f || last) p.at = Vector3.down * 50f; }      // fell off the map
        }

        private void Meets(in Bit p, Vector3 step, float l)
        {
            float speed = p.speed.magnitude, harm = Harm(p.mass, speed);
            if (harm <= 0f || !LR2BigThing.Playing) return;       // after the end of the match nobody is hurt any more
            for (int i = Combatant.All.Count - 1; i >= 0; i--)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsAlive || c.Health == null) continue;
                Vector3 o = c.Position - p.at;
                if (o.x * o.x + o.z * o.z > 4f) continue;
                float k = l > 1e-4f ? Mathf.Clamp01(Vector3.Dot(new Vector3(o.x, 0f, o.z), new Vector3(step.x, 0f, step.z)) / Mathf.Max(1e-5f, step.x * step.x + step.z * step.z)) : 0f;
                Vector3 at = p.at + step * k;
                float x = at.x - c.Position.x, z = at.z - c.Position.z, wide = 0.26f + p.wide * 0.5f, high = at.y - c.Position.y;
                if (x * x + z * z > wide * wide || high < 0f || high > Mathf.Max(0.35f, c.HeadPosition.y - c.Position.y + 0.12f)) continue;
                if (_hitAt.TryGetValue(c, out float was) && _clock - was < OneHitIn) continue;
                _hitAt[c] = _clock;
                Hits++;
                var info = new DamageInfo
                {
                    amount = harm, type = DamageType.Environment, zone = HitZone.Generic, attacker = _by, source = gameObject, weaponName = LR2BigThing.Cause,
                    point = at, normal = -p.speed / speed, direction = p.speed / speed, distance = 0f, force = Mathf.Min(80f, p.mass * speed)
                };
                c.Health.ApplyDamage(ref info);
            }
        }

        private static void Write(Heap h, float k)
        {
            bool wrote = false;
            for (int i = 0; i < h.next; i++)
            {
                ref var p = ref h.bits[i];
                if (p.state != 1 && p.state != 2) continue;
                bool lies = p.state == 2;
                Vector3 at = lies ? p.at : Vector3.LerpUnclamped(p.was, p.at, k);
                Quaternion q = lies ? p.turn : Quaternion.Slerp(p.before, p.turn, k);
                var v = p.form.v;
                var n = p.form.n;
                for (int c = 0, o = p.first; c < v.Length; c++, o++) { h.v[o] = at + q * v[c]; h.n[o] = q * n[c]; }
                if (lies) p.state = 3;
                wrote = true;
            }
            if (!wrote && !h.dirty) return;
            h.dirty = false;
            h.mesh.SetVertices(h.v);
            h.mesh.SetNormals(h.n);
        }

        // ------------------------------------------------------------------------------------------------ their forms

        private static float F(int k, int n, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(k, n, 7331));

        private static Form Of(LR2SteelShape s)
        {
            var f = new Form { v = s.V.ToArray(), n = s.N.ToArray(), uv = s.Uv.ToArray(), tri = s.Part[0].ToArray() };
            foreach (var p in f.v) f.half = Vector3.Max(f.half, new Vector3(Mathf.Abs(p.x), Mathf.Abs(p.y), Mathf.Abs(p.z)));
            return f;
        }

        private static Form Heavy(LR2SteelShape s, float kg) { var f = Of(s); f.kg = kg; return f; }

        /// <summary>A box whose corners are pushed about by up to <paramref name="rough"/> of its size.</summary>
        private static Form Rock(int k, Vector3 half, float rough)
        {
            var s = new LR2SteelShape(1);
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var g = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                for (int q = 0; q < 3; q++) g[q] *= 1f - rough * F(k, i * 3 + q, 0f, 1f);
                c[i] = Vector3.Scale(g, half);
            }
            void Side(int p, int q, int r, int t)
            {
                Vector3 n = Vector3.Cross(c[r] - c[p], c[t] - c[q]).normalized, mid = (c[p] + c[q] + c[r] + c[t]) * 0.25f;
                s.Quad(0, c[p], c[q], c[r], c[t], Vector3.Dot(n, mid) < 0f ? -n : n);
            }
            Side(0, 1, 3, 2); Side(4, 5, 7, 6); Side(0, 1, 5, 4); Side(2, 3, 7, 6); Side(0, 2, 6, 4); Side(1, 3, 7, 5);
            return Of(s);
        }

        // 24 x 11.5 x 7.1 cm; some still hold together with mortar
        private static Form Bricks(int k)
        {
            if (k % 9 != 0) return Rock(k, new Vector3(0.12f, 0.0355f, 0.0575f), 0.05f);
            var s = new LR2SteelShape(1);
            int n = 2 + k % 3;
            for (int i = 0; i < n; i++) s.Box(0, new Vector3((i & 1) * 0.12f - 0.06f, (i - (n - 1) * 0.5f) * 0.079f, 0f), new Vector3(0.24f, 0.071f, 0.115f));
            return Of(s);
        }

        private static Form HalfBricks(int k)
        {
            var f = Rock(k, new Vector3(F(k, 40, 0.035f, 0.085f), 0.0355f, F(k, 41, 0.035f, 0.0575f)), 0.34f);
            return f;
        }

        /// <summary>A broken plate of concrete, a step or two across.</summary>
        private static Form Slabs(int k) => Rock(k, new Vector3(F(k, 40, 0.32f, 0.62f), F(k, 41, 0.07f, 0.13f), F(k, 42, 0.25f, 0.5f)), 0.5f);
        private static Form Lumps(int k) => Rock(k, new Vector3(F(k, 40, 0.09f, 0.24f), F(k, 41, 0.06f, 0.15f), F(k, 42, 0.08f, 0.2f)), 0.42f);
        private static Form Small(int k) => Rock(k, new Vector3(F(k, 40, 0.03f, 0.09f), F(k, 41, 0.02f, 0.06f), F(k, 42, 0.03f, 0.08f)), 0.42f);
        private static Form Crumbs(int k) { var f = Rock(k, new Vector3(F(k, 40, 0.014f, 0.05f), F(k, 41, 0.01f, 0.028f), F(k, 42, 0.014f, 0.045f)), 0.45f); f.strewn = true; return f; }

        /// <summary>A brace torn out of a girder, bent once.</summary>
        private static Form Braces(int k)
        {
            var s = new LR2SteelShape(1);
            float l = F(k, 40, 0.5f, 1.6f), bend = F(k, 41, 0.1f, 0.5f), t = F(k, 42, 0.05f, 0.075f);
            Vector3 a = new Vector3(-l * 0.55f, 0f, 0f), b = new Vector3(l * F(k, 43, -0.15f, 0.25f), 0f, bend * l * 0.6f), c = new Vector3(l * 0.5f, 0f, -bend * l * 0.2f);
            s.Bar(0, a, b, t);
            s.Bar(0, b, c, t);
            if (k % 3 == 0) s.Bar(0, b, b + new Vector3(0.1f, 0f, 0.4f * l), t);
            return Heavy(s, 7f * l * (t / 0.07f));      // an angle of 70 x 70 x 7 mm weighs 7 kg the metre
        }

        private static Form Sheets(int k)
        {
            var s = new LR2SteelShape(1);
            float x = F(k, 40, 0.25f, 0.55f), z = F(k, 41, 0.2f, 0.4f), fold = F(k, 42, 8f, 35f);
            s.Box(0, new Vector3(-x * 0.5f, 0f, 0f), new Vector3(x, 0.008f, z * 2f), Quaternion.identity);
            var q = Quaternion.Euler(0f, 0f, fold);
            s.Box(0, q * new Vector3(x * 0.4f, 0f, 0f), new Vector3(x * 0.8f, 0.008f, z * 2f * F(k, 43, 0.6f, 1f)), q);
            return Heavy(s, 1.8f * x * z * 2f * 16f);      // 2 mm sheet
        }

        private static Form Rods(int k)
        {
            var s = new LR2SteelShape(1);
            float l = F(k, 40, 0.35f, 1.0f), b = F(k, 41, -0.2f, 0.2f);
            s.Bar(0, new Vector3(-l, 0f, 0f), new Vector3(0f, 0f, b), 0.018f);
            s.Bar(0, new Vector3(0f, 0f, b), new Vector3(l, 0f, -b * 0.5f), 0.018f);
            return Heavy(s, 2f * l * 2f);
        }

        private static Form Cables(int k)
        {
            var s = new LR2SteelShape(1);
            const int n = 9;
            float l = F(k, 40, 0.7f, 1.9f), wave = F(k, 41, 0.1f, 0.35f);
            Vector3 Of1(int i) { float t = i / (float)n; return new Vector3((t - 0.5f) * l * 2f, 0f, Mathf.Sin(t * F(k, 42, 4f, 9f) + k) * wave * (0.4f + t)); }
            for (int i = 0; i < n; i++) s.Bar(0, Of1(i), Of1(i + 1), 0.026f);
            return Heavy(s, 2f * l * 0.7f);          // a cable whips, only a part of it hits
        }

        private static Form Bolts(int k) => Rock(k, new Vector3(F(k, 40, 0.02f, 0.05f), 0.012f, 0.014f), 0.1f);
    }
}
