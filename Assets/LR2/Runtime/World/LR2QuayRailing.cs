using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B325 (user 12-18 12:22: "Put railings before the water in saltworks"): a galvanised steel pipe railing along the quay of
    /// Saltworks, just behind the curb. The map's invisible player wall already stops soldiers 2.7 m before the quay edge, at
    /// the curb; the railing stands inside that invisible wall, so it shows where the edge of play is and nobody can touch it.
    /// Built as a guard rail is specified (EN ISO 14122-3, OSHA 1910.29): hand rail at 1.1 m, knee rail at half that height,
    /// posts at most 1.5 m apart; tubes of 48.3 mm and 33.7 mm, base plates under the posts. One drawn mesh; thin colliders so
    /// bullets ring off it. Live play only; <c>-lr2Railing</c> in scripted runs, <c>-lr2NoRailing</c> off.
    /// </summary>
    public static class LR2QuayRailing
    {
        public static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoRailing") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Railing"));
        public static string Last { get; private set; } = "";

        private const float Height = 1.10f, Knee = 0.55f, MaxBay = 1.5f;
        private const float PostD = 0.0483f, RailD = 0.0483f, KneeD = 0.0337f;
        private static Material s_steel;
        private static Mesh s_cyl;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Last = "";
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "LR2_Saltworks" || !Enabled) return;
            try { Build(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B325 railing failed: " + e.Message); }
        }

        private static void Build(Scene scene)
        {
            Transform curb = null;
            foreach (var top in scene.GetRootGameObjects())
            {
                foreach (var t in top.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Curb" && t.parent != null && t.parent.name == "Quay") { curb = t; break; }
                if (curb != null) break;
            }
            var col = curb != null ? curb.GetComponent<Collider>() : null;
            if (col == null) { Last = "no quay curb"; Debug.Log("[LR2] B325 railing: " + Last); return; }
            Bounds b = col.bounds;
            // the curb runs along x on the north side of the map, the water beyond it
            float z = b.max.z + 0.17f;
            float mid = b.center.x;
            float probeY = b.max.y + 0.6f;
            float xMin = b.min.x + 0.2f, xMax = b.max.x - 0.2f;
            // stop at the outer walls rather than run through them
            if (Physics.Raycast(new Vector3(mid, probeY, z), Vector3.left, out var hl, mid - xMin, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) xMin = hl.point.x + 0.12f;
            if (Physics.Raycast(new Vector3(mid, probeY, z), Vector3.right, out var hr, xMax - mid, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) xMax = hr.point.x - 0.12f;
            if (xMax - xMin < 2f) { Last = "no room"; Debug.Log("[LR2] B325 railing: " + Last); return; }

            if (s_cyl == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tmp.SetActive(false);   // never drawn, nothing hits it
                s_cyl = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            var mat = Steel();
            if (mat == null) { Last = "no HDRP/Lit"; Debug.Log("[LR2] B325 railing: " + Last); return; }

            var root = new GameObject("[LR2 Quay railing]");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
            var parts = new List<CombineInstance>();
            int bays = Mathf.CeilToInt((xMax - xMin) / MaxBay);
            float bay = (xMax - xMin) / bays;
            var ys = new float[bays + 1];
            for (int i = 0; i <= bays; i++)
            {
                float x = xMin + i * bay;
                ys[i] = Physics.Raycast(new Vector3(x, b.max.y + 3f, z), Vector3.down, out var g, 6f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) ? g.point.y : b.min.y;
                Vector3 foot = new Vector3(x, ys[i], z);
                // post with a base plate
                parts.Add(Cyl(foot + Vector3.up * (Height + 0.012f) * 0.5f, Vector3.up, Height + 0.012f, PostD));
                parts.Add(Cyl(foot + Vector3.up * 0.006f, Vector3.up, 0.012f, 0.14f));
                Collider(root, foot + Vector3.up * Height * 0.5f, Vector3.up, Height, PostD);
            }
            for (int i = 0; i < bays; i++)
            {
                Vector3 a = new Vector3(xMin + i * bay, 0f, z), c = new Vector3(xMin + (i + 1) * bay, 0f, z);
                foreach (var (h, d) in new[] { (Height, RailD), (Knee, KneeD) })
                {
                    Vector3 p = new Vector3(a.x, ys[i] + h, z), q = new Vector3(c.x, ys[i + 1] + h, z);
                    parts.Add(Cyl((p + q) * 0.5f, (q - p).normalized, (q - p).magnitude, d));
                    Collider(root, (p + q) * 0.5f, (q - p).normalized, (q - p).magnitude, d);
                }
            }
            var mesh = new Mesh { name = "B325 quay railing" };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            var draw = new GameObject("Railing");
            draw.transform.SetParent(root.transform, false);
            draw.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = draw.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            Last = $"{bays + 1} posts, {bays} bays of {bay:F2} m, x {xMin:F1} to {xMax:F1} at z {z:F2}";
            Debug.Log("[LR2] B325 railing: " + Last);
        }

        private static CombineInstance Cyl(Vector3 centre, Vector3 axis, float length, float diameter)
            => new CombineInstance
            {
                mesh = s_cyl,
                transform = Matrix4x4.TRS(centre, Quaternion.FromToRotation(Vector3.up, axis), new Vector3(diameter, length * 0.5f, diameter))
            };

        private static void Collider(GameObject root, Vector3 centre, Vector3 axis, float length, float diameter)
        {
            var go = new GameObject("RailCollider");
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.FromToRotation(Vector3.up, axis));
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 1;
            c.radius = diameter * 0.5f;
            c.height = length + diameter;
        }

        private static Material Steel()
        {
            if (s_steel != null) return s_steel;
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            // hot-dip galvanised steel, weathered: light grey, metallic, a dull sheen
            s_steel = new Material(sh) { name = "M_LR2_B325_Galvanised", hideFlags = HideFlags.DontSave };
            s_steel.SetColor("_BaseColor", new Color(0.62f, 0.63f, 0.62f));
            s_steel.SetFloat("_Metallic", 0.85f);
            s_steel.SetFloat("_Smoothness", 0.42f);
            return s_steel;
        }
    }
}
