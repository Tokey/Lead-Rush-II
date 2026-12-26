using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>Test aids for the gun surfaces (nothing happens without their switches).</summary>
    public static partial class LR2GunShape
    {
        private static readonly Dictionary<Material, Material> s_tried = new Dictionary<Material, Material>();
        private static readonly HashSet<string> s_dumped = new HashSet<string>();

        private static void TestAids(Transform gun)
        {
            if (!LR2Edition.Research) return;      // reads and writes folders named on the command line
            string from = LR2RunFlags.Text("-lr2GunTry", null), to = LR2RunFlags.Text("-lr2GunDump", null);
            if (to != null) Dump(gun, to);
            if (from == null) return;
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++) { var m = Tried(mats[i], from); if (m != mats[i]) { mats[i] = m; changed = true; } }
                if (changed) r.sharedMaterials = mats;
            }
            var fa = gun.GetComponent<LR2Firearm>();
            if (fa == null) return;
            Swap(fa.ironSightsMaterials, from);
            Swap(fa.scopedNoIronsMaterials, from);
        }

        private static void Swap(Material[] mats, string from)
        {
            if (mats == null) return;
            for (int i = 0; i < mats.Length; i++) mats[i] = Tried(mats[i], from);
        }

        private static Material Tried(Material m, string from)
        {
            if (m == null || !m.name.StartsWith("M_Surf_")) return m;
            if (s_tried.TryGetValue(m, out var made)) return made;
            string id = m.name.Substring("M_Surf_".Length);
            made = m;
            if (File.Exists($"{from}/T_{id}_Base.png"))
            {
                made = new Material(m) { name = m.name, hideFlags = HideFlags.HideAndDontSave };
                made.SetTexture("_BaseColorMap", Load($"{from}/T_{id}_Base.png", false));
                made.SetTexture("_MaskMap", Load($"{from}/T_{id}_Mask.png", true));
                made.SetTexture("_NormalMap", Load($"{from}/T_{id}_Normal.png", true));
                s_tried[made] = made;
            }
            s_tried[m] = made;
            return made;
        }

        private static Texture2D Load(string path, bool linear)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.HideAndDontSave, anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            t.LoadImage(File.ReadAllBytes(path));
            // the normal map as HDRP's shader reads an uncompressed one: x in alpha, y in green
            if (path.EndsWith("_Normal.png"))
            {
                var px = t.GetPixels32();
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, px[i].g, px[i].b, px[i].r);
                t.SetPixels32(px);
                t.Apply(true);
            }
            return t;
        }

        /// <summary>One file per gun: every mesh with a baked surface, in the gun's own space, as the baker wants it.</summary>
        private static void Dump(Transform gun, string dir)
        {
            if (!s_dumped.Add(gun.name)) return;
            Directory.CreateDirectory(dir);
            using var w = new BinaryWriter(File.Create($"{dir}/{gun.name.Replace("(Clone)", "").Trim()}.gun"));
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = null; Matrix4x4 toGun = gun.worldToLocalMatrix * r.transform.localToWorldMatrix;
                Matrix4x4[] skin = null;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null && smr.sharedMesh.isReadable)
                {
                    // as the baker places it: each vertex by its bones, so that the result is in gun space
                    mesh = smr.sharedMesh;
                    var bind = mesh.bindposes; var bones = smr.bones;
                    if (bind.Length == bones.Length && bones.Length > 0)
                    {
                        skin = new Matrix4x4[bind.Length];
                        for (int i = 0; i < bind.Length; i++) skin[i] = bones[i] != null ? gun.worldToLocalMatrix * bones[i].localToWorldMatrix * bind[i] : toGun;
                    }
                }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null && mf.sharedMesh.isReadable) mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var first = r.sharedMaterials;
                if (!System.Array.Exists(first, x => x != null && x.name.StartsWith("M_Surf_"))) continue;
                var mats = r.sharedMaterials;
                var source = r is SkinnedMeshRenderer s2 ? s2.sharedMesh : mesh;
                w.Write(true); w.Write(source.name);
                Vector3[] p = mesh.vertices, n = mesh.normals; Vector4[] t = mesh.tangents; Vector2[] uv = source.uv;
                if (n.Length != p.Length || t.Length != p.Length || uv.Length != p.Length) continue;
                w.Write(p.Length);
                var weights = skin != null ? mesh.boneWeights : null;
                for (int i = 0; i < p.Length; i++)
                {
                    Matrix4x4 to = weights != null && weights.Length == p.Length ? skin[weights[i].boneIndex0] : toGun;
                    Vector3 a = to.MultiplyPoint3x4(p[i]), b = to.MultiplyVector(n[i]).normalized, c = to.MultiplyVector((Vector3)t[i]).normalized;
                    w.Write(a.x); w.Write(a.y); w.Write(a.z); w.Write(b.x); w.Write(b.y); w.Write(b.z); w.Write(c.x); w.Write(c.y); w.Write(c.z); w.Write(t[i].w);
                    w.Write(uv[i].x); w.Write(uv[i].y);
                }
                w.Write(mesh.subMeshCount);
                for (int k = 0; k < mesh.subMeshCount; k++)
                {
                    w.Write(k < mats.Length && mats[k] != null ? mats[k].name : "");
                    var tri = source.GetTriangles(k);
                    w.Write(tri.Length);
                    foreach (int i in tri) w.Write(i);
                }
            }
            w.Write(false);
        }
    }
}
