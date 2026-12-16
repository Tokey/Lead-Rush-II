#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>B264: what the guns are made of (meshes, submeshes, materials, surface, texture coordinates). Writes Logs/gun_inventory.txt.</summary>
    public static class LR2GunInventory
    {
        public static void InventoryBatch()
        {
            var sb = new StringBuilder();
            foreach (var id in new[] { "AK12", "AK74N", "Mk18", "FAL", "SVD", "Mk23", "Knife", "Torch" })
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/LR2/Prefabs/Weapons/LR2_{id}.prefab");
                if (pf == null) { sb.AppendLine(id + ": none"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                sb.AppendLine($"==== {id}");
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var smr = r as SkinnedMeshRenderer;
                    var mf = r.GetComponent<MeshFilter>();
                    var mesh = smr != null ? smr.sharedMesh : mf != null ? mf.sharedMesh : null;
                    string path = AnimationUtility.CalculateTransformPath(r.transform, go.transform);
                    if (mesh == null) { sb.AppendLine($"  {r.GetType().Name} {path}: no mesh"); continue; }
                    bool active = r.enabled; for (var t = r.transform; t != null && t != go.transform.parent; t = t.parent) active &= t.gameObject.activeSelf;
                    Mesh use = mesh; Matrix4x4 m = r.transform.localToWorldMatrix;
                    if (smr != null) { use = new Mesh(); smr.BakeMesh(use, true); m = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one) * Matrix4x4.Scale(r.transform.lossyScale); }
                    var v = use.vertices;
                    sb.AppendLine($"  {(active ? "ON " : "off")} {r.GetType().Name} {path} | mesh {mesh.name} [{AssetDatabase.GetAssetPath(mesh)}] verts {mesh.vertexCount} bones {(smr != null ? smr.bones.Length : 0)} readable {mesh.isReadable} uv0 {mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)} uv1 {mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)} tan {mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)} col {mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)} bounds {r.bounds.size:F3} at {r.bounds.center:F3} scale {r.transform.lossyScale:F3}");
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var tri = use.GetTriangles(s); double area = 0, uvArea = 0; var uv = mesh.uv;
                        for (int i = 0; i + 2 < tri.Length; i += 3)
                        {
                            Vector3 a = m.MultiplyPoint3x4(v[tri[i]]), b = m.MultiplyPoint3x4(v[tri[i + 1]]), c = m.MultiplyPoint3x4(v[tri[i + 2]]);
                            area += Vector3.Cross(b - a, c - a).magnitude * 0.5;
                            if (uv.Length > 0) { Vector2 p = uv[tri[i + 1]] - uv[tri[i]], q = uv[tri[i + 2]] - uv[tri[i]]; uvArea += Mathf.Abs(p.x * q.y - p.y * q.x) * 0.5; }
                        }
                        var mats = r.sharedMaterials;
                        var mat = s < mats.Length ? mats[s] : null;
                        sb.AppendLine($"        sub {s}: {tri.Length / 3} tris, {area * 1e4:0.0} cm2, uv {uvArea:0.000}, material {(mat != null ? mat.name + " [" + mat.shader.name + "] q" + mat.renderQueue : "none")}");
                    }
                    if (use != mesh) Object.DestroyImmediate(use);
                }
                Object.DestroyImmediate(go);
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/gun_inventory.txt", sb.ToString());
            Debug.Log("[LR2] Batch: gun inventory written");
            EditorApplication.Exit(0);
        }
    }
}
#endif
