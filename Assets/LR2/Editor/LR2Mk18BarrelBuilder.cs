#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// The MK18's front end, made from <see cref="LR2Mk18FrontGeo"/>: a free-float handguard with long open slots, a turned
    /// barrel with gas block and tube (the child <c>Mk18_LongBarrel</c>) and a muzzle brake whose tip is where the long
    /// barrel's flash hider ended (0.5174 m). The old quad rail, barrel, gas parts and flash hider come off the two body
    /// meshes in Data as whole pieces; the handguard and the brake go on in their place, in the submeshes that held the rail
    /// and the barrel, so the gun-surface bake gives them the receiver's anodizing and the gun's phosphated steel, with soot
    /// on the brake. Also moves <c>Supperssor_Mk18</c> over the brake, updates the renderer's bounds and re-seats
    /// <c>Muzzle</c>. Runs on the original meshes, on the long-barrel ones and on its own result (the same files come out).
    /// The firearm is pointed back at the Data meshes: a gun-surface bake must follow (<see cref="Apply"/> runs it, the
    /// weapon build does it at its end), then LR2CarriedLods.BakeBatch and the HUD icons.
    /// </summary>
    public static class LR2Mk18BarrelBuilder
    {
        public const string PrefabPath = "Assets/LR2/Prefabs/Weapons/LR2_Mk18.prefab";
        public const string ScopedMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_ScopedNoIrons.asset";
        public const string IronsMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_IronsNewRear.asset";
        public const string LongBarrelMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_LongBarrel.asset";
        public const string SteelMatPath = "Assets/LR2/Resources/LR2/FX/M_FX_SuppressorSteel.mat";
        public const string LongBarrelObjectName = LR2.FX.LR2GunFx.LongBarrelName;

        private const float TargetSuppressorZ = 0.4768f;   // 0.3318 + 0.145 m, over the brake as it was over the hider
        private const int HandguardSubmesh = 2;            // the rail's: anodized in both finish lists
        private const int SteelSubmesh = 3;                // the old barrel's: phosphate in both
        private const int OldPieces = 14;                  // rail shells 4, clamp 1, screws 5, barrel, tube, block, hider
        private const float Mark = 8f;                     // added to u of every vertex made here, so a second run finds them

        [MenuItem("LR2/Weapons/Rebuild MK18 front end")]
        public static void RebuildMenu()
        {
            string summary = Apply();
            Debug.Log("[LR2Mk18BarrelBuilder] " + summary);
        }

        public static string Apply(bool bake = true)
        {
            string summary;
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (contents == null)
                throw new InvalidOperationException($"Failed to load prefab: {PrefabPath}");
            try
            {
                summary = ApplyToPrefab(contents);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool saved);
                if (!saved)
                    throw new InvalidOperationException($"Failed to save prefab: {PrefabPath}");
                AssetDatabase.SaveAssets();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
            // the meshes on screen are the baked copies: without this the gun would wear its textures on the wrong coordinates
            if (!bake) return summary + "; the gun surfaces still have to be baked";
            LR2GunSurface.BakeAll();
            return summary + "; gun surfaces baked";
        }

        internal static string ApplyToPrefab(GameObject root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));

            // The body renderer the firearm swaps its meshes on; without that field, the active Mk18Mesh (not the hidden legacy one).
            var gun = root.GetComponent<LR2Firearm>();
            var so = gun != null ? new SerializedObject(gun) : null;
            var smr = so?.FindProperty("primaryBodyRenderer").objectReferenceValue as SkinnedMeshRenderer;
            if (smr == null)
                smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .FirstOrDefault(r => r != null && r.gameObject.activeSelf && r.name == "Mk18Mesh");
            if (smr == null)
                throw new InvalidOperationException("Active Mk18Mesh SkinnedMeshRenderer not found on LR2_Mk18.");

            var handguard = LR2Mk18FrontGeo.Handguard();
            var brake = LR2Mk18FrontGeo.Brake();
            var notes = new List<string>
            {
                $"{ScopedMeshPath}: {RebuildBody(root.transform, smr, ScopedMeshPath, handguard, brake)}",
                $"{IronsMeshPath}: {RebuildBody(root.transform, smr, IronsMeshPath, handguard, brake)}",
            };
            var scoped = AssetDatabase.LoadAssetAtPath<Mesh>(ScopedMeshPath);
            var irons = AssetDatabase.LoadAssetAtPath<Mesh>(IronsMeshPath);
            // back to the Data meshes: the bake reads what the prefab points to, and the old baked copies have the old shape
            if (so != null)
            {
                so.Update();
                var scopedField = so.FindProperty("scopedNoIronsMesh");
                var ironField = so.FindProperty("ironSightsMesh");
                if (scopedField.objectReferenceValue != null) scopedField.objectReferenceValue = scoped;
                if (ironField.objectReferenceValue != null) ironField.objectReferenceValue = irons;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            smr.sharedMesh = scoped;

            var barrel = BuildBarrelMesh(LR2Mk18FrontGeo.Barrel());
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(barrel, LongBarrelMeshPath);
            var savedBarrelMesh = AssetDatabase.LoadAssetAtPath<Mesh>(LongBarrelMeshPath);
            if (savedBarrelMesh == null)
                throw new InvalidOperationException($"Failed to reload saved barrel mesh: {LongBarrelMeshPath}");
            var steelMat = AssetDatabase.LoadAssetAtPath<Material>(SteelMatPath);
            if (steelMat == null)
                throw new InvalidOperationException($"Steel material not found: {SteelMatPath}");

            // Create or update direct child Mk18_LongBarrel (not LR2_-prefixed so SeatMuzzleOnBore & LR2GunFx treat it as native metal).
            Transform barrelTf = root.transform.Find(LongBarrelObjectName);
            if (barrelTf == null)
            {
                var go = new GameObject(LongBarrelObjectName);
                barrelTf = go.transform;
                barrelTf.SetParent(root.transform, false);
            }
            barrelTf.localPosition = Vector3.zero;
            barrelTf.localRotation = Quaternion.identity;
            barrelTf.localScale = Vector3.one;
            barrelTf.gameObject.layer = root.layer;

            var mf = barrelTf.GetComponent<MeshFilter>();
            if (mf == null) mf = barrelTf.gameObject.AddComponent<MeshFilter>();
            var mr = barrelTf.GetComponent<MeshRenderer>();
            if (mr == null) mr = barrelTf.gameObject.AddComponent<MeshRenderer>();
            // plain steel by name, so the bake gives it the phosphate finish and then dresses it in its own set
            mf.sharedMesh = savedBarrelMesh;
            mr.sharedMaterial = steelMat;
            mr.renderingLayerMask = smr.renderingLayerMask;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            // The suppressor mounts over the brake.
            Transform suppTf = root.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t != null && t.name == "Supperssor_Mk18");
            string suppNote = "Supperssor_Mk18 not found";
            if (suppTf != null)
            {
                var lp = suppTf.localPosition;
                suppTf.localPosition = new Vector3(lp.x, lp.y, TargetSuppressorZ);
                suppNote = $"Supperssor_Mk18.z={suppTf.localPosition.z:F4}";
            }

            // The renderer's bounds cover both variants, so culling never clips the muzzle.
            var bounds = scoped.bounds;
            bounds.Encapsulate(irons.bounds);
            // 4 mm of room on every side, in the units of the root bone (the body mesh is stored at a hundredth of its size)
            var space = smr.rootBone != null ? smr.rootBone : smr.transform;
            bounds.Expand(0.008f / Mathf.Max(1e-4f, Mathf.Abs(space.lossyScale.x)));
            smr.localBounds = bounds;
            EditorUtility.SetDirty(smr);

            // Re-seat Muzzle on the brake's crown.
            Transform muzzleTf = root.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t != null && t.name == "Muzzle");
            string muzzleNote = "Muzzle not found";
            if (muzzleTf != null)
            {
                bool seated = LR2WeaponFxBuilder.SeatMuzzleOnBore(root, muzzleTf, false, out string report);
                muzzleNote = $"Muzzle={muzzleTf.localPosition:F4} (seated={seated}: {report})";
                EditorUtility.SetDirty(muzzleTf);
            }

            string summary = $"[{string.Join("; ", notes)}], barrel={savedBarrelMesh.vertexCount}v, {suppNote}, {muzzleNote}";
            Debug.Log("[LR2Mk18BarrelBuilder] " + summary);
            return summary;
        }

        /// <summary>
        /// Takes the old front end off one body mesh (and whatever this builder put on before) and puts the handguard and the
        /// brake on. Everything else keeps its vertices, weights and order.
        /// </summary>
        private static string RebuildBody(Transform weaponRoot, SkinnedMeshRenderer smr, string meshPath, LR2Mk18FrontGeo.Part handguard, LR2Mk18FrontGeo.Part brake)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
                throw new InvalidOperationException($"Mesh asset not found: {meshPath}");
            if (mesh.subMeshCount <= SteelSubmesh)
                throw new InvalidOperationException($"{meshPath}: {mesh.subMeshCount} submeshes, not the mesh this was made for.");
            int root = Array.FindIndex(smr.bones, b => b != null && b.name == "Root");
            if (root < 0)
                throw new InvalidOperationException($"{meshPath}: the renderer has no bone named Root.");

            var skinMats = BuildSkinMatrices(weaponRoot, smr, mesh);
            var verts = mesh.vertices;
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var uv = mesh.uv;
            var weights = mesh.boneWeights;
            if (normals.Length != verts.Length || tangents.Length != verts.Length || uv.Length != verts.Length || weights.Length != verts.Length)
                throw new InvalidOperationException($"{meshPath}: a vertex channel is missing.");
            var pos = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) pos[i] = EvalSkinMat(skinMats, weights, i).MultiplyPoint3x4(verts[i]);

            // the mesh's own triangles, without what an earlier run made
            var subs = new List<int>[mesh.subMeshCount];
            var all = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                subs[s] = new List<int>();
                var tris = mesh.GetTriangles(s);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    if (uv[tris[t]].x >= Mark - 0.5f && uv[tris[t + 1]].x >= Mark - 0.5f && uv[tris[t + 2]].x >= Mark - 0.5f) continue;
                    for (int k = t; k < t + 3; k++) { subs[s].Add(tris[k]); all.Add(tris[k]); }
                }
            }
            var gone = LR2Mk18FrontGeo.OldFront(pos, all.ToArray(), out int pieces);
            if (pieces != 0 && pieces != OldPieces)
                throw new InvalidOperationException($"{meshPath}: found {pieces} pieces of the old front end, expected {OldPieces} or none. Aborting without modifying the mesh.");
            bool already = false;
            foreach (var q in uv) if (q.x >= Mark - 0.5f) { already = true; break; }
            if (pieces == 0 && !already)
                throw new InvalidOperationException($"{meshPath}: neither the old front end nor the new one is on this mesh.");

            var p = new List<Vector3>(); var n = new List<Vector3>(); var tg = new List<Vector4>();
            var u = new List<Vector2>(); var w = new List<BoneWeight>();
            var map = new int[verts.Length];
            var used = new bool[verts.Length];
            int first = 0;
            for (int s = 0; s < subs.Length; s++)
            {
                var kept = new List<int>(subs[s].Count);
                for (int t = 0; t + 2 < subs[s].Count; t += 3)
                {
                    if (gone[first + t / 3]) continue;
                    for (int k = t; k < t + 3; k++) { kept.Add(subs[s][k]); used[subs[s][k]] = true; }
                }
                first += subs[s].Count / 3;
                subs[s] = kept;
            }
            for (int i = 0; i < verts.Length; i++)
            {
                if (!used[i]) continue;
                map[i] = p.Count;
                p.Add(verts[i]); n.Add(normals[i]); tg.Add(tangents[i]); u.Add(uv[i]); w.Add(weights[i]);
            }
            foreach (var list in subs)
                for (int i = 0; i < list.Count; i++) list[i] = map[list[i]];

            // the new parts hang wholly on the root bone, as the parts they replace did
            Matrix4x4 toGun = skinMats[root], toMesh = toGun.inverse, turnBack = toGun.transpose;
            void Put(LR2Mk18FrontGeo.Part part, int sub)
            {
                int start = p.Count;
                for (int i = 0; i < part.P.Count; i++)
                {
                    Vector3 at = part.P[i];
                    p.Add(toMesh.MultiplyPoint3x4(at));
                    Vector3 nn = LR2Mk18FrontGeo.Unit(turnBack.MultiplyVector(part.N[i]));
                    n.Add(nn);
                    tg.Add(TangentFor(nn));
                    u.Add(new Vector2(Mark + Mathf.Clamp01(at.z + 0.2f), Mathf.Clamp01(at.y + 0.5f)));
                    w.Add(new BoneWeight { boneIndex0 = root, weight0 = 1f });
                }
                foreach (int i in part.T) subs[sub].Add(start + i);
            }
            Put(handguard, HandguardSubmesh);
            Put(brake, SteelSubmesh);

            var made = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(meshPath),
                indexFormat = p.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            made.SetVertices(p);
            made.SetNormals(n);
            made.SetTangents(tg);
            made.SetUVs(0, u);
            made.boneWeights = w.ToArray();
            made.bindposes = mesh.bindposes;
            made.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) made.SetTriangles(subs[s], s, true);
            made.RecalculateBounds();
            made.RecalculateUVDistributionMetrics();
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(made, meshPath);
            return $"{pieces} old pieces off, {handguard.T.Count / 3}+{brake.T.Count / 3} triangles on, {p.Count} vertices";
        }

        /// <summary>A tangent for a mesh without a texture yet: along the barrel where it can be. Never zero (ray tracing).</summary>
        private static Vector4 TangentFor(Vector3 n)
        {
            // any direction across the normal does; the bake writes its own
            Vector3 along = Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 t = LR2Mk18FrontGeo.Unit(along - n * Vector3.Dot(n, along));
            return new Vector4(t.x, t.y, t.z, 1f);
        }

        private static Mesh BuildBarrelMesh(LR2Mk18FrontGeo.Part part)
        {
            var uvs = new Vector2[part.P.Count];
            var tangents = new Vector4[part.P.Count];
            for (int i = 0; i < uvs.Length; i++)
            {
                Vector3 p = part.P[i];
                uvs[i] = new Vector2(Mathf.Atan2(p.y - LR2Mk18FrontGeo.BoreY, p.x) / (2f * Mathf.PI) + 0.5f, p.z / LR2Mk18FrontGeo.TipZ);
                Vector3 n = part.N[i];
                Vector3 along = Mathf.Abs(n.z) < 0.9f ? Vector3.forward : Vector3.right;
                Vector3 t = LR2Mk18FrontGeo.Unit(along - n * Vector3.Dot(n, along));
                tangents[i] = new Vector4(t.x, t.y, t.z, 1f);
            }
            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(LongBarrelMeshPath) };
            mesh.SetVertices(part.P);
            mesh.SetNormals(part.N);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(part.T, 0, true);
            mesh.RecalculateUVDistributionMetrics();
            return mesh;
        }

        private static Matrix4x4[] BuildSkinMatrices(Transform weaponRoot, SkinnedMeshRenderer smr, Mesh mesh)
        {
            var bones = smr.bones;
            var bps = mesh.bindposes;
            var mats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                Transform bt = bones[b] != null ? bones[b] : smr.transform;
                Matrix4x4 bp = b < bps.Length ? bps[b] : Matrix4x4.identity;
                mats[b] = weaponRoot.worldToLocalMatrix * bt.localToWorldMatrix * bp;
            }
            return mats;
        }

        private static Matrix4x4 EvalSkinMat(Matrix4x4[] skinMats, BoneWeight[] weights, int i)
        {
            if (i >= weights.Length || skinMats.Length == 0) return Matrix4x4.identity;
            var bw = weights[i];
            Matrix4x4 m = ScaleMat(skinMats[bw.boneIndex0], bw.weight0);
            if (bw.weight1 > 0f && bw.boneIndex1 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex1], bw.weight1);
            if (bw.weight2 > 0f && bw.boneIndex2 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex2], bw.weight2);
            if (bw.weight3 > 0f && bw.boneIndex3 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex3], bw.weight3);
            return m;
        }

        private static Matrix4x4 ScaleMat(Matrix4x4 m, float s)
        {
            for (int r = 0; r < 16; r++) m[r] *= s;
            return m;
        }

        private static void AddMat(ref Matrix4x4 dst, Matrix4x4 src, float s)
        {
            for (int r = 0; r < 16; r++) dst[r] += src[r] * s;
        }
    }
}
#endif
