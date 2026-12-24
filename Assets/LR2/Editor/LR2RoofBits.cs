using System.Collections.Generic;
using System.Linq;
using LR2.AI;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// B329 stage 4, the large roofs: the debris of a map is merged into meshes that reach over several buildings, so what lies on a roof
    /// (heaps, bent steel in the parapet tops) and the corner stones of the parapets would stay in the air when the roof falls. While a
    /// player is built this cuts what lies over a large roof into small objects of its own, <c>RS_RoofBits_n</c>, about one panel each;
    /// <c>LR2RoofPanels</c> hides them with their panels. The scene files stay as they are, and a map in the editor, where this does not
    /// run, only keeps its debris. It runs before <see cref="LR2BuildLods"/>, which gives the new objects their levels, and so before
    /// static batching.
    /// </summary>
    public sealed class LR2RoofBits : AssetPostprocessor
    {
        /// <summary>Raise after every change here or to the choice of roofs and panels, else the kept scenes stay in use.</summary>
        private const uint Version = 2;
        /// <summary>Metres: the panel size of LR2RoofPanels, how far past its roof a thing may lie, and how high over it.</summary>
        private const float Panel = 2.4f, Edge = 0.25f, High = 2f;

        public override uint GetVersion() => Version;
        public override int GetPostprocessOrder() => -1100;

        public void OnProcessScene(Scene scene, SceneImportContext why)
        {
            if (why.loadingReason != ProcessSceneMode.PlayerBuild) return;
            var roofs = Roofs(scene);
            if (roofs.Count == 0) return;
            var sources = new List<MeshRenderer>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                    if (r.enabled && (r.name.StartsWith("RS_WarDebris", System.StringComparison.Ordinal) || r.name == "RS_ParapetCorner")) sources.Add(r);
            int made = 0, moved = 0, cut = 0;
            foreach (var r in sources)
            {
                int before = made;
                moved += Split(r, roofs, ref made);
                if (made > before) cut++;
            }
            Debug.Log($"[LR2] Roof bits for the build, {scene.name}: {roofs.Count} large roofs, {moved} triangles of {cut} meshes (of {sources.Count} looked at) in {made} objects RS_RoofBits");
        }

        private struct Roof { public Vector3 middle, size; public Quaternion turn; public int nx, nz; }

        /// <summary>The same roofs and panels as <c>LR2RoofPanels.LargeRoof</c> and its Setup choose while the game runs.</summary>
        private static List<Roof> Roofs(Scene scene)
        {
            var taken = new List<Vector3>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var p in root.GetComponentsInChildren<CoverPoint>(true)) taken.Add(p.transform.position);
                foreach (var p in root.GetComponentsInChildren<TacticalPoint>(true)) taken.Add(p.transform.position);
            }
            var found = new List<Roof>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                {
                    if (box.name != "Roof" && box.name != "RoofWest" && box.name != "RoofEast") continue;
                    var t = box.transform;
                    if (box.isTrigger || !box.enabled || t.up.y <= 0.97f || !box.TryGetComponent(out MeshRenderer _)) continue;
                    Vector3 s = Vector3.Scale(box.size, t.lossyScale), size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                    if (size.y >= 0.5f || size.x * size.z <= 8f || !Stays(t)) continue;
                    var roof = new Roof { middle = t.TransformPoint(box.center), size = size, turn = t.rotation };
                    var inverse = Quaternion.Inverse(roof.turn);
                    if (taken.Any(at =>
                    {
                        Vector3 l = inverse * (at - roof.middle);
                        return Mathf.Abs(l.x) <= size.x * 0.5f && Mathf.Abs(l.z) <= size.z * 0.5f && l.y > size.y * 0.5f - 0.1f && l.y < size.y * 0.5f + 2f;
                    })) continue;
                    float panel = Panel;
                    do
                    {
                        roof.nx = Mathf.Max(1, Mathf.RoundToInt(size.x / panel));
                        roof.nz = Mathf.Max(1, Mathf.RoundToInt(size.z / panel));
                        panel *= 1.1f;
                    } while (roof.nx * roof.nz > 64);
                    found.Add(roof);
                }
            return found;
        }

        /// <summary>Under Environment/Structures, and not one of the two roofs that a scripted fall of the map breaks.</summary>
        private static bool Stays(Transform roof)
        {
            bool structures = false;
            for (var p = roof.parent; p != null; p = p.parent)
            {
                if (p.name == "NorthPumpHall" || p.name == "TransitDepot_NW") return false;
                structures |= p.name == "Structures" && p.parent != null && p.parent.name == "Environment";
            }
            return structures;
        }

        /// <summary>The panel this place is on or over, as roof * 64 + panel, or -1.</summary>
        private static int PanelAt(List<Roof> roofs, Vector3 at)
        {
            // a roof that really lies under it first, then one that it only hangs past
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < roofs.Count; i++)
                {
                    var r = roofs[i];
                    Vector3 l = Quaternion.Inverse(r.turn) * (at - r.middle);
                    float margin = pass * Edge, x = l.x + r.size.x * 0.5f, z = l.z + r.size.z * 0.5f;
                    if (x < -margin || z < -margin || x > r.size.x + margin || z > r.size.z + margin) continue;
                    if (l.y < -r.size.y * 0.5f || l.y > r.size.y * 0.5f + High) continue;
                    return i * 64 + Mathf.Clamp((int)(z / r.size.z * r.nz), 0, r.nz - 1) * r.nx + Mathf.Clamp((int)(x / r.size.x * r.nx), 0, r.nx - 1);
                }
            return -1;
        }

        /// <summary>Takes what lies over the roofs out of this mesh, one new object for each panel it lies on. Returns the triangles moved.</summary>
        private static int Split(MeshRenderer r, List<Roof> roofs, ref int made)
        {
            if (!r.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return 0;
            var old = filter.sharedMesh;
            var mesh = LR2LodMesh.Read(old);
            if (mesh == null) { Debug.LogWarning("[LR2] Roof bits: " + r.name + " cannot be read, it stays whole"); return 0; }
            var m = r.transform.localToWorldMatrix;
            var world = new Vector3[mesh.P.Length];
            for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(mesh.P[i]);

            // a loose piece goes as a whole: corners that share a triangle or a place are one piece
            var of = new int[world.Length];
            for (int i = 0; i < of.Length; i++) of[i] = i;
            int Piece(int i) { while (of[i] != i) i = of[i] = of[of[i]]; return i; }
            void Join(int a, int b) => of[Piece(a)] = Piece(b);
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < world.Length; i++)
            {
                var key = Vector3Int.RoundToInt(world[i] * 1000f);
                if (at.TryGetValue(key, out int first)) Join(i, first); else at[key] = i;
            }
            foreach (var t in mesh.Tris)
                for (int i = 0; i + 2 < t.Length; i += 3) { Join(t[i], t[i + 1]); Join(t[i], t[i + 2]); }
            var boxes = new Dictionary<int, Bounds>();
            for (int i = 0; i < world.Length; i++)
            {
                int p = Piece(i);
                if (!boxes.TryGetValue(p, out var b)) b = new Bounds(world[i], Vector3.zero);
                b.Encapsulate(world[i]);
                boxes[p] = b;
            }
            var panelOf = boxes.ToDictionary(kv => kv.Key, kv => PanelAt(roofs, kv.Value.center));

            // for each panel, and -1 for what stays: the triangles of each material
            var parts = new SortedDictionary<int, List<int>[]>();
            for (int s = 0; s < mesh.Tris.Length; s++)
                for (int i = 0; i + 2 < mesh.Tris[s].Length; i += 3)
                {
                    int panel = panelOf[Piece(mesh.Tris[s][i])];
                    if (!parts.TryGetValue(panel, out var lists)) parts[panel] = lists = mesh.Tris.Select(_ => new List<int>()).ToArray();
                    lists[s].Add(i / 3);
                }
            if (parts.Count == 0 || parts.Count == 1 && parts.ContainsKey(-1)) return 0;

            var materials = r.sharedMaterials;
            int moved = 0;
            foreach (var (panel, lists) in parts)
            {
                if (panel < 0) continue;
                var part = mesh.Part($"{old.name}_roof{made}", lists);
                var used = Enumerable.Range(0, part.Tris.Length).Where(s => part.Tris[s].Length > 0).ToArray();
                part.Tris = used.Select(s => part.Tris[s]).ToArray();
                moved += part.Count;
                // a copy of the object keeps layer, flags, shadows, probes and the distance at which it ends
                var go = Object.Instantiate(r.gameObject, r.transform.parent);
                go.name = "RS_RoofBits_" + made++;
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(r.gameObject));
                go.GetComponent<MeshFilter>().sharedMesh = Write(part);
                var bit = go.GetComponent<MeshRenderer>();
                bit.sharedMaterials = used.Select(s => materials[Mathf.Min(s, materials.Length - 1)]).ToArray();
                if (go.TryGetComponent(out LODGroup group)) Ends(group, bit);
            }

            // the rest keeps its name, its materials and its box, by which other parts of the game measure it
            bool none = !parts.TryGetValue(-1, out var stays);
            if (none)
            {
                stays = mesh.Tris.Select(_ => new List<int>()).ToArray();
                // the first triangle with three corners of its own: the dummy below needs all three
                int s = System.Array.FindIndex(mesh.Tris, t => t.Length > 0), at3 = 0;
                var list = mesh.Tris[s];
                while (at3 + 3 < list.Length && (list[at3] == list[at3 + 1] || list[at3 + 1] == list[at3 + 2] || list[at3] == list[at3 + 2])) at3 += 3;
                stays[s].Add(at3 / 3);
            }
            var rest = mesh.Part(old.name, stays);
            // all gone: one triangle without area from corner to corner of the box, which static batching reads from the corners
            if (none && rest.P.Length == 3) (rest.P[0], rest.P[1], rest.P[2]) = (old.bounds.min, old.bounds.center, old.bounds.max);
            rest.Bounds = old.bounds;
            filter.sharedMesh = Write(rest);
            return moved;
        }

        private static Mesh Write(LR2LodMesh m)
        {
            var one = new LR2MeshReduce.Result();
            one.Levels.Add(new LR2MeshReduce.Level { Tris = m.Tris, Count = m.Count });
            return m.Write(one, Vector3.one, true, new[] { 0 }, 0f, 0f, true, out _);
        }

        /// <summary>The same distance for a much smaller object: the share of the screen it must cover shrinks with its size.</summary>
        private static void Ends(LODGroup group, Renderer bit)
        {
            var lods = group.GetLODs();
            float was = group.size;
            for (int i = 0; i < lods.Length; i++) lods[i].renderers = new[] { bit };
            group.SetLODs(lods);
            group.RecalculateBounds();
            float share = was > 0f ? group.size / was : 1f;
            for (int i = 0; i < lods.Length; i++) lods[i].screenRelativeTransitionHeight = Mathf.Clamp(lods[i].screenRelativeTransitionHeight * share, 0.0005f, 0.95f);
            group.SetLODs(lods);
        }
    }
}
