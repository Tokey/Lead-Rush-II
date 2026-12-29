using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// B420, plain things (owner: "the objects look too flat and low poly", "bland and colorless"): what stands close to the
        /// player and was one flat coat of paint. Containers get rust that runs down from the roof rail and eats up from the floor,
        /// their numbers and data plates, patches in another paint, scrapes and chips; barriers get worn hazard stripes and dirt
        /// streaks; walls get rain streaks from their tops; the test panes become steel windows with glazing bars, putty and tape.
        /// Marks are thin decals, the window parts go with their pane. No collider. <c>-lr2NoPlain</c> turns it off.
        /// </summary>
        private static void BuildPlain(Scene_ map)
        {
            if (WarFor(map) == null) return;
            var plain = new Plain(map, new System.Random(WallBreach.StableHash(map.name + " plain things")));
            WarFor(map).Plain = plain.Marks;      // in the rain they darken with the other marks
            map.later.Add(plain.Work);
        }

        private sealed partial class Plain
        {
            private readonly Scene_ _map;
            private readonly System.Random _rnd;
            private readonly Transform _home;
            private readonly Material _mat;
            private readonly List<DecalProjector> _made = new List<DecalProjector>(1024);
            private readonly Queue<System.Action> _jobs = new Queue<System.Action>();
            private readonly List<MeshRenderer> _panes = new List<MeshRenderer>(8);
            private int _seen;
            private bool _planned, _corrugated;

            public Material Marks => _mat;

            public Plain(Scene_ map, System.Random rnd)
            {
                _map = map;
                _rnd = rnd;
                _home = new GameObject("LR2 plain things").transform;
                _home.SetParent(map.home, false);
                var m = new Material(LR2.FX.LR2FxLibrary.Instance.blastCrater) { name = "LR2 plain marks", hideFlags = HideFlags.DontSave, enableInstancing = true };
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Smoothness", 0.11f);
                if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", -1);
                m.renderQueue = 1999;
                map.owned.Add(m);
                _mat = m;
                WarArt.BeginPlain();
                if (Part("-lr2NoLetters")) _glyphs = GlyphMaterial(map, m);
            }

            private float R(float a, float b) => a + (b - a) * (float)_rnd.NextDouble();
            private int I(int n) => _rnd.Next(n);
            private bool Chance(float p) => _rnd.NextDouble() < p;

            public void Work()
            {
                var t = System.Diagnostics.Stopwatch.StartNew();
                // first over the map's things, a slice a frame: their names are asked for, and that costs
                while (!_planned && t.Elapsed.TotalMilliseconds < 4.0)
                {
                    if (_seen < _map.renderers.Count) { Sort(_map.renderers[_seen++]); continue; }
                    Plan();
                    _planned = true;
                }
                if (!_planned) { _map.later.Add(Work); return; }
                while (_jobs.Count > 0 && t.Elapsed.TotalMilliseconds < 6.0) _jobs.Dequeue()();
                if (_jobs.Count == 0) SendLettering();
                _map.later.Add(_jobs.Count > 0 ? Work : (System.Action)Show);
            }

            private void Show()
            {
                bool letters = _glyphs == null || WarArt.GlyphsReady(_glyphs);
                if (!WarArt.PlainReady(_mat) || !letters) { _map.later.Add(Show); return; }
                if (Bake.On) foreach (var d in _made) _map.bake.Add(d);      // cut into meshes at the end
                else Wake(0);
                Debug.Log($"[LR2] Plain things ({_map.name}): {_made.Count} marks");
            }

            private void Wake(int from)
            {
                int to = Mathf.Min(_made.Count, from + 200);
                for (int i = from; i < to; i++) if (_made[i] != null) _made[i].gameObject.SetActive(true);
                if (to < _made.Count) _map.later.Add(() => Wake(to));
            }

            /// <summary>One side of a thing: where marks go.</summary>
            private struct Side
            {
                public Vector3 mid, normal, right;
                public float wide, bottom, top;
                public float High => top - bottom;
            }

            /// <summary>The four upright sides of an upright box.</summary>
            private static IEnumerable<Side> Sides(Transform t, Vector3 centre, Vector3 size)
            {
                if (Vector3.Dot(t.up, Vector3.up) < 0.97f) yield break;
                Vector3 s = Vector3.Scale(size, t.lossyScale);
                s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                Vector3 c = t.TransformPoint(centre);
                Vector3 ax = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized, az = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 n = (k < 2 ? az : ax) * ((k & 1) == 0 ? 1f : -1f);
                    yield return new Side
                    {
                        normal = n, right = Vector3.Cross(Vector3.up, -n), wide = k < 2 ? s.x : s.z,
                        mid = c + n * ((k < 2 ? s.z : s.x) * 0.5f), bottom = c.y - s.y * 0.5f, top = c.y + s.y * 0.5f
                    };
                }
            }

            private void Sort(MeshRenderer r)
            {
                if (r == null || r.sharedMaterial == null) return;
                var t = r.transform;
                string parent = t.parent != null ? t.parent.name : "";
                if (r.sharedMaterial.name.StartsWith("M_LR2_Container", System.StringComparison.Ordinal) && r.TryGetComponent(out BoxCollider box))
                    _jobs.Enqueue(() =>
                    {
                        // ribs and dents lie behind the box's face: the marks reach in after them, not out to who leans on it
                        _corrugated = true;
                        foreach (var f in Sides(t, box.center, box.size)) Container(f);
                        _corrugated = false;
                    });
                else if (r.name == "RS_Visual" && parent.StartsWith("SM_Jersey", System.StringComparison.Ordinal))
                    _jobs.Enqueue(() => Barrier(r));
                else if (r.name == "RS_Visual" && parent.StartsWith("SM_ConcreteColumn", System.StringComparison.Ordinal))
                    _jobs.Enqueue(() => Column(r));
                else if (r.name == "RS_Visual" && (parent == "Lockers" || parent.StartsWith("Generator", System.StringComparison.Ordinal)))
                    _jobs.Enqueue(() =>
                    {
                        var b = r.GetComponentInParent<BoxCollider>();
                        if (b != null) foreach (var f in Sides(b.transform, b.center, b.size)) Machine(f);
                    });
                else if (parent.StartsWith("SM_Trashcan", System.StringComparison.Ordinal) && r.name.StartsWith("Side", System.StringComparison.Ordinal))
                    _jobs.Enqueue(() => SkipSide(r));
                else if (r.name.Contains("GlassPanel") || r.name.StartsWith("PaneFrame", System.StringComparison.Ordinal)) _panes.Add(r);
            }

            private void Plan()
            {
                if (_panes.Count > 0) _jobs.Enqueue(() => PlainPanes(_map, _panes));
                if (Part("-lr2NoFloorTones")) _jobs.Enqueue(FloorTones);
                foreach (var face in WarFaces(_map))
                {
                    var f = face;
                    if (!f.steel && !f.lintel) _jobs.Enqueue(() => Wall(f));
                }
            }

            private void Container(Side f)
            {
                float wide = f.wide, half = wide * 0.5f, high = f.High;
                if (high < 1.5f || wide < 1.8f) return;
                bool longSide = wide > 4f;
                int parts = longSide ? 3 : 1;
                for (int k = 0; k < parts; k++)
                {
                    float u = -half + wide * (k + R(0.25f, 0.75f)) / parts;
                    if (Chance(0.75f))
                    {
                        float w = R(1f, 2.1f), h = R(0.8f, 2f);
                        Put(f, u, f.top - 0.05f - h * 0.5f, w, h, WarArt.PCurtain + I(2), R(0.75f, 1f), 0f);
                    }
                    if (Chance(0.8f))
                    {
                        float w = R(1.5f, 2.6f), h = R(0.4f, 0.8f);
                        Put(f, u + R(-0.4f, 0.4f), f.bottom + h * 0.5f - 0.02f, w, h, WarArt.PFoot + I(2), 1f, 0f);
                    }
                    if (Chance(0.45f)) { float s = R(0.5f, 1.2f); Put(f, u + R(-0.5f, 0.5f), f.bottom + R(0.6f, high - 0.5f), s, s, WarArt.PChips, 1f, R(-20f, 20f)); }
                }
                // its number, high up on the right; on the ends the plate with its weights as well
                float id = longSide ? 1.45f : 1.15f;
                if (_glyphs != null) Letter(f, longSide);
                else
                {
                    Put(f, half - id * 0.5f - 0.12f, f.top - id * 0.36f, id, id, WarArt.PNumber + I(2), R(0.8f, 1f), 0f);
                    if (!longSide && Chance(0.8f)) Put(f, R(0.1f, 0.45f), f.bottom + R(0.75f, 1.05f), 0.85f, 0.85f, WarArt.PPlate, R(0.75f, 0.95f), 0f);
                }
                // patches in whatever paint there was
                for (int k = longSide ? I(3) : (Chance(0.3f) ? 1 : 0); k > 0; k--)
                {
                    float w = R(0.55f, 1.5f), h = R(0.5f, 1.15f);
                    Put(f, R(-half + w * 0.5f, half - w * 0.5f), Mathf.Min(f.bottom + R(0.35f, high - 0.6f), f.top - id * 0.8f - h * 0.5f), w, h, WarArt.PPatch + I(3), R(0.65f, 0.95f), R(-4f, 4f));
                }
                if (longSide && Chance(0.6f)) Put(f, R(-1.6f, 1.6f), f.bottom + R(0.5f, 1.2f), R(1.3f, 2.6f), R(0.35f, 0.7f), WarArt.PScrape, R(0.7f, 1f), R(-5f, 5f));
            }

            /// <summary>The height, the length and the thickness of a drawn thing, whichever way its mesh was made. False if it lies over.</summary>
            private static bool Upright(MeshRenderer r, out Vector3 centre, out Vector3 along, out Vector3 across, out float len, out float thick, out float high)
            {
                var b = r.localBounds;
                var t = r.transform;
                centre = t.TransformPoint(b.center);
                Vector3 up = Vector3.zero;
                along = across = Vector3.zero;
                len = thick = high = 0f;
                for (int i = 0; i < 3; i++)
                {
                    var a = Vector3.zero;
                    a[i] = b.size[i];
                    Vector3 v = t.TransformVector(a);
                    if (Mathf.Abs(v.y) > v.magnitude * 0.9f) { up = v; high = v.magnitude; continue; }
                    if (Mathf.Abs(v.y) > v.magnitude * 0.45f) return false;
                    var flat = new Vector3(v.x, 0f, v.z);
                    if (flat.magnitude > len) { thick = len; across = along; len = flat.magnitude; along = flat.normalized; }
                    else { thick = flat.magnitude; across = flat.normalized; }
                }
                if (across == Vector3.zero) across = Vector3.Cross(Vector3.up, along);
                return up != Vector3.zero;
            }

            /// <summary>A jersey barrier: its long sides lean in above the foot, so the marks reach deep.</summary>
            private void Barrier(MeshRenderer r)
            {
                if (!Upright(r, out var c, out _, out var across, out float len, out float thick, out float high)) return;
                if (len < 1f || len > 5f || high < 0.6f || high > 1.8f || thick > 1.9f) return;
                across = Vector3.ProjectOnPlane(across, Vector3.up).normalized;
                bool striped = Chance(0.45f);
                int stripe = Chance(0.6f) ? WarArt.PHazard : WarArt.PRedWhite;
                for (int k = -1; k < 2; k += 2)
                {
                    var n = across * k;
                    // the foot is far wider than the neck: the marks reach through the whole of this half
                    var f = new Side { normal = n, right = Vector3.Cross(Vector3.up, -n), wide = len, mid = c + n * (thick * 0.27f), bottom = c.y - high * 0.5f, top = c.y + high * 0.5f };
                    float depth = thick * 0.52f;
                    if (striped) Put(f, 0f, f.top - 0.25f, len * 0.94f, 0.38f, stripe, R(0.8f, 0.95f), 0f, depth, false);
                    if (Chance(0.75f)) Put(f, R(-0.2f, 0.2f), f.top - 0.34f, len * R(0.6f, 0.95f), 0.66f, WarArt.PStreaks + I(2), R(0.6f, 0.9f), 0f, depth, false);
                    if (Chance(0.55f)) Put(f, R(-0.35f, 0.35f) * len, f.bottom + R(0.35f, 0.75f), R(0.4f, 0.7f), R(0.4f, 0.6f), WarArt.PChips, 1f, R(-25f, 25f), depth, false);
                }
            }

            private void Column(MeshRenderer r)
            {
                var box = r.GetComponentInParent<BoxCollider>();
                if (box == null) return;
                foreach (var f in Sides(box.transform, box.center, box.size))
                {
                    if (f.High < 1.5f || f.wide < 0.3f || f.wide > 2f) continue;
                    float h = R(0.9f, 1.8f);
                    if (Chance(0.8f)) Put(f, 0f, f.top - h * 0.5f, f.wide, h, WarArt.PStreaks + I(2), R(0.6f, 0.9f), 0f, 0.2f, false);
                    if (Chance(0.6f)) Put(f, 0f, f.bottom + 0.22f, f.wide, 0.45f, WarArt.PFoot + I(2), 0.8f, 0f, 0.2f, false);
                    if (Chance(0.5f)) Put(f, 0f, f.bottom + R(1f, f.High - 0.5f), f.wide * 0.8f, f.wide * 0.8f, WarArt.PChips, 1f, R(-30f, 30f), 0.2f, false);
                }
            }

            private void Machine(Side f)
            {
                if (f.wide < 0.5f || f.High < 0.8f) return;
                float half = f.wide * 0.5f;
                if (Chance(0.8f)) { float h = R(0.25f, 0.5f); Put(f, 0f, f.bottom + h * 0.5f, f.wide * R(0.8f, 1f), h, WarArt.PFoot + I(2), R(0.8f, 1f), 0f, 0.14f, false); }
                if (Chance(0.6f)) { float h = f.High * R(0.4f, 0.8f); Put(f, R(-0.3f, 0.3f) * half, f.top - h * 0.5f, f.wide * R(0.5f, 0.9f), h, WarArt.PCurtain + I(2), R(0.3f, 0.55f), 0f, 0.14f, false); }
                if (Chance(0.7f)) { float s = Mathf.Min(f.wide, R(0.4f, 0.8f)); Put(f, R(-0.4f, 0.4f) * half, f.bottom + R(0.35f, f.High - 0.3f), s, s, WarArt.PChips, 1f, R(-20f, 20f), 0.14f, false); }
            }

            private void SkipSide(MeshRenderer r)
            {
                if (!Upright(r, out var c, out _, out var across, out float len, out float thick, out float high)) return;
                if (len < 0.8f || high < 0.6f) return;
                var t = r.transform;
                var n = Vector3.ProjectOnPlane(across, Vector3.up).normalized;
                if (t.parent != null && Vector3.Dot(n, c - t.parent.position) < 0f) n = -n;
                var f = new Side { normal = n, right = Vector3.Cross(Vector3.up, -n), wide = len, mid = c, bottom = c.y - high * 0.5f, top = c.y + high * 0.5f };
                // its ends lean far out
                float depth = Mathf.Min(1f, thick + 0.16f);
                Put(f, R(-0.2f, 0.2f) * len, f.top - high * 0.36f, len * R(0.5f, 0.85f), high * 0.7f, WarArt.PCurtain + I(2), 0.95f, 0f, depth, false);
                Put(f, 0f, f.bottom + 0.28f, len * 0.95f, 0.55f, WarArt.PFoot + I(2), 1f, 0f, depth, false);
                Put(f, R(-0.25f, 0.25f) * len, f.bottom + R(0.6f, 1.1f), 0.8f, 0.7f, WarArt.PChips, 1f, R(-20f, 20f), depth, false);
                // the warning band along the rim that skips carry, most of it left
                if (len > 1.9f) Put(f, 0f, f.top - 0.2f, len * 0.9f, 0.2f, WarArt.PHazard, 0.95f, 0f, depth, false);
                Put(f, R(-0.2f, 0.2f) * len, f.bottom + R(0.6f, 1f), len * 0.7f, 0.5f, WarArt.PScrape, 0.9f, R(-8f, 8f), depth, false);
            }

            /// <summary>Rain has run down every wall from its top for years, and the dirt in it stays.</summary>
            private void Wall(WarFace w)
            {
                float high = w.top - w.floor, wide = w.wide, half = wide * 0.5f;
                if (high < 1.3f || high > 9f || wide < 1f) return;
                var f = new Side { mid = w.mid, normal = w.normal, right = w.right, wide = wide, bottom = w.floor, top = w.top };
                int parts = Mathf.Max(1, Mathf.RoundToInt(wide / 2f));
                for (int k = 0; k < parts; k++)
                {
                    float u = -half + wide * (k + R(0.2f, 0.8f)) / parts;
                    if (!Chance(0.6f)) continue;
                    float h = Mathf.Min(high * 0.85f, R(0.6f, 1.7f));
                    Put(f, u, w.top - h * 0.5f - 0.01f, R(0.9f, 2.1f), h, WarArt.PStreaks + I(2), R(0.55f, 0.95f), 0f, 0.1f, true);
                }
                // walls differ in tone: one once limed all over, one smoked dark, one painted to shoulder height; most of it gone again
                if (wide > 2f && high > 1.7f)
                {
                    float roll = R(0f, 1f);
                    int coat = roll < 0.13f ? WarArt.PCoatLime : roll < 0.23f ? WarArt.PCoatSoot : roll < 0.33f ? WarArt.PCoatRed
                        : roll < 0.43f ? WarArt.PCoatGreen : roll < 0.5f ? WarArt.PCoatOchre : -1;
                    if (coat >= 0)
                    {
                        bool whole = coat <= WarArt.PCoatSoot && coat >= WarArt.PCoatLime;
                        float h = whole ? high : Mathf.Min(high, R(0.95f, 1.25f));
                        // square pieces side by side, so that nothing is pulled long
                        int pieces = Mathf.Max(1, Mathf.RoundToInt(wide / h));
                        float each = wide / pieces, strength = R(0.75f, 1f);
                        for (int k = 0; k < pieces; k++)
                            Put(f, -half + each * (k + 0.5f), w.floor + h * 0.5f, each, h, coat, strength, 0f, 0.1f, true);
                    }
                }
            }

            private void Put(Side f, float u, float y, float w, float h, int cell, float strength, float roll, float depth = 0.12f, bool check = false)
            {
                w = Mathf.Min(w, f.wide * 1.02f);
                h = Mathf.Min(h, f.High);
                if (w < 0.15f || h < 0.1f) return;
                var centre = f.mid + f.right * Mathf.Clamp(u, -(f.wide - w) * 0.5f, (f.wide - w) * 0.5f);
                centre.y = Mathf.Clamp(y, f.bottom + h * 0.5f - 0.03f, f.top - h * 0.5f + 0.01f);
                var turn = Quaternion.LookRotation(-f.normal, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
                if (check)
                {
                    // only where most of its place is really wall
                    int hits = 0;
                    for (int i = 0; i < 5; i++)
                    {
                        var p = centre + (i == 0 ? Vector3.zero : turn * new Vector3((i & 1) == 0 ? w * 0.26f : -w * 0.26f, i > 2 ? h * 0.26f : -h * 0.26f, 0f));
                        if (Physics.Raycast(p + f.normal * 0.14f, -f.normal, out var hit, 0.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && hit.distance > 0.1f) hits++;
                    }
                    if (hits < 3) return;
                }
                var go = new GameObject("LR2 plain mark");
                go.SetActive(false);    // shown together, once the pictures are drawn
                go.transform.SetParent(_home, false);
                go.transform.SetPositionAndRotation(centre, turn);
                var d = go.AddComponent<DecalProjector>();
                d.scaleMode = DecalScaleMode.ScaleInvariant;
                d.material = _mat;
                d.size = new Vector3(w, h, _corrugated ? 0.22f : depth);
                d.pivot = new Vector3(0f, 0f, _corrugated ? 0.05f : 0f);
                const float Step = 1f / WarArt.PlainAcross, Pad = 1.5f / (WarArt.PlainAcross * WarArt.Cell);
                var scale = new Vector2(Step - Pad * 2f, Step - Pad * 2f);
                var bias = new Vector2(cell % WarArt.PlainAcross * Step + Pad, cell / WarArt.PlainAcross * Step + Pad);
                if (cell <= WarArt.PStreaks + 1 && I(2) == 0) { bias.x += scale.x; scale.x = -scale.x; }      // no words on these
                d.uvScale = scale;
                d.uvBias = bias;
                d.fadeFactor = strength;
                d.fadeScale = 0.8f;
                d.drawDistance = 40f;
                _made.Add(d);
            }
        }

        // ------------------------------------------------------------------------------------------------ the test panes

        /// <summary>The two large panes of the range were one sheet of green each. Now they are steel windows: glazing bars bolted at
        /// their crossings, old putty, tape stuck across against blast. All of it is part of the pane and goes with it. Their posts
        /// stand on bolted plates.</summary>
        private static void PlainPanes(Scene_ map, List<MeshRenderer> found)
        {
            var rnd = new System.Random(WallBreach.StableHash(map.name + " panes"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            Material steel = null, putty = null, tape = null;
            Builder posts = null;
            int windows = 0, triangles = 0;
            foreach (var r in found)
            {
                if (r == null || r.sharedMaterial == null) continue;
                bool pane = r.name.Contains("GlassPanel") && r.sharedMaterial.name.StartsWith("M_LR2_Glass", System.StringComparison.Ordinal);
                bool post = r.name.StartsWith("PaneFrame", System.StringComparison.Ordinal) && r.name.Contains("_Post");
                if (!pane && !post) continue;
                if (steel == null)
                {
                    var iron = map.Steel ?? r.sharedMaterial;
                    steel = map.Tinted(map.Concrete ?? iron, new Color(0.42f, 0.52f, 0.44f), 0.38f);
                    putty = map.Tinted(map.Concrete ?? iron, new Color(0.95f, 0.88f, 0.72f), 0.12f);
                    tape = map.Tinted(map.Concrete ?? iron, new Color(1.25f, 1.08f, 0.76f), 0.2f);
                }
                var s = r.transform.lossyScale;
                s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                if (post)
                {
                    if (posts == null) posts = new Builder(2, 7717);
                    var b = r.bounds;
                    var foot = new Vector3(b.center.x, b.min.y, b.center.z);
                    posts.Box(0, foot + Vector3.up * 0.012f, new Vector3(0.3f, 0.024f, 0.34f), Quaternion.Euler(0f, R(-3f, 3f), 0f), 0.03f);
                    for (int k = 0; k < 4; k++)
                        posts.Box(1, foot + new Vector3((k & 1) * 0.22f - 0.11f, 0.034f, (k >> 1) * 0.26f - 0.13f), new Vector3(0.034f, 0.026f, 0.034f), Quaternion.Euler(0f, R(0f, 90f), 0f), 0.1f);
                    for (int k = -1; k < 2; k += 2)
                    {
                        // flanges down both faces, rivets on them, a gusset at the foot
                        posts.Box(0, b.center + new Vector3(0f, 0f, k * (b.extents.z + 0.008f)), new Vector3(b.size.x + 0.03f, b.size.y, 0.016f), Quaternion.identity);
                        for (float y = b.min.y + 0.14f; y < b.max.y; y += 0.21f)
                            posts.Box(1, new Vector3(b.center.x, y, b.center.z + k * (b.extents.z + 0.02f)), new Vector3(0.026f, 0.026f, 0.012f), Quaternion.Euler(0f, 0f, 45f), 0.08f);
                        posts.Tri(0, foot + new Vector3(0f, 0.02f, k * 0.17f), foot + new Vector3(0f, 0.02f, k * b.extents.z), foot + new Vector3(0f, 0.3f, k * b.extents.z));
                        posts.Tri(0, foot + new Vector3(0f, 0.3f, k * b.extents.z), foot + new Vector3(0f, 0.02f, k * b.extents.z), foot + new Vector3(0f, 0.02f, k * 0.17f));
                    }
                    posts.Box(0, new Vector3(b.center.x, b.max.y + 0.012f, b.center.z), new Vector3(b.size.x + 0.04f, 0.024f, b.size.z + 0.04f), Quaternion.identity, 0.04f);
                    continue;
                }
                bool alongX = s.x >= s.z;
                float wide = alongX ? s.x : s.z, high = s.y, deep = alongX ? s.z : s.x;
                if (wide < 1.5f || high < 1.2f || deep > 0.2f) continue;
                var g = new Builder(3, WallBreach.StableHash(PathOf(r.transform)));
                Vector3 At(float x, float y, float z) => alongX ? new Vector3(x, y, z) : new Vector3(z, y, -x);
                var turn = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
                void Box(int sub, float x, float y, float z, float w, float h, float d, float roll = 0f, float jit = 0f) =>
                    g.Box(sub, At(x, y, z), new Vector3(w, h, d), turn * Quaternion.Euler(0f, 0f, roll), jit);
                const int cols = 4, rows = 3;
                float face = deep * 0.5f;
                float colW = wide / cols, rowH = high / rows;
                for (int i = 1; i < cols; i++)
                {
                    float x = -wide * 0.5f + colW * i, w = i == cols / 2 ? 0.064f : 0.03f;
                    Box(0, x, 0f, 0f, w * 0.35f, high - 0.03f, deep + 0.012f);
                    for (int k = -1; k < 2; k += 2)
                    {
                        Box(0, x, 0f, k * (face + 0.012f), w, high - 0.03f, 0.014f);
                        // putty along both sides of the bar, gone in places
                        for (int e = -1; e < 2; e += 2)
                            for (float y = -high * 0.5f + 0.06f; y < high * 0.5f - 0.08f;)
                            {
                                float len = R(0.1f, 0.55f);
                                len = Mathf.Min(len, high * 0.5f - 0.05f - y);
                                if (rnd.Next(5) != 0) Box(1, x + e * (w * 0.5f + 0.006f), y + len * 0.5f, k * (face + 0.003f), R(0.01f, 0.017f), len, 0.007f);
                                y += len + R(0.005f, 0.05f);
                            }
                    }
                }
                for (int j = 1; j < rows; j++)
                {
                    float y = -high * 0.5f + rowH * j;
                    Box(0, 0f, y, 0f, wide - 0.03f, 0.013f, deep + 0.012f);
                    for (int k = -1; k < 2; k += 2)
                    {
                        Box(0, 0f, y, k * (face + 0.01f), wide - 0.03f, 0.028f, 0.012f);
                        for (float x = -wide * 0.5f + 0.06f; x < wide * 0.5f - 0.08f;)
                        {
                            float len = Mathf.Min(R(0.1f, 0.6f), wide * 0.5f - 0.05f - x);
                            if (rnd.Next(5) != 0) Box(1, x + len * 0.5f, y - 0.025f, k * (face + 0.003f), len, R(0.01f, 0.017f), 0.007f);
                            x += len + R(0.005f, 0.05f);
                        }
                        for (int i = 1; i < cols; i++) Box(0, -wide * 0.5f + colW * i, y, k * (face + 0.022f), 0.026f, 0.026f, 0.012f, 45f, 0.08f);
                    }
                }
                // tape across some of the lights, two strips from corner to corner, on one face; some torn short
                for (int i = 0; i < cols; i++)
                    for (int j = 0; j < rows; j++)
                    {
                        if (rnd.Next(100) >= 24) continue;
                        float x = -wide * 0.5f + colW * (i + 0.5f), y = -high * 0.5f + rowH * (j + 0.5f);
                        float side = rnd.Next(2) == 0 ? 1f : -1f, diag = Mathf.Sqrt(colW * colW + rowH * rowH) - 0.08f;
                        float a = Mathf.Atan2(rowH, colW) * Mathf.Rad2Deg;
                        for (int k = -1; k < 2; k += 2)
                        {
                            float keep = rnd.Next(4) == 0 ? R(0.35f, 0.7f) : 1f, len = diag * keep, ang = k * a + R(-4f, 4f);
                            float off = (diag - len) * 0.5f;
                            var along = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                            Box(2, x - along.x * off, y - along.y * off, side * (face + 0.0025f + k * 0.0006f), len, R(0.03f, 0.04f), 0.0016f, ang, 0.03f);
                        }
                    }
                var mesh = g.Make("LR2 places window");
                map.owned.Add(mesh);
                windows++;
                for (int k = 0; k < mesh.subMeshCount; k++) triangles += (int)(mesh.GetIndexCount(k) / 3);
                var go = Draw(r.transform, "LR2 window bars", mesh, new[] { steel, putty, tape }, true);
                var lossy = r.transform.lossyScale;
                go.transform.localScale = new Vector3(1f / lossy.x, 1f / lossy.y, 1f / lossy.z);
                go.GetComponent<MeshRenderer>().rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }
            if (posts != null)
            {
                var mesh = posts.Make("LR2 places pane posts");
                map.owned.Add(mesh);
                var go = Draw(map.home, "pane posts", mesh, new[] { steel, map.Steel != null ? map.Tinted(map.Steel, new Color(0.75f, 0.62f, 0.5f), 0.35f) : steel }, true);
                go.GetComponent<MeshRenderer>().rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                for (int k = 0; k < mesh.subMeshCount; k++) triangles += (int)(mesh.GetIndexCount(k) / 3);
            }
            if (windows > 0 || posts != null) Debug.Log($"[LR2] Plain windows ({map.name}): {windows} panes, {triangles} triangles with the posts");
        }

        // ------------------------------------------------------------------------------------------------ the pictures

        private static partial class WarArt
        {
            public const int PlainAcross = 5, PlainSize = PlainAcross * Cell;
            public const int PCurtain = 0, PFoot = 2, PStreaks = 4, PPatch = 6, PNumber = 9, PPlate = 11, PScrape = 12, PHazard = 13, PRedWhite = 14, PChips = 15;
            // coats of paint that run on from piece to piece, floor slabs, asphalt, a painted line
            public const int PCoatRed = 16, PCoatGreen = 17, PCoatOchre = 18, PCoatLime = 19, PCoatSoot = 20,
                PSlab = 21, PSlabDark = 22, PAsphalt = 23, PLine = 24;

            private static Task<(Color32[][] col, Color32[][] nor)> s_plainTask;
            private static (Color32[][] col, Color32[][] nor) s_plain;
            private static Texture2D s_plainColour, s_plainNormal;
            private static int s_plainStep, s_plainFrame = -1;

            public static void BeginPlain()
            {
                if (s_plainColour == null && s_plainTask == null && s_plain.col == null) s_plainTask = Task.Run(DrawPlain);
            }

            /// <summary>True when the sheets are on the material. One sheet a frame.</summary>
            public static bool PlainReady(Material mat)
            {
                if (s_plainColour == null)
                {
                    BeginPlain();
                    if (s_plain.col == null)
                    {
                        if (s_plainTask == null || !s_plainTask.IsCompleted) return false;
                        s_plain = s_plainTask.Result;
                        s_plainTask = null;
                        s_plainStep = 0;
                    }
                    if (s_plainFrame == Time.frameCount) return false;
                    s_plainFrame = Time.frameCount;
                    Texture2D Up(Color32[][] mips, int size, bool linear)
                    {
                        var t = new Texture2D(size, size, TextureFormat.RGBA32, mips.Length, linear) { name = "LR2 plain marks", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                        for (int i = 0; i < mips.Length; i++) t.SetPixelData(mips[i], i);
                        t.Apply(false, true);
                        return t;
                    }
                    if (s_plainStep == 0) { s_plainStep = 1; s_plainPending = Up(s_plain.col, PlainSize, false); return false; }
                    s_plainNormal = Up(s_plain.nor, PlainSize / 2, true);
                    s_plainColour = s_plainPending;
                    s_plain = default;
                }
                mat.SetTexture("_BaseColorMap", s_plainColour);
                mat.SetTexture("_NormalMap", s_plainNormal);
                return true;
            }

            private static Texture2D s_plainPending;

            private static (Color32[][] col, Color32[][] nor) DrawPlain()
            {
                var colour = new Color32[PlainSize * PlainSize];
                const int Half = Cell / 2, HalfSize = PlainSize / 2;
                var normal = new Color32[HalfSize * HalfSize];
                Parallel.For(0, PlainAcross * PlainAcross, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 4, 1, 3) }, () => new Canvas(), (cell, _, canvas) =>
                {
                    var k = canvas.Start(5000 + cell * 31);
                    PaintPlain(k, cell);
                    int ox = cell % PlainAcross * Cell, oy = cell / PlainAcross * Cell;
                    float r = 0f, g = 0f, b = 0f, w = 0f;
                    foreach (var c in k.c) { r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; w += c.a; }
                    var mean = w > 0f ? new Color(r / w, g / w, b / w) : Color.gray;
                    for (int y = 0; y < Cell; y++)
                        for (int x = 0; x < Cell; x++)
                        {
                            var c = k.c[y * Cell + x];
                            if (c.a <= 0.01f) c = new Color(mean.r, mean.g, mean.b, c.a);
                            colour[(oy + y) * PlainSize + ox + x] = c;
                        }
                    for (int y = 0; y < Half; y++)
                        for (int x = 0; x < Half; x++)
                        {
                            float H(int xx, int yy) => k.h[Mathf.Clamp(yy, 0, Cell - 1) * Cell + Mathf.Clamp(xx, 0, Cell - 1)];
                            int px = x * 2 + 1, py = y * 2 + 1;
                            var n = new Vector3((H(px - 2, py) - H(px + 2, py)) * 0.42f, (H(px, py - 2) - H(px, py + 2)) * 0.42f, 1f).normalized;
                            normal[(oy / 2 + y) * HalfSize + ox / 2 + x] = new Color32(255, (byte)(127.5f + n.y * 127f), 255, (byte)(127.5f + n.x * 127f));
                        }
                    return canvas;
                }, _ => { });
                return (Smaller(colour, PlainSize), Smaller(normal, HalfSize));
            }

            /// <summary>The picture and its smaller copies.</summary>
            private static Color32[][] Smaller(Color32[] px, int size)
            {
                var all = new List<Color32[]> { px };
                for (int n = size / 2; n >= 1 && all.Count < 9; n /= 2)
                {
                    var from = all[all.Count - 1];
                    var to = new Color32[n * n];
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            int i = y * 4 * n + x * 2;
                            Color32 a = from[i], b = from[i + 1], c = from[i + n * 2], d = from[i + n * 2 + 1];
                            to[y * n + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4),
                                (byte)((a.b + b.b + c.b + d.b + 2) / 4), (byte)((a.a + b.a + c.a + d.a + 2) / 4));
                        }
                    all.Add(to);
                }
                return all.ToArray();
            }

            private static void PaintPlain(Canvas k, int cell)
            {
                Color orange = Rgb(128, 82, 38), mid = Rgb(88, 54, 30), dark = Rgb(50, 31, 21), primer = Rgb(146, 126, 102), grime = Rgb(34, 27, 20);
                int s = k.seed;
                // a run downward from (u, v), thinning and fading
                void Run(float u, float v, float width, float length, Color col, float a, float height = 0f, float sway = 1.8f)
                {
                    int y1 = (int)(v * Cell), y0 = Mathf.Max(1, (int)((v - length) * Cell));
                    int seed = k.rnd.Next(100000);
                    for (int y = Mathf.Min(Cell - 1, y1); y >= y0; y--)
                    {
                        float t = (y1 - y) / Mathf.Max(1f, length * Cell);
                        float cu = u + (Noise(y * 0.035f, 0.3f, seed) - 0.5f) * width * sway;
                        float w = width * (1f - 0.55f * t) * (0.7f + 0.6f * Noise(y * 0.09f, 1.7f, seed)) * Cell;
                        float fade = a * (1f - t * t) * (0.55f + 0.9f * Noise(y * 0.02f, 4.1f, seed));
                        int cx = (int)(cu * Cell), half = Mathf.CeilToInt(w) + 1;
                        for (int x = Mathf.Max(0, cx - half); x <= Mathf.Min(Cell - 1, cx + half); x++)
                        {
                            float d = Mathf.Abs(x - cu * Cell) / Mathf.Max(0.8f, w);
                            float c = fade * Sat(1.25f - d * d) * (0.6f + 0.8f * Noise(x * 0.3f, y * 0.06f, seed + 2));
                            if (c <= 0.01f) continue;
                            k.Over(y * Cell + x, col, c);
                            if (height != 0f) k.h[y * Cell + x] += height * c * 0.2f;
                        }
                    }
                }
                // a spot of lost paint: pale primer rim, rust in it
                void Chip(float u, float v, float r)
                {
                    k.Blot(u, v, r * 1.25f, primer, 0.6f, 0.3f, 0.9f, 0.4f);
                    k.Blot(u, v, r, Color.Lerp(mid, dark, k.R(0f, 1f)), 1f, 0.15f, 0.7f, -1.2f);
                    if (r > 0.012f) k.Blot(u + k.R(-r, r) * 0.4f, v + k.R(-r, r) * 0.4f, r * 0.45f, orange, 0.55f, 0.6f, 0.8f);
                }

                if (cell < PFoot)
                {
                    // where the roof rail holds the water: blisters along the top, runs from them
                    for (int n = 0; n < 34; n++)
                    {
                        float u = 0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.23f;
                        float wide = k.R(0.003f, 0.016f), len = k.R(0.1f, 0.55f) + (k.rnd.Next(5) == 0 ? k.R(0.2f, 0.45f) : 0f);
                        Color col = Color.Lerp(orange, mid, k.R(0f, 1f));
                        Run(u, 0.985f - k.R(0f, 0.05f), wide * 2.4f, len * 0.7f, col, 0.24f);
                        Run(u, 0.985f - k.R(0f, 0.05f), wide * 0.8f, len, Color.Lerp(mid, dark, k.R(0.2f, 1f)), 0.8f);
                    }
                    for (int n = 0; n < 90; n++) Chip(0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.22f, 0.99f - k.R(0f, 1f) * k.R(0f, 1f) * 0.1f, k.R(0.003f, 0.012f));
                    k.Each((i, u, v) => k.c[i].a *= Step(0f, 0.16f, u) * Step(0f, 0.16f, 1f - u));
                }
                else if (cell < PStreaks)
                {
                    // the foot: rust eating up from the floor, the paint lifting above it, dust splashed by rain
                    k.Each((i, u, v) =>
                    {
                        float ends = Step(0f, 0.18f, u) * Step(0f, 0.18f, 1f - u);
                        float n = Fbm(u * 7f, v * 6f, s), f = Fbm(u * 34f, v * 30f, s + 3), g = Noise(u * 140f, v * 130f, s + 5);
                        float top = (0.06f + 0.5f * Fbm(u * 4f, 0.4f, s + 7) - 0.12f) * (0.4f + 0.6f * ends);
                        float e = top - v + (n - 0.5f) * 0.34f + (f - 0.5f) * 0.16f;
                        float dust = Sat(1f - v / (0.3f + 0.45f * n)) * 0.5f * ends;
                        k.Over(i, Color.Lerp(Rgb(142, 112, 78), Rgb(166, 140, 104), g), dust * (0.5f + f));
                        float rim = Step(-0.05f, -0.01f, e) * (1f - Step(-0.01f, 0.02f, e));
                        k.Over(i, primer, rim * 0.35f * ends);
                        // above the eaten part: stain that has soaked up, thinner the higher it is
                        float stain = Sat(1f - (v - top) / (0.3f + 0.3f * n)) * Step(0.35f, 0.7f, Fbm(u * 15f, v * 12f, s + 9)) * ends;
                        k.Over(i, mid, stain * 0.6f);
                        float gone = Step(-0.012f, 0.012f, e) * ends;
                        Color col = Color.Lerp(dark, mid, Step(0.3f, 0.62f, f));
                        col = Color.Lerp(col, orange, Step(0.55f, 0.75f, n * 0.5f + g * 0.5f) * 0.8f);
                        col = Color.Lerp(col, Rgb(48, 32, 22), Step(0.1f, 0f, v));
                        k.Over(i, col, gone * (0.7f + 0.3f * g) * (1f - 0.3f * Sat(v * 3f)));
                        k.h[i] = -gone * (0.8f + f) + rim * 0.6f;
                    });
                    for (int n = 0; n < 40; n++) Chip(k.R(0.12f, 0.88f), k.R(0.05f, 0.62f), k.R(0.003f, 0.015f));
                }
                else if (cell < PPatch)
                {
                    // rain, soot and a little rust down from a top edge: thin, straight, dull, with a band where they start. Nothing
                    // pale: pale and black streaks side by side on grey concrete read as polished metal
                    k.Each((i, u, v) =>
                    {
                        float ends = Step(0f, 0.2f, u) * Step(0f, 0.2f, 1f - u);
                        float n = Fbm(u * 9f, v * 5f, s);
                        float band = Step(0.8f - (n - 0.5f) * 0.3f, 1f, v);
                        k.Over(i, grime, band * ends * (0.35f + 0.4f * Fbm(u * 30f, v * 30f, s + 2)));
                    });
                    Color dirt = Rgb(62, 50, 37), soil = Rgb(92, 74, 52), rust = Rgb(96, 62, 38);
                    for (int n = 0; n < 54; n++)
                    {
                        float u = 0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.22f;
                        float wide = k.R(0.002f, 0.009f), len = k.R(0.1f, 0.75f);
                        Run(u, k.R(0.86f, 0.99f), wide, len, Color.Lerp(dirt, soil, k.R(0f, 1f)), k.R(0.16f, 0.46f), 0f, 0.7f);
                    }
                    for (int n = 0; n < 3; n++) Run(k.R(0.28f, 0.72f), 0.97f, k.R(0.004f, 0.009f), k.R(0.3f, 0.7f), rust, 0.55f, 0f, 0.7f);
                    // the concrete shows through in specks, and keeps its grain under the marks
                    k.Each((i, u, v) =>
                    {
                        float fine = Noise(u * 170f, v * 120f, s + 11);
                        k.c[i].a *= Mathf.Min(1f, 0.45f + 0.75f * Fbm(u * 38f, v * 24f, s + 12)) * (0.7f + 0.6f * fine);
                        k.h[i] = (fine - 0.5f) * 0.5f * k.c[i].a;
                    });
                }
                else if (cell < PNumber)
                {
                    // a patch in another paint, brushed on: oxide red, primer grey, a faded ochre
                    Color coat = cell == PPatch ? Rgb(112, 52, 38) : cell == PPatch + 1 ? Rgb(96, 104, 102) : Rgb(140, 108, 56);
                    k.Each((i, u, v) =>
                    {
                        float wu = u + (Fbm(u * 5f, v * 5f, s + 1) - 0.5f) * 0.2f, wv = v + (Fbm(u * 5f, v * 5f, s + 2) - 0.5f) * 0.16f;
                        float e = Mathf.Min(Mathf.Min(wu - 0.08f, 0.92f - wu), Mathf.Min(wv - 0.1f, 0.9f - wv));
                        // (mottled evenly: streaks along the brush read as brush strokes on the picture itself)
                        float brush = Fbm(u * 17f, v * 17f, s + 3), tone = Fbm(u * 6f, v * 6f, s + 4), g = Noise(u * 120f, v * 120f, s + 5);
                        float cover = Step(-0.01f, 0.05f, e + (brush - 0.5f) * 0.22f);
                        // thin in places, flaked off in others
                        cover *= 1f - Step(0.55f, 0.68f, Fbm(u * 11f, v * 11f, s + 6));
                        cover *= 0.82f + 0.18f * brush;
                        Color col = coat * (0.78f + 0.4f * tone + 0.14f * (g - 0.5f));
                        col = Color.Lerp(col, grime, Step(0.55f, 0.8f, Fbm(u * 9f, v * 2f, s + 8)) * 0.45f);
                        col.a = 1f;
                        k.Over(i, col, cover);
                        k.h[i] = cover * (0.35f + 0.2f * brush);
                    });
                    for (int n = 0; n < 9; n++) Run(k.R(0.12f, 0.88f), k.R(0.12f, 0.2f), k.R(0.004f, 0.01f), k.R(0.04f, 0.14f), coat * 0.85f, 0.95f);
                    for (int n = 0; n < 22; n++) Chip(k.R(0.14f, 0.86f), k.R(0.16f, 0.84f), k.R(0.003f, 0.018f));
                    for (int n = 0; n < 6; n++) Run(k.R(0.15f, 0.85f), 0.9f, k.R(0.003f, 0.008f), k.R(0.2f, 0.6f), mid, 0.8f);
                }
                else if (cell < PPlate)
                {
                    bool second = cell != PNumber;
                    Write(k, second ? "VXRU 730164 8" : "LRKU 204518 3", 0.5f, 0.68f, 0.17f, WhiteC, 1f, 0.026f, 0.001f, false, 0.92f);
                    Write(k, second ? "45G1" : "22G1", 0.62f, 0.45f, 0.15f, WhiteC, 1f, 0.026f, 0.001f, false);
                    if (second) Write(k, "B-14", 0.3f, 0.28f, 0.16f, Rgb(222, 180, 40), 1f, 0.03f, 0.002f, true, 0.4f);
                    k.Each((i, u, v) => k.c[i].a *= 0.94f * Sat(Fbm(u * 24f, v * 24f, s) * 3.6f - 0.15f));
                    for (int n = 0; n < 7; n++) Run(k.R(0.1f, 0.9f), k.R(0.58f, 0.72f), k.R(0.003f, 0.008f), k.R(0.15f, 0.5f), mid, 0.7f);
                }
                else if (cell < PScrape)
                {
                    // the plate with the weights
                    string[] lines = { "MAX GROSS 30480 KG", "TARE 2250 KG", "PAYLOAD 28230 KG", "CU.CAP 33.2 M3" };
                    for (int n = 0; n < lines.Length; n++) Write(k, lines[n], 0.5f, 0.72f - n * 0.145f, 0.095f, WhiteC, 1f, 0.015f, 0.0005f, false, 0.9f);
                    k.Each((i, u, v) => k.c[i].a *= 0.85f * Sat(Fbm(u * 28f, v * 28f, s) * 3f - 0.5f));
                    for (int n = 0; n < 5; n++) Run(k.R(0.15f, 0.85f), k.R(0.6f, 0.8f), k.R(0.003f, 0.007f), k.R(0.2f, 0.5f), mid, 0.7f);
                }
                else if (cell == PScrape)
                {
                    // something heavy knocked and dragged along: short bundles of curved, broken scratches at their own angles
                    for (int group = 0; group < 7; group++)
                    {
                        float gx = k.R(0.18f, 0.82f), gy = k.R(0.3f, 0.7f), way = k.R(-0.45f, 0.45f), bend = k.R(-1.6f, 1.6f), reach = k.R(0.08f, 0.34f);
                        for (int n = 4 + k.rnd.Next(14); n > 0; n--)
                        {
                            float across = (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.04f, start = k.R(-0.5f, 0.2f), len = k.R(0.15f, 0.75f);
                            int kind = k.rnd.Next(5);
                            Color col = kind == 0 ? Rgb(176, 170, 160) : kind == 1 ? primer : kind == 2 ? mid : kind == 3 ? dark : Rgb(150, 90, 60);
                            float width = k.R(0.002f, 0.008f), a0 = k.R(0.45f, 0.95f);
                            Vector2 last = default;
                            const int Steps = 6;
                            for (int step = 0; step <= Steps; step++)
                            {
                                float t = start + len * step / Steps, ang = way + bend * t * reach;
                                var at = new Vector2(gx + Mathf.Cos(ang) * t * reach - Mathf.Sin(ang) * across, gy + Mathf.Sin(ang) * t * reach + Mathf.Cos(ang) * across);
                                if (step > 0 && k.rnd.Next(5) != 0) k.Line(last, at, width * (1f - 0.6f * step / Steps), col, a0 * (1f - 0.4f * step / Steps), 0.012f, -0.6f);
                                last = at;
                            }
                        }
                    }
                    k.Each((i, u, v) => k.c[i].a *= Step(0f, 0.1f, u) * Step(0f, 0.1f, 1f - u) * (0.35f + 0.65f * Step(0.3f, 0.6f, Fbm(u * 18f, v * 18f, s + 2))));
                }
                else if (cell < PChips)
                {
                    // hazard stripes; the picture is stretched five to one, so they are drawn steep
                    bool red = cell == PRedWhite;
                    k.Each((i, u, v) =>
                    {
                        float phase = Mathf.Repeat(red ? u * 6f : u * 9f + v * 1.6f, 1f);
                        float on = Step(0.47f, 0.5f, Mathf.Abs(phase - 0.5f) * 2f);
                        Color a = red ? Rgb(134, 40, 28) : Rgb(186, 138, 38), b = red ? Rgb(172, 164, 146) : Rgb(34, 30, 26);
                        float tone = Fbm(u * 30f, v * 6f, s), g = Noise(u * 300f, v * 80f, s + 2);
                        Color col = Color.Lerp(a, b, on) * (0.66f + 0.52f * tone + 0.2f * (g - 0.5f));
                        col = Color.Lerp(col, Rgb(104, 84, 60), Sat(1.1f - v * 1.6f) * Fbm(u * 55f, v * 6f, s + 7));
                        col.a = 1f;
                        float edge = Step(0.14f, 0.2f, v + (Fbm(u * 40f, v * 8f, s + 3) - 0.5f) * 0.16f) * Step(0.14f, 0.2f, 1f - v + (Fbm(u * 40f, v * 8f, s + 4) - 0.5f) * 0.16f);
                        float worn = Step(0.38f, 0.56f, Fbm(u * 26f, v * 7f, s + 5) * 0.7f + g * 0.3f) * (0.76f + 0.24f * Step(0.3f, 0.6f, Fbm(u * 7f, v * 2f, s + 9)));
                        // whole lengths rubbed off by what drove against it, the rest faded in patches
                        float rubbed = Step(0.3f, 0.52f, Fbm(u * 3.3f + 1f, v * 1.4f, s + 11)) * (0.45f + 0.55f * Fbm(u * 6f, v * 3f, s + 12) * 1.4f);
                        k.Over(i, col, Sat(edge * worn * rubbed) * Step(0f, 0.03f, u) * Step(0f, 0.03f, 1f - u));
                    });
                    for (int n = 0; n < 16; n++) k.Blot(k.R(0.08f, 0.92f), k.R(0.2f, 0.8f), k.R(0.008f, 0.04f), Rgb(120, 112, 98), k.R(0.6f, 0.95f), 0.3f, 0.9f, -0.8f);
                    for (int n = 0; n < 12; n++) Run(k.R(0.05f, 0.95f), 0.82f, k.R(0.002f, 0.006f), k.R(0.2f, 0.7f), grime, 0.7f);
                }
                else if (cell >= PCoatRed && cell <= PCoatSoot) Coat(k, cell);
                else if (cell == PSlab || cell == PSlabDark) Slab(k, cell == PSlabDark);
                else if (cell == PAsphalt) Asphalt(k);
                else if (cell == PLine)
                {
                    // a painted line, worn through where feet and tyres went
                    k.Each((i, u, v) =>
                    {
                        float edge = Step(0.38f, 0.43f, v + (Fbm(u * 40f, v * 9f, s) - 0.5f) * 0.1f) * Step(0.38f, 0.43f, 1f - v + (Fbm(u * 40f, v * 9f, s + 1) - 0.5f) * 0.1f);
                        float worn = Step(0.42f, 0.55f, Fbm(u * 13f, v * 13f, s + 2)) * Step(0.3f, 0.55f, Fbm(u * 4f, 0.3f, s + 3));
                        k.Over(i, Rgb(196, 190, 170) * (0.8f + 0.35f * Noise(u * 200f, v * 200f, s + 4)), edge * (0.15f + 0.8f * worn) * Step(0f, 0.04f, u) * Step(0f, 0.04f, 1f - u));
                    });
                }
                else
                {
                    // chips in clusters round a few blows, with what has run from them
                    for (int c = 0; c < 4; c++)
                    {
                        float cu = k.R(0.3f, 0.7f), cv = k.R(0.35f, 0.75f);
                        float big = k.R(0.02f, 0.055f);
                        Chip(cu, cv, big);
                        for (int n = 0; n < 24; n++)
                        {
                            float a = k.R(0f, 6.283f), r = k.R(0f, 1f) * k.R(0f, 1f) * 0.22f + big * 0.7f;
                            Chip(Mathf.Clamp(cu + Mathf.Cos(a) * r, 0.08f, 0.92f), Mathf.Clamp(cv + Mathf.Sin(a) * r * 0.7f, 0.08f, 0.92f), k.R(0.003f, 0.016f) * (1.2f - r * 2.5f) + 0.003f);
                        }
                        Run(cu, cv - big * 0.5f, big * 0.35f, k.R(0.1f, 0.3f), mid, 0.7f);
                    }
                }
            }
        }
    }
}
