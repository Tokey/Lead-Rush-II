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
        private const string OutPath = "Assets/LR2/Resources/LR2WallTops.txt";
        private const float Step = 0.05f;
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
        private static bool IsWall(BoxCollider box, out bool lengthOnZ)
        {
            lengthOnZ = false;
            if (box == null || box.isTrigger) return false;
            var mf = box.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || box.GetComponent<MeshRenderer>() == null) return false;
            var b = mf.sharedMesh.bounds;
            if (Mathf.Abs(b.size.x - 1f) > 0.2f || Mathf.Abs(b.size.y - 1f) > 0.2f || Mathf.Abs(b.size.z - 1f) > 0.2f || b.center.magnitude > 0.15f) return false;
            return LR2.World.CellWall.IsWallShape(box.transform, box, out lengthOnZ);
        }

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (var c = t; c != null; c = c.parent) parts.Add(c.name + "#" + c.GetSiblingIndex());
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>
        /// The upper edge of the mesh every 5 cm along the wall; null when the top is flat. A vertex is part of the edge when no
        /// vertex within 7 cm along the wall is higher (review 12-18: the crumbled ends of BrokenWallMesh shift their lower rows
        /// sideways, so the highest vertex per 5 cm bin was sometimes a low one and cut a false slot into the wall end). The edge
        /// runs in straight lines between those vertices, as the mesh's top faces do.
        /// </summary>
        private static float[] TopOutline(Mesh mesh, Vector3 scale, bool lengthOnZ)
        {
            if (mesh == null || !mesh.isReadable) return null;
            float len = lengthOnZ ? scale.z : scale.x;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / Step) + 1);
            var verts = mesh.vertices;
            if (verts.Length == 0) return null;
            var pts = new List<Vector2>(verts.Length);                       // (metres along the wall, unit height)
            foreach (var v in verts) pts.Add(new Vector2(((lengthOnZ ? v.z : v.x) + 0.5f) * len, v.y));
            pts.Sort((p, q) => p.x.CompareTo(q.x));
            const float Window = 0.07f;
            var edge = new List<Vector2>();
            int lo = 0, hi = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                while (pts[lo].x < pts[i].x - Window) lo++;
                while (hi + 1 < pts.Count && pts[hi + 1].x <= pts[i].x + Window) hi++;
                bool highest = true;
                for (int k = lo; k <= hi && highest; k++) highest = pts[k].y <= pts[i].y + 1e-5f;
                if (!highest) continue;
                if (edge.Count > 0 && Mathf.Abs(edge[edge.Count - 1].x - pts[i].x) < 1e-4f) continue;   // same vertex again
                edge.Add(pts[i]);
            }
            var top = new float[n];
            int e = 0;
            for (int i = 0; i < n; i++)
            {
                float u = len * i / (n - 1);
                while (e + 1 < edge.Count && edge[e + 1].x <= u) e++;
                if (u <= edge[0].x) top[i] = edge[0].y;
                else if (e + 1 >= edge.Count) top[i] = edge[edge.Count - 1].y;
                else top[i] = Mathf.Lerp(edge[e].y, edge[e + 1].y, (u - edge[e].x) / Mathf.Max(1e-5f, edge[e + 1].x - edge[e].x));
            }
            float lowest = 0.5f;
            for (int i = 0; i < n; i++) lowest = Mathf.Min(lowest, top[i]);
            float height = scale.y;
            return (0.5f - lowest) * height < 0.02f ? null : top;
        }
    }
}
