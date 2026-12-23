using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;
using Object = UnityEngine.Object;

namespace LR2.EditorTools
{
    /// <summary>
    /// 12-23 (user: "Make the map bigger to accomodate"): adds to each of the four maps the part behind its old edge where a missile hit.
    /// The maps are NOT built again: recorded matches, replays, the wall tops and the bot evaluations need every object where it is. The step
    /// opens a scene, adds one root object at the end (<see cref="LR2SiteGate"/> with one child that is switched off) and saves. Run it again
    /// as often as you like: it replaces only its own object. Numbers: LR2MapSitePlans.json. Building: LR2MapBuilder.BlastSite.cs.
    /// <para>For each map: 1. the scene is opened, the part built and opened, the nav mesh baked into a file of its own
    /// (LR2_Map_BlastSiteNav.asset), cover points looked for, the minimap drawn; nothing of that scene is saved. 2. The scene is opened again,
    /// the part built again, closed, and the scene saved. 3. The saved scene is opened, and its gameplay fingerprint and its file are
    /// compared with those from before: with the part closed both must be the same but for the new root.</para>
    /// <para>Batch: <c>Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2MapSite.ApplyAll</c> (or ApplyFoundry, ApplyDeadsector,
    /// ApplySaltworks, ApplyTestRange). <c>-lr2SiteDry</c>: everything but saving; no file of the project is other than before afterwards (the
    /// same holds for a map that fails). <c>-lr2SitePics folder</c>: pictures of the opened part. No -quit needed; exit code 0 when
    /// every map passed. Written report: Logs/LR2_BlastSite/Map.txt.</para>
    /// </summary>
    public static class LR2MapSite
    {
        private const string PlanPath = "Assets/LR2/Editor/LR2MapSitePlans.json";
        private const string LogDir = "Logs/LR2_BlastSite";

        [MenuItem("LR2/Maps/Blast sites: all maps", priority = 231)]
        private static void Menu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Run("Foundry", "Deadsector", "Saltworks", "TestRange");
        }

        public static void ApplyAll() => Batch("Foundry", "Deadsector", "Saltworks", "TestRange");
        public static void ApplyFoundry() => Batch("Foundry");
        public static void ApplyDeadsector() => Batch("Deadsector");
        public static void ApplySaltworks() => Batch("Saltworks");
        public static void ApplyTestRange() => Batch("TestRange");

