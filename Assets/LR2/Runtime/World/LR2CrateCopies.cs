using System.Collections.Generic;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// The maps built at load borrow their ammunition crates from the scene they start in. That crate is made of fifty little boxes, each
    /// a draw of its own in every pass: four of them cost as many draws as a whole map. Here the still boxes are poured into one mesh
    /// with one part per material, which all copies share; lamp strip, light and colliders stay what they are.
    /// </summary>
    internal static class LR2CrateCopies
    {
        public static int Put(Scene scene, IReadOnlyList<Vector3> places, Transform home, List<Mesh> made)
        {
            AmmoCrate from = null;
            foreach (var g in scene.GetRootGameObjects())
                foreach (var a in g.GetComponentsInChildren<AmmoCrate>(true)) if (from == null && !a.IsGrenadeStation) from = a;
            if (from == null) return 0;
            Mesh body = null;
            Material[] mats = null;
            foreach (var p in places)
            {
                var copy = Object.Instantiate(from.gameObject, p, Quaternion.identity, home);
                copy.name = from.name;
                copy.SetActive(true);
                var still = Still(copy);
                if (still.Count < 4) continue;
                if (body == null)
                {
                    body = Pour(copy.transform, still, out mats);
                    if (body == null) continue;
                    made.Add(body);
                }
                var go = new GameObject("Crate_Body") { layer = still[0].gameObject.layer };
                go.transform.SetParent(copy.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = body;
                go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                foreach (var r in still) r.enabled = false;
            }
            return places.Count;
        }

        // every box that is drawn and that the crate's own script does not switch
        private static List<MeshRenderer> Still(GameObject crate)
        {
            var l = new List<MeshRenderer>();
            if (crate.GetComponentInChildren<LODGroup>(true) != null) return l;
            foreach (var r in crate.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || r == crate.GetComponent<AmmoCrate>().IndicatorRenderer || r.sharedMaterials.Length != 1 || r.sharedMaterial == null) continue;
                if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null || !f.sharedMesh.isReadable || f.sharedMesh.subMeshCount != 1) continue;
                l.Add(r);
            }
            return l;
        }

        private static Mesh Pour(Transform root, List<MeshRenderer> still, out Material[] mats)
        {
            var kinds = new List<Material>();
            var parts = new List<List<CombineInstance>>();
            foreach (var r in still)
            {
                int k = kinds.IndexOf(r.sharedMaterial);
                if (k < 0) { k = kinds.Count; kinds.Add(r.sharedMaterial); parts.Add(new List<CombineInstance>()); }
                parts[k].Add(new CombineInstance { mesh = r.GetComponent<MeshFilter>().sharedMesh, transform = root.worldToLocalMatrix * r.transform.localToWorldMatrix });
            }
            var whole = new CombineInstance[kinds.Count];
            for (int k = 0; k < whole.Length; k++)
            {
                var m = new Mesh();
                m.CombineMeshes(parts[k].ToArray(), true, true);
                whole[k] = new CombineInstance { mesh = m, transform = Matrix4x4.identity };
            }
            var body = new Mesh { name = "Crate_Body", indexFormat = IndexFormat.UInt16 };
            body.CombineMeshes(whole, false, false);
            body.RecalculateBounds();
            foreach (var w in whole) Object.Destroy(w.mesh);
            mats = kinds.ToArray();
            return body;
        }
    }
}
