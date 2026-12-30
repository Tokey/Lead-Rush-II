using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.FX;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>Hides what stood on a roof when the roof goes down (the big things that fall take roofs with them): it is gone
        /// in the dust of it, and back when the roof is whole again.</summary>
        private sealed class WarFall : MonoBehaviour
        {
            private Collider _roof;
            private Renderer _drawn;
            public void Init(Collider roof) { _roof = roof; _drawn = GetComponent<Renderer>(); }
            private void Update()
            {
                if (_roof != null && _drawn != null && _drawn.enabled != _roof.enabled) _drawn.enabled = _roof.enabled;
            }
        }

        private sealed partial class Item
        {
            /// <summary>One small leaf of cloth, its whole face one point of the picture.</summary>
            public void Leaf(M m, Vector3 a, Vector3 b, Vector3 c, Vector2 uv, float loose)
            {
                var buf = Of(m);
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                int i = Add(buf, a, n, uv, loose), j = Add(buf, b, n, uv, loose), k = Add(buf, c, n, uv, loose);
                buf.t.Add(i); buf.t.Add(j); buf.t.Add(k);
            }

            /// <summary>Moves and turns all that has been made so far round <paramref name="pivot"/>.</summary>
            public void Move(Vector3 pivot, Quaternion turn, Vector3 shift)
            {
                foreach (var b in parts)
                {
                    if (b == null) continue;
                    for (int i = 0; i < b.v.Count; i++) { b.v[i] = pivot + turn * (b.v[i] - pivot) + shift; b.n[i] = turn * b.n[i]; }
                }
            }

            public Bounds Box()
            {
                var all = new Bounds();
                bool any = false;
                foreach (var b in parts)
                    if (b != null)
                        foreach (var v in b.v) { if (!any) { all = new Bounds(v, Vector3.zero); any = true; } else all.Encapsulate(v); }
                return all;
            }
        }

        private sealed partial class War
        {
            /// <summary>Scraps of cloth tied into a net: they stand out of it and give it depth.</summary>
            private void Leaves(Item it, System.Func<float, float, Vector3> f, System.Func<float, float, float> free, int n)
            {
                for (int i = 0; i < n; i++)
                {
                    float u = R(0.01f, 0.99f), v = R(0.03f, 0.99f);
                    Vector3 p = f(u, v) + Random3(0.035f);
                    Vector3 a = Random3(1f).normalized, b = Vector3.Cross(a, Random3(1f)).normalized;
                    float s = R(0.035f, 0.085f);
                    int k = rng.Next(4);
                    it.Leaf(M.Net, p - a * s, p + b * (s * 0.55f), p + a * s + Vector3.down * (s * 0.5f), LeafSpot(k), free(u, v));
                }
            }

            // ------------------------------------------------------------------------------------------- roofs that can go

            private List<(Collider roof, Vector3 hole)> falls;

            private void FindFalls()
            {
                falls = new List<(Collider, Vector3)>();
                void Add(string path, Vector3 hole)
                {
                    foreach (var root in map.scene.GetRootGameObjects())
                    {
                        // (the level is a root of its own or one step down, as the big things themselves look for it)
                        var t = root.name == "Environment" ? root.transform.Find(path) : root.transform.Find("Environment/" + path);
                        if (t != null && t.TryGetComponent(out Collider c)) { falls.Add((c, hole)); return; }
                    }
                    if (s_warLog) Debug.Log($"[LR2] WARFALL|{map.name}|not found: {path}");
                }
                foreach (var site in LR2BigFall.Sites)
                {
                    if (site.scene != map.name || site.roof == null) continue;
                    float a = site.azimuth * Mathf.Deg2Rad;
                    var way = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Add(site.roof, site.foot + way * site.roofHole.x + Vector3.up * site.roofHole.y);
                }
                if (map.name == "LR2_Foundry") Add("Structures/NorthPumpHall/Roof", new Vector3(-8.2f, 6.3f, 17.1f));     // the chimney's way through it
                if (s_warLog) Debug.Log($"[LR2] WARFALL|{map.name}|roofs watched: {falls.Count}");
            }

            /// <summary>The roof a thing goes down with, or -1.</summary>
            private int FallOf(Item it)
            {
                if (falls == null) FindFalls();
                for (int f = 0; f < falls.Count; f++)
                {
                    Vector3 hole = falls[f].hole;
                    foreach (var b in it.parts)
                        if (b != null)
                            foreach (var v in b.v)
                                if (v.y > hole.y - 1.6f && (v.x - hole.x) * (v.x - hole.x) + (v.z - hole.z) * (v.z - hole.z) < 4.5f * 4.5f) return f;
                }
                return -1;
            }

            private void WatchFall(int f, GameObject go) => go.AddComponent<WarFall>().Init(falls[f].roof);

            // ------------------------------------------------------------------------------------------- soot

            /// <summary>The soot of burning: a picture in two halves (the burnt round on the floor, the tongue of smoke up a wall),
            /// laid as a decal of its own.</summary>
            private void MakeSoot()
            {
                var lib = LR2FxLibrary.Instance;
                if (lib == null || lib.blastCrater == null) return;
                const int w = 512, h = 256;
                var px = new Color32[w * h];
                var painted = Task.Run(() => Parallel.For(0, h, y =>
                {
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w, v = (y + 0.5f) / h, alpha;
                        float lx = Mathf.Repeat(u * 2f, 1f) - 0.5f;
                        float grain = Val(u, v, 128, 241), soft = Fbm(u, v, 10, 243);
                        if (u < 0.5f)
                        {
                            float ly = v - 0.5f, r = Mathf.Sqrt(lx * lx + ly * ly) * 2f, ang = Mathf.Atan2(ly, lx) / (2f * Mathf.PI) + 0.5f;
                            float ray = Val(ang, 0.3f, 37, 245) * 0.6f + Val(ang, 0.7f, 90, 247) * 0.4f;
                            alpha = Ramp(0.45f + 0.55f * ray, 0.15f + 0.2f * ray, r) * (0.55f + 0.75f * soft);
                        }
                        else
                        {
                            // thickest at the top, licks running down and breaking up
                            float lick = Val(u * 2f, 0.4f, 23, 249) * 0.65f + Val(u * 2f, 0.6f, 61, 251) * 0.35f;
                            float reach = 0.25f + 0.75f * lick;
                            alpha = Ramp(1f - reach, 1f - reach * 0.25f, v) * Ramp(0.5f, 0.15f, Mathf.Abs(lx)) * (0.45f + 0.9f * soft);
                        }
                        var c = Color.Lerp(new Color(0.012f, 0.01f, 0.009f), new Color(0.09f, 0.055f, 0.035f), Ramp(0.4f, 0.75f, soft));
                        c.a = Mathf.Clamp01(alpha * (0.75f + 0.5f * grain)) * 0.93f;
                        px[y * w + x] = c;
                    }
                }));
                var m = new Material(lib.blastCrater) { name = "LR2 war soot", hideFlags = HideFlags.DontSave, renderQueue = 1999 };
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Smoothness", 0.08f);
                if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", -1);
                if (m.HasProperty("_DecalMeshBiasType")) m.SetFloat("_DecalMeshBiasType", 1f);
                if (m.HasProperty("_DecalMeshViewBias")) m.SetFloat("_DecalMeshViewBias", 0.04f);
                map.owned.Add(m);
                Texture2D Tex(int tw, int th, Color32[] pixels, bool linear)
                {
                    var t = new Texture2D(tw, th, TextureFormat.RGBA32, true, linear) { name = m.name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                    t.SetPixels32(pixels);
                    t.Apply(true, true);
                    map.owned.Add(t);
                    return t;
                }
                Color32[] Flat(Color32 c) { var a = new Color32[16]; for (int i = 0; i < 16; i++) a[i] = c; return a; }
                Once(painted, () =>
                {
                    m.SetTexture("_BaseColorMap", Tex(w, h, px, false));
                    m.SetTexture("_NormalMap", Tex(4, 4, Flat(new Color32(255, 128, 255, 128)), true));
                    m.SetTexture("_MaskMap", Tex(4, 4, Flat(new Color32(0, 255, 255, 20)), true));
                    skins[(int)M.Soot] = m;
                });
            }

            /// <summary>The burnt ground round a wreck.</summary>
            private void Scorch(Vector3 c, float radius)
            {
                var it = new Item { what = "scorched ground", shadow = false };
                var q = Yaw(R(0f, 360f));
                it.Sheet(M.Soot, 8, 8, (u, v) =>
                {
                    Vector3 p = c + q * new Vector3((u - 0.5f) * 2f * radius, 0f, (0.5f - v) * 2f * radius);
                    p.y = GroundAt(p, c.y + 1f) + 0.012f;
                    return p;
                }, new Vector2(0.5f, 1f));
                Put(it);
            }

            /// <summary>Smoke stain down the inner face from the top of a wall, over what burns behind it.</summary>
            private void Stained(Wall w, float x, float wide, float down, float top = -1f)
            {
                var it = new Item { what = "smoke stains", shadow = false };
                float half = w.length * 0.5f, from = Mathf.Clamp(x - wide * 0.5f, -half, half), to = Mathf.Clamp(x + wide * 0.5f, -half, half);
                if (top < 0f) top = w.top;
                if (to - from < 0.5f) return;
                // the winding that faces into the yard
                bool flip = Vector3.Dot(Vector3.Cross(w.along, Vector3.down), w.inward) < 0f;
                it.Sheet(M.Soot, 6, 3, (u, v) => w.Face(Mathf.Lerp(from, to, flip ? 1f - u : u), top - v * down, 0.012f), new Vector2(0.5f, 1f));
                var b = it.Of(M.Soot);
                for (int i = 0; i < b.uv.Count; i++) b.uv[i] = new Vector2(0.5f + b.uv[i].x, 1f - b.uv[i].y);
                for (int i = 0; i < b.n.Count; i++) b.n[i] = w.inward;
                Put(it);
            }

            // ------------------------------------------------------------------------------------------- wrecks against the walls

            /// <summary>Lays a thing built behind a wall, its nose towards it, so that its foot is sunk in the ground and its
            /// highest end rests on the outer face: nothing of it passes through.</summary>
            private void Rest(Item it, Wall w, float ground, float sunk)
            {
                Vector3 face = w.centre - w.inward * (w.thick * 0.5f);
                float low = 1e9f, near = -1e9f;
                foreach (var b in it.parts)
                    if (b != null)
                        foreach (var v in b.v) { low = Mathf.Min(low, v.y); near = Mathf.Max(near, Vector3.Dot(v - face, w.inward)); }
                if (low > 1e8f) return;
                it.Move(Vector3.zero, Quaternion.identity, Vector3.up * (ground - sunk - low) + w.inward * (-0.02f - near));
            }

            private static float YawTo(Vector3 d) => Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;

            private static Quaternion NoseUp(float yaw, float deg) => Yaw(yaw) * Quaternion.AngleAxis(deg, Vector3.forward) * Quaternion.Inverse(Yaw(yaw));

            /// <summary>A burnt vehicle or gun thrown against the wall from outside, its end over the top, the smoke stain of its
            /// fire down the inside.</summary>
            private void Thrown(Item it, Wall w, Vector3 near, bool burns, float smoke)
            {
                Rest(it, w, near.y, 0.45f);
                var box = it.Box();
                if (LR2Places.Part("-lr2NoWreckBeds"))
                {
                    Mound(new Item(), Vector3.zero, 2.1f, 0.9f);      // the same draws of chance as before: everything after it stays where it was
                    Lean(it, w);
                    box = it.Box();
                    Bed(it, w, near.y);
                }
                else Heap(new Vector3(box.center.x, near.y, box.center.z) - w.inward * 1.3f, 2.1f, 0.9f);
                Put(it);
                float x = Vector3.Dot(box.center - w.centre, w.along);
                Stained(w, x + R(-0.3f, 0.3f), R(2.4f, 3.4f), R(1.2f, 1.9f));
                Scorch(new Vector3(box.center.x, near.y, box.center.z), 3.4f);
                if (!burns) return;
                Vector3 top = new Vector3(box.center.x, box.max.y - 0.5f, box.center.z);
                Job(() => Column(top, smoke, 0.08f, true));
                Job(() => Flames(top - w.inward * 0.6f + Vector3.down * 0.9f, 1.1f));
            }

            /// <summary>Slides a thing that hung behind the wall towards it until its underside lies on the top edge of the wall: what is
            /// higher than the wall may reach over it, what is lower stays outside.</summary>
            private void Lean(Item it, Wall w)
            {
                Vector3 face = w.centre - w.inward * (w.thick * 0.5f);
                float room = 2.2f;
                foreach (var b in it.parts)
                    if (b != null)
                        for (int i = 0; i + 2 < b.t.Count; i += 3)
                        {
                            // where an edge passes the height of the wall, and every corner under it
                            for (int k = 0; k < 3; k++)
                            {
                                Vector3 p = b.v[b.t[i + k]], q = b.v[b.t[i + (k + 1) % 3]];
                                float a = Vector3.Dot(p - face, w.inward), c = Vector3.Dot(q - face, w.inward), y = w.top + 0.03f;
                                if (p.y <= y) room = Mathf.Min(room, -0.03f - a);
                                else room = Mathf.Min(room, w.thick + 0.75f - a);      // not far out over the yard
                                if ((p.y - y) * (q.y - y) < 0f) room = Mathf.Min(room, -0.03f - Mathf.Lerp(a, c, (y - p.y) / (q.y - p.y)));
                            }
                        }
                if (room > 0f) it.Move(Vector3.zero, Quaternion.identity, w.inward * room);
            }

            /// <summary>Broken floors and brickwork banked up under a wreck behind a wall. It follows the underside of the wreck and stays
            /// low, so that the wreck's outline is free; stones of all sizes, the ones that show small.</summary>
            private void Bed(Item on, Wall w, float ground)
            {
                var pile = new Item { what = "rubble mounds" };
                var rnd = new System.Random(WallBreach.StableHash(map.name + " bed") + Mathf.RoundToInt(w.centre.x * 7f + w.centre.z * 31f));
                float Q(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
                Vector3 face = w.centre - w.inward * (w.thick * 0.5f);
                Bounds box = on.Box();
                // the underside of the wreck over squares of 0.35 m
                const float Cell = 0.35f;
                const int N = 48;
                Vector3 corner = new Vector3(box.center.x - N * Cell * 0.5f, 0f, box.center.z - N * Cell * 0.5f);
                var under = new float[N, N];
                for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) under[i, j] = 1e9f;
                foreach (var b in on.parts)
                    if (b != null)
                        for (int i = 0; i + 2 < b.t.Count; i += 3)
                        {
                            Vector3 p = b.v[b.t[i]], q = b.v[b.t[i + 1]], r = b.v[b.t[i + 2]];
                            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((p - q).magnitude, (q - r).magnitude, (r - p).magnitude) / 0.25f), 1, 24);
                            for (int u = 0; u <= n; u++)
                                for (int v = 0; v <= n - u; v++)
                                {
                                    Vector3 m = p + (q - p) * (u / (float)n) + (r - p) * (v / (float)n) - corner;
                                    int x = (int)(m.x / Cell), z = (int)(m.z / Cell);
                                    if (x >= 0 && z >= 0 && x < N && z < N) under[x, z] = Mathf.Min(under[x, z], m.y);
                                }
                        }
                float wall = Mathf.Max(w.top - ground, 1.4f), radius = Mathf.Max(box.extents.x, box.extents.z) + 1f;
                float Height(Vector3 p)
                {
                    float dx = p.x - box.center.x, dz = p.z - box.center.z, d = Mathf.Sqrt(dx * dx + dz * dz) / radius;
                    float rough = Mathf.PerlinNoise(p.x * 0.8f + 60f, p.z * 0.8f + 60f) - 0.5f;
                    float h = (wall + 0.15f) * (1f - d * d) + rough * 1.1f;
                    // up to what lies on it, never over it
                    float low = 1e9f, beside = 1e9f;
                    int x = (int)((p.x - corner.x) / Cell), z = (int)((p.z - corner.z) / Cell);
                    for (int a = -1; a <= 1; a++)
                        for (int c = -1; c <= 1; c++)
                            if (x + a >= 0 && z + c >= 0 && x + a < N && z + c < N) { float y = under[x + a, z + c]; beside = Mathf.Min(beside, y); if (a == 0 && c == 0) low = y; }
                    if (low < 1e8f) h = Mathf.Min(Mathf.Clamp(low - ground, Mathf.Min(h, wall * 0.6f), wall + 0.55f + rough * 0.4f), h + 0.7f);
                    else if (beside < 1e8f) h = Mathf.Min(h, beside - ground + 0.12f);
                    return ground + Mathf.Max(h, 0.05f);
                }
                Vector3 Spot(float reach)
                {
                    float a = Q(0f, 6.2832f), d = Mathf.Sqrt(Q(0f, 1f)) * radius * reach;
                    return new Vector3(box.center.x + Mathf.Cos(a) * d, 0f, box.center.z + Mathf.Sin(a) * d);
                }
                bool Behind(ref Vector3 p, float half)
                {
                    float through = Vector3.Dot(p - face, w.inward) + half;
                    if (through > 1.2f) return false;
                    if (through > 0f) p -= w.inward * through;
                    return true;
                }
                int left = 0;
                void Keep(Item one)
                {
                    // where a soldier can stand no stone may be: a single one would take the whole bank away (see Offends)
                    foreach (var b in one.parts)
                        if (b != null)
                            for (int i = 0; i < b.v.Count * 2; i++)
                            {
                                Vector3 v = (i & 1) == 0 ? b.v[i / 2] : (b.v[i / 2] + b.v[(i / 2 + 1) % b.v.Count]) * 0.5f;
                                if (OverWalked(v) && !Physics.CheckSphere(v, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { left++; return; }
                            }
                    for (int m = 0; m < one.parts.Length; m++)
                    {
                        var b = one.parts[m];
                        if (b == null) continue;
                        var into = pile.Of((M)m);
                        int from = into.v.Count;
                        into.v.AddRange(b.v); into.n.AddRange(b.n); into.uv.AddRange(b.uv); into.loose.AddRange(b.loose);
                        foreach (int i in b.t) into.t.Add(from + i);
                    }
                }
                void Stone(Vector3 p, float s)
                {
                    var one = new Item();
                    var size = new Vector3(s * Q(0.8f, 1.5f), s * Q(0.45f, 0.9f), s);
                    var q = Quaternion.Euler(Q(-35f, 35f), Q(0f, 360f), Q(-35f, 35f));
                    double kind = rnd.NextDouble();
                    var m = kind < 0.8 ? M.Concrete : kind < 0.93 ? M.Burnt : M.Rust;
                    one.Cut(m, p, size, q, rnd.Next(1000));
                    Keep(one);
                }
                // the body of it, under the skin
                void Body()
                {
                    Vector3 p = Spot(1f);
                    float s = Q(0.32f, 0.62f);
                    if (!Behind(ref p, s * 0.75f)) return;
                    p.y = Height(p) - s * 0.42f - Q(0f, 0.25f);
                    Stone(p, s);
                }
                // the skin: a few large, many small
                void Skin(int i)
                {
                    Vector3 p = Spot(1.08f);
                    float u = Q(0f, 1f), s = 0.09f + 0.2f * u + 0.38f * Mathf.Pow(u, 7f);
                    if (!Behind(ref p, s * 0.7f)) return;
                    p.y = Height(p) - s * 0.1f;
                    // deep behind the wall nobody sees the small ones
                    if (p.y < w.top - 1.3f && s < 0.3f && i % 4 != 0) return;
                    Stone(p, s);
                }
                // some of it each frame
                const int Bodies = 380, Skins = 1500, Batch = 60;
                for (int i = 0; i < Bodies + Skins; i += Batch)
                {
                    int from = i;
                    Job(() => { for (int k = from; k < Mathf.Min(from + Batch, Bodies + Skins); k++) if (k < Bodies) Body(); else Skin(k - Bodies); });
                }
                Job(() =>
                {
                    // boards and bars lying in it, not standing out of it
                    for (int i = 0; i < 7; i++)
                    {
                        Vector3 p = Spot(0.8f), d = new Vector3(Q(-1f, 1f), 0f, Q(-1f, 1f)).normalized * Q(0.35f, 0.8f), e = p + d;
                        p -= d;
                        if (!Behind(ref p, 0.15f) || !Behind(ref e, 0.15f)) continue;
                        p.y = Height(p) + 0.06f; e.y = Height(e) + 0.06f;
                        var lying = new Item();
                        if (i < 4) lying.Box(M.Wood, (p + e) * 0.5f, new Vector3(0.12f, 0.035f, (e - p).magnitude), Quaternion.LookRotation(e - p), 0.006f);
                        else lying.Tube(M.Rust, new[] { p, (p + e) * 0.5f + Vector3.up * 0.09f, e, e + (e - p) * 0.2f + Vector3.up * 0.14f }, 0.011f, 0.011f, 4);
                        Keep(lying);
                    }
                    if (s_warLog) Debug.Log($"[LR2] WARBED|{map.name}|{box.center.x:F1},{box.center.z:F1}|{left} pieces left out");
                    Put(pile);
                });
            }

            private void Heap(Vector3 ground, float radius, float high)
            {
                var heap = new Item { what = "rubble mounds" };
                Mound(heap, ground, radius, high);
                Put(heap);
            }

            /// <summary>A boat hauled out and shelled: planked hull, keel, ribs where the planks are gone. Its bow is +x.</summary>
            private void Boat(Item it, Vector3 ground, float yaw)
            {
                it.at = Matrix4x4.TRS(ground, Yaw(yaw), Vector3.one);
                Vector3 Hull(float u, float v)      // u along (0 stern, 1 bow), v from keel to rail
                {
                    float x = (u - 0.5f) * 6.4f, full = Mathf.Sqrt(Mathf.Max(0.001f, 1f - Mathf.Pow(Mathf.Max(0f, u - 0.42f) / 0.58f, 2f)));
                    float a = v * Mathf.PI * 0.5f;
                    return new Vector3(x, 1.25f * (1f - Mathf.Cos(a)) + 0.35f * u * u * u, 1.15f * Mathf.Sin(a) * full * (0.8f + 0.2f * Mathf.Min(1f, u * 3f)));
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int plank = 0; plank < 6; plank++)
                    {
                        float v0 = plank / 6f, v1 = (plank + 0.93f) / 6f;
                        float end = s > 0 && (plank == 3 || plank == 4) ? R(0.35f, 0.55f) : 1f;     // staved in on one side
                        Vector3 Side(float u, float v) { var p = Hull(u * end, Mathf.Lerp(v0, v1, v)); p.z *= s; return p; }
                        it.Sheet(plank < 2 ? M.Rust : M.Wood, 16, 2, Side, new Vector2(6.4f * end, 0.3f), null, true);
                    }
                    for (int k = 0; k < 8; k++)
                    {
                        var rib = new Vector3[6];
                        for (int i = 0; i < 6; i++) { rib[i] = Hull(0.08f + k * 0.11f, i / 5f); rib[i].z *= s * 0.95f; }
                        it.Tube(M.Wood, rib, 0.045f, 0.035f, 5);
                    }
                    var rail = new Vector3[17];
                    for (int i = 0; i < 17; i++) { rail[i] = Hull(i / 16f, 1f); rail[i].z *= s; }
                    it.Tube(M.Burnt, rail, 0.06f, 0.06f, 6);
                }
                var keel = new Vector3[13];
                for (int i = 0; i < 13; i++) keel[i] = Hull(i / 12f, 0f) + Vector3.down * 0.07f;
                it.Tube(M.Burnt, keel, 0.09f, 0.07f, 6);
                it.Sheet(M.Wood, 1, 6, (u, v) => { var p = Hull(0f, Mathf.Abs(v * 2f - 1f)); p.z *= Mathf.Sign(v - 0.5f) * (u > 0.5f ? 1f : 1f); p.x += u * 0.04f; p.y = Mathf.Lerp(p.y, 1.25f, u); return p; }, new Vector2(1f, 2f), null, true);
                for (int k = 0; k < 2; k++) it.Box(M.Wood, new Vector3(-1.6f + k * 2.1f, 0.95f, 0f), new Vector3(0.28f, 0.05f, 2.05f), Quaternion.identity);
                it.at = Matrix4x4.identity;
            }

            /// <summary>A field gun knocked out: two wheels, split trail, bent shield, the long barrel. Its muzzle is +x.</summary>
            private void Gun(Item it, Vector3 ground, float yaw)
            {
                it.at = Matrix4x4.TRS(ground, Yaw(yaw), Vector3.one);
                for (int s = -1; s <= 1; s += 2)
                {
                    Tyre(it, new Vector3(0.1f, 0.55f, s * 0.95f), Quaternion.Euler(90f, 0f, 0f), 0.55f);
                    it.Tube(M.Army, new[] { new Vector3(0f, 0.6f, s * 0.35f), new Vector3(-1.4f, 0.35f, s * 0.8f), new Vector3(-3.1f, 0.08f, s * 1.35f) }, 0.11f, 0.09f, 8);
                    it.Box(M.Rust, new Vector3(-3.15f, 0.1f, s * 1.37f), new Vector3(0.12f, 0.3f, 0.5f), Quaternion.Euler(0f, s * -16f, 0f), 0.02f);
                    it.Box(M.Army, new Vector3(0.5f, 1.15f, s * 0.55f), new Vector3(0.04f, 0.95f, 0.68f), Quaternion.Euler(0f, s * -9f, s > 0 ? -14f : -6f), 0.012f);
                }
                it.Box(M.Burnt, new Vector3(0f, 0.72f, 0f), new Vector3(0.7f, 0.3f, 0.75f), Quaternion.identity, 0.06f);
                it.Box(M.Burnt, new Vector3(-0.3f, 1.05f, 0f), new Vector3(1.1f, 0.36f, 0.34f), Quaternion.Euler(0f, 0f, 9f), 0.05f);
                it.Tube(M.Army, new[] { new Vector3(0.2f, 1.14f, 0f), new Vector3(2f, 1.42f, 0f), new Vector3(3.9f, 1.72f, 0f) }, 0.13f, 0.095f, 14);
                it.Turned(M.Rust, new Vector3(3.9f, 1.72f, 0f), Quaternion.Euler(0f, 0f, -81f), 14, new Vector2(0.09f, 0f), new Vector2(0.15f, 0.05f), new Vector2(0.15f, 0.4f), new Vector2(0.08f, 0.42f));
                it.Rod(M.Rust, new Vector3(-0.2f, 0.9f, 0f), new Vector3(1.7f, 1.22f, 0f), 0.06f, 8);
                it.at = Matrix4x4.identity;
            }

            // ------------------------------------------------------------------------------------------- what only one map has

            /// <summary>The high walls of the map in a mixed order, for the things of its story.</summary>
            private void Character()
            {
                var high = new List<Wall>();
                foreach (var w in walls)
                    if (w.top - GroundAt(w.Face(0f, w.top, 0.4f)) > 2.75f) high.Add(w);
                for (int i = high.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (high[i], high[j]) = (high[j], high[i]); }
                if (high.Count == 0) return;
                int next = 0;
                void Some(float share, System.Action<Wall, float> make)
                {
                    int n = Mathf.CeilToInt(share * high.Count);
                    for (int i = 0; i < n; i++)
                    {
                        var w = high[next++ % high.Count];
                        float x = R(-0.3f, 0.3f) * w.length;
                        Job(() => make(w, x));
                    }
                }
                switch (map.name)
                {
                    case "LR2_Saltworks": Some(0.25f, Floats); Some(0.3f, Ropes); break;
                    case "LR2_Foundry": Some(0.22f, Pipes); Some(0.25f, Chains); break;
                    case "LR2_Deadsector": Some(0.25f, Mattress); Some(0.2f, Household); break;
                    default: Some(0.2f, Hedgehogs); Some(0.18f, Markers); break;
                }
            }

            private void Floats(Wall w, float x)
            {
                var it = new Item { what = "net floats" };
                float y = w.top - R(0.35f, 0.55f);
                var line = new Vector3[9];
                for (int i = 0; i < 9; i++) { float t = i / 8f; line[i] = w.Face(x + (t - 0.5f) * 1.7f, y - 0.2f * Mathf.Sin(t * Mathf.PI), 0.07f); }
                it.Paint(Swatch.Tan, () =>
                {
                    it.Tube(M.Paints, line, 0.012f, 0.012f, 4);
                    it.Tube(M.Paints, new[] { w.Top(x - 0.85f), w.Face(x - 0.85f, w.top, 0.05f), line[0] }, 0.012f, 0.012f, 4);
                    it.Tube(M.Paints, new[] { w.Top(x + 0.85f), w.Face(x + 0.85f, w.top, 0.05f), line[8] }, 0.012f, 0.012f, 4);
                });
                for (int i = 1; i < 8; i++)
                {
                    Vector3 p = line[i] + Vector3.down * R(0.08f, 0.14f) + w.inward * 0.015f;
                    float r = i == 4 ? 0.16f : R(0.065f, 0.09f);
                    if (i == 4) p += Vector3.down * 0.12f;
                    it.Paint(i == 4 ? Swatch.Red : i % 2 == 0 ? Swatch.Yellow : Swatch.White, () =>
                        it.Turned(M.Paints, p, Quaternion.identity, 12, new Vector2(0f, -r), new Vector2(r * 0.7f, -r * 0.72f), new Vector2(r, 0f), new Vector2(r * 0.7f, r * 0.72f), new Vector2(0.015f, r), new Vector2(0f, r * 1.25f)));
                }
                Put(it);
            }

            private void Ropes(Wall w, float x)
            {
                var it = new Item { what = "rope coils" };
                Vector3 c = w.Top(x, 0.02f);
                float radius = Mathf.Min(0.24f, w.thick * 0.7f);
                var coil = new List<Vector3>();
                for (int i = 0; i <= 5 * 18; i++)
                {
                    float a = i * Mathf.PI / 9f, r = radius * (1f + 0.08f * Mathf.Sin(a * 0.37f));
                    coil.Add(c + new Vector3(Mathf.Cos(a) * r, i / 90f * 0.16f + 0.012f * Mathf.Sin(a * 2.3f), Mathf.Sin(a) * r));
                }
                Vector3 end = w.Face(x + R(-0.3f, 0.3f), w.top - R(0.7f, 1.2f), 0.04f);
                it.Paint(Swatch.Tan, () =>
                {
                    it.Tube(M.Paints, coil, 0.024f, 0.024f, 5);
                    it.Tube(M.Paints, new[] { coil[coil.Count - 1], w.Face(x + radius, w.top + 0.03f, 0.04f), w.Face(x + radius * 0.8f, w.top - 0.3f, 0.05f), end }, 0.024f, 0.022f, 5);
                });
                Put(it);
            }

            private void Pipes(Wall w, float x)
            {
                var it = new Item { what = "pipes on walls" };
                float half = w.length * 0.5f - 0.1f, y = w.top - R(0.3f, 0.5f), gap = R(-0.2f, 0.5f) * half;
                for (int k = 0; k < 2; k++)
                {
                    float r = k == 0 ? 0.075f : 0.04f, yy = y - k * 0.21f;
                    Vector3 a = w.Face(-half, yy, r + 0.008f), cut = w.Face(k == 0 ? gap : half, yy, r + 0.008f);
                    it.Tube(M.Rust, new[] { a, cut }, r, r, 10);
                    for (float u = -half + 0.3f; u < (k == 0 ? gap : half); u += 1.3f)
                    {
                        it.Box(M.Burnt, w.Face(u, yy, r + 0.008f), new Vector3(0.05f, r * 2.3f, r * 2.3f), Quaternion.LookRotation(w.inward) , 0.01f);
                        it.Box(M.Rust, w.Face(u, yy - r - 0.02f, 0.03f), new Vector3(0.06f, 0.05f, 0.08f), Quaternion.LookRotation(w.inward), 0.008f);
                    }
                    if (k == 0)
                    {
                        // burst: the far piece hangs from its bracket
                        Vector3 b = w.Face(gap + 0.35f, yy - 0.1f, r + 0.02f), c = w.Face(half, y - 0.55f, r + 0.008f);
                        it.Tube(M.Rust, new[] { b, c }, r, r, 10);
                        for (int i = 0; i < 6; i++) { var q = Quaternion.AngleAxis(i * 60f, w.along); it.Tri(M.Rust, cut + q * Vector3.up * r, cut + w.along * R(0.05f, 0.14f) + q * Vector3.up * r * 1.3f, cut + q * Quaternion.AngleAxis(45f, w.along) * Vector3.up * r); }
                    }
                }
                Put(it);
                Stained(w, gap + 0.1f, 0.9f, R(1.1f, 1.7f), y);
            }

            private void Chains(Wall w, float x)
            {
                var it = new Item { what = "chains and hooks" };
                float low = Mathf.Max(GroundAt(w.Face(x, w.top, 0.4f)) + 2.35f, w.top - R(0.8f, 1.6f));
                for (int k = 0; k < 2; k++)
                {
                    float u = x + k * 0.32f, to = low + k * R(0.1f, 0.4f);
                    int link = 0;
                    for (float y = w.top; y > to; y -= 0.075f, link++)
                    {
                        Vector3 c = w.Face(u, y, 0.055f);
                        var q = Quaternion.LookRotation(w.inward) * Quaternion.Euler(0f, link % 2 == 0 ? 0f : 80f, 0f);
                        var ring = new Vector3[7];
                        for (int i = 0; i < 7; i++) { float a = i * Mathf.PI / 3f; ring[i] = c + q * new Vector3(Mathf.Cos(a) * 0.026f, Mathf.Sin(a) * 0.05f, 0f); }
                        it.Tube(M.Rust, ring, 0.011f, 0.011f, 4, false);
                    }
                    it.Box(M.Rust, w.Top(u, 0.02f) + w.inward * (w.thick * 0.3f), new Vector3(0.08f, 0.06f, w.thick * 0.5f), Quaternion.LookRotation(w.inward), 0.01f);
                    if (k == 0)
                    {
                        Vector3 h = w.Face(u, to, 0.055f);
                        it.Box(M.Army, h + Vector3.down * 0.08f, new Vector3(0.16f, 0.18f, 0.09f), Quaternion.LookRotation(w.inward), 0.03f);
                        var hook = new Vector3[8];
                        for (int i = 0; i < 8; i++) { float a = -0.5f + i * 0.65f; hook[i] = h + Vector3.down * 0.27f + w.along * (Mathf.Sin(a) * 0.09f) + Vector3.up * (Mathf.Cos(a) * 0.09f); }
                        it.Tube(M.Rust, hook, 0.028f, 0.012f, 6);
                    }
                }
                Put(it);
            }

            /// <summary>A striped mattress thrown over the wall.</summary>
            private void Mattress(Wall w, float x)
            {
                var it = new Item { what = "mattresses on walls" };
                float wide = R(0.75f, 0.95f), hang = R(0.55f, 0.9f), phase = R(0f, 6f), tilt = R(-0.2f, 0.2f);
                for (int face = 0; face < 2; face++)
                {
                    float t = face * 0.11f;
                    it.Sheet(M.Wash, 8, 16, (u, v) =>
                    {
                        float ux = x + (u - 0.5f) * wide, s = v * (hang + w.thick + 0.3f);
                        float edge = Mathf.Sin(Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f) * Mathf.PI * 0.5f) * Mathf.Sin(Mathf.Clamp01(Mathf.Min(v, 1f - v) * 10f) * Mathf.PI * 0.5f);
                        float off = 0.015f + t * edge * (0.75f + 0.25f * Mathf.Abs(Mathf.Sin(u * 12f) * Mathf.Sin(v * 17f))) + 0.01f * Mathf.Sin(u * 14f + phase) * Mathf.Sin(v * 19f);
                        ux += tilt * s * 0.3f;
                        if (s < 0.3f) return w.Face(ux, w.top + off, -w.thick + s / 0.3f * w.thick * 0.4f - 0.05f) ;
                        if (s < 0.3f + w.thick * 0.6f) return w.Face(ux, w.top + off, -w.thick * 0.6f + (s - 0.3f));
                        float d = s - 0.3f - w.thick * 0.6f;
                        return w.Face(ux, w.top + off * Mathf.Clamp01(1f - d * 6f) - Mathf.Max(0f, d - 0.05f), Mathf.Min(off + d * 0.5f, off + 0.015f));
                    }, new Vector2(1f, 1f), null, true);
                }
                // the striped ticking of the washing picture, away from its torn hem
                var b = it.Of(M.Wash);
                for (int i = 0; i < b.uv.Count; i++) b.uv[i] = new Vector2(0.008f + b.uv[i].x * 0.15f, 0.2f + b.uv[i].y * 0.75f);
                Put(it);
            }

            /// <summary>What people left on the wall: a chair on its side, a picture frame, a radiator torn off.</summary>
            private void Household(Wall w, float x)
            {
                var it = new Item { what = "household things" };
                var q = Quaternion.LookRotation(w.inward) * Quaternion.Euler(0f, R(-30f, 30f), R(60f, 110f));
                Vector3 c = w.Top(x, 0.2f);
                Vector3 P(float a, float b, float d) => c + q * new Vector3(a, b, d);
                it.Box(M.Wood, c, new Vector3(0.44f, 0.04f, 0.42f), q, 0.01f);
                for (int a = -1; a <= 1; a += 2)
                    for (int d = -1; d <= 1; d += 2) it.Rod(M.Wood, P(a * 0.19f, 0f, d * 0.18f), P(a * 0.2f, d < 0 ? 0.5f : -0.44f, d * 0.19f), 0.022f);
                for (int a = -1; a <= 1; a += 2) it.Rod(M.Wood, P(a * 0.19f, 0f, -0.18f), P(a * 0.2f, -0.44f, -0.19f), 0.022f);
                for (int k = 0; k < 2; k++) it.Box(M.Wood, P(0f, 0.3f + k * 0.16f, -0.19f), new Vector3(0.42f, 0.07f, 0.025f), q, 0.006f);
                // a radiator hanging by its pipe
                float u = x + (x > 0f ? -1.1f : 1.1f), y = w.top - R(0.4f, 0.6f);
                var lean = Quaternion.LookRotation(w.inward) * Quaternion.Euler(0f, 0f, R(8f, 24f));
                Vector3 m = w.Face(u, y, 0.06f);
                for (int k = -5; k <= 5; k++) it.Box(M.Army, m + lean * new Vector3(k * 0.07f, 0f, 0f), new Vector3(0.05f, 0.45f, 0.09f), lean, 0.02f);
                for (int k = -1; k <= 1; k += 2) it.Rod(M.Rust, m + lean * new Vector3(-0.38f, k * 0.17f, 0f), m + lean * new Vector3(0.38f, k * 0.17f, 0f), 0.025f);
                it.Tube(M.Rust, new[] { w.Top(u - 0.5f, 0.02f), w.Face(u - 0.5f, w.top, 0.05f), m + lean * new Vector3(-0.38f, 0.17f, 0f) }, 0.016f, 0.016f, 5);
                Put(it);
            }

            /// <summary>Anti-tank crosses of rail, on the wall top and thrown down behind it.</summary>
            private void Hedgehogs(Wall w, float x)
            {
                var it = new Item { what = "tank crosses" };
                for (int k = 0; k < 2; k++)
                {
                    Vector3 c = w.centre - w.inward * (w.thick * 0.5f + R(0.9f, 1.3f)) + w.along * (x + (k - 0.5f) * 2.2f);
                    c.y = w.top - 0.35f - k * 0.25f;
                    // on a heap of their own, so that they stand up over the wall
                    var q = Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f));
                    for (int a = 0; a < 3; a++)
                    {
                        Vector3 d = q * new Vector3(a == 0 ? 1f : 0.3f, a == 1 ? 1f : 0.3f, a == 2 ? 1f : -0.3f).normalized * 0.95f;
                        Beam(it, M.Rust, c - d, c + d, 0.14f);
                    }
                    Vector3 foot = new Vector3(c.x, 0f, c.z);
                    foot.y = GroundAt(foot);
                    Vector3 at = foot;
                    float h = c.y - 0.6f - foot.y;
                    if (h > 0.4f) Job(() => Heap(at, 1f, h));
                }
                Put(it);
            }

            /// <summary>Range marker: a striped post with a torn red flag.</summary>
            private void Markers(Wall w, float x)
            {
                var it = new Item { what = "range markers" };
                Vector3 foot = w.Top(x, -0.02f);
                Vector3 up = (Vector3.up + w.along * R(-0.2f, 0.2f)).normalized;
                for (int k = 0; k < 6; k++)
                {
                    int i = k;
                    it.Paint(i % 2 == 0 ? Swatch.White : Swatch.Red, () => it.Rod(M.Paints, foot + up * (i * 0.25f), foot + up * ((i + 1) * 0.25f), 0.028f, 7));
                }
                Vector3 top = foot + up * 1.5f;
                float phase = R(0f, 6f);
                it.Paint(Swatch.Red, () => it.Sheet(M.Paints, 10, 5, (u, v) =>
                {
                    float torn = 1f - 0.45f * Mathf.Abs(Mathf.Sin(v * 9f + phase)) * u;
                    return top + w.along * (u * 0.55f * torn) + Vector3.down * (v * 0.34f + u * u * 0.18f) + w.inward * (Mathf.Sin(u * 8f + phase + v * 2f) * 0.05f * u);
                }, new Vector2(0.5f, 0.3f), null, true));
                Put(it);
            }
        }
    }
}
