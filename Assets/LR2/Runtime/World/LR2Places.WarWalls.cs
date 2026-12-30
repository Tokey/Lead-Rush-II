using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>One side of something that stands: where a mark can go.</summary>
        private struct WarFace
        {
            public Vector3 mid, normal, right;
            public float wide, floor, bottom, top;
            public bool lintel, steel;
        }

        private static List<WarFace> s_faces;
        private static Transform s_facesOf;

        /// <summary>The faces of the boxes that stand on the map, the broken wooden walls among them.</summary>
        private static List<WarFace> WarFaces(Scene_ map)
        {
            if (s_faces != null && s_facesOf == map.home) return s_faces;
            var faces = new List<WarFace>(1024);
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (box.isTrigger || box.attachedRigidbody != null || (LR2Layers.EnvironmentMask & (1 << box.gameObject.layer)) == 0) continue;
                    if (!box.enabled && box.GetComponent<CellWall>() == null) continue;
                    var t = box.transform;
                    if (Vector3.Dot(t.up, Vector3.up) < 0.97f || t.name.StartsWith("Berm", System.StringComparison.Ordinal)) continue;
                    Vector3 s = Vector3.Scale(box.size, t.lossyScale);
                    s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                    Vector3 c = t.TransformPoint(box.center);
                    string name = t.name;
                    bool steel = name.StartsWith("EdgeContainer", System.StringComparison.Ordinal);
                    if (!steel && !name.StartsWith("Seg", System.StringComparison.Ordinal) && !name.StartsWith("ConcreteBlock", System.StringComparison.Ordinal)
                        && !name.StartsWith("Stack", System.StringComparison.Ordinal) && name.IndexOf("Wall", System.StringComparison.Ordinal) < 0) continue;
                    if (s.y < 0.8f || Mathf.Max(s.x, s.z) < 0.7f || s.x > 40f && s.z > 40f || c.y - s.y * 0.5f > 6f) continue;
                    if (box.GetComponent<MeshRenderer>() == null && t.GetComponentInChildren<MeshRenderer>() == null) continue;
                    Vector3 ax = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized, az = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                    for (int side = 0; side < 4; side++)
                    {
                        Vector3 n = (side < 2 ? az : ax) * ((side & 1) == 0 ? 1f : -1f);
                        float wide = side < 2 ? s.x : s.z, out_ = (side < 2 ? s.z : s.x) * 0.5f;
                        if (wide < 0.7f) continue;
                        var f = new WarFace { steel = steel, normal = n, right = Vector3.Cross(Vector3.up, -n), wide = wide, bottom = c.y - s.y * 0.5f, top = c.y + s.y * 0.5f };
                        f.mid = c + n * out_;
                        var probe = new Vector3(f.mid.x, f.bottom + 0.5f, f.mid.z) + n * 0.25f;
                        f.floor = Physics.Raycast(probe, Vector3.down, out var hit, 4.5f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.y : f.bottom;
                        f.lintel = f.bottom - f.floor > 1.4f;
                        f.floor = f.lintel ? f.floor : Mathf.Max(f.floor, f.bottom);
                        if (f.top - f.floor < 0.6f) continue;
                        if (LR2SheetWalls.Covers(f.mid, f.normal, f.right, f.wide, f.bottom, f.top)) continue;      // B424: tin or boards
                        faces.Add(f);
                    }
                }
            s_faces = faces;
            s_facesOf = map.home;
            return faces;
        }

        /// <summary>
        /// What weeks of fighting leave on the walls (B420): soot above openings and burnt places, strafing and clusters of
        /// holes, render fallen to the brick with its bricks at the foot, rust and damp, paint that is left of another time,
        /// posters, warnings in paint, stencilled numbers, patches of new mortar. Decals a few centimetres deep, so nothing
        /// prints on what is not the wall, and a hole broken in a wall shows none. <c>-lr2NoWarWalls</c> turns it off.
        /// </summary>
        private static void BuildWarWalls(Scene_ map)
        {
            if (!Part("-lr2NoWar")) return;
            var war = WarFor(map);
            if (war == null) return;
            var walls = new WarWaller(map, war, new System.Random(WallBreach.StableHash(map.name + " war walls")));
            map.later.Add(walls.Work);
        }

        private sealed class WarWaller
        {
            private readonly Scene_ _map;
            private readonly WarSheet _war;
            private readonly System.Random _rnd;
            private List<WarFace> _faces;
            private readonly List<DecalProjector> _made = new List<DecalProjector>(1500);
            private readonly Transform _home;
            private readonly Builder _rubble;
            private int _next, _fallen;

            public WarWaller(Scene_ map, WarSheet war, System.Random rnd)
            {
                _map = map;
                _war = war;
                _rnd = rnd;
                _home = new GameObject("LR2 war walls").transform;
                _home.SetParent(map.home, false);
                _rubble = new Builder(2, 4211);
            }

            private float R(float a, float b) => a + (b - a) * (float)_rnd.NextDouble();
            private int I(int n) => _rnd.Next(n);
            private bool Chance(float p) => _rnd.NextDouble() < p;

            public void Work()
            {
                var t = System.Diagnostics.Stopwatch.StartNew();
                if (_faces == null) _faces = WarFaces(_map);
                while (_next < _faces.Count && t.Elapsed.TotalMilliseconds < 7.0) Face(_faces[_next++]);
                _map.later.Add(_next < _faces.Count ? Work : (System.Action)Show);
            }

            private void Show()
            {
                if (!WarArt.Ready()) { _map.later.Add(Show); return; }
                _war.Pictures(_map);
                if (Bake.On) foreach (var d in _made) _map.bake.Add(d);      // cut into meshes at the end
                else Wake(0);
                if (_rubble.Verts > 0 && _map.Brick != null)
                {
                    var mesh = _rubble.Make("LR2 war wall rubble");
                    _map.owned.Add(mesh);
                    var brick = _map.Tinted(_map.Brick, new Color(0.62f, 0.56f, 0.52f), 0.08f);
                    var go = Draw(_map.home, "war rubble", mesh, new[] { brick, _map.Concrete ?? brick }, false);
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(0.05f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                    lod.RecalculateBounds();
                }
                Debug.Log($"[LR2] War walls ({_map.name}): {_faces.Count} faces, {_made.Count} marks, {_fallen} falls of render");
            }

            private void Wake(int from)
            {
                int to = Mathf.Min(_made.Count, from + 250);
                for (int i = from; i < to; i++) if (_made[i] != null) _made[i].gameObject.SetActive(true);
                if (to < _made.Count) _map.later.Add(() => Wake(to));
            }

            private void Face(WarFace f)
            {
                var m = _war.mix;
                float high = Mathf.Min(f.top - (f.lintel ? f.bottom : f.floor), 6f), low = (f.lintel ? f.bottom : f.floor) - f.mid.y, wide = f.wide;
                float half = wide * 0.5f;
                int stretches = Mathf.Max(1, Mathf.RoundToInt(wide / 2.6f));
                // large soft tones: no wall is one colour
                var tones = new (int cell, float weight)[]
                {
                    // no rust on render and no brick dust away from brick: rust is for the steel, dust for under the falls
                    (WarArt.Black, m.black), (WarArt.Lime, m.lime), (WarArt.Dust, m.dust * 0.5f),
                    (WarArt.GreenPaint, m.green), (WarArt.BluePaint, m.blue), (WarArt.Salt, m.salt * 0.5f),
                };
                float total = 0f;
                foreach (var t in tones) total += t.weight;
                int Tone()
                {
                    float pick = R(0f, total);
                    foreach (var t in tones) { pick -= t.weight; if (pick <= 0f) return t.cell; }
                    return tones[0].cell;
                }
                // painted steel takes holes, rust and soot, not render and paper
                if (f.steel)
                {
                    for (int k = 0; k < stretches; k++)
                    {
                        float u = -half + wide * (k + R(0.2f, 0.8f)) / stretches;
                        if (Chance(0.6f)) { float w = R(0.9f, 2.2f); Put(f, _war.Patch, u, low + R(0.1f, 0.8f) * high, w, w, Chance(0.6f) ? WarArt.Rust : WarArt.Black, R(0.6f, 1f), 0f); }
                        if (Chance(0.35f)) { float w = R(0.7f, 1.8f); Put(f, _war.Mark, u, low + R(0.5f, 1.8f), w, w * 0.8f, WarArt.Holes + I(2), 1f, R(-8f, 8f)); }
                        if (Chance(0.4f)) { float h = Mathf.Min(high, R(1f, 2.2f)); Put(f, _war.Mark, u, low + high - h * 0.5f, h * 0.7f, h, WarArt.Runs, R(0.6f, 1f), 0f); }
                    }
                    if (high > 1.6f && wide > 2f && Chance(0.3f)) Put(f, _war.Mark, R(-0.3f, 0.3f) * wide, low + 1.6f, 1f, 1f, WarArt.Stencil + I(4), 0.9f, 0f);
                    return;
                }
                for (int k = 0; k < stretches; k++)
                {
                    float u = -half + wide * (k + R(0.2f, 0.8f)) / stretches;
                    if (Chance(0.55f))
                    {
                        float w = R(0.8f, 2f);
                        int cell = Tone();
                        if (cell == WarArt.GreenPaint || cell == WarArt.BluePaint) { float h = R(1f, 1.5f); Put(f, _war.Patch, u, low + h * 0.5f, w * 1.2f, h, cell, R(0.7f, 1f), 0f); }
                        else Put(f, _war.Patch, u, low + R(0.1f, 1f) * high, w, w * R(0.6f, 1.2f), cell, R(0.55f, 1f), R(-12f, 12f));
                    }
                    // the foot: damp and dirt splashed up
                    if (!f.lintel && Chance(0.35f + m.damp * 0.25f)) { float h = R(0.45f, 1.3f); Put(f, _war.Patch, u + R(-0.5f, 0.5f), low + h * 0.5f - 0.02f, R(1.4f, 3f), h, WarArt.Damp, R(0.6f, 1f), 0f); }
                    // strafing and clusters
                    if (Chance(0.5f))
                    {
                        bool row = Chance(0.45f);
                        float w = row ? R(1.4f, 2.8f) : R(0.7f, 1.6f);
                        Put(f, _war.Mark, u + R(-0.6f, 0.6f), low + Mathf.Min(high - 0.2f, R(0.5f, 1.9f)), w, row ? w * R(0.8f, 1f) : w * R(0.7f, 1.1f), (row ? WarArt.Strafe : WarArt.Holes) + I(2), 1f, R(-8f, 8f));
                    }
                    // render fallen to the brick, the bricks under it
                    if (!f.lintel && Chance(0.22f * m.brick + 0.16f) && high > 1.2f)
                    {
                        float w = R(0.7f, 2.3f), h = w * R(0.6f, 1f);
                        float y = Chance(0.35f) ? low + h * 0.35f : low + R(0.3f, 0.95f) * high;
                        float at = Mathf.Clamp(u, -half + w * 0.4f, half - w * 0.4f);
                        if (Put(f, _war.Mark, at, y, w, h, WarArt.Plaster + I(4), 1f, R(-7f, 7f)))
                        {
                            // its dust, down the wall below it
                            float drop = Mathf.Min(y - low, 1.2f);
                            if (drop > 0.35f) Put(f, _war.Patch, at, y - drop * 0.5f - h * 0.2f, w * 0.8f, drop, WarArt.BrickDust, 0.6f, 0f);
                            _fallen++;
                            Fallen(f, at, w);
                        }
                    }
                }
                // soot: above an opening, or where something burnt against the wall
                if (f.lintel && Chance(0.6f))
                    Put(f, _war.Patch, R(-0.3f, 0.3f), low + 0.75f, R(1.4f, 2.4f), 1.7f, WarArt.Soot + I(4), R(0.8f, 1f), 0f);
                else if (!f.lintel && Chance(0.06f + 0.07f * m.black))
                {
                    float h = Mathf.Min(high, R(1.6f, 3f));
                    Put(f, _war.Patch, R(-half, half) * 0.8f, low + h * 0.5f, h * R(0.7f, 1.1f), h, WarArt.Soot + I(4), R(0.7f, 1f), 0f);
                }
                if (Chance(0.1f * m.rust) && high > 1.2f)
                {
                    float h = Mathf.Min(high, R(1f, 2.4f));
                    Put(f, _war.Mark, R(-half, half) * 0.8f, low + high - h * 0.5f, h * R(0.5f, 0.8f), h, WarArt.Runs, R(0.6f, 1f), 0f);
                }
                if (Chance(0.05f * m.stars)) { float s = R(0.8f, 1.8f); Put(f, _war.Mark, R(-half, half) * 0.7f, low + R(0.3f, 1.2f), s, s, WarArt.Star + I(3), R(0.7f, 1f), R(0f, 360f)); }
                if (Chance(0.12f)) { float s = R(0.8f, 2f); Put(f, _war.Mark, R(-half, half) * 0.7f, low + R(0.3f, 1f) * high, s, s, WarArt.Crack + I(2), R(0.6f, 1f), R(0f, 360f)); }
                if (f.lintel || high < 1.6f || wide < 1.3f) return;
                // words and paper: at most one story to a face
                float x = R(-0.5f, 0.5f) * Mathf.Max(0f, wide - 1.6f), eye = low + R(1.35f, 1.75f);
                float roll = R(0f, 1f);
                if (roll < 0.08f + 0.04f * m.paper)
                {
                    int n = 1 + I(3);
                    for (int k = 0; k < n; k++)
                    {
                        float s = R(0.85f, 1.1f);
                        Put(f, _war.Mark, x + (k - (n - 1) * 0.5f) * s * 0.62f, eye + R(-0.1f, 0.1f), s, s, WarArt.Poster + I(4), 1f, R(-4f, 4f));
                    }
                }
                else if (roll < 0.24f) { float s = R(1.2f, 2f); Put(f, _war.Mark, x, eye, s, s, WarArt.Warn + I(8), R(0.8f, 1f), R(-4f, 4f)); }
                else if (roll < 0.31f) { float s = R(0.8f, 1.2f); Put(f, _war.Mark, x, eye + 0.3f, s, s, WarArt.Stencil + I(4), R(0.75f, 1f), 0f); }
                else if (roll < 0.36f) { float s = R(0.8f, 1.6f); Put(f, _war.Patch, x, low + R(0.7f, 1.6f), s, s * R(0.6f, 1f), WarArt.Repair + I(2), 1f, R(-3f, 3f)); }
            }

            /// <summary>A projector on the face, if most of its place is really wall.</summary>
            private bool Put(WarFace f, Material mat, float u, float y, float w, float h, int cell, float strength, float roll)
            {
                w = Mathf.Min(w, f.wide * 1.05f);
                var centre = f.mid + f.right * Mathf.Clamp(u, -f.wide * 0.5f + w * 0.3f, f.wide * 0.5f - w * 0.3f);
                centre.y = f.mid.y + y;
                // never below the floor
                float under = f.floor + 0.01f - (centre.y - h * 0.5f);
                if (under > 0f && Mathf.Abs(roll) < 30f) centre.y += under;
                var turn = Quaternion.LookRotation(-f.normal, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
                int hits = 0;
                for (int i = 0; i < 5; i++)
                {
                    var p = centre + (i == 0 ? Vector3.zero : turn * new Vector3((i & 1) == 0 ? w * 0.26f : -w * 0.26f, i > 2 ? h * 0.26f : -h * 0.26f, 0f));
                    if (Physics.Raycast(p + f.normal * 0.14f, -f.normal, out var hit, 0.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && hit.distance > 0.1f) hits++;
                }
                if (hits < 3) return false;
                var go = new GameObject("LR2 war mark");
                go.SetActive(false);    // shown together, once the pictures are drawn
                go.transform.SetParent(_home, false);
                go.transform.SetPositionAndRotation(centre, turn);
                var d = go.AddComponent<DecalProjector>();
                d.scaleMode = DecalScaleMode.ScaleInvariant;
                d.material = mat;
                d.size = new Vector3(w, h, 0.1f);
                d.pivot = Vector3.zero;
                const float Step = 1f / WarArt.Across, Pad = 1.5f / WarArt.Size;
                var scale = new Vector2(Step - Pad * 2f, Step - Pad * 2f);
                var bias = new Vector2(cell % WarArt.Across * Step + Pad, cell / WarArt.Across * Step + Pad);
                // words read one way only
                bool words = cell >= WarArt.Poster && cell < WarArt.Repair;
                if (!words && cell != WarArt.Runs && cell != WarArt.Damp && I(2) == 0) { bias.x += scale.x; scale.x = -scale.x; }
                d.uvScale = scale;
                d.uvBias = bias;
                d.fadeFactor = strength;
                d.fadeScale = 0.8f;
                d.drawDistance = 34f;
                _made.Add(d);
                return true;
            }

            /// <summary>The bricks that came out of the wall, lying at its foot, no further out than a hand.</summary>
            private void Fallen(WarFace f, float u, float w)
            {
                var from = f.mid + f.right * u;
                from.y = f.floor;
                float yaw = Mathf.Atan2(f.right.x, f.right.z) * Mathf.Rad2Deg + 90f;
                for (int k = (int)(R(14f, 30f) * w); k > 0; k--)
                {
                    float away = R(0f, 1f);
                    away *= away;
                    var p = from + f.right * ((R(-0.5f, 0.5f) + R(-0.5f, 0.5f)) * w * 0.7f) + f.normal * (0.02f + away * 0.45f);
                    bool brick = I(3) != 0;
                    float s = brick ? 1f : R(0.2f, 1f);
                    var size = brick ? new Vector3(I(3) == 0 ? R(0.07f, 0.13f) : 0.215f, 0.066f, 0.103f) : new Vector3(0.09f, 0.04f, 0.07f) * s;
                    // heaped only against the wall itself
                    float up = away < 0.02f ? R(0f, 0.09f) : 0f;
                    var c = p + Vector3.up * (size.y * 0.4f + up);
                    var q = Quaternion.Euler(R(-18f, 18f), yaw + R(-70f, 70f), R(-18f, 18f));
                    if (brick) BrickShape(_rnd, c, size, q, (a, b, d) => _rubble.Tri(0, a, b, d));
                    else _rubble.Chunk(1, c, size, q, 0.35f);
                }
            }
        }
    }
}
