using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // what the layer assets held before this session first touched them: every load starts from these, so nothing adds up
        private static readonly Dictionary<TerrainLayer, (Vector2 tile, Vector4 max)> s_layerWas = new Dictionary<TerrainLayer, (Vector2, Vector4)>();

        /// <summary>
        /// The ground photo of the hill map was laid about three times too large (pebbles the size of eggs), and the spoil banks
        /// read as pale sand in the sun. The layers are changed in memory and put back when the map goes. No copy of the
        /// terrain's data (a copy shares the painted maps with the asset), and this runs as the scene loads, before the weather
        /// collects the layers that get wet.
        /// </summary>
        private static void SetTiles(Scene scene, List<TerrainLayer> touched)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var terrain in root.GetComponentsInChildren<Terrain>(false))
                    foreach (var l in terrain.terrainData.terrainLayers)
                    {
                        if (l == null || touched.Contains(l)) continue;
                        if (!s_layerWas.TryGetValue(l, out var was)) s_layerWas[l] = was = (l.tileSize, l.diffuseRemapMax);
                        float to = l.name == "TL_ForestFloor" ? 2.6f : l.name == "TL_Mud" ? 2.2f : l.name == "TL_OldConcrete" ? 3f : was.tile.x;
                        Vector3 k = l.name == "TL_Mud" ? new Vector3(0.48f, 0.43f, 0.37f) : l.name == "TL_ForestFloor" ? new Vector3(0.45f, 0.43f, 0.38f) : Vector3.one;
                        l.tileSize = new Vector2(to, to);
                        l.diffuseRemapMax = new Vector4(was.max.x * k.x, was.max.y * k.y, was.max.z * k.z, was.max.w);
                        touched.Add(l);
                    }
        }

        private static void RestoreTiles(List<TerrainLayer> touched)
        {
            foreach (var l in touched)
                if (l != null && s_layerWas.TryGetValue(l, out var was)) { l.tileSize = was.tile; l.diffuseRemapMax = was.max; }
            touched.Clear();
        }

        /// <summary>Flat round leaves the size of a hand that fell out of the sky, and leaf marks on the ground as big as plates.</summary>
        private static void BuildLeaves(Scene_ map)
        {
            int off = 0, decals = 0;
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("M_Leaf", System.StringComparison.Ordinal) || r.sharedMaterial.name.Contains("Decal")) continue;
                    r.forceRenderingOff = true;    // the particle system may run on: nothing is drawn
                    map.hidden.Add(r);
                    off++;
                }
            var tinted = new Dictionary<Material, Material>();
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(false))
                {
                    var m = d.material;
                    if (m == null || m.name.IndexOf("Leaf", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!tinted.TryGetValue(m, out var dull))
                    {
                        dull = new Material(m) { name = m.name + " places", hideFlags = HideFlags.DontSave };
                        if (dull.HasProperty("_BaseColor")) dull.SetColor("_BaseColor", new Color(0.5f, 0.4f, 0.28f, 0.85f));
                        tinted[m] = dull;
                        map.owned.Add(dull);
                    }
                    d.material = dull;
                    var s = d.size;
                    d.size = new Vector3(s.x * 0.42f, s.y * 0.42f, s.z);
                    d.drawDistance = Mathf.Min(d.drawDistance, 35f);
                    decals++;
                }
            if (off + decals > 0) map.log.Append($" {off} leaf sheets off, {decals} leaf marks smaller;");
        }

        /// <summary>
        /// Grit and small broken pieces where walls, containers, barriers and posts stand on the ground, thick in places and gone
        /// in others, so that nothing meets the floor in a ruled line. A few centimetres high, in one mesh per 20 m square.
        /// </summary>
        private static void BuildGrit(Scene_ map)
        {
            const float Cell = 20f;
            var cells = new Dictionary<Vector2Int, Builder>();
            var soil = default(Material);
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(false))
                    if (d.material != null && d.material.name.Contains("StainSoil")) { soil = d.material; break; }
            var rnd = new System.Random(WallBreach.StableHash(map.name + " grit"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            int pieces = 0, stains = 0;
            float ox = R(0f, 30f);
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (box.isTrigger || !box.enabled || box.attachedRigidbody != null || (LR2Layers.EnvironmentMask & (1 << box.gameObject.layer)) == 0) continue;
                    var t = box.transform;
                    if (Vector3.Dot(t.up, Vector3.up) < 0.95f) continue;
                    Vector3 s = Vector3.Scale(box.size, t.lossyScale);
                    s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                    var b = box.bounds;
                    // a thing that stands on the floor: not a floor itself, not a ceiling, not the map's clip
                    if (s.y < 0.6f || Mathf.Max(s.x, s.z) < 0.5f || s.x > 40f && s.z > 40f || b.min.y > 0.6f && map.name != "LR2_Saltworks") continue;
                    if (box.GetComponent<MeshRenderer>() == null && t.GetComponentInChildren<MeshRenderer>() == null) continue;
                    if (t.name.StartsWith("Berm", System.StringComparison.Ordinal)) continue;     // the heaps have their own
                    Vector3 c = t.TransformPoint(box.center);
                    Vector3 ax = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized, az = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                    for (int side = 0; side < 4; side++)
                    {
                        Vector3 along = side < 2 ? ax : az, outward = (side < 2 ? az : ax) * ((side & 1) == 0 ? 1f : -1f);
                        float len = side < 2 ? s.x : s.z, off = (side < 2 ? s.z : s.x) * 0.5f;
                        float ground = 0f;
                        bool on = false;
                        float nextRay = 0f;
                        for (float u = 0f; u < len; u += 0.09f)
                        {
                            Vector3 p = c + along * (u - len * 0.5f) + outward * off;
                            if (u >= nextRay)
                            {
                                nextRay = u + 0.72f;
                                on = Physics.Raycast(new Vector3(p.x, b.min.y + 0.5f, p.z) + outward * 0.12f, Vector3.down, out var hit, 0.9f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)
                                     && hit.normal.y > 0.85f && hit.collider != box;
                                ground = on ? hit.point.y : 0f;
                                if (on && soil != null && stains < 300 && rnd.NextDouble() < 0.09)
                                {
                                    var soiled = Stain(map.home, soil, hit.point + outward * 0.06f, R(0.6f, 1.3f), R(0.45f, 0.9f), Quaternion.LookRotation(Vector3.down, outward), R(0.45f, 0.8f));
                                    if (Bake.On) map.bake.Add(soiled);
                                    stains++;
                                }
                            }
                            if (!on) continue;
                            float much = Mathf.PerlinNoise(p.x * 1.1f + ox, p.z * 1.1f) - 0.3f;
                            if (much <= 0f) continue;
                            var key = new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                            if (!cells.TryGetValue(key, out var g)) cells[key] = g = new Builder(3, key.x * 977 + key.y);
                            int n = 1 + (int)(much * 5f);
                            for (int k = 0; k < n && pieces < 42000; k++)
                            {
                                float away = g.R(0f, 1f);
                                away = away * away * (0.12f + much * 0.55f);
                                float size = g.R(0.008f, 0.035f) * (1.25f - away) * (g.rng.Next(14) == 0 ? 2.6f : 1f);
                                Vector3 at = p + outward * (away - 0.015f) + along * g.R(-0.07f, 0.07f);
                                at.y = ground + size * 0.3f;
                                int kind = g.rng.Next(10);
                                g.Box(kind < 5 ? 0 : kind < 9 ? 1 : 2, at, new Vector3(size * 1.5f, size * 0.8f, size), Quaternion.Euler(g.R(-20f, 20f), g.R(0f, 360f), g.R(-20f, 20f)), 0.45f);
                                pieces++;
                            }
                        }
                    }
                }
            var mats = new[] { map.Concrete, map.Dirt, map.Brick };
            if (mats[0] == null) return;
            if (mats[1] == null) mats[1] = mats[0];
            if (mats[2] == null) mats[2] = mats[0];
            foreach (var kv in cells)
            {
                if (kv.Value.Verts == 0) continue;
                var mesh = kv.Value.Make("LR2 places grit");
                map.owned.Add(mesh);
                var go = Draw(map.home, "grit", mesh, mats, false);
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.22f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                lod.RecalculateBounds();
            }
            map.log.Append($" grit: {pieces} pieces in {cells.Count} squares, {stains} soil marks;");
        }

        private static DecalProjector Stain(Transform parent, Material mat, Vector3 point, float wide, float high, Quaternion turn, float strength)
        {
            var go = new GameObject("LR2 places soil");
            go.SetActive(false);   // a decal that wakes up without its material writes a warning
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(point + Vector3.up * 0.06f, turn);
            var dp = go.AddComponent<DecalProjector>();
            dp.scaleMode = DecalScaleMode.ScaleInvariant;
            dp.material = mat;
            dp.size = new Vector3(wide, high, 0.14f);
            dp.pivot = new Vector3(0f, 0f, 0.07f);
            dp.fadeFactor = strength;
            dp.drawDistance = 32f;
            go.SetActive(true);
            return dp;
        }
    }
}
