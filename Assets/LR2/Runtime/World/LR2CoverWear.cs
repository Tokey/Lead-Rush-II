using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// User 12-19, with a picture of a clean plank wall on Proving Grounds: "some of the newer objects in the scene doesnt have that
    /// wartorn feel. fix like the wood here". The breakable wooden cover of B339 (booth and shelter walls, screens, low walls,
    /// workbenches, shelter roofs) came after the war-torn passes, so it stood there new: straight tops, sharp corners, fresh
    /// planks. At load, on every map:
    /// <list type="bullet">
    /// <item>Each thin wooden wall becomes a cell wall at once (it would on its first hole anyway) and gets old damage:
    /// <see cref="CellWall.Weather"/> bites its top and knocks its corners.</item>
    /// <item>All wooden boxes get weathered planks: darker, greyer, less shiny, three shades so no two neighbours match.</item>
    /// <item>The map's own stains (its soil, soot and water-run decals) go on the walls: mud splashed up the foot of both faces,
    /// and on one face a run of water or soot from the top.</item>
    /// <item>Under a bitten top, a few broken boards lie at the foot.</item>
    /// </list>
    /// Same result on every run (seeds from each object's place in the scene). Live play and <c>-lr2Look</c> or <c>-lr2CoverWear</c>
    /// picture runs; <c>-lr2NoCoverWear</c> leaves them new.
    /// </summary>
    public static class LR2CoverWear
    {
        public static int LastWalls { get; private set; }
        public static int LastBoxes { get; private set; }

        private static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoCoverWear")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2CoverWear"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            LastWalls = LastBoxes = 0;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            City.LR2City.OnMapLoaded(scene);  // B426: the run-time Manhattan (-lr2City)
            Jungle.LR2Jungle.OnMapLoaded(scene);  // B431: the run-time Jungle (-lr2Jungle)
            Desert.LR2Desert.OnMapLoaded(scene);  // B432: the run-time Desert (-lr2Desert)
            Mars.LR2Mars.OnMapLoaded(scene);  // B433: Redrock Pit (-lr2Mars)
            Moon.LR2Moon.OnMapLoaded(scene);  // B434: Selena Base (-lr2Moon)
            LR2Places.OnMapLoaded(scene);    // edges, distance, debris: its own switches
            if (!Enabled) return;
            string n = scene.name;
            if (n != "LR2_Foundry" && n != "LR2_Deadsector" && n != "LR2_Saltworks" && n != "LR2_TestRange") return;
            var go = new GameObject("[LR2 Cover Wear]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<Runner>();
        }

        private sealed class Runner : MonoBehaviour
        {
            private IEnumerator Start()
            {
                yield return null;    // after the outer walls of WallBreach and everything else that sets up at load
                try { Wear(gameObject.scene, transform); }
                catch (System.Exception e) { Debug.LogWarning("[LR2] Cover wear failed: " + e); }
            }
        }

        // q133 pictures: the plank cover of B335/B339 is drawn with M_LR2_RS_FloorPlanks, not M_LR2_Wood, so none was found. The plank
        // material also lays the Saltworks stairs and upper floors, so a piece must be cover by its name as well.
        private static bool IsWood(Material m) => m != null && (m.name.StartsWith("M_LR2_Wood") || m.name.Contains("FloorPlanks"));
        private static readonly string[] CoverNames = { "Booth", "Shelter", "Shed", "WoodScreen", "WoodLowWall", "LowWall", "CoverWall", "Workbench", "Barricade_Shelter" };
        private static bool IsCover(string name)
        {
            foreach (var c in CoverNames) if (name.StartsWith(c, System.StringComparison.Ordinal)) return true;
            return false;
        }

        private static void Wear(Scene scene, Transform home)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // the map's own stains
            Material soil = null, soot = null, leak = null;
            foreach (var dp in Object.FindObjectsByType<DecalProjector>())
            {
                var m = dp.material;
                if (m == null) continue;
                if (soil == null && m.name.Contains("StainSoil")) soil = m;
                else if (soot == null && m.name.Contains("StainSoot")) soot = m;
                else if (leak == null && m.name.Contains("LeakDecal")) leak = m;
            }

            var boxes = new List<BoxCollider>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (box.isTrigger || box.attachedRigidbody != null || !box.enabled) continue;
                    if (!IsCover(box.name) || !box.TryGetComponent(out MeshRenderer mr) || !mr.enabled && LR2SheetWalls.Over(box) == null || !IsWood(mr.sharedMaterial)) continue;
                    if (CellWall.IsOuterWall(box.transform) || box.GetComponent<CellWall>() != null) continue;
                    boxes.Add(box);
                }

            var worn = new Dictionary<Material, Material[]>();
            int walls = 0, plain = 0, cells = 0, stains = 0, boards = 0, holes = 0;
            var woodFx = LR2.FX.SurfaceLibrary.Instance != null ? LR2.FX.SurfaceLibrary.Instance.Get(LR2.Combat.SurfaceType.Wood) : null;
            Material holeMat = woodFx != null ? (woodFx.holeMaterial != null ? woodFx.holeMaterial : woodFx.decalMaterial) : null;
            Vector2 holeSize = woodFx != null ? (woodFx.holeMaterial != null ? woodFx.holeSize : woodFx.decalSize) : Vector2.zero;
            bool grain = woodFx != null && woodFx.holeKeepsGrain;
            if (holeMat != null) LR2.FX.LR2ParticleLightSync.Ensure();   // the hole shader reads the sun's direction from it
            foreach (var box in boxes)
            {
                var t = box.transform;
                var mr = box.GetComponent<MeshRenderer>();
                int seed = WallBreach.StableHash(WallBreach.PathOf(t, true));
                var shades = Shades(mr.sharedMaterial, worn);
                var mats = new[] { shades[(seed & 0x7fffffff) % shades.Length] };

                if (!WallBreach.Enabled || !CellWall.IsWallShape(t, box, out _)) { mr.sharedMaterials = mats; plain++; continue; }   // benches, roofs, posts
                bool roofed = Roofed(box);
                var cw = CellWall.Make(box, scene);
                if (cw == null) { mr.sharedMaterials = mats; plain++; continue; }
                int gone = cw.Weather(seed, roofed);
                cw.UseMaterials(mats);
                cw.ForgetGone();   // old damage of the map, not of this match
                cw.RebuildAll();
                cells += gone;
                walls++;

                var r = new System.Random(seed ^ 0x5a17);
                float len = cw.Length, h = cw.Height, th = cw.Thickness;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 n = cw.ThroughWorld * side;
                    if (soil != null) { Stain(cw.transform, soil, cw.WorldAt(len * 0.5f, 0.3f, 0f) + n * (th * 0.5f), n, len * 0.96f, 0.62f, Mathf.Min(0.1f, th * 0.45f), R(r, 0.75f, 1f)); stains++; }
                }
                Material run = r.NextDouble() < 0.6 ? leak ?? soot : soot ?? leak;
                if (run != null && h > 1.2f)
                {
                    int side = r.NextDouble() < 0.5 ? -1 : 1;
                    Vector3 n = cw.ThroughWorld * side;
                    float w = R(r, 0.5f, Mathf.Min(1.3f, len * 0.6f));
                    float u = R(r, w * 0.5f, len - w * 0.5f);
                    Stain(cw.transform, run, cw.WorldAt(u, h * 0.62f, 0f) + n * (th * 0.5f), n, w, h * 0.7f, Mathf.Min(0.1f, th * 0.45f), R(r, 0.6f, 0.95f));
                    stains++;
                }
                // q136: the old bullet holes, the game's own wood holes kept for good: in on one face, splintered out on the other
                if (holeMat != null)
                    foreach (var sh in cw.Shots)
                    {
                        Vector3 n = cw.ThroughWorld * sh.z;
                        Vector3 c = cw.WorldAt(sh.x, sh.y, 0f);
                        float s = R(r, holeSize.x, holeSize.y);
                        Hole(cw.transform, holeMat, c + n * (th * 0.5f), n, s, grain ? (r.NextDouble() < 0.5 ? 0f : 180f) + R(r, -4f, 4f) : R(r, 0f, 360f));
                        Hole(cw.transform, holeMat, c - n * (th * 0.5f) + cw.AlongWorld * R(r, -0.02f, 0.02f), -n, s * 1.35f, grain ? R(r, -4f, 4f) : R(r, 0f, 360f));
                        holes += 2;
                    }
                // q135: soot round what was shot or broken through, both faces, and a grime patch on one face
                if (soot != null)
                    foreach (var sc in cw.Scars)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 n = cw.ThroughWorld * side;
                            float sz = sc.z * R(r, 1.1f, 1.5f);
                            Stain(cw.transform, soot, cw.WorldAt(sc.x, sc.y, 0f) + n * (th * 0.5f), n, sz, sz * R(r, 0.7f, 1f), Mathf.Min(0.1f, th * 0.45f), R(r, 0.45f, 0.75f));
                            stains++;
                        }
                Material grime = r.NextDouble() < 0.5 ? soil ?? soot : soot ?? soil;
                if (grime != null && h > 1f)
                {
                    int side = r.NextDouble() < 0.5 ? -1 : 1;
                    Vector3 n = cw.ThroughWorld * side;
                    float w = R(r, 0.6f, Mathf.Min(1.4f, len * 0.7f));
                    Stain(cw.transform, grime, cw.WorldAt(R(r, w * 0.5f, len - w * 0.5f), R(r, 0.6f, h * 0.8f), 0f) + n * (th * 0.5f), n, w, w * R(r, 0.5f, 0.9f),
                          Mathf.Min(0.1f, th * 0.45f), R(r, 0.4f, 0.7f));
                    stains++;
                }
                if (gone > 12 && !roofed) boards += Boards(cw, r, mats[0], home);
            }
            LastWalls = walls;
            LastBoxes = plain;
            Debug.Log($"[LR2] Cover wear ({scene.name}): {walls} wooden walls weathered ({cells} cells knocked out), {plain} other wooden boxes, {stains} stains, {holes} bullet holes, {boards} broken boards, {sw.Elapsed.TotalMilliseconds:F0} ms");
        }

        private static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        /// <summary>Weathered planks: three shades of the wood, darker and greyer, a little less shiny.</summary>
        private static readonly Dictionary<Material, Material[]> s_shades = new Dictionary<Material, Material[]>();
        private static readonly List<KeyValuePair<Material, Material[]>> s_gone = new List<KeyValuePair<Material, Material[]>>();
        private static Material[] Shades(Material orig, Dictionary<Material, Material[]> cache)
        {
            if (s_shades.TryGetValue(orig, out var kept) && kept[0] != null && kept[1] != null && kept[2] != null) { cache[orig] = kept; return kept; }
            if (cache.TryGetValue(orig, out var have)) return have;
            // the wood of an earlier map was a wet copy that went with it: its shades go too
            s_gone.Clear();
            foreach (var pair in s_shades) if (pair.Key == null) s_gone.Add(pair);
            foreach (var pair in s_gone)
            {
                foreach (var m in pair.Value) if (m != null) Object.Destroy(m);
                s_shades.Remove(pair.Key);
            }
            var list = new Material[3];
            float[] v = { 0.80f, 0.88f, 0.96f };
            Color baseColor = orig.HasProperty("_BaseColor") ? orig.GetColor("_BaseColor") : Color.white;
            for (int i = 0; i < 3; i++)
            {
                var m = new Material(orig) { name = orig.name + " (weathered " + i + ")", hideFlags = HideFlags.DontSave };
                var c = new Color(baseColor.r * 0.80f * v[i], baseColor.g * 0.77f * v[i], baseColor.b * 0.74f * v[i], baseColor.a);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", m.GetFloat("_SmoothnessRemapMax") * 0.8f);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", m.GetFloat("_Smoothness") * 0.8f);
                list[i] = m;
            }
            cache[orig] = list;
            s_shades[orig] = list;    // review q133: made once a session, not again on every map load
            return list;
        }

        /// <summary>Something rests on the top (a roof, a beam): a collider in a thin box over the top whose lowest point is no more
        /// than 20 cm under it. A neighbouring wall that rises past it from the floor does not count.</summary>
        private static bool Roofed(BoxCollider box)
        {
            var t = box.transform;
            Vector3 s = t.lossyScale;
            float top = box.bounds.max.y;
            Vector3 centre = t.position + Vector3.up * (s.y * 0.5f + 0.05f);
            Vector3 half = new Vector3(s.x * 0.48f, 0.12f, s.z * 0.48f);
            if (s.x < s.z) half.x = s.x * 0.5f + 0.03f; else half.z = s.z * 0.5f + 0.03f;
            foreach (var c in Physics.OverlapBox(centre, half, t.rotation, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                if (c != box && c.bounds.min.y > top - 0.2f) return true;
            return false;
        }

        /// <summary>A decal of the map's own, laid flat on a face (normal n) with its picture upright.</summary>
        private static void Stain(Transform parent, Material mat, Vector3 faceCentre, Vector3 n, float width, float height, float depth, float strength)
        {
            var go = new GameObject("Stain " + mat.name);
            go.SetActive(false);   // a decal that wakes up without its material writes a warning
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(faceCentre + n * (depth * 0.5f), Quaternion.LookRotation(-n, Vector3.up));
            var dp = go.AddComponent<DecalProjector>();
            dp.scaleMode = DecalScaleMode.ScaleInvariant;   // the wall under it is a scaled box: the stain takes its size from here only
            dp.material = mat;
            dp.size = new Vector3(width, height, depth);
            dp.pivot = new Vector3(0f, 0f, depth * 0.5f);
            dp.fadeFactor = strength;
            dp.drawDistance = 70f;
            go.SetActive(true);
        }

        /// <summary>A bullet hole as ImpactSystem places one (its shader leaves out faces that look another way, so it reaches deep),
        /// but kept: a child of the wall, gone with it.</summary>
        private static void Hole(Transform parent, Material mat, Vector3 point, Vector3 n, float size, float roll)
        {
            var go = new GameObject("Old bullet hole");
            go.SetActive(false);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(point + n * 0.02f,
                Quaternion.LookRotation(-n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, roll));
            var dp = go.AddComponent<DecalProjector>();
            dp.scaleMode = DecalScaleMode.ScaleInvariant;
            dp.material = mat;
            dp.size = new Vector3(size, size, 0.40f);
            dp.pivot = new Vector3(0f, 0f, 0.14f);
            dp.drawDistance = 60f;
            dp.fadeScale = 0.9f;
            dp.startAngleFade = 55f;
            dp.endAngleFade = 82f;
            go.SetActive(true);
        }

        /// <summary>Two to four boards that came off the top, lying at the foot on one side.</summary>
        private static int Boards(CellWall cw, System.Random r, Material mat, Transform home)
        {
            int count = 2 + r.Next(3), made = 0;
            int side = r.NextDouble() < 0.5 ? -1 : 1;
            for (int i = 0; i < count; i++)
            {
                float u = R(r, 0.2f, cw.Length - 0.2f);
                Vector3 foot = cw.WorldAt(u, 0f, 0f) + cw.ThroughWorld * (side * (cw.Thickness * 0.5f + R(r, 0.12f, 0.7f)));
                if (!Physics.Raycast(foot + Vector3.up * 0.6f, Vector3.down, out var hit, 1.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Broken board";
                Object.Destroy(go.GetComponent<Collider>());
                go.layer = LR2Layers.Debris;
                go.transform.SetParent(home, true);
                float l = R(r, 0.22f, 0.6f), w = R(r, 0.07f, 0.13f), th = R(r, 0.016f, 0.026f);
                go.transform.localScale = new Vector3(w, th, l);
                Quaternion lie = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, R(r, 0f, 360f), 0f);
                // now and then one leans on another or on the wall: a little tilt
                lie *= Quaternion.Euler(R(r, -6f, 6f), 0f, R(r, -4f, 4f));
                go.transform.SetPositionAndRotation(hit.point + hit.normal * (th * 0.5f + 0.004f), lie);
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                made++;
            }
            return made;
        }
    }
}
