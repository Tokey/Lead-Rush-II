using System.Collections;
using System.Collections.Generic;
using System.Text;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// Realism of the places (12-26, owner: "as photorealistic as possible"): made at load from the map as it is, for the eye only.
    /// No collider, no navigation, no change to what bots see or hear, so the map files and their fingerprint stay as they were.
    /// Started by <see cref="LR2CoverWear"/> (an existing load hook). Live play; automated runs with <c>-lr2Look</c> or
    /// <c>-lr2Places</c>. <c>-lr2NoPlaces</c> turns all of it off, each part has its own switch too.
    /// </summary>
    public static partial class LR2Places
    {
        public static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoPlaces")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2Places"));
        private static bool Part(string off) => !LR2RunFlags.HasFlag(off);

        // Mends, slabs and patches on floors and walls take ragged outlines, no ruled sides. -lr2NoGroundRepair keeps the old ones.
        internal static bool Mends => s_mends ??= Part("-lr2NoGroundRepair");
        private static bool? s_mends;

        // Frame time (B420), the picture stays: large merged meshes are cut by squares of the ground, so that a ray meets only what is
        // near it, and the small new lamps stay out of the ray traced light. -lr2NoFrameCuts turns that off.
        private static bool? s_cuts;
        internal static bool FrameCuts => s_cuts ??= !LR2RunFlags.HasFlag("-lr2NoFrameCuts");
        private const float Square = 24f;
        /// <summary>The number of the square of the ground, 1 to 1024; 0 without the cuts.</summary>
        internal static int SquareOf(float x, float z) =>
            FrameCuts ? 1 + Mathf.Clamp(Mathf.FloorToInt(x / Square) + 16, 0, 31) + 32 * Mathf.Clamp(Mathf.FloorToInt(z / Square) + 16, 0, 31) : 0;

        /// <summary>All parts of the dressing of this map are made (they take a step a frame).</summary>
        internal static bool Made;

        internal static void OnMapLoaded(Scene scene)
        {
            Made = false;
            string n = City.LR2City.Key(scene);
            // B426: the war-worn passes are not tuned for Manhattan and its dressing is its own; -lr2CityPlaces tries them there
            bool city = n == City.CityPlan.SceneName && LR2RunFlags.HasFlag("-lr2CityPlaces");
            if (n != "LR2_Foundry" && n != "LR2_Deadsector" && n != "LR2_Saltworks" && n != "LR2_TestRange" && !city) return;
            if (!Enabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("[LR2 Places]");
            SceneManager.MoveGameObjectToScene(go, scene);
            var run = go.AddComponent<Runner>();
            if (Part("-lr2NoGroundTile")) SetTiles(scene, run.layers);   // now, before the weather reads them
        }

        private sealed class Runner : MonoBehaviour
        {
            // everything made at run time, to be destroyed with the map
            internal readonly List<Object> owned = new List<Object>();
            internal readonly List<TerrainLayer> layers = new List<TerrainLayer>();
            internal readonly List<GraphicsBuffer> buffers = new List<GraphicsBuffer>();    // held while the walls are read back

            private IEnumerator Start()
            {
                yield return null;    // after the outer walls of WallBreach and the other load passes
                yield return null;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                if (LR2RunFlags.HasFlag("-lr2PlacesDump")) Dump(gameObject.scene);
                s_drawn.Clear();
                var map = new Scene_(gameObject.scene, this);
                s_labelSheet = Part("-lr2NoCrateLabels") ? System.Threading.Tasks.Task.Run(WarArt.DrawLabels) : null;
                // one step a frame, so no single frame holds all of the work
                double busy = sw.Elapsed.TotalMilliseconds, longest = busy; string longestIn = "setup";
                IEnumerator read = Part("-lr2NoCrests") ? ReadWalls(map) : null;
                foreach (var (what, off, build) in new (string, string, System.Action<Scene_>)[]
                {
                    ("paint", "-lr2NoPaintFix", BuildPaint), ("decal edges", "-lr2NoDecalEdges", BuildDecalEdges), ("leaves", "-lr2NoLeafFix", BuildLeaves), ("debris", "-lr2NoDebris", BuildDebris),
                    ("sea cut", "-lr2NoSeaEnd", CutSeaEnd), ("banks", "-lr2NoBanks", BuildBanks), ("grit", "-lr2NoGrit", BuildGrit), ("land", "-lr2NoLand", BuildSkirt), ("sea end", "-lr2NoSeaEnd", BuildSeaEnd), ("footings", "-lr2NoFootings", BuildFootings), ("crate labels", "-lr2NoCrateLabels", BuildCrateLabels), ("racking", "-lr2NoRacking", BuildRacking), ("pipe runs", "-lr2NoPipeRuns", BuildPipeRuns), ("sacks", "-lr2NoSacks", BuildSacks),
                    ("big things", "-lr2NoBigDetail", m => LR2BigDetail.Standing(m.scene, m.home, m.hidden, m.later)), ("glass", "-lr2NoWiredGlass", BuildGlass),
                    ("war walls", "-lr2NoWarWalls", BuildWarWalls), ("war floor", "-lr2NoWarGround", BuildWarGround), ("tops of machines", "-lr2NoPlantLids", BuildLids), ("wind", "-lr2NoTreeSway", BuildWind), ("tops", "-lr2NoCrests", BuildTops), ("war things", "-lr2NoWarThings", BuildWar), ("plain things", "-lr2NoPlain", BuildPlain),
                })
                {
                    if (what == "tops" && read != null) yield return read;
                    sw.Restart();
                    Step(what, off, map, build);
                    busy += sw.Elapsed.TotalMilliseconds;
                    if (sw.Elapsed.TotalMilliseconds > longest) { longest = sw.Elapsed.TotalMilliseconds; longestIn = what; }
                    yield return null;
                    for (int i = 0; i < map.later.Count; i++)
                    {
                        sw.Restart();
                        try { map.later[i](); }
                        catch (System.Exception e) { Debug.LogWarning("[LR2] Places, " + what + " failed: " + e); }
                        busy += sw.Elapsed.TotalMilliseconds;
                        if (sw.Elapsed.TotalMilliseconds > longest) { longest = sw.Elapsed.TotalMilliseconds; longestIn = what; } if (sw.Elapsed.TotalMilliseconds > 80) map.log.Append($" [{what} part {i}: {sw.Elapsed.TotalMilliseconds:F0} ms]");
                        yield return null;
                    }
                    map.later.Clear();
                }
                map.bake.Run(map);
                Made = true;
                LR2RtNear.Sort(map.scene, true);
                Debug.Log($"[LR2] Places ({map.name}):{map.log} {busy:F0} ms in all, longest frame {longest:F0} ms ({longestIn})");
                if (LR2RunFlags.HasFlag("-lr2PlacesDump")) StartCoroutine(LogWet(map));
                if (LR2RunFlags.HasFlag("-lr2PlacesPerf")) StartCoroutine(Cost(map));
                if (RayTesting) StartCoroutine(RayTest.Run(gameObject.scene));
                else if (LR2RunFlags.HasFlag("-lr2PlacesPixels")) StartCoroutine(RayTest.Trace(gameObject.scene));
            }

            private static void Step(string what, string off, Scene_ map, System.Action<Scene_> build)
            {
                if (!Part(off)) return;
                var t = System.Diagnostics.Stopwatch.StartNew();
                try { build(map); map.log.Append($" ({what} {t.Elapsed.TotalMilliseconds:F0} ms)"); }
                catch (System.Exception e) { Debug.LogWarning("[LR2] Places, " + what + " failed: " + e); }
            }

            /// <summary>For the check: that the hill's layers take the rain (smoothness rises from the dry value).</summary>
            private IEnumerator LogWet(Scene_ map)
            {
                yield return new WaitForSeconds(2f);
                var text = new StringBuilder($"[LR2] Places wet ({map.name}): wetness {(WeatherSystem.Instance != null ? WeatherSystem.Instance.Wetness : 0f):F2}");
                foreach (var t in Object.FindObjectsByType<Terrain>())
                    foreach (var l in t.terrainData.terrainLayers) text.Append($", {l.name} smoothness {l.smoothness:F2} max {l.diffuseRemapMax.x:F2} tile {l.tileSize.x:F1}");
                Debug.Log(text.ToString());
            }

            /// <summary>For the check: all of it on and off in turns of 40 frames, both mean frame times in the log.</summary>
            private IEnumerator Cost(Scene_ map)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string[] states = { "none", "all", "debris", "land", "ruin", "heap", "grit", "crest", "sway" };
                var times = new List<float>[states.Length];
                for (int i = 0; i < times.Length; i++) times[i] = new List<float>(4096);
                var order = new System.Random(1);
                var sway = GetComponent<TreeSway>();
                for (int turn = 1; ; turn++)
                {
                    int s = order.Next(states.Length);      // no fixed order: nothing periodic lines up with one state
                    string want = states[s];
                    foreach (var r in s_drawn)
                    {
                        if (r == null) continue;
                        string kind = r.name == "near" || r.name == "far" || r.name.StartsWith("LR2 debris", System.StringComparison.Ordinal) ? "debris"
                            : r.name == "sea" || r.name == "scree" || r.name == "bank" || r.name == "wild" ? "land" : r.name == "tower" ? "ruin" : r.name;
                        r.forceRenderingOff = want != "all" && want != kind;
                    }
                    foreach (var r in map.hidden) if (r != null) r.forceRenderingOff = want != "none";
                    foreach (var r in map.hidden) if (r is MeshRenderer) r.enabled = true;
                    bool swaying = want == "all" || want == "sway";
                    if (sway != null) { sway.enabled = swaying; if (swaying) sway.Again(); }
                    for (int i = 0; i < 16; i++)
                    {
                        clock.Restart();
                        yield return null;
                        if (i >= 8) times[s].Add((float)clock.Elapsed.TotalMilliseconds);   // the upscaler and the lights settle first
                    }
                    if (turn % 90 != 0) continue;
                    var text = new StringBuilder($"[LR2] Places cost ({map.name}), ms per frame (median, lower quarter):");
                    for (int k = 0; k < states.Length; k++)
                    {
                        var sorted = times[k].ToArray();
                        System.Array.Sort(sorted);
                        if (sorted.Length > 0) text.Append($" {states[k]} {sorted[sorted.Length / 2]:F2}/{sorted[sorted.Length / 4]:F2} ({sorted.Length})");
                    }
                    Debug.Log(text.ToString());
                }
            }

            private void OnDestroy()
            {
                RestoreTiles(layers);
                foreach (var o in owned) if (o != null) Destroy(o);
                owned.Clear();
                foreach (var b in buffers) b?.Dispose();
                buffers.Clear();
            }
        }

        /// <summary>What the parts need to know of the loaded map.</summary>
        private sealed class Scene_
        {
            public bool tearing;                     // the decal masks are being torn, the mark bake waits
            public readonly Scene scene;
            public readonly string name;
            public readonly Transform home;
            public readonly List<Object> owned;
            public readonly List<Object> extra;
            public readonly List<GraphicsBuffer> buffers;
            public readonly Dictionary<Mesh, (Vector3[] v, int[] idx)> read = new Dictionary<Mesh, (Vector3[], int[])>();
            public readonly List<System.Action> later = new List<System.Action>();     // what a step left for the frames after it
            public readonly Bake bake = new Bake();                                     // marks to be cut into meshes at the end
            public readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
            public readonly List<Renderer> hidden = new List<Renderer>();
            public readonly StringBuilder log = new StringBuilder();
            public readonly Material Concrete, Ground, Dirt, Brick, Steel, Pale, Wood, Gravel;

            public readonly List<Material> WallSkins = new List<Material>();

            /// <summary>A darker copy of a material, gone with the map.</summary>
            public Material Tinted(Material src, Color tint, float smooth)
            {
                var m = new Material(src) { name = src.name + " places tint", hideFlags = HideFlags.DontSave };
                Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                m.SetColor("_BaseColor", new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a));
                if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", smooth);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                owned.Add(m);
                return m;
            }

            public Scene_(Scene scene, Runner runner)
            {
                this.scene = scene;
                name = scene.name;
                home = runner.transform;
                owned = runner.owned;
                extra = runner.owned;
                buffers = runner.buffers;
                var mats = new Dictionary<string, Material>();
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        renderers.Add(r);
                        var m = r.sharedMaterial;
                        if (m == null) continue;
                        string key = m.name;
                        int cut = key.IndexOf(" (", System.StringComparison.Ordinal);
                        if (cut > 0) key = key.Substring(0, cut);
                        // the copy that gets the whole rain is the one for what lies in the open
                        if (!mats.ContainsKey(key) || m.name.EndsWith("(WetRuntime)", System.StringComparison.Ordinal)) mats[key] = m;
                    }
                Material Find(params string[] names)
                {
                    foreach (var n in names)
                        if (mats.TryGetValue(n, out var m)) return m;
                    return null;
                }
                Concrete = Find("M_LR2_TR_WornConcrete", "M_LR2_Concrete");
                Ground = Find("M_LR2_TR_WornGround", "M_LR2_TR_WornConcrete");
                Dirt = Find("M_LR2_TR_Dirt", "M_LR2_WT_RubbleCoat", "M_LR2_TR_WornGround");
                Brick = Find("M_LR2_WT_Brick", "M_LR2_WT_BrickDark", "M_LR2_WT_RubbleRed");
                Steel = Find("M_LR2_TR_Rebar", "M_LR2_Rust", "M_LR2_DarkMetal");
                Gravel = Find("M_LR2_Gravel", "M_LR2_TR_Dirt", "M_LR2_WT_RubbleCoat");
                Wood = Find("M_LR2_RS_CrateBoards", "M_LR2_RS_PalletWood", "M_LR2_RS_FloorPlanks");
                Pale = Find("M_LR2_WT_RubbleGrey", "M_LR2_WT_Block", "M_LR2_WT_RubbleCoat", "M_LR2_Wall");
                foreach (var n in new[] { "M_LR2_WT_RenderGrey", "M_LR2_WT_Brick", "M_LR2_WT_RenderOchre", "M_LR2_WT_Block", "M_LR2_WT_RenderWhite", "M_LR2_Wall",
                    "M_LR2_WT_RenderWarm", "M_LR2_WT_BrickDark", "M_LR2_WT_RenderGreen", "M_LR2_TR_WornConcrete" })
                    if (WallSkins.Count < 4 && mats.TryGetValue(n, out var w)) WallSkins.Add(w);
            }
        }

        internal static string PathOf(Transform t)
        {
            string p = t.name;
            for (var q = t.parent; q != null; q = q.parent) p = q.name + "/" + p;
            return p;
        }

        private static void Dump(Scene scene)
        {
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    var m = mf != null ? mf.sharedMesh : null;
                    var b = r.bounds;
                    var c = r.GetComponent<Collider>();
                    sb.Append(PathOf(r.transform)).Append('\t').Append(m != null ? m.name : "-").Append('\t')
                        .Append(m != null && m.isReadable ? "R" : "-").Append(r.isPartOfStaticBatch ? "S" : "-").Append(r.enabled ? "E" : "-").Append('\t')
                        .Append(r.sharedMaterial != null ? r.sharedMaterial.name : "-").Append('\t').Append(r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "-").Append('\t')
                        .Append(b.center.ToString("F1")).Append('\t').Append(b.size.ToString("F1")).Append('\t').Append(c != null ? c.GetType().Name : "-").Append('\t').Append(r.rayTracingMode).Append('\t').Append(r.sharedMaterials.Length).Append('\n');
                }
            foreach (var t in Object.FindObjectsByType<Terrain>())
            {
                sb.Append("TERRAIN ").Append(t.transform.position).Append(' ').Append(t.terrainData.size).Append(' ').Append(t.materialTemplate != null ? t.materialTemplate.shader.name : "-").Append('\n');
                foreach (var l in t.terrainData.terrainLayers) sb.Append("LAYER ").Append(l.name).Append(' ').Append(l.tileSize).Append(' ').Append(l.diffuseTexture != null ? l.diffuseTexture.name : "-").Append('\n');
            }
            foreach (var d in Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>())
                sb.Append("DECAL ").Append(d.material != null ? d.material.name : "-").Append(' ').Append(d.transform.position.ToString("F1")).Append(' ').Append(d.size.ToString("F1")).Append(' ').Append(d.transform.forward.ToString("F1")).Append('\n');
            var shown = new HashSet<Shader>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || !m.shader.name.StartsWith("Shader Graphs/S_") || !shown.Add(m.shader)) continue;
                    sb.Append("SHADER ").Append(m.shader.name).Append(" mat ").Append(m.name).Append(':');
                    for (int i = 0; i < m.shader.GetPropertyCount(); i++) sb.Append(' ').Append(m.shader.GetPropertyName(i)).Append('=').Append(m.shader.GetPropertyType(i).ToString().Substring(0, 2));
                    sb.Append("\n  keywords ").Append(string.Join(" ", m.shaderKeywords)).Append('\n');
                }
            string dir = LR2RunFlags.Text("-lr2PlacesDump", ".");
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "dump_" + scene.name + ".tsv"), sb.ToString());
        }
    }
}
