#if UNITY_EDITOR
using System.Collections.Generic;
using LR2.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B253: the Proving Grounds as a range that has been shot at for years. User 12-15 ~18:22: "the proving grounds map has way
    /// too many sharp edges... make them broken, wartorn... the textures should have cracks, dirt, rust, wartorn, used feel".
    /// The map was four ruler-straight walls, one flat grey floor and clean posts. Now:
    /// - the wall tops are shot away in bites that follow the blocks, the ends are crumbled, steel bars stand out of the breaks,
    ///   broken blocks lie under every bite, and blown soil lies along the foot of every wall, so no wall meets the floor in a line;
    /// - the surfaces come from Tools/gen_wartorn_textures.py (computed, no photos): cracked slabs with potholes, blocks with the
    ///   render fallen off, spalled concrete with the steel showing, rusted tread plate, flaking paint, worn road lines.
    /// Visual only, like the rest of the reskin: no collider, layer, name, NavMesh, spawn, cover or tactical value changes, and
    /// nothing is drawn from the build RNG _rnd (this file has its own). The bites stay above the height at which a soldier on the
    /// ground could see over, so what you see still matches what stops a bullet, except in the top of the walls.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        private sealed class WornMats { public Material ground, block, concrete, plate, paint, line, dirt, rebar, soot, soil, oil; }
        private static WornMats _wm;

        private static GenSet WornSet(string name)
        {
            string p = $"{GenTexDir}/T_LR2_Gen2_{name}";
            return new GenSet { bc = WornTexture(GenFile(p + "_BC"), true, false), n = WornTexture(GenFile(p + "_N"), false, true), mask = WornTexture(p + "_Mask.png", false, false) };
        }

        /// <summary>Photographed sets are .jpg (Tools/gen_photo_surfaces.py), computed ones .png.</summary>
        private static string GenFile(string path) => System.IO.File.Exists(path + ".jpg") ? path + ".jpg" : path + ".png";

        /// <summary>The textures come from a Python tool, so the import settings are set here, once.</summary>
        private static Texture2D WornTexture(string path, bool srgb, bool normal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp))
            {
                Debug.LogError($"[LR2] B253: {path} is missing. Run Tools/gen_photo_surfaces.py (or gen_wartorn_textures.py).");
                return null;
            }
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            int size = path.EndsWith(".jpg") && path.Contains("_Worn") ? 4096 : 2048;     // the large photographed surfaces
            if (imp.textureType != type || imp.sRGBTexture != srgb || imp.wrapMode != TextureWrapMode.Repeat || imp.anisoLevel != 8 || imp.maxTextureSize != size)
            {
                imp.textureType = type;
                imp.sRGBTexture = srgb;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.alphaIsTransparency = false;
                imp.anisoLevel = 8;             // the floor is seen at a flat angle
                imp.maxTextureSize = size;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static bool EnsureWornMats()
        {
            if (_wm != null && _wm.ground != null && _wm.oil != null) return true;
            var ground = WornSet("WornGround");
            var block = WornSet("WornBlock");
            var concrete = WornSet("WornConcrete");
            var plate = WornSet("RustPlate");
            var paint = WornSet("RustPaint");
            var line = WornSet("LinePaint");
            var dirt = WornSet("Dirt");
            if (ground.bc == null || block.bc == null || concrete.bc == null || plate.bc == null || paint.bc == null || line.bc == null || dirt.bc == null) return false;
            _wm = new WornMats
            {
                ground = GenMat("M_LR2_TR_WornGround", ground, 6f, new Color(0.66f, 0.62f, 0.555f)),    // white looked like marble in the sun
                block = GenMat("M_LR2_TR_WornBlock", block, 4.8f, new Color(0.80f, 0.775f, 0.73f)),
                concrete = GenMat("M_LR2_TR_WornConcrete", concrete, 3.6f, new Color(0.66f, 0.645f, 0.61f)),
                plate = GenMat("M_LR2_TR_RustPlate", plate, 1.8f, Color.white),
                paint = GenMat("M_LR2_TR_RustPaint", paint, 2.4f, Color.white),
                line = GenMat("M_LR2_TR_WornLine", line, 1.5f, new Color(0.62f, 0.60f, 0.55f)),
                dirt = GenMat("M_LR2_TR_Dirt", dirt, 2f, Color.white),
                rebar = GenMat("M_LR2_TR_Rebar", paint, 0.7f, new Color(0.62f, 0.5f, 0.44f)),
                soot = StainMat("StainSoot"),
                soil = StainMat("StainSoil"),
                oil = StainMat("StainOil"),
            };
            // the holes in the road paint are in the alpha of its colour map
            _wm.line.SetFloat("_AlphaCutoffEnable", 1f);
            _wm.line.SetFloat("_AlphaCutoff", 0.5f);
            HDMaterial.ValidateMaterial(_wm.line);
            EditorUtility.SetDirty(_wm.line);
            return true;
        }

        /// <summary>A mark that lies on whatever is there: only the colour, the surface keeps its relief.</summary>
        private static Material StainMat(string name)
        {
            var tex = WornTexture($"{GenTexDir}/T_LR2_Gen2_{name}_BC.png", true, false);
            return LR2BulletHoleBuilder.Mark($"{MatDir}/M_LR2_TR_{name}.mat", tex);
        }

        // ============================================================================================ the map

        private static int WearTestRange()
        {
            if (!EnsureWornMats()) return 0;
            var rnd = new System.Random(4253);
            int n = 0;
            var g = _structures.Find("Ground");
            var west = _structures.Find("WestElevationLane");
            var bnd = _structures.Find("Boundary");
            var baffles = _structures.Find("SpawnBaffles");

            // surfaces
            n += SwapMaterialUnder(g, _m.wallPlaster, _wm.ground, t => t.name.StartsWith("Court"));
            n += SwapMaterialUnder(g, _m.concrete, _wm.line, t => t.name.StartsWith("RangeLine_"));
            n += SwapMaterialUnder(baffles, _m.concrete, _wm.concrete);
            n += SwapMaterialUnder(west, _m.concrete, _wm.concrete, t => t.name == "DeckParapet");
            n += SwapMaterialUnder(west, _m.wallPlaster, _wm.block, t => t.name == "DeckSupport");
            n += SwapMaterialUnder(bnd, _m.wallPlaster, _wm.block);
            n += SwapMaterialUnder(west, _m.steelGrate, _wm.plate);
            n += SwapMaterialUnder(_structures, _m.darkMetal, _wm.paint);
            n += SwapMaterialUnder(_structures, _m.concrete, _wm.concrete);

            // Broken walls. How deep a bite goes depends on what the wall hides: the 4.5 m range walls lose up to 1.5 m, the
            // 2.4 m spawn shields at most 0.45 m (still above the eyes of a standing soldier), the parapet only its edge.
            var pb = new Pb();
            var dirt = new DirtStrips();
            foreach (Transform w in bnd)
            {
                if (!w.name.StartsWith("Wall") || w.name.StartsWith("Wall_Edge")) continue;   // B335: the organic edge has its own look
                // the side that faces the court, along the wall's thin axis
                float side = Mathf.Sign(Vector3.Dot(w.localScale.z > w.localScale.x ? w.right : w.forward, -w.position));
                BreakWall(w, rnd, 1.5f, 6.5f, true, pb, _wm.block, side);
                dirt.Add(w, side, rnd, 0.85f);
            }
            if (baffles != null)
                foreach (Transform w in baffles)
                {
                    BreakWall(w, rnd, 0.45f, 2.6f, false, pb, _wm.concrete, 0f);
                    dirt.Add(w, 1f, rnd, 0.55f);
                    dirt.Add(w, -1f, rnd, 0.55f);
                }
            var parapet = west != null ? west.Find("DeckParapet") : null;
            if (parapet != null) BreakWall(parapet, rnd, 0.11f, 1.3f, false, null, _wm.concrete, 0f);
            var support = west != null ? west.Find("DeckSupport") : null;
            if (support != null)
            {
                ApplyMeshKeepBoxCollider(support.gameObject, GetBevelBoxMesh(support.localScale, 0.05f, 2, 0.6f));
                dirt.AddBox(support, rnd, 0.5f);
            }

            // Grit and broken bits over the whole court: mostly near the walls, a few anywhere.
            for (int i = 0; i < 420; i++)
            {
                bool nearWall = i % 3 != 0;
                float x = F(rnd, -29f, 29f), z = F(rnd, -29f, 29f);
                if (nearWall)
                {
                    float off = 29.8f - 3.2f * Mathf.Pow((float)rnd.NextDouble(), 2.2f);
                    if ((i & 1) == 0) x = (i & 2) == 0 ? off : -off; else z = (i & 2) == 0 ? off : -off;
                }
                if (x > -21.2f && x < -14.8f && Mathf.Abs(z) < 11f) continue;                       // deck and ramps
                float s = Mathf.Lerp(0.018f, 0.075f, Mathf.Pow((float)rnd.NextDouble(), 2.5f));
                pb.Part(ChunkMesh(rnd.Next(6)), new Vector3(x, s * 0.28f, z), Spin(rnd), new Vector3(s * F(rnd, 0.8f, 1.6f), s, s * F(rnd, 0.8f, 1.4f)), _wm.concrete);
            }
            int stains = Stains(rnd, bnd);
            var flags = GameObjectUtility.GetStaticEditorFlags(g.gameObject);
            pb.Build("RS_WarDebris", _structures, LR2Layers.Debris, flags);
            dirt.Build("RS_DirtDrifts", _structures, _wm.dirt, flags);
            Debug.Log($"[LR2] B253 war-torn range: {n} surfaces, {pb.Count} broken pieces, {dirt.Count} dirt drifts, {stains} stains (visual only)");
            return n;
        }

        /// <summary>Soot, dried mud and oil on the floor and soot on the walls, so the 6 m tile of the floor is not seen again and again.</summary>
        private static int Stains(System.Random rnd, Transform boundary)
        {
            if (_decals == null) return 0;
            var root = Child(_decals, "RS_Stains");
            int n = 0;
            void Put(Material mat, Vector3 at, Vector3 normal, float size, float strength)
            {
                var go = new GameObject("Stain_" + mat.name);
                go.transform.SetParent(root, false);
                go.transform.position = at + normal * 0.05f;
                go.transform.rotation = Quaternion.LookRotation(-normal, Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, F(rnd, 0f, 360f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = mat;
                dp.size = new Vector3(size, size * F(rnd, 0.75f, 1.2f), 0.24f);
                dp.pivot = new Vector3(0f, 0f, 0.06f);
                dp.startAngleFade = 50f;
                dp.endAngleFade = 80f;
                dp.drawDistance = 90f;
                dp.fadeScale = 0.8f;
                dp.fadeFactor = strength;
                n++;
            }
            bool OnDeck(float x, float z) => x > -21.5f && x < -14.5f && Mathf.Abs(z) < 11.5f;
            for (int i = 0; i < 34; i++)
            {
                float x = F(rnd, -27f, 27f), z = F(rnd, -27f, 27f);
                if (i % 2 == 0) { if ((i & 2) == 0) x = Mathf.Sign(x) * F(rnd, 24f, 28.5f); else z = Mathf.Sign(z) * F(rnd, 24f, 28.5f); }    // more along the walls
                if (!OnDeck(x, z)) Put(_wm.soil, new Vector3(x, 0f, z), Vector3.up, F(rnd, 4f, 9f), F(rnd, 0.65f, 1f));
            }
            for (int i = 0; i < 11; i++)
            {
                float x = F(rnd, -26f, 26f), z = F(rnd, -26f, 26f);
                if (!OnDeck(x, z)) Put(_wm.soot, new Vector3(x, 0f, z), Vector3.up, F(rnd, 2.8f, 5.5f), F(rnd, 0.8f, 1f));
            }
            for (int i = 0; i < 12; i++)
            {
                float x = F(rnd, -26f, 26f), z = F(rnd, -26f, 26f);
                if (!OnDeck(x, z)) Put(_wm.oil, new Vector3(x, 0f, z), Vector3.up, F(rnd, 1.4f, 3.2f), F(rnd, 0.7f, 1f));
            }
            foreach (Transform w in boundary)
            {
                if (!w.name.StartsWith("Wall") || w.name.StartsWith("Wall_Edge")) continue;   // B335: the organic edge has its own look
                Vector3 size = w.localScale;
                bool turned = size.z > size.x;
                Vector3 along = turned ? w.forward : w.right, across = turned ? w.right : w.forward;
                float side = Mathf.Sign(Vector3.Dot(across, -w.position)), len = turned ? size.z : size.x, thick = turned ? size.x : size.z;
                for (int i = 0; i < 6; i++)
                {
                    Vector3 at = w.position + along * F(rnd, -0.46f, 0.46f) * len + across * side * thick * 0.5f;
                    at.y = F(rnd, 0.5f, 2.4f);
                    Put(i % 3 == 2 ? _wm.oil : _wm.soot, at, across * side, F(rnd, 1.6f, 4.2f), F(rnd, 0.55f, 0.95f));
                }
            }
            return n;
        }

        private static float F(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        private static Quaternion Spin(System.Random r) => Quaternion.Euler(F(r, -25f, 25f), F(r, 0f, 360f), F(r, -25f, 25f));

        /// <summary>Breaks one wall box: a new mesh in the same box collider, steel and fallen blocks under the bites.</summary>
        /// <param name="side">+1 or -1: rubble falls to this side of the wall (its own z). 0: to both sides.</param>
        /// <param name="found">Gets the bites: x = centre along the wall, y = half width, z = depth.</param>
        private static void BreakWall(Transform wall, System.Random rnd, float maxBite, float spacing, bool blocks, Pb debris, Material mat, float side, List<Vector3> found = null)
        {
            var mf = wall.GetComponent<MeshFilter>();
            if (mf == null) return;
            Vector3 size = wall.localScale;
            bool turned = size.z > size.x;             // the long side runs along z: build it along x and turn it
            Vector3 s = turned ? new Vector3(size.z, size.y, size.x) : size;
            var notches = new List<Vector3>();         // x = centre along the wall, y = half width, z = depth
            mf.sharedMesh = BrokenWallMesh("SM_LR2_WarWall_" + wall.name, s, rnd, maxBite, spacing, blocks, turned, notches);
            found?.AddRange(notches);
            if (debris == null) return;
            Vector3 along = turned ? wall.forward : wall.right, across = turned ? wall.right : wall.forward;
            Vector3 foot = wall.position - Vector3.up * (size.y * 0.5f);
            foreach (var c in notches)
            {
                if (c.z < 0.10f) continue;
                Vector3 at = foot + along * c.x;
                // steel bars out of the broken top, bent
                int rods = c.z > 0.25f ? rnd.Next(1, 5) : rnd.Next(0, 2);
                for (int i = 0; i < rods; i++)
                {
                    Vector3 a = at + along * F(rnd, -0.7f, 0.7f) * c.y + across * F(rnd, -0.28f, 0.28f) * s.z;
                    a.y = wall.position.y + size.y * 0.5f - c.z - 0.06f;
                    Vector3 b = a + Vector3.up * F(rnd, 0.12f, 0.35f) + along * F(rnd, -0.08f, 0.08f) + across * F(rnd, -0.07f, 0.07f);
                    Vector3 e = b + Vector3.up * F(rnd, -0.03f, 0.16f) + along * F(rnd, -0.22f, 0.22f) + across * F(rnd, -0.16f, 0.16f);
                    debris.Bar(a, b, 0.015f, _wm.rebar);
                    debris.Bar(b, e, 0.014f, _wm.rebar);
                }
                // what fell out of the bite lies below it: a heap of broken blocks, thinner with distance from the wall
                int pieces = Mathf.Clamp(Mathf.RoundToInt(c.y * c.z * 16f) + rnd.Next(2, 6), 3, 26);
                for (int i = 0; i < pieces; i++)
                {
                    float sg = side != 0f ? side : ((i & 1) == 0 ? 1f : -1f);
                    float far = Mathf.Pow((float)rnd.NextDouble(), 1.8f) * (blocks ? 1.3f : 0.7f);
                    float big = Mathf.Lerp(0.05f, blocks ? 0.30f : 0.20f, Mathf.Pow((float)rnd.NextDouble(), 2f)) * (1f - 0.45f * far);
                    Vector3 p = at + along * F(rnd, -1.15f, 1.15f) * Mathf.Max(0.3f, c.y) + across * sg * (s.z * 0.5f + 0.04f + big * 0.45f + far);
                    p.y = foot.y + big * F(rnd, 0.18f, 0.34f);
                    Vector3 sz = blocks && i % 3 == 0 ? new Vector3(big * 1.5f, big * 0.8f, big * 0.8f) : new Vector3(big * F(rnd, 0.8f, 1.3f), big * F(rnd, 0.6f, 0.95f), big * F(rnd, 0.8f, 1.2f));
                    debris.Part(ChunkMesh(rnd.Next(6)), p, Spin(rnd), sz, mat);
                }
            }
        }

        /// <summary>
        /// A wall in the unit box (it keeps the scale of its transform) whose top is shot away. The faces are smooth, the broken
        /// top is faceted, and the stone next to a break is thinner, as it is when a face spalls off.
        /// </summary>
        private static Mesh BrokenWallMesh(string name, Vector3 size, System.Random rnd, float maxBite, float spacing, bool blocks, bool turned, List<Vector3> notches,
            Vector2[] profile = null, float column = 0.2f)
        {
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f, s = (float)rnd.NextDouble() * 900f;
            int count = Mathf.Max(1, Mathf.RoundToInt(size.x / spacing));
            for (int i = 0; i < count; i++)
            {
                float cx = -hx + (i + F(rnd, 0.1f, 0.9f)) * size.x / count;
                float depth = maxBite * Mathf.Lerp(0.18f, 1f, Mathf.Pow((float)rnd.NextDouble(), 1.7f));
                notches.Add(new Vector3(cx, Mathf.Clamp(depth * F(rnd, 0.9f, 2.4f) + 0.15f, 0.2f, size.x * 0.3f), depth));
            }
            // one corner of most walls is gone
            if (rnd.Next(3) != 0) notches.Add(new Vector3(rnd.Next(2) == 0 ? -hx : hx, F(rnd, 0.35f, 0.9f), maxBite * F(rnd, 0.5f, 0.95f)));

            float rag = Mathf.Min(0.05f, maxBite * 0.5f);
            float Bite(float x)
            {
                float b = rag * (0.15f + Mathf.PerlinNoise(x * 2.1f + s, 3.7f) * 0.9f);
                for (int i = 0; i < notches.Count; i++)
                {
                    var c = notches[i];
                    float d = Mathf.Abs(x - c.x) + (Mathf.PerlinNoise(x * 3.1f + i * 17f, s) - 0.5f) * 0.35f * c.y;
                    float t = Mathf.Clamp01((c.y - d) / Mathf.Max(0.12f, c.y * 0.55f));
                    b = Mathf.Max(b, c.z * t * (0.72f + 0.28f * Mathf.PerlinNoise(x * 1.7f + i * 31f, s + 9f)));
                }
                // blocks break along their joints, 20 cm high
                if (blocks && b > 0.12f) b = Mathf.Lerp(b, Mathf.Round(b / 0.2f) * 0.2f, 0.85f) + (Mathf.PerlinNoise(x * 6f, s + 4f) - 0.5f) * 0.05f;
                return Mathf.Clamp(b, 0.004f, maxBite);
            }

            int cols = Mathf.Clamp(Mathf.CeilToInt(size.x / column), 6, 320);
            float yb = hy - maxBite - 0.12f;                                   // below this height the wall is whole
            int low = Mathf.Clamp(Mathf.CeilToInt((yb + hy) / 0.9f), 1, 5);
            // a cast profile (height 0..1, half width 0..1): the rows below the break follow its bends
            var lowY = new List<float>();
            if (profile != null)
                foreach (var q in profile)
                    if (-hy + q.x * size.y < yb - 0.02f) lowY.Add(-hy + q.x * size.y);
            if (profile != null) low = lowY.Count;
            lowY.Add(yb);
            float Half(float y)
            {
                if (profile == null) return 1f;
                float t = Mathf.Clamp01((y + hy) / size.y);
                for (int i = 1; i < profile.Length; i++)
                    if (t <= profile[i].x) return Mathf.Lerp(profile[i - 1].y, profile[i].y, (t - profile[i - 1].x) / Mathf.Max(1e-4f, profile[i].x - profile[i - 1].x));
                return profile[profile.Length - 1].y;
            }
            const int High = 4;
            int rows = low + High;
            var top = new float[cols + 1];
            var xs = new float[cols + 1];
            for (int i = 0; i <= cols; i++)
            {
                float jitter = i == 0 || i == cols ? 0f : (Mathf.PerlinNoise(i * 1.37f, s + 2f) - 0.5f) * 0.12f;
                xs[i] = -hx + size.x * i / cols + jitter;
                top[i] = hy - Bite(xs[i]);
            }

            // one point of a face; face = -1 (front, z-) or +1 (back)
            Vector3 Point(int i, int r, int face)
            {
                float y = r > low ? Mathf.Lerp(yb, top[i], (r - low) / (float)High) : profile != null ? lowY[r] : Mathf.Lerp(-hy, yb, r / (float)low);
                float x = xs[i];
                float into = 0.012f * Mathf.PerlinNoise(x * 0.8f + s, y * 0.9f + face * 5f);
                float near = Mathf.Clamp01(1f - (top[i] - y) / 0.35f);         // 1 at the break
                float deep = Mathf.Clamp01((hy - top[i]) / Mathf.Max(0.05f, maxBite));
                into += near * near * (0.012f + (0.04f + 0.16f * deep) * Mathf.Max(0f, Mathf.PerlinNoise(x * 1.9f + face * 41f, y * 1.3f + s) - 0.35f) * 1.6f);
                float half = hz * Half(y);
                if (profile != null)                                            // knocks and spalls all over, deeper at the bends and the ends
                {
                    float hit = Mathf.Max(0f, Mathf.PerlinNoise(x * 5.3f + s + face * 7f, y * 6.1f + 2f) - 0.60f) * 2.5f;
                    float end = Mathf.Clamp01(1f - (size.x * 0.5f - Mathf.Abs(x)) / 0.16f);
                    into += 0.034f * hit + 0.045f * end * Mathf.Max(0f, Mathf.PerlinNoise(y * 5.1f + s, x * 2f + face * 11f) - 0.35f) * 1.5f;
                }
                into = Mathf.Min(into, half * (profile == null ? 0.72f : 0.45f));
                if (i == 0 || i == cols)                                        // the ends crumble too
                {
                    float e = 0.008f + 0.06f * Mathf.Max(0f, Mathf.PerlinNoise(y * 2.6f + s, i * 0.7f + face * 13f) - 0.4f) * 1.6f;
                    x += i == 0 ? e : -e;
                }
                return new Vector3(x, y, face * (half - into));
            }

            var v = new List<Vector3>();
            var tri = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)             // flat, clockwise from outside
            {
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                v.Add(a); v.Add(c); v.Add(d);
                for (int q = 0; q < 6; q++) tri.Add(k + q);
            }
            for (int face = -1; face <= 1; face += 2)
            {
                int k = v.Count;
                for (int r = 0; r <= rows; r++)
                    for (int i = 0; i <= cols; i++) v.Add(Point(i, r, face));
                for (int r = 0; r < rows; r++)
                    for (int i = 0; i < cols; i++)
                    {
                        int a = k + r * (cols + 1) + i, b = a + cols + 1, c = b + 1, d = a + 1;
                        if (face < 0) { tri.Add(a); tri.Add(b); tri.Add(c); tri.Add(a); tri.Add(c); tri.Add(d); }
                        else { tri.Add(a); tri.Add(c); tri.Add(b); tri.Add(a); tri.Add(d); tri.Add(c); }
                    }
            }
            // the broken top: rough, so it is faceted and dips and rises between the two faces
            Vector3 Core(int i, float u)
            {
                Vector3 p = Vector3.Lerp(Point(i, rows, -1), Point(i, rows, 1), u);
                float mid = 4f * u * (1f - u);
                p.y = Mathf.Min(hy - 0.002f, p.y + (Mathf.PerlinNoise(xs[i] * 4.3f + s, u * 5.1f) - 0.55f) * 0.16f * mid * Mathf.Clamp01((hy - top[i]) / 0.15f));
                return p;
            }
            for (int i = 0; i < cols; i++)
                for (int q = 0; q < 3; q++)
                {
                    float u0 = q / 3f, u1 = (q + 1) / 3f;
                    Quad(Core(i, u0), Core(i, u1), Core(i + 1, u1), Core(i + 1, u0));
                }
            for (int r = 0; r < rows; r++)
            {
                Quad(Point(0, r, 1), Point(0, r + 1, 1), Point(0, r + 1, -1), Point(0, r, -1));
                Quad(Point(cols, r, -1), Point(cols, r + 1, -1), Point(cols, r + 1, 1), Point(cols, r, 1));
            }

            if (turned)                                                         // built along x, the box runs along z
                for (int i = 0; i < v.Count; i++) v[i] = new Vector3(-v[i].z, v[i].y, v[i].x);
            Vector3 box = turned ? new Vector3(size.z, size.y, size.x) : size;
            return UnitMesh(name, v, tri, box);
        }

        /// <summary>Metre vertices into the unit box of a scaled object, with normals that come out right after the scaling.</summary>
        private static Mesh UnitMesh(string name, List<Vector3> v, List<int> tri, Vector3 box)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);      // only how it is stored: these meshes are kept in the scene files
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            var nrm = mesh.normals;
            var uv = new Vector2[v.Count];
            var tan = new Vector4[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i], m = nrm[i];
                uv[i] = Mathf.Abs(m.y) > 0.7f ? new Vector2(p.x, p.z) : new Vector2(p.x + p.z, p.y);
                v[i] = new Vector3(p.x / box.x, p.y / box.y, p.z / box.z);
                nrm[i] = new Vector3(m.x * box.x, m.y * box.y, m.z * box.z).normalized;
                Vector3 t = Vector3.Cross(Mathf.Abs(m.y) > 0.7f ? Vector3.forward : Vector3.up, m).normalized;
                tan[i] = new Vector4(t.x, t.y, t.z, -1f);
            }
            mesh.SetVertices(v);
            mesh.normals = nrm;
            mesh.tangents = tan;
            mesh.uv = uv;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The photo-scanned posts of the range are clean and square: a cast post that has been hit, with its steel showing.</summary>
        private static void BrokenColumnParts(Pb pb, Bounds b, int seed)
        {
            var rnd = new System.Random(7000 + seed);
            // a post, not the whole bounds of a mesh that flares at its foot
            float w = Mathf.Min(b.size.x, 0.62f), d = Mathf.Min(b.size.z, 0.62f);
            var size = new Vector3(w, b.size.y, d);
            Vector3 foot = new Vector3(b.center.x, b.min.y, b.center.z);
            var notches = new List<Vector3>();
            var mesh = BrokenWallMesh("SM_LR2_WarPost", size, rnd, 0.42f, 1f, false, false, notches);
            pb.Part(mesh, b.center, Quaternion.identity, size, _wm.concrete);
            float top = b.max.y - 0.35f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = new Vector3(foot.x + ((i & 1) == 0 ? -1f : 1f) * w * 0.28f, top - 0.2f, foot.z + ((i & 2) == 0 ? -1f : 1f) * d * 0.28f);
                Vector3 c = a + new Vector3(F(rnd, -0.04f, 0.04f), F(rnd, 0.28f, 0.6f), F(rnd, -0.04f, 0.04f));
                Vector3 e = c + new Vector3(F(rnd, -0.16f, 0.16f), F(rnd, 0.02f, 0.18f), F(rnd, -0.16f, 0.16f));
                pb.Bar(a, c, 0.016f, _wm.rebar);
                pb.Bar(c, e, 0.016f, _wm.rebar);
            }
            // the painted band that marks a post stays, thinner than before
            float by = foot.y + Mathf.Min(1.1f, b.size.y * 0.45f);
            pb.Box(new Vector3(foot.x, by, foot.z), new Vector3(w + 0.006f, 0.26f, d + 0.006f), _rm.hazard);
            for (int i = 0; i < 12; i++)
            {
                float a = F(rnd, 0f, 6.283f), r = w * 0.5f + F(rnd, 0.05f, 0.45f), big = F(rnd, 0.03f, 0.13f);
                pb.Part(ChunkMesh(rnd.Next(6)), foot + new Vector3(Mathf.Cos(a) * r, big * 0.28f, Mathf.Sin(a) * r), Spin(rnd), new Vector3(big * 1.2f, big * 0.8f, big), _wm.concrete);
            }
        }

        /// <summary>The cast barriers of the range: the same profile with its edges knocked off. The top loses at most 9 cm, so what
        /// looks like a gap is not one that stops bullets.</summary>
        private static void BrokenBarrierParts(Pb pb, Bounds b, int seed)
        {
            var rnd = new System.Random(8100 + seed);
            bool turned = b.size.z > b.size.x;
            var s = turned ? new Vector3(b.size.z, b.size.y, b.size.x) : b.size;
            var profile = new[]
            {
                new Vector2(0f, 1f), new Vector2(0.075f, 1f), new Vector2(0.10f, 0.97f), new Vector2(0.20f, 0.79f), new Vector2(0.31f, 0.60f),
                new Vector2(0.35f, 0.555f), new Vector2(0.48f, 0.515f), new Vector2(0.62f, 0.48f), new Vector2(0.76f, 0.445f), new Vector2(1f, 0.39f)
            };
            var notches = new List<Vector3>();
            var mesh = BrokenWallMesh("SM_LR2_WarBarrier", s, rnd, 0.09f, 0.8f, false, turned, notches, profile, 0.055f);
            pb.Part(mesh, b.center, Quaternion.identity, b.size, _wm.concrete);
            Vector3 along = turned ? Vector3.forward : Vector3.right, across = turned ? Vector3.right : Vector3.forward;
            Vector3 foot = new Vector3(b.center.x, b.min.y, b.center.z);
            // a lifting loop, bent over, where the top is broken
            foreach (var c in notches)
            {
                if (c.z < 0.05f || rnd.Next(3) == 0) continue;
                Vector3 a = foot + along * Mathf.Clamp(c.x, -s.x * 0.44f, s.x * 0.44f) + Vector3.up * (s.y - c.z - 0.03f);
                Vector3 e = a + Vector3.up * F(rnd, 0.06f, 0.13f) + across * F(rnd, -0.05f, 0.05f);
                pb.Bar(a, e, 0.014f, _wm.rebar);
                pb.Bar(e, e + along * F(rnd, -0.12f, 0.12f) + Vector3.up * F(rnd, -0.02f, 0.05f), 0.014f, _wm.rebar);
            }
            for (int i = 0; i < 16; i++)
            {
                float side = (i & 1) == 0 ? 1f : -1f, big = Mathf.Lerp(0.02f, 0.12f, Mathf.Pow((float)rnd.NextDouble(), 2f));
                Vector3 p = foot + along * F(rnd, -0.55f, 0.55f) * s.x + across * side * (s.z * 0.5f + big * 0.5f + 0.4f * Mathf.Pow((float)rnd.NextDouble(), 2f)) + Vector3.up * big * 0.26f;
                pb.Part(ChunkMesh(rnd.Next(6)), p, Spin(rnd), new Vector3(big * F(rnd, 0.9f, 1.4f), big * 0.8f, big), _wm.concrete);
            }
        }

        // ============================================================================================ pieces

        private static readonly Mesh[] _chunks = new Mesh[6];

        /// <summary>A broken piece of block or concrete in the unit box: a cube with its corners cut and moved, faceted.</summary>
        private static Mesh ChunkMesh(int variant)
        {
            int k = Mathf.Abs(variant) % _chunks.Length;
            if (_chunks[k] != null) return _chunks[k];
            var rnd = new System.Random(900 + k * 7);
            // an eight-sided prism with a tilted, cut top reads as broken stone from every side
            const int N = 6;
            var lo = new Vector3[N]; var hi = new Vector3[N];
            for (int i = 0; i < N; i++)
            {
                float a = (i + F(rnd, -0.28f, 0.28f)) / N * 6.2831853f;
                float r = F(rnd, 0.38f, 0.5f), q = r * F(rnd, 0.45f, 0.95f);
                lo[i] = new Vector3(Mathf.Cos(a) * r, -0.5f + F(rnd, 0f, 0.12f), Mathf.Sin(a) * r);
                hi[i] = new Vector3(Mathf.Cos(a) * q, F(rnd, 0.12f, 0.5f), Mathf.Sin(a) * q);
            }
            Vector3 cap = new Vector3(F(rnd, -0.12f, 0.12f), F(rnd, 0.36f, 0.5f), F(rnd, -0.12f, 0.12f));
            var v = new List<Vector3>();
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                // outward: the piece is convex enough around its centre
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f) < 0f) { var t = b; b = c; c = t; }
                v.Add(a); v.Add(b); v.Add(c);
            }
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N;
                Tri(lo[i], hi[i], hi[j]);
                Tri(lo[i], hi[j], lo[j]);
                Tri(hi[i], cap, hi[j]);
            }
            var tri = new List<int>();
            for (int i = 0; i < v.Count; i++) tri.Add(i);
            return _chunks[k] = UnitMesh("SM_LR2_Chunk" + k, v, tri, Vector3.one);
        }

        /// <summary>A small stone: 8 faces. For the many pieces that are only a few centimetres big.</summary>
        private static Mesh PebbleMesh(int variant)
        {
            int k = Mathf.Abs(variant) % _pebbles.Length;
            if (_pebbles[k] != null) return _pebbles[k];
            var rnd = new System.Random(1700 + k * 11);
            Vector3 P(float x, float y, float z) => new Vector3(x * F(rnd, 0.36f, 0.5f), y * F(rnd, 0.36f, 0.5f), z * F(rnd, 0.36f, 0.5f)) + new Vector3(F(rnd, -0.1f, 0.1f), F(rnd, -0.06f, 0.06f), F(rnd, -0.1f, 0.1f));
            Vector3 up = P(0f, 1f, 0f), down = P(0f, -1f, 0f);
            Vector3[] ring = { P(1f, 0f, 0f), P(0f, 0f, 1f), P(-1f, 0f, 0f), P(0f, 0f, -1f) };
            var v = new List<Vector3>();
            var tri = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
                foreach (var p in new[] { a, b, c }) { tri.Add(v.Count); v.Add(p); }
            }
            for (int i = 0; i < 4; i++) { Tri(ring[i], up, ring[(i + 1) % 4]); Tri(ring[i], down, ring[(i + 1) % 4]); }
            return _pebbles[k] = UnitMesh("SM_LR2_Pebble" + k, v, tri, Vector3.one);
        }

        private static readonly Mesh[] _pebbles = new Mesh[5];

        /// <summary>A brick with knocked corners, filling the unit box.</summary>
        private static Mesh BrickMesh(int variant)
        {
            int k = Mathf.Abs(variant) % _bricks.Length;
            if (_bricks[k] != null) return _bricks[k];
            var rnd = new System.Random(2300 + k * 13);
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float d = rnd.Next(3) == 0 ? 0.16f : 0.03f;
                c[i] = new Vector3(((i & 1) - 0.5f) * (1f - F(rnd, 0f, d)), (((i >> 1) & 1) - 0.5f) * (1f - F(rnd, 0f, d)), ((i >> 2) - 0.5f) * (1f - F(rnd, 0f, d)));
            }
            var v = new List<Vector3>();
            var tri = new List<int>();
            foreach (var q in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
                foreach (var t in new[] { (q.Item1, q.Item2, q.Item3), (q.Item1, q.Item3, q.Item4) })
                {
                    Vector3 a = c[t.Item1], b = c[t.Item2], e = c[t.Item3];
                    if (Vector3.Dot(Vector3.Cross(b - a, e - a), a + b + e) < 0f) (b, e) = (e, b);
                    foreach (var p in new[] { a, b, e }) { tri.Add(v.Count); v.Add(p); }
                }
            return _bricks[k] = UnitMesh("SM_LR2_Brick" + k, v, tri, Vector3.one);
        }

        private static readonly Mesh[] _bricks = new Mesh[5];

        /// <summary>Soil blown against the foot of the walls: ragged strips that hide the straight line where a wall meets the floor.</summary>
        private sealed class DirtStrips
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<int> _t = new List<int>();
            public int Count { get; private set; }

            public void Add(Transform wall, float side, System.Random rnd, float width)
            {
                Vector3 size = wall.localScale;
                bool turned = size.z > size.x;
                Vector3 along = turned ? wall.forward : wall.right, across = turned ? wall.right : wall.forward;
                float len = turned ? size.z : size.x, thick = turned ? size.x : size.z;
                Strip(wall.position - Vector3.up * size.y * 0.5f, along, across * side, len, thick, rnd, width);
            }

            public void AddBox(Transform box, System.Random rnd, float width)
            {
                Vector3 s = box.localScale, foot = box.position - Vector3.up * s.y * 0.5f;
                Strip(foot, box.right, box.forward, s.x, s.z, rnd, width);
                Strip(foot, box.right, -box.forward, s.x, s.z, rnd, width);
                Strip(foot, box.forward, box.right, s.z, s.x, rnd, width);
                Strip(foot, box.forward, -box.right, s.z, s.x, rnd, width);
            }

            /// <summary>Like Add, on ground that is not level: every part lies on the floor or the terrain below it.</summary>
            public void Follow(Vector3 foot, Vector3 along, Vector3 outward, float len, float thick, System.Random rnd, float width)
            {
                int k = _v.Count;
                Strip(foot, along, outward, len, thick, rnd, width);
                for (int i = k; i < _v.Count; i++)
                {
                    Vector3 p = _v[i];
                    float up = p.y - foot.y;
                    // the first point of a row is inside the wall: look for the ground a little in front of it
                    Vector3 from = (i - k) % 4 == 0 ? p + outward * 0.06f : p;
                    if (Floor(new Vector3(from.x, foot.y + 0.9f, from.z), 2.2f, out var at)) p.y = at.y + up;
                    else p = foot + along * Vector3.Dot(p - foot, along) + outward * (thick * 0.5f - 0.03f) - Vector3.up * 0.3f;      // nothing to lie on
                    _v[i] = p;
                }
            }

            /// <summary>A low pile against the foot of a wall.</summary>
            public void Mound(Vector3 foot, Vector3 along, Vector3 outward, float width, float depth, float height, System.Random rnd)
            {
                const int U = 12, V = 6;
                int k = _v.Count;
                float s = (float)rnd.NextDouble() * 500f;
                for (int v = 0; v <= V; v++)
                    for (int u = 0; u <= U; u++)
                    {
                        float a = u / (float)U * 2f - 1f, b = v / (float)V, round = Mathf.Sqrt(Mathf.Max(0f, 1f - a * a * 0.92f));
                        float rim = 0.75f + 0.5f * Mathf.PerlinNoise(a * 2.3f + s, 4.1f);
                        Vector3 p = foot + along * (a * width * 0.5f) + outward * (b * depth * round * rim - 0.02f);
                        bool edge = v == V || u == 0 || u == U;
                        float h = height * Mathf.Pow(1f - Mathf.Abs(a), 0.7f) * Mathf.Pow(1f - b, 1.3f) * (0.55f + 0.9f * Mathf.PerlinNoise(p.x * 4.1f + s, p.z * 4.1f));
                        Vector3 from = p + outward * (v == 0 ? 0.08f : 0f);
                        float y = Floor(new Vector3(from.x, foot.y + 0.7f, from.z), 1.6f, out var at) ? at.y : foot.y;
                        p.y = y + (edge ? -0.012f : 0.006f + h);
                        _v.Add(p);
                    }
                bool flip = Vector3.Dot(Vector3.Cross(outward, along), Vector3.up) < 0f;
                for (int v = 0; v < V; v++)
                    for (int u = 0; u < U; u++)
                    {
                        int a = k + v * (U + 1) + u, b = a + U + 1, c = b + 1, d = a + 1;
                        if (flip) { _t.Add(a); _t.Add(c); _t.Add(b); _t.Add(a); _t.Add(d); _t.Add(c); }
                        else { _t.Add(a); _t.Add(b); _t.Add(c); _t.Add(a); _t.Add(c); _t.Add(d); }
                    }
            }

            private void Strip(Vector3 foot, Vector3 along, Vector3 outward, float len, float thick, System.Random rnd, float width)
            {
                float s = (float)rnd.NextDouble() * 500f;
                int cols = Mathf.Max(4, Mathf.CeilToInt(len / 0.28f)), k = _v.Count;
                for (int i = 0; i <= cols; i++)
                {
                    float x = -len * 0.5f + len * i / cols;
                    float big = Mathf.PerlinNoise(x * 0.35f + s, 1.3f), fine = Mathf.PerlinNoise(x * 2.3f + s, 8.1f);
                    float w = width * Mathf.Clamp(0.12f + 1.15f * big * big + 0.35f * (fine - 0.5f), 0.08f, 1.2f);
                    float h = 0.015f + 0.09f * big * big + 0.02f * fine;
                    Vector3 p = foot + along * x + outward * (thick * 0.5f - 0.02f);
                    _v.Add(p + Vector3.up * h);
                    _v.Add(p + outward * (w * 0.45f) + Vector3.up * (0.014f + h * 0.42f));
                    _v.Add(p + outward * w + Vector3.up * 0.0135f);                      // just above the road lines
                    _v.Add(p + outward * (w + 0.03f) - Vector3.up * 0.01f);              // and into the floor
                }
                bool flip = Vector3.Dot(Vector3.Cross(outward, along), Vector3.up) < 0f;
                for (int i = 0; i < cols; i++)
                    for (int r = 0; r < 3; r++)
                    {
                        int a = k + i * 4 + r, b = a + 1, c = a + 5, d = a + 4;
                        if (flip) { _t.Add(a); _t.Add(c); _t.Add(b); _t.Add(a); _t.Add(d); _t.Add(c); }
                        else { _t.Add(a); _t.Add(b); _t.Add(c); _t.Add(a); _t.Add(c); _t.Add(d); }
                    }
                Count++;
            }

            public void Build(string name, Transform parent, Material mat, StaticEditorFlags flags)
            {
                if (_v.Count == 0) return;
                var mesh = UnitMesh(name, _v, _t, Vector3.one);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                go.layer = LR2Layers.Debris;
                GameObjectUtility.SetStaticEditorFlags(go, flags);
            }
        }
    }
}
#endif
