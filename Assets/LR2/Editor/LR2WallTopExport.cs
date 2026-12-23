using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B324: writes the top outline of every wall box of the maps to Resources/LR2WallTops.txt, so that the game can rebuild a
    /// wall with holes (LR2.World.CellWall) and keep its broken top. In the player the maps are static-batched, so a wall's own
    /// mesh can no longer be read there. The scenes are opened read-only and never saved.
    /// <para>Run: <c>-executeMethod LR2.EditorTools.LR2WallTopExport.ExportBatch</c>. One line per wall:
    /// <c>scene|path|step|top0,top1,...</c>: path is the hierarchy path with sibling indexes, step the spacing in metres along
    /// the wall's length, top the height of the top in the unit box (0.5 = flat). Walls with a flat top are left out.</para>
    /// </summary>
    public static class LR2WallTopExport
    {
        internal const string OutPath = "Assets/LR2/Resources/LR2WallTops.txt";
        internal const float Step = 0.05f;
        private static readonly string[] Maps = { "LR2_Saltworks", "LR2_Foundry", "LR2_Deadsector", "LR2_TestRange", "LR2_AimLab" };

        public static void ExportBatch()
        {
            int code = 0;
            try { Export(); }
            catch (System.Exception e) { Debug.LogError("[LR2] B324 wall tops failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("LR2/Export wall tops (B324)")]
        public static void Export()
        {
            var sb = new StringBuilder();
            sb.Append("# B324 wall tops, written by LR2WallTopExport; scene|path|step|tops\n");
            int walls = 0, broken = 0;
            foreach (var map in Maps)
            {
                string path = FindScene(map);
                if (path == null) { Debug.LogWarning("[LR2] B324 wall tops: no scene " + map); continue; }
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                    {
                        if (!IsWall(box, out bool lengthOnZ)) continue;
                        walls++;
                        var mesh = box.GetComponent<MeshFilter>().sharedMesh;
                        float[] tops = TopOutline(mesh, box.transform.lossyScale, lengthOnZ);
                        if (tops == null) continue;
                        broken++;
                        sb.Append(map).Append('|').Append(PathOf(box.transform)).Append('|')
                          .Append(Step.ToString("F3", CultureInfo.InvariantCulture)).Append('|');
                        for (int i = 0; i < tops.Length; i++)
                        {
                            if (i > 0) sb.Append(',');
                            sb.Append(tops[i].ToString("F4", CultureInfo.InvariantCulture));
                        }
                        sb.Append('\n');
                    }
                }
            }
            File.WriteAllText(OutPath, sb.ToString());
            AssetDatabase.ImportAsset(OutPath);
            Debug.Log($"[LR2] B324 wall tops: {walls} wall boxes in {Maps.Length} maps, {broken} with a broken top, written to {OutPath}");
        }

        private static string FindScene(string name)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Scene"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(p) == name) return p;
            }
            return null;
        }

        /// <summary>The same test as the game's: an upright thin box with a unit mesh (LR2.World.CellWall.IsWallBox).</summary>
        internal static bool IsWall(BoxCollider box, out bool lengthOnZ)
        {
            lengthOnZ = false;
            if (box == null || box.isTrigger) return false;
            var mf = box.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || box.GetComponent<MeshRenderer>() == null) return false;
            var b = mf.sharedMesh.bounds;
            if (Mathf.Abs(b.size.x - 1f) > 0.2f || Mathf.Abs(b.size.y - 1f) > 0.2f || Mathf.Abs(b.size.z - 1f) > 0.2f || b.center.magnitude > 0.15f) return false;
            return LR2.World.CellWall.IsWallShape(box.transform, box, out lengthOnZ);
        }

        internal static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (var c = t; c != null; c = c.parent) parts.Add(c.name + "#" + c.GetSiblingIndex());
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>
        /// The upper edge of the mesh every 5 cm along the wall; null when the top is flat. B329 (12-18): the top is where vertical
        /// lines meet the mesh's highest face, five lines across the thickness at each step. The first version took the highest
        /// vertex near each step; a flat wall with few vertices on its top edge (a door or window cut into the mesh) then got its
        /// lower corners as the top, and a building wall turned into a breakable one drew a jagged top under the roof.
        /// </summary>
        internal static float[] TopOutline(Mesh mesh, Vector3 scale, bool lengthOnZ)
        {
            if (mesh == null || !mesh.isReadable) return null;
            float len = lengthOnZ ? scale.z : scale.x;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / Step) + 1);
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            if (verts.Length == 0 || tris.Length < 3) return null;
            var top = new float[n];
            for (int i = 0; i < n; i++) top[i] = float.NegativeInfinity;
            float[] across = { -0.4f, -0.2f, 0f, 0.2f, 0.4f };     // unit box, across the thickness
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                // (metres along the wall, unit across, unit height)
                float au = ((lengthOnZ ? a.z : a.x) + 0.5f) * len, bu = ((lengthOnZ ? b.z : b.x) + 0.5f) * len, cu = ((lengthOnZ ? c.z : c.x) + 0.5f) * len;
                float aw = lengthOnZ ? a.x : a.z, bw = lengthOnZ ? b.x : b.z, cw = lengthOnZ ? c.x : c.z;
                float den = (bw - cw) * (au - cu) + (cu - bu) * (aw - cw);
                if (Mathf.Abs(den) < 1e-7f) continue;                 // an upright face: seen edge-on from above
                float uMin = Mathf.Min(au, Mathf.Min(bu, cu)), uMax = Mathf.Max(au, Mathf.Max(bu, cu));
                int i0 = Mathf.Max(0, Mathf.CeilToInt((uMin - 0.011f) / len * (n - 1) - 1e-4f)), i1 = Mathf.Min(n - 1, Mathf.FloorToInt((uMax + 0.011f) / len * (n - 1) + 1e-4f));
                for (int i = i0; i <= i1; i++)
                {
                    // 1 cm inside at the ends: a line on the box's end grazes the edge of the top face and finds a lower face
                    // (hud66 export: the ends of the Aim Lab's backdrop wall came out at 0.18 instead of 0.5)
                    float u = Mathf.Clamp(len * i / (n - 1), 0.01f, len - 0.01f);
                    foreach (float w in across)
                    {
                        float l1 = ((bw - cw) * (u - cu) + (cu - bu) * (w - cw)) / den;
                        float l2 = ((cw - aw) * (u - cu) + (au - cu) * (w - cw)) / den;
                        float l3 = 1f - l1 - l2;
                        if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                        float y = l1 * a.y + l2 * b.y + l3 * c.y;
                        if (y > top[i]) top[i] = y;
                    }
                }
            }
            // the end steps lie on the box's ends, where the mesh may stop a hair short (or crumble): they take the nearest step
            // with a top (hud65 export: every outer wall had its first and last step at the floor)
            int first = 0, last = n - 1;
            while (first < n && float.IsNegativeInfinity(top[first])) first++;
            if (first == n) return null;
            while (float.IsNegativeInfinity(top[last])) last--;
            for (int i = 0; i < first; i++) top[i] = top[first];
            for (int i = last + 1; i < n; i++) top[i] = top[last];
            // a step inside the wall that no line meets has no face above any material: the wall is open to the floor there (a
            // closed mesh always has a face on top of its material)
            for (int i = first; i <= last; i++) if (float.IsNegativeInfinity(top[i])) top[i] = -0.5f;
            // the two end steps copy their inner neighbours: on the box's end a line finds the crumbled corner or grazes the top
            // face's edge (hud66 export: the first step of six outer walls came out 0.17 to 0.83 lower than the next one)
            if (n >= 3) { top[0] = top[1]; top[n - 1] = top[n - 2]; }
            float lowest = 0.5f;
            for (int i = 0; i < n; i++) lowest = Mathf.Min(lowest, top[i]);
            float height = scale.y;
            return (0.5f - lowest) * height < 0.02f ? null : top;
        }
    }
}
