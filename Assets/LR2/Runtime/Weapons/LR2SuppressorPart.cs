using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Weapons
{
    /// <summary>
    /// B298 (user 12-18 03:08: "also let the supressor be an add on too. make sure the change the sound of all guns accordingly").
    /// Three guns of the pack come with a suppressor of their own (AK-12, Mk18, Mk23). The others (AK-74N, FAL, SVD) get this one:
    /// a turned steel can that slides over the muzzle device, with a wider rear collar, three grooves for the wrench, a chamfered
    /// front cap and the bore. The mesh is made once per size; the steel comes from the effects library.
    /// </summary>
    public static class LR2SuppressorPart
    {
        public const string PartName = "LR2_Suppressor";

        /// <summary>Radius of the can, how far it reaches past the bare muzzle and how far back over the muzzle device, metres.</summary>
        public readonly struct Size
        {
            public readonly float radius, ahead, back;
            public Size(float radius, float ahead, float back) { this.radius = radius; this.ahead = ahead; this.back = back; }
        }

        private static readonly Dictionary<int, Mesh> s_meshes = new Dictionary<int, Mesh>();
        private static Material s_fallback;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_meshes.Clear(); s_fallback = null; }

        /// <summary>
        /// The can for a gun, by its cartridge: the 7.62 rifles need more room for the gas than the 5.45 one, and the long
        /// 7.62x54R of the SVD the most. All three slide over a muzzle device of about 22 mm.
        /// </summary>
        public static Size For(WeaponDefinition def)
        {
            string n = def != null && def.displayName != null ? def.displayName.ToUpperInvariant() : string.Empty;
            if (n.Contains("SVD")) return new Size(0.0215f, 0.175f, 0.060f);
            if (n.Contains("FAL")) return new Size(0.0210f, 0.160f, 0.050f);
            if (n.Contains("74")) return new Size(0.0205f, 0.125f, 0.070f);
            return new Size(0.0200f, 0.150f, 0.040f);
        }

        /// <summary>
        /// Builds the part at the bare muzzle. <paramref name="muzzle"/> looks along the barrel; the part hangs on the muzzle's parent,
        /// so it stays where it is when the muzzle point moves to its tip. <paramref name="like"/>: a renderer of the gun, for the
        /// layer and the light settings.
        /// </summary>
        public static GameObject Build(Transform muzzle, Vector3 bareMuzzle, Size size, Renderer like)
        {
            if (muzzle == null || muzzle.parent == null) return null;
            var go = new GameObject(PartName);
            var t = go.transform;
            t.SetParent(muzzle.parent, false);
            t.SetPositionAndRotation(bareMuzzle, muzzle.rotation);
            Vector3 s = muzzle.parent.lossyScale;
            t.localScale = new Vector3(Inv(s.x), Inv(s.y), Inv(s.z));
            go.layer = like != null ? like.gameObject.layer : muzzle.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = MeshFor(size);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Steel(like);
            if (like != null)
            {
                r.shadowCastingMode = like.shadowCastingMode;
                r.renderingLayerMask = like.renderingLayerMask;
                r.lightProbeUsage = like.lightProbeUsage;
                r.reflectionProbeUsage = like.reflectionProbeUsage;
                r.motionVectorGenerationMode = like.motionVectorGenerationMode;
                r.rayTracingMode = like.rayTracingMode;
            }
            return go;
        }

        private static float Inv(float v) => Mathf.Abs(v) > 1e-4f ? 1f / v : 1f;

        private static Material Steel(Renderer like)
        {
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib != null && lib.suppressorSteel != null) return lib.suppressorSteel;
            if (s_fallback == null && like != null && like.sharedMaterial != null)
            {
                // without the library's steel: the gun's own surface without its pictures, dark
                s_fallback = new Material(like.sharedMaterial) { name = "LR2 suppressor (fallback)" };
                foreach (string tex in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap", "_EmissiveColorMap", "_DetailMap" })
                    if (s_fallback.HasProperty(tex)) s_fallback.SetTexture(tex, null);
                if (s_fallback.HasProperty("_BaseColor")) s_fallback.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.055f, 1f));
                if (s_fallback.HasProperty("_Metallic")) s_fallback.SetFloat("_Metallic", 0.85f);
                if (s_fallback.HasProperty("_Smoothness")) s_fallback.SetFloat("_Smoothness", 0.4f);
            }
            return s_fallback;
        }

        private static Mesh MeshFor(Size size)
        {
            int key = Mathf.RoundToInt(size.radius * 10000f) * 1000003 + Mathf.RoundToInt(size.ahead * 1000f) * 1009 + Mathf.RoundToInt(size.back * 1000f);
            if (s_meshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            s_meshes[key] = mesh = Lathe(size);
            return mesh;
        }

        /// <summary>The can as a turned part: a profile of (place along the barrel, radius) points, spun about the barrel line.</summary>
        private static Mesh Lathe(Size size)
        {
            float R = size.radius, z0 = -size.back, z1 = size.ahead;
            var prof = new List<Vector2>
            {
                new Vector2(z0, R * 0.55f),                 // rear face, open towards the barrel
                new Vector2(z0, R * 1.07f),                 // rear collar
                new Vector2(z0 + 0.016f, R * 1.07f),
                new Vector2(z0 + 0.019f, R),
            };
            float g = z0 + 0.026f;                          // three grooves for the wrench
            for (int i = 0; i < 3; i++, g += 0.0075f)
            {
                prof.Add(new Vector2(g, R));
                prof.Add(new Vector2(g + 0.0008f, R * 0.93f));
                prof.Add(new Vector2(g + 0.0030f, R * 0.93f));
                prof.Add(new Vector2(g + 0.0038f, R));
            }
            prof.Add(new Vector2(z1 - 0.022f, R));          // the long tube
            prof.Add(new Vector2(z1 - 0.0215f, R * 0.965f));    // the seam of the front cap
            prof.Add(new Vector2(z1 - 0.0205f, R * 0.965f));
            prof.Add(new Vector2(z1 - 0.020f, R));
            prof.Add(new Vector2(z1 - 0.003f, R));
            prof.Add(new Vector2(z1, R * 0.86f));           // chamfer
            prof.Add(new Vector2(z1, R * 0.30f));           // front face
            prof.Add(new Vector2(z1 - 0.030f, R * 0.27f));  // the bore
            prof.Add(new Vector2(z1 - 0.030f, 0f));

            const int Around = 28;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float run = 0f;
            for (int i = 0; i < prof.Count - 1; i++)
            {
                Vector2 a = prof[i], b = prof[i + 1];
                Vector2 d = b - a;
                float len = d.magnitude;
                if (len < 1e-6f) continue;
                // each band has its own corners, so the edges between the bands stay sharp and the tube stays round
                Vector2 nrm = new Vector2(-d.y, d.x) / len;     // (along z, outwards)
                int first = verts.Count;
                for (int k = 0; k <= Around; k++)
                {
                    float ang = k * (2f * Mathf.PI / Around);
                    float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
                    verts.Add(new Vector3(cx * a.y, sy * a.y, a.x));
                    verts.Add(new Vector3(cx * b.y, sy * b.y, b.x));
                    var n = new Vector3(cx * nrm.y, sy * nrm.y, nrm.x);
                    normals.Add(n); normals.Add(n);
                    uvs.Add(new Vector2(k / (float)Around, run * 4f));
                    uvs.Add(new Vector2(k / (float)Around, (run + len) * 4f));
                }
                for (int k = 0; k < Around; k++)
                {
                    int p = first + k * 2;
                    tris.Add(p); tris.Add(p + 1); tris.Add(p + 2);
                    tris.Add(p + 1); tris.Add(p + 3); tris.Add(p + 2);
                }
                run += len;
            }
            var mesh = new Mesh { name = "LR2 suppressor", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            // which side faces out depends on the turn of the profile: check one band and turn all triangles if needed
            Vector3 v0 = verts[tris[0]], v1 = verts[tris[1]], v2 = verts[tris[2]];
            if (Vector3.Dot(Vector3.Cross(v1 - v0, v2 - v0), normals[tris[0]]) < 0f)
            {
                for (int i = 0; i < tris.Count; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
                mesh.SetTriangles(tris, 0);
            }
            return mesh;
        }
    }
}