        private static void Batch(params string[] maps)
        {
            bool ok = false;
            try { ok = Run(maps); }
            catch (Exception e) { Debug.LogError("[LR2 Site] FAILED: " + e); }
            Debug.Log(ok ? "[LR2 Site] SUCCESS" : "[LR2 Site] FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Run(params string[] maps)
        {
            var plans = JsonUtility.FromJson<LR2MapBuilder.SitePlans>(File.ReadAllText(PlanPath));
            bool dry = LR2RunFlags.HasFlag("-lr2SiteDry"), ok = true;
            Directory.CreateDirectory(LogDir);
            foreach (var map in maps)
            {
                var plan = Array.Find(plans.sites, p => p.map == map);
                if (plan == null) { Debug.LogError("[LR2 Site] no plan for " + map); ok = false; continue; }
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try { ok &= One(plan, dry); }
                catch (Exception e) { Debug.LogError($"[LR2 Site] {map} FAILED: {e}"); ok = false; }
                Debug.Log($"[LR2 Site] {map}: {watch.Elapsed.TotalSeconds:F0} s");
            }
            // an empty scene, so that nothing opened here can be saved by accident
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.SaveAssets();
            return ok;
        }

        private static string ScenePathOf(string map) => $"Assets/LR2/Scenes/LR2_{map}.unity";

        private static Transform MapRootOf(string map)
        {
            var root = GameObject.Find("/" + map);
            if (root == null) throw new Exception("no root object " + map);
            return root.transform;
        }

        private static void RemoveOld()
        {
            foreach (var g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (g.name == LR2MapBuilder.SiteRootName) Object.DestroyImmediate(g);
            Physics.SyncTransforms();
        }

        private static string NavPathOf(string map) => $"Assets/LR2/Scenes/LR2_{map}_BlastSiteNav.asset";
        private static string MinimapPathOf(string map) => $"Assets/LR2/UI/Minimap/{map}_Minimap_BlastSite.png";

        /// <summary>The files this step writes for a map: what was there is kept, and put back unless the map is accepted. Meshes of other maps
        /// are only read, so of the shared folder only new files count.</summary>
        private sealed class Files
        {
            private const string Own = "Assets/LR2/Meshes/BlastSite", Shared = "Assets/LR2/Meshes/Procedural";
            private readonly Dictionary<string, byte[]> _was = new Dictionary<string, byte[]>();
            private readonly HashSet<string> _shared = new HashSet<string>();
            private readonly string[] _single;
            private readonly string _map;

            public Files(string map)
            {
                _map = map;
                _single = new[] { NavPathOf(map), MinimapPathOf(map), LR2WallTopExport.OutPath, ScenePathOf(map) };
                foreach (var f in OwnFiles().Concat(_single)) if (File.Exists(f)) { _was[f] = File.ReadAllBytes(f); if (File.Exists(f + ".meta")) _was[f + ".meta"] = File.ReadAllBytes(f + ".meta"); }
                if (Directory.Exists(Shared)) foreach (var f in Directory.GetFiles(Shared, "*.asset")) _shared.Add(f);
            }

            private IEnumerable<string> OwnFiles() => Directory.Exists(Own) ? Directory.GetFiles(Own, $"LR2_{_map}_*.asset").Select(f => f.Replace('\\', '/')) : Enumerable.Empty<string>();

            /// <summary>Call with no scene of the map open.</summary>
            public void PutBack()
            {
                foreach (var f in OwnFiles().Concat(_single).Where(f => File.Exists(f) && !_was.ContainsKey(f)).ToList()) AssetDatabase.DeleteAsset(f);
                if (Directory.Exists(Shared)) foreach (var f in Directory.GetFiles(Shared, "*.asset").Where(f => !_shared.Contains(f)).ToList()) AssetDatabase.DeleteAsset(f.Replace('\\', '/'));
                foreach (var kv in _was)
                    if (!File.Exists(kv.Key) || !File.ReadAllBytes(kv.Key).AsSpan().SequenceEqual(kv.Value)) File.WriteAllBytes(kv.Key, kv.Value);
                foreach (var f in _was.Keys) if (!f.EndsWith(".meta", StringComparison.Ordinal)) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate);
            }
        }

        private static bool One(LR2MapBuilder.SitePlan plan, bool dry)
        {
            var files = new Files(plan.map);
            bool accepted = false;
            try { return Steps(plan, dry, ref accepted); }
            finally
            {
                DropNav();
                if (!accepted)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    files.PutBack();
                    Debug.Log($"[LR2 Site] {plan.map}: all files as before");
                }
            }
        }

        private static bool Steps(LR2MapBuilder.SitePlan plan, bool dry, ref bool accepted)
        {
            string scenePath = ScenePathOf(plan.map);
            var report = new StringBuilder();
            void Say(string line) { report.AppendLine(line); Debug.Log($"[LR2 Site] {plan.map}: {line}"); }
            int warnings = 0;
            void Warn(string line) { warnings++; report.AppendLine("WARNING " + line); Debug.LogWarning($"[LR2 Site] {plan.map}: {line}"); }

            // ---- before
            var before = Blocks(scenePath);
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            RemoveOld();
            var linesBefore = LR2MapGameplayFingerprint.SceneLines();

            // ---- 1. built and opened, never saved
            var s = LR2MapBuilder.BuildSite(plan, MapRootOf(plan.map));
            var surface = s.map.GetComponent<NavMeshSurface>();
            if (surface == null || surface.navMeshData == null) throw new Exception("no nav mesh surface on " + plan.map);
            var old = Probe(s, surface.navMeshData);
            var outsideOld = Outside(s, surface.navMeshData);
            foreach (var g in s.walls.Concat(s.things)) g.SetActive(false);
            TerrainData cut = null;
            if (s.heights.Length > 0)
            {
                cut = LR2SiteGate.PatchedCopy(s.terrain.terrainData, s.heightsAt, s.heights, s.layersAt, s.layers);
                s.terrain.terrainData = cut;
                s.terrain.GetComponent<TerrainCollider>().terrainData = cut;
            }
            Physics.SyncTransforms();
            Unseen(s, surface, Say);
            var nav = Bake(surface);       // in memory; KeepNav writes it before the scene is opened again
            surface.RemoveData();
            NavMesh.RemoveAllNavMeshData();
            Compare(s, nav, old, Say, Warn);
            NavMesh.AddNavMeshData(nav);
            Audit(s, outsideOld, Outside(s, null), Say, Warn);
            var cover = LR2MapBuilder.SiteCover(s);
            Say($"{cover.Count} cover points in the new part");
            if (cover.Count < 6) Warn("few cover points");
            LR2MapBuilder.SiteMinimap(s, out Vector2 mapMin, out Vector2 mapMax);
            NavMesh.RemoveAllNavMeshData();
            Pictures(s, Say);
            KeepNav(nav, NavPathOf(plan.map));      // Unity 7 destroys it when the scene is opened again, whatever its flags say
            int errors = s.errors;
            Say($"switched off while the part is open: {s.walls.Count} pieces of the old edge (after the start), {s.things.Count} other things");
            foreach (var w in s.why) report.AppendLine("  " + w);

            // ---- 2. built again in the scene as it is, closed, saved
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (cut != null) Object.DestroyImmediate(cut);
            RemoveOld();
            s = LR2MapBuilder.BuildSite(plan, MapRootOf(plan.map));
            LR2MapBuilder.AddSiteCover(s, cover);
            var map = Object.FindAnyObjectByType<MinimapData>(FindObjectsInactive.Include);
            var gate = s.root.gameObject.AddComponent<LR2SiteGate>();
            var so = new SerializedObject(gate);
            so.FindProperty("part").objectReferenceValue = s.open.gameObject;
            List(so.FindProperty("walls"), s.walls);
            List(so.FindProperty("things"), s.things);
            so.FindProperty("surface").objectReferenceValue = s.map.GetComponent<NavMeshSurface>();
            so.FindProperty("map").objectReferenceValue = map;
            so.FindProperty("mapOpen").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(MinimapPathOf(plan.map));
            so.FindProperty("mapMin").vector2Value = mapMin;
            so.FindProperty("mapMax").vector2Value = mapMax;
            if (s.heights.Length > 0)
            {
                so.FindProperty("ground").objectReferenceValue = s.terrain;
                so.FindProperty("heightsAt").rectIntValue = s.heightsAt;
                so.FindProperty("layersAt").rectIntValue = s.layersAt;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            if (s.heights.Length > 0) { SetBytes(gate, "heights", s.heights); SetBytes(gate, "layers", s.layers); }
            s.open.gameObject.SetActive(false);
            s.root.SetAsLastSibling();
            foreach (var name in new[] { "part", "surface", "map", "mapOpen" })
                if (new SerializedObject(gate).FindProperty(name).objectReferenceValue == null) { errors++; Debug.LogError($"[LR2 Site] {plan.map}: {name} is empty"); }
            errors += s.errors;
            if (errors > 0) { Say($"{errors} errors, nothing saved"); Write(plan.map, report); return false; }

            // ---- 3. closed, it must be the old map
            bool same = Same(linesBefore, LR2MapGameplayFingerprint.SceneLines(), Say);
            if (!same) { Say("fingerprint differs with the part closed, nothing saved"); Write(plan.map, report); return false; }
            if (dry) { Say($"dry run: passed with {warnings} warnings, nothing saved"); Write(plan.map, report); return true; }
            var written = WriteNav(NavPathOf(plan.map));
            so = new SerializedObject(gate);
            so.FindProperty("navOpen").objectReferenceValue = written;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (written == null || new SerializedObject(gate).FindProperty("navOpen").objectReferenceValue == null) { Say("the new nav mesh could not be written, nothing saved"); Write(plan.map, report); return false; }
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            AssetDatabase.SaveAssets();
            WallTops(plan.map, s, Say);
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            same = Same(linesBefore, LR2MapGameplayFingerprint.SceneLines(), Say);
            same &= SameFile(before, Blocks(scenePath), Say, Warn);
            var link = Object.FindAnyObjectByType<LR2SiteGate>(FindObjectsInactive.Include);
            if (link == null || new SerializedObject(link).FindProperty("navOpen").objectReferenceValue == null) { same = false; Say("the saved scene has lost the link to its new nav mesh"); }
            accepted = same;
            Say(same ? "closed, the map is the old one" : "closed, the map is NOT the old one: all files are put back as they were");
            Say($"{warnings} warnings");
            Write(plan.map, report);
            return same;
        }

        private static void Write(string map, StringBuilder report) => File.WriteAllText(Path.Combine(LogDir, map + ".txt"), report.ToString());

        private static void List(SerializedProperty p, List<GameObject> all)
        {
            p.arraySize = all.Count;
            for (int i = 0; i < all.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = all[i];
        }

        private static void SetBytes(Object target, string field, byte[] value)
        {
            target.GetType().GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(target, value);
            EditorUtility.SetDirty(target);
        }

        // ------------------------------------------------------------------------------------------------ nav mesh

        private const float Grid = 0.5f;

        /// <summary>Height of the nav mesh over a grid inside the old edge, NaN where there is none; up to three floors.</summary>
        private static Dictionary<Vector3Int, float> Probe(LR2MapBuilder.SiteBuild s, NavMeshData data)
        {
            NavMesh.RemoveAllNavMeshData();
            var at = NavMesh.AddNavMeshData(data);
            var got = new Dictionary<Vector3Int, float>();
            float[] floors = { 0.1f, 3.3f, 5.3f };
            Vector2 min = s.outline[0], max = s.outline[0];
            foreach (var p in s.outline) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            for (int x = Mathf.FloorToInt(min.x / Grid); x * Grid < max.x; x++)
                for (int z = Mathf.FloorToInt(min.y / Grid); z * Grid < max.y; z++)
                {
                    var p = new Vector2(x * Grid, z * Grid);
                    if (!LR2MapBuilder.PointInPolygon(s.outline, p)) continue;
                    for (int f = 0; f < floors.Length; f++)
                    {
                        bool on = NavMesh.SamplePosition(new Vector3(p.x, floors[f], p.y), out var hit, 1.6f, NavMesh.AllAreas)
                                  && Mathf.Abs(hit.position.x - p.x) < 0.06f && Mathf.Abs(hit.position.z - p.y) < 0.06f;
                        got[new Vector3Int(x, f, z)] = on ? hit.position.y : float.NaN;
                    }
                }
            NavMesh.RemoveNavMeshData(at);
            return got;
        }

        /// <summary>Inside the old edge the new file must be the old one, but for the places right at the openings.</summary>
        private static void Compare(LR2MapBuilder.SiteBuild s, NavMeshData nav, Dictionary<Vector3Int, float> old, Action<string> say, Action<string> warn)
        {
            var now = Probe(s, nav);
            var gone = s.walls.Concat(s.things).Where(g => g.name != "Clip").Select(g => g.transform.position).ToList();
            int all = 0, less = 0, more = 0, high = 0, near = 0;
            var where = new List<string>();
            foreach (var kv in old)
            {
                float a = kv.Value, b = now[kv.Key];
                all++;
                bool ha = !float.IsNaN(a), hb = !float.IsNaN(b);
                if (ha == hb && (!ha || Mathf.Abs(a - b) < 0.12f)) continue;
                var p = new Vector2(kv.Key.x * Grid, kv.Key.z * Grid);
                if (LR2MapBuilder.DistanceToOutline(s.edge, p) < 2f || gone.Exists(g => (new Vector2(g.x, g.z) - p).sqrMagnitude < 16f && LR2MapBuilder.DistanceToOutline(s.outline, p) < 3f)) { near++; continue; }
                if (ha && !hb) less++; else if (!ha) more++; else high++;
                if (where.Count < 12) where.Add($"({p.x:F1}, {p.y:F1}) {(ha ? a.ToString("F2") : "none")} to {(hb ? b.ToString("F2") : "none")}");
            }
            int bad = less + more + high;
            string line = $"nav mesh inside the old edge, {all} places: {less} lost, {more} new, {high} at another height, {near} right at the openings (meant)";
            if (bad > all * 0.004f) warn(line + "; " + string.Join("; ", where)); else say(line + (bad > 0 ? "; " + string.Join("; ", where) : ""));
        }

        /// <summary>
        /// Some colliders came into the scene after its nav mesh was baked (the bots walk through where they stand on the old file). They are
        /// left out here too, so that both files agree: a collider higher than a step with old nav mesh right through its middle.
        /// </summary>
        private static void Unseen(LR2MapBuilder.SiteBuild s, NavMeshSurface surface, Action<string> say)
        {
            NavMesh.RemoveAllNavMeshData();
            var at = NavMesh.AddNavMeshData(surface.navMeshData);
            var home = Home(s);
            var way = new NavMeshPath();
            var left = new List<string>();
            foreach (var c in s.map.GetComponentsInChildren<Collider>(false))
            {
                if (!c.enabled || c.isTrigger || c is TerrainCollider || (surface.layerMask.value & (1 << c.gameObject.layer)) == 0) continue;
                if (c is MeshCollider mc && !mc.convex) continue;                     // no ClosestPoint; Compare tells if one of them matters
                if (c.GetComponentInParent<NavMeshObstacle>() != null) continue;      // left out by the surface itself
                var mod = c.GetComponentInParent<NavMeshModifier>();
                if (mod != null && mod.ignoreFromBuild) continue;
                var b = c.bounds;
                if (b.size.y < 0.55f || b.size.x < 0.3f || b.size.z < 0.3f || b.size.x > 12f || b.size.z > 12f) continue;
                Vector3 p = b.center;
                p.y = b.min.y;
                if (!NavMesh.SamplePosition(p + Vector3.up * 0.1f, out var hit, 0.5f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.x - p.x) > 0.05f || Mathf.Abs(hit.position.z - p.z) > 0.05f) continue;
                // the bake leaves islands inside solid boxes; those say nothing. Unseen is only what one can walk into.
                if (!NavMesh.CalculatePath(home.position, hit.position, NavMesh.AllAreas, way) || way.status != NavMeshPathStatus.PathComplete) continue;
                Vector3 in1 = hit.position + Vector3.up * 0.9f;
                if ((c.ClosestPoint(in1) - in1).sqrMagnitude > 1e-6f) continue;
                c.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;       // this scene is not saved
                left.Add(LR2MapBuilder.FullPath(c.transform));
            }
            NavMesh.RemoveNavMeshData(at);
            say($"{left.Count} colliders the old nav mesh does not know, left out: {string.Join(", ", left.Take(20))}{(left.Count > 20 ? " ..." : "")}");
        }

        /// <summary>All of the scene with the settings of the map's own surface. Not saved.</summary>
        private static NavMeshData Bake(NavMeshSurface from)
        {
            var go = new GameObject("BlastSiteBake");
            go.SetActive(false);
            var s = go.AddComponent<NavMeshSurface>();
            s.agentTypeID = from.agentTypeID;
            s.collectObjects = CollectObjects.All;
            s.useGeometry = from.useGeometry;
            s.layerMask = from.layerMask;
            s.defaultArea = from.defaultArea;
            s.ignoreNavMeshAgent = from.ignoreNavMeshAgent;
            s.ignoreNavMeshObstacle = from.ignoreNavMeshObstacle;
            s.overrideTileSize = from.overrideTileSize;
            s.tileSize = from.tileSize;
            s.overrideVoxelSize = from.overrideVoxelSize;
            s.voxelSize = from.voxelSize;
            s.minRegionArea = from.minRegionArea;
            s.buildHeightMesh = from.buildHeightMesh;
            go.SetActive(true);
            NavMesh.RemoveAllNavMeshData();
            s.BuildNavMesh();
            var data = s.navMeshData;
            s.RemoveData();
            s.navMeshData = null;
            Object.DestroyImmediate(go);
            if (data == null) throw new Exception("the nav mesh bake gave nothing");
            return data;
        }

        private const string NavTemp = "Assets/LR2/Scenes/BlastSiteTemp";
        private static string NavTempOf(string path) => NavTemp + "/" + Path.GetFileName(path);

        /// <summary>The new nav mesh into a file of its own until the map is accepted.</summary>
        private static void KeepNav(NavMeshData data, string path)
        {
            DropNav();
            AssetDatabase.CreateFolder("Assets/LR2/Scenes", "BlastSiteTemp");
            AssetDatabase.CreateAsset(data, NavTempOf(path));
            AssetDatabase.SaveAssetIfDirty(data);
            if (!File.Exists(NavTempOf(path))) throw new Exception("the nav mesh could not be written to " + NavTempOf(path));
        }

        private static void DropNav()
        {
            if (AssetDatabase.IsValidFolder(NavTemp)) AssetDatabase.DeleteAsset(NavTemp);
        }

        /// <summary>Into the file of the map. A file that is there keeps its .meta and with it the link of a scene saved before: the bytes are
        /// exchanged, the asset is never deleted.</summary>
        private static NavMeshData WriteNav(string path)
        {
            File.Copy(NavTempOf(path), path, true);
            DropNav();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
        }

        // ------------------------------------------------------------------------------------------------ is it good to play

        private static float Length(NavMeshPath path)
        {
            float d = 0f;
            for (int i = 0; i + 1 < path.corners.Length; i++) d += (path.corners[i + 1] - path.corners[i]).magnitude;
            return d;
        }

        private static bool Way(Vector3 a, Vector3 b, out float length)
        {
            length = 0f;
            if (!NavMesh.SamplePosition(a, out var ha, 1.2f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 1.2f, NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            length = Length(path);
            return true;
        }

        /// <summary>A place on the nav mesh at a team spawn.</summary>
        private static NavMeshHit Home(LR2MapBuilder.SiteBuild s)
        {
            foreach (var sp in s.map.GetComponentsInChildren<SpawnPoint>(false))
                if (sp.team != TeamId.None && NavMesh.SamplePosition(sp.transform.position, out var hit, 1.2f, NavMesh.AllAreas)) return hit;
            throw new Exception("no team spawn on the nav mesh");
        }

        /// <summary>Places (whole metres) outside the edge that hang together with the nav mesh inside it. Null: the nav mesh that is loaded.</summary>
        private static HashSet<Vector2Int> Outside(LR2MapBuilder.SiteBuild s, NavMeshData data)
        {
            var got = new HashSet<Vector2Int>();
            NavMeshDataInstance at = default;
            if (data != null) { NavMesh.RemoveAllNavMeshData(); at = NavMesh.AddNavMeshData(data); }
            var from = Home(s).position;
            Vector2 min = s.edge[0], max = s.edge[0];
            foreach (var p in s.edge) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            var path = new NavMeshPath();
            for (int x = Mathf.FloorToInt(min.x) - 8; x <= max.x + 8f; x++)
                for (int z = Mathf.FloorToInt(min.y) - 8; z <= max.y + 8f; z++)
                {
                    var p = new Vector2(x, z);
                    if (LR2MapBuilder.PointInPolygon(s.union, p) || LR2MapBuilder.DistanceToOutline(s.union, p) < 1f) continue;
                    for (float y = 0.1f; y < 9f; y += 1.4f)
                    {
                        if (!NavMesh.SamplePosition(new Vector3(x, y, z), out var h, 0.7f, NavMesh.AllAreas)) continue;
                        if (LR2MapBuilder.PointInPolygon(s.union, new Vector2(h.position.x, h.position.z))) continue;
                        if (NavMesh.CalculatePath(from, h.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) { got.Add(new Vector2Int(x, z)); break; }
                    }
                }
            if (data != null) NavMesh.RemoveNavMeshData(at);
            return got;
        }

        private static void Audit(LR2MapBuilder.SiteBuild s, HashSet<Vector2Int> outsideOld, HashSet<Vector2Int> outsideNew, Action<string> say, Action<string> warn)
        {
            var plan = s.plan;
            var spawn = s.spawns.GetChild(0).position;
            var o = plan.open;
            Vector2[] openings = { new Vector2((o[0] + o[2]) * 0.5f, (o[1] + o[3]) * 0.5f), new Vector2((o[4] + o[6]) * 0.5f, (o[5] + o[7]) * 0.5f) };
            for (int i = 0; i < 2; i++)
            {
                Vector2 a = new Vector2(o[4 * i], o[4 * i + 1]), b = new Vector2(o[4 * i + 2], o[4 * i + 3]);
                float free = 0f;
                for (float t = 0.02f; t < 1f; t += 0.04f)
                {
                    Vector2 p = Vector2.Lerp(a, b, t);
                    if (NavMesh.SamplePosition(new Vector3(p.x, 0.1f, p.y), out var h, 0.6f, NavMesh.AllAreas) && new Vector2(h.position.x - p.x, h.position.z - p.y).magnitude < 0.05f) free += (b - a).magnitude * 0.04f;
                }
                if (!Way(spawn, new Vector3(openings[i].x, 0.1f, openings[i].y), out float d)) warn($"opening {i + 1} at {openings[i]} cannot be reached from the new spawn");
                else say($"opening {i + 1} at {openings[i]}: {free:F1} m wide for bots, {d:F0} m from the new spawn");
                if (free < 2.45f) warn($"opening {i + 1} is narrow for bots");
            }
            var mean = new Dictionary<TeamId, float>();
            foreach (var g in new[] { TeamId.Alpha, TeamId.Bravo, TeamId.None })
            {
                float sum = 0f, best = float.MaxValue;
                int n = 0, lost = 0;
                foreach (var sp in s.map.GetComponentsInChildren<SpawnPoint>(false))
                {
                    if (sp.team != g) continue;
                    bool a = Way(sp.transform.position, new Vector3(openings[0].x, 0.1f, openings[0].y), out float d0), b = Way(sp.transform.position, new Vector3(openings[1].x, 0.1f, openings[1].y), out float d1);
                    if (!a && !b) { lost++; continue; }
                    float d = a && b ? Mathf.Min(d0, d1) : a ? d0 : d1;
                    sum += d; best = Mathf.Min(best, d); n++;
                }
                if (n > 0) { mean[g] = sum / n; say($"spawns {g}: nearest opening {best:F1} m, on average {sum / n:F1} m"); }
                if (lost > 0) warn($"{lost} spawns {g} without a way to the openings");
            }
            float apart = mean.TryGetValue(TeamId.Alpha, out float ma) && mean.TryGetValue(TeamId.Bravo, out float mb) ? Mathf.Abs(ma - mb) / 6.1f : 99f;
            if (apart > 0.8f) warn($"the teams are {apart:F2} s apart on their way to the part"); else say($"the teams are {apart:F2} s apart on their way to the part");
            // nobody walks out where the old edge kept them in; places behind the old walls that the old nav mesh reaches too are no fault of the part
            var leaks = outsideNew.Where(c => !outsideOld.Contains(c)).ToList();
            string known = $"{outsideNew.Count - leaks.Count} places behind the old edge are reached by the old nav mesh too";
            if (leaks.Count > 0) warn($"{leaks.Count} places outside the new edge can be walked to: {string.Join(", ", leaks.Take(12))}; {known}"); else say("the new edge is closed for walkers; " + known);
            Vector2 min = s.edge[0], max = s.edge[0];
            foreach (var p in s.edge) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            // a body cannot stand in the spawn, and nobody sees it from another spawn
            var eye = spawn + Vector3.up * 1.6f;
            if (Physics.CheckCapsule(spawn + Vector3.up * 0.5f, spawn + Vector3.up * 1.5f, 0.38f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) warn("the new spawn stands in something");
            foreach (var sp in s.map.GetComponentsInChildren<SpawnPoint>(false))
                if (!Physics.Linecast(eye, sp.transform.position + Vector3.up * 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) warn($"the new spawn sees the spawn at {sp.transform.position}");
            foreach (var f in s.shape.Fires)
                if (f.hurts > 0f && new Vector2(f.position.x + plan.cx - spawn.x, f.position.z + plan.cz - spawn.z).magnitude < f.hurts + 1f) warn("the new spawn stands beside a fire");
            // long lines out of the new part
            var places = new List<Vector3>();
            for (float x = min.x; x < max.x; x += 1.5f)
                for (float z = min.y; z < max.y; z += 1.5f)
                    if (LR2MapBuilder.InSite(s, new Vector2(x, z)) && NavMesh.SamplePosition(new Vector3(x, 0.1f, z), out var h, 0.7f, NavMesh.AllAreas) && LR2MapBuilder.InSite(s, new Vector2(h.position.x, h.position.z))) places.Add(h.position + Vector3.up * 1.6f);
            var targets = new List<Vector3>();
            Vector2 m0 = s.outline[0], m1 = s.outline[0];
            foreach (var p in s.outline) { m0 = Vector2.Min(m0, p); m1 = Vector2.Max(m1, p); }
            for (float x = m0.x; x < m1.x; x += 2f)
                for (float z = m0.y; z < m1.y; z += 2f)
                    if (LR2MapBuilder.PointInPolygon(s.outline, new Vector2(x, z)) && NavMesh.SamplePosition(new Vector3(x, 0.1f, z), out var h, 0.7f, NavMesh.AllAreas)) targets.Add(h.position + Vector3.up * 1.3f);
            int farPlaces = 0;
            var worst = new List<(int n, Vector3 from, Vector3 to, float d)>();
            foreach (var p in places)
            {
                int n = 0;
                float d = 0f;
                Vector3 to = p;
                foreach (var t in targets)
                {
                    float q = (t - p).magnitude;
                    if (q < 35f || Physics.Linecast(p, t, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    n++;
                    if (q > d) { d = q; to = t; }
                }
                if (n > 0) farPlaces++;
                if (n > 0) worst.Add((n, p, to, d));
            }
            worst.Sort((a, b) => b.n.CompareTo(a.n));
            int most = worst.Count > 0 ? worst[0].n : 0;
            float longest = worst.Count > 0 ? worst.Max(w => w.d) : 0f;
            string open = $"{worst.Count(w => w.n > 60)} places see more than 60 far places (most {most}), {worst.Count(w => w.d > 46f)} see over 46 m (longest {longest:F0} m)";
            if (most > 60 || longest > 46f)
                warn(open + ": " + string.Join("; ", worst.OrderByDescending(w => w.d).Take(5).Select(w => $"({w.from.x:F1}, {w.from.z:F1}) to ({w.to.x:F1}, {w.to.z:F1}) {w.d:F0} m")));
            else say(open);
            say($"lines over 35 m into the map: from {farPlaces} of {places.Count} places; most: " + string.Join("; ", worst.Take(5).Select(w => $"({w.from.x:F1}, {w.from.z:F1}) sees {w.n} of {targets.Count} places, longest {w.d:F0} m to ({w.to.x:F1}, {w.to.z:F1})")));
        }

        // ------------------------------------------------------------------------------------------------ pictures

        /// <summary><c>-lr2SitePics folder</c>: pictures of the opened part, to look at. The rubble is drawn by the game only, so its solid boxes
        /// stand in for it here (this scene is not saved).</summary>
        private static void Pictures(LR2MapBuilder.SiteBuild s, Action<string> say)
        {
            string dir = LR2RunFlags.Text("-lr2SitePics", "");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var plan = s.plan;
            var wall = s.boundary.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cube = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(primitive);
            var floor = s.floor.GetComponentInChildren<MeshRenderer>();
            foreach (var c in s.rubble.GetComponentsInChildren<Collider>(false))
            {
                var g = new GameObject("Picture");
                g.transform.SetParent(c.transform, false);
                Mesh mesh = cube;
                if (c is BoxCollider b) { g.transform.localPosition = b.center; g.transform.localScale = b.size; }
                else if (c is MeshCollider m) mesh = m.sharedMesh;
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                g.AddComponent<MeshRenderer>().sharedMaterial = c is MeshCollider && floor != null ? floor.sharedMaterial : wall;
            }
            var o = plan.open;
            Vector3 mid = new Vector3(plan.cx, 0.7f, plan.cz), a = new Vector3((o[0] + o[2]) * 0.5f, 1.6f, (o[1] + o[3]) * 0.5f), d = new Vector3((o[4] + o[6]) * 0.5f, 1.6f, (o[5] + o[7]) * 0.5f);
            Vector3 To(Vector3 at) { var v = at - mid; v.y = 0f; return v.normalized; }
            Vector3 map = To((a + d) * 0.5f);
            var spawn = s.spawns.GetChild(0);
            var shots = new List<(string name, Vector3 from, Vector3 to)>
            {
                ("above", mid + Vector3.up * 30f + map * 3f, mid + map * 2f),
                ("side", mid + Vector3.up * 14f + map * 21f, mid),
                ("open1_in", a, mid), ("open2_in", d, mid),
                ("open1_from_map", a + map * 9f + Vector3.up * 0.4f, a - Vector3.up * 0.4f), ("open2_from_map", d + map * 9f + Vector3.up * 0.4f, d - Vector3.up * 0.4f),
                ("open1_out", mid + (a - mid) * 0.55f + Vector3.up * 0.9f, a + map * 4f), ("open2_out", mid + (d - mid) * 0.55f + Vector3.up * 0.9f, d + map * 4f),
                ("spawn", spawn.position + Vector3.up * 1.6f, spawn.position + Vector3.up * 1.5f + spawn.forward * 5f),
            };
            var go = new GameObject("SitePictures") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            hd.volumeLayerMask = ~0;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            cam.targetTexture = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            foreach (var (name, from, to) in shots)
            {
                go.transform.position = from;
                go.transform.LookAt(to);
                for (int i = 0; i < 6; i++) cam.Render();
                var active = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0, false);
                tex.Apply(false, false);
                RenderTexture.active = active;
                File.WriteAllBytes(Path.Combine(dir, plan.map + "_" + name + ".png"), tex.EncodeToPNG());
            }
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            say($"{shots.Count} pictures in {dir}");
        }

        // ------------------------------------------------------------------------------------------------ is it the old map

        private static bool Same(List<string> a, List<string> b, Action<string> say)
        {
            var left = new Dictionary<string, int>();
            foreach (var l in a) { left.TryGetValue(l, out int n); left[l] = n + 1; }
            var added = new List<string>();
            foreach (var l in b)
                if (left.TryGetValue(l, out int n) && n > 0) left[l] = n - 1; else added.Add(l);
            var lost = left.Where(k => k.Value > 0).Select(k => k.Key).ToList();
            bool same = lost.Count == 0 && added.Count == 0;
            say($"gameplay fingerprint with the part closed: {a.Count} lines before, {b.Count} after, {(same ? "the same" : $"{lost.Count} lost, {added.Count} new")}");
            foreach (var l in lost.Take(8)) say("  lost: " + l);
            foreach (var l in added.Take(8)) say("  new: " + l);
            return same;
        }

        /// <summary>The objects of a scene file: id to text.</summary>
        private static Dictionary<string, string> Blocks(string path)
        {
            var got = new Dictionary<string, string>();
            foreach (var block in File.ReadAllText(path).Replace("\r\n", "\n").Split(new[] { "\n--- !u!" }, StringSplitOptions.None).Skip(1))
            {
                int end = block.IndexOf('\n');
                got[end < 0 ? block : block.Substring(0, end)] = end < 0 ? "" : block.Substring(end).TrimEnd('\n');
            }
            return got;
        }

        /// <summary>The scene file itself: every object that was there is still there with the same text. Only the list of roots may differ, and
        /// what belonged to an earlier blast site.</summary>
        private static bool SameFile(Dictionary<string, string> a, Dictionary<string, string> b, Action<string> say, Action<string> warn)
        {
            int changed = 0, added = 0;
            var which = new List<string>();
            var lost = new List<string>();
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var now)) { lost.Add(kv.Key); continue; }
                if (now == kv.Value || kv.Value.TrimStart().StartsWith("SceneRoots", StringComparison.Ordinal)) continue;
                changed++;
                if (which.Count < 6) which.Add(kv.Key + " " + kv.Value.TrimStart('\n').Split('\n')[0]);
            }
            foreach (var kv in b) if (!a.ContainsKey(kv.Key)) added++;
            bool first = !a.Values.Any(t => t.Contains("m_Name: " + LR2MapBuilder.SiteRootName + "\n"));
            string line = $"scene file: {a.Count} objects before, {added} added, {changed} with other text, {lost.Count} gone{(first ? "" : " (an earlier blast site was replaced)")}";
            if (changed > 0 || first && lost.Count > 0) { warn(line + ": " + string.Join(", ", which) + " " + string.Join(", ", lost.Take(6))); return !(first && lost.Count > 0) && OnlyNoise(a, b); }
            say(line);
            return true;
        }

        /// <summary>Unity may write an old object anew without a change that matters (order of keys, a new default). The fingerprint has the last
        /// word on play; here only a moved, renamed or reordered object counts as damage.</summary>
        private static bool OnlyNoise(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            string[] keys = { "m_Name:", "m_IsActive:", "m_LocalPosition:", "m_LocalRotation:", "m_LocalScale:", "m_Father:", "m_Children:", "  - {fileID:" };
            string Pick(string t) => string.Join("\n", t.Split('\n').Where(l => keys.Any(k => l.TrimStart().StartsWith(k.Trim(), StringComparison.Ordinal))));
            foreach (var kv in a)
            {
                if (kv.Value.TrimStart().StartsWith("SceneRoots", StringComparison.Ordinal)) continue;
                if (!b.TryGetValue(kv.Key, out var now)) continue;      // counted by the caller
                if (now != kv.Value && Pick(now) != Pick(kv.Value)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------------------------------------ wall tops

        /// <summary>The torn tops of the new walls for the game (LR2WallTopExport), after the lines that are there.</summary>
        private static void WallTops(string map, LR2MapBuilder.SiteBuild s, Action<string> say)
        {
            string start = "LR2_" + map + "|" + LR2MapBuilder.SiteRootName + "#";
            var lines = File.ReadAllText(LR2WallTopExport.OutPath).Replace("\r\n", "\n").TrimEnd('\n').Split('\n').Where(l => !l.StartsWith(start, StringComparison.Ordinal)).ToList();
            int had = lines.Count, walls = 0;
            foreach (var box in s.boundary.GetComponentsInChildren<BoxCollider>(true))
            {
                if (!LR2WallTopExport.IsWall(box, out bool lengthOnZ)) continue;
                var tops = LR2WallTopExport.TopOutline(box.GetComponent<MeshFilter>().sharedMesh, box.transform.lossyScale, lengthOnZ);
                if (tops == null) continue;
                walls++;
                lines.Add("LR2_" + map + "|" + LR2WallTopExport.PathOf(box.transform) + "|" + LR2WallTopExport.Step.ToString("F3", CultureInfo.InvariantCulture) + "|"
                          + string.Join(",", tops.Select(t => t.ToString("F4", CultureInfo.InvariantCulture))));
            }
            File.WriteAllText(LR2WallTopExport.OutPath, string.Join("\n", lines) + "\n");
            AssetDatabase.ImportAsset(LR2WallTopExport.OutPath);
            say($"wall tops: {had} lines kept, {walls} added");
        }
    }
}
