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
    /// Extends the default bare barrel of <c>LR2_Mk18</c> by +145 mm (muzzle from 0.3724 m to 0.5174 m, between
    /// AK-12 0.509 m and FAL 0.531 m) so sustained-fire overheat glow (<see cref="LR2.FX.LR2GunFx"/> / LR2/HeatGlow)
    /// is clearly visible past the quad-rail handguard (ends at 0.324 m).
    /// Idempotent: shifts the disconnected A2 flash-hider island to <see cref="TargetTipZ"/> on every body mesh the gun can
    /// show, bridges the exposed span with a procedural turned-steel M4A1/SOCOM barrel (<c>Mk18_LongBarrel</c>), moves
    /// <c>Supperssor_Mk18</c> to <see cref="TargetSuppressorZ"/>, updates SMR localBounds, and re-seats <c>Muzzle</c>.
    /// The meshes on screen are the baked copies the firearm points to (Generated/GunSurface, see LR2GunSurface), not only the
    /// two in Data: both kinds are extended. A new gun-surface bake afterwards puts the muzzle soot on the new tip.
    /// </summary>
    public static class LR2Mk18BarrelBuilder
    {
        public const string PrefabPath = "Assets/LR2/Prefabs/Weapons/LR2_Mk18.prefab";
        public const string ScopedMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_ScopedNoIrons.asset";
        public const string IronsMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_IronsNewRear.asset";
        public const string LongBarrelMeshPath = "Assets/LR2/Data/Weapons/Meshes/Mesh_Mk18_LongBarrel.asset";
        public const string SteelMatPath = "Assets/LR2/Resources/LR2/FX/M_FX_SuppressorSteel.mat";
        public const string LongBarrelObjectName = LR2.FX.LR2GunFx.LongBarrelName;

        private const float TargetTipZ = 0.5174f;          // 0.3724 + 0.145 m (19.3 cm exposed past handguard at 0.324 m)
        private const float TargetSuppressorZ = 0.4768f;   // 0.3318 + 0.145 m
        private const float BoreY = 0.0100f;
        private const float MinIslandZ = 0.312f;
        private const float MaxIslandRadius = 0.024f;
        private const int RadialSegments = 28;

        // Turned-steel M4A1/SOCOM barrel profile (weapon-root z, radius in metres). All radii stay < barrelGlowRadius (0.0125 m).
        private static readonly Vector2[] Profile =
        {
            new Vector2(0.316f, 0.0094f), // tucked 8 mm inside handguard / gas block
            new Vector2(0.340f, 0.0094f),
            new Vector2(0.344f, 0.0082f),
            new Vector2(0.388f, 0.0082f), // long exposed barrel tube
            new Vector2(0.391f, 0.0096f),
            new Vector2(0.415f, 0.0096f), // M203 shoulder
            new Vector2(0.418f, 0.0078f),
            new Vector2(0.436f, 0.0078f), // M203 step cut
            new Vector2(0.439f, 0.0093f),
            new Vector2(0.462f, 0.0093f),
            new Vector2(0.463f, 0.0102f),
            new Vector2(0.466f, 0.0102f), // crush-washer collar
            new Vector2(0.467f, 0.0080f),
            new Vector2(0.472f, 0.0080f), // tenon tucked 6.5 mm into shifted A2 flash hider (starts at 0.4655 m)
        };

        [MenuItem("LR2/Weapons/Extend MK18 Default Barrel")]
        public static void RebuildMenu()
        {
            string summary = Apply();
            Debug.Log("[LR2Mk18BarrelBuilder] " + summary);
        }

        public static string Apply()
        {
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (contents == null)
                throw new InvalidOperationException($"Failed to load prefab: {PrefabPath}");
            try
            {
                string summary = ApplyToPrefab(contents);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool saved);
                if (!saved)
                    throw new InvalidOperationException($"Failed to save prefab: {PrefabPath}");
                AssetDatabase.SaveAssets();
                return summary;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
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

            // What the game puts on that renderer: baked copies after a gun-surface bake, the Data meshes before one.
            var shownScoped = so?.FindProperty("scopedNoIronsMesh").objectReferenceValue as Mesh;
            var shownIron = so?.FindProperty("ironSightsMesh").objectReferenceValue as Mesh;
            var paths = new List<string> { ScopedMeshPath, IronsMeshPath };
            foreach (var shown in new[] { shownScoped, shownIron })
            {
                if (shown == null) continue;
                string path = AssetDatabase.GetAssetPath(shown);
                // only mesh assets of the project's own can be rewritten; a model file of a pack stays as it is
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    Debug.LogWarning($"[LR2Mk18BarrelBuilder] {shown.name} ({path}) is not a mesh asset: its flash hider stays short.");
                else if (!paths.Contains(path)) paths.Add(path);
            }
            var notes = new List<string>(paths.Count);
            foreach (string path in paths)
                notes.Add($"{path}: {ExtendMeshFlashHider(root.transform, smr, path)}");
            // read again: the meshes were saved and imported anew
            so?.Update();
            shownScoped = so?.FindProperty("scopedNoIronsMesh").objectReferenceValue as Mesh;
            shownIron = so?.FindProperty("ironSightsMesh").objectReferenceValue as Mesh;

            // Generate / refresh the procedural turned-steel barrel bridge mesh.
            Mesh barrelMesh = BuildLongBarrelMesh();
            barrelMesh.name = Path.GetFileNameWithoutExtension(LongBarrelMeshPath);
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(barrelMesh, LongBarrelMeshPath);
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
            // A baked copy of this same shape stays on (with its surface material); anything else gets the plain steel mesh.
            var worn = mf.sharedMesh;
            bool baked = worn != null && AssetDatabase.GetAssetPath(worn).StartsWith(LR2GunSurface.OutDir + "/", StringComparison.Ordinal)
                         && (worn.bounds.center - savedBarrelMesh.bounds.center).sqrMagnitude < 1e-8f
                         && (worn.bounds.size - savedBarrelMesh.bounds.size).sqrMagnitude < 1e-8f;
            if (!baked)
            {
                mf.sharedMesh = savedBarrelMesh;
                mr.sharedMaterial = steelMat;
            }
            mr.renderingLayerMask = smr.renderingLayerMask;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            // Shift suppressor mount point idempotently so attaching Supperssor_Mk18 seats over the moved flash hider.
            Transform suppTf = root.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t != null && t.name == "Supperssor_Mk18");
            string suppNote = "Supperssor_Mk18 not found";
            if (suppTf != null)
            {
                var lp = suppTf.localPosition;
                suppTf.localPosition = new Vector3(lp.x, lp.y, TargetSuppressorZ);
                suppNote = $"Supperssor_Mk18.z={suppTf.localPosition.z:F4}";
            }

            // The renderer keeps the mesh the firearm shows with a sight (its materials are made for that one), and its bounds
            // cover both variants, so culling never clips the extended muzzle.
            var look = shownScoped != null ? shownScoped : AssetDatabase.LoadAssetAtPath<Mesh>(ScopedMeshPath);
            if (look != null)
            {
                if (smr.sharedMesh == null || smr.sharedMesh.name == look.name)
                    smr.sharedMesh = look;
                var bounds = look.bounds;
                if (shownIron != null) bounds.Encapsulate(shownIron.bounds);
                // 4 mm of room on every side, in the units of the root bone (the body mesh is stored at a hundredth of its size)
                var space = smr.rootBone != null ? smr.rootBone : smr.transform;
                bounds.Expand(0.008f / Mathf.Max(1e-4f, Mathf.Abs(space.lossyScale.x)));
                smr.localBounds = bounds;
            }
            EditorUtility.SetDirty(smr);

            // Re-seat Muzzle on the extended flash hider tip.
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

        private static string ExtendMeshFlashHider(Transform weaponRoot, SkinnedMeshRenderer smr, string meshPath)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
                throw new InvalidOperationException($"Mesh asset not found: {meshPath}");

            var skinMats = BuildSkinMatrices(weaponRoot, smr, mesh);
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            var wp = new Vector3[verts.Length];
            float maxZ = float.NegativeInfinity;

            for (int i = 0; i < verts.Length; i++)
            {
                var m = EvalSkinMat(skinMats, weights, i);
                wp[i] = m.MultiplyPoint3x4(verts[i]);
                if (wp[i].z > maxZ) maxZ = wp[i].z;
            }

            float shiftZ = TargetTipZ - maxZ;
            if (Mathf.Abs(shiftZ) < 0.002f)
                return $"already extended (maxZ={maxZ:F4})";

            // Weld coincident vertex positions (0.1 mm quantization) so split-normal seams on the flash hider stay connected.
            var posGroups = new Dictionary<Vector3Int, List<int>>(verts.Length);
            for (int i = 0; i < wp.Length; i++)
            {
                var key = new Vector3Int(
                    Mathf.RoundToInt(wp[i].x * 10000f),
                    Mathf.RoundToInt(wp[i].y * 10000f),
                    Mathf.RoundToInt(wp[i].z * 10000f));
                if (!posGroups.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    posGroups[key] = list;
                }
                list.Add(i);
            }

            var adj = new List<int>[verts.Length];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>(6);
            void Link(int a, int b) { adj[a].Add(b); adj[b].Add(a); }

            var inFull = new bool[verts.Length];   // drawn by the full mesh (level 0)
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tris = mesh.GetTriangles(sm, 0, true);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    Link(a, b); Link(b, c); Link(c, a);
                    inFull[a] = inFull[b] = inFull[c] = true;
                }
            }
            foreach (var group in posGroups.Values)
            {
                if (group.Count <= 1) continue;
                int rootIdx = group[0];
                for (int g = 1; g < group.Count; g++) Link(rootIdx, group[g]);
            }

            var visited = new bool[verts.Length];
            var queue = new Queue<int>();
            for (int i = 0; i < wp.Length; i++)
            {
                if (wp[i].z > maxZ - 0.025f)
                {
                    visited[i] = true;
                    queue.Enqueue(i);
                }
            }

            var island = new List<int>(512);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                island.Add(cur);

                var neighbors = adj[cur];
                for (int k = 0; k < neighbors.Count; k++)
                {
                    int nxt = neighbors[k];
                    if (!visited[nxt])
                    {
                        visited[nxt] = true;
                        queue.Enqueue(nxt);
                    }
                }
            }

            // A mesh with levels (LR2CarriedLods) has vertices that only its coarser levels draw; those on the flash hider move with
            // it. A full-mesh vertex is never taken in this way, so a coarse triangle cannot spread the island over the gun.
            for (bool grew = mesh.lodCount > 1; grew;)
            {
                grew = false;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                    for (int lod = 1; lod < mesh.lodCount; lod++)
                    {
                        var tris = mesh.GetTriangles(sm, lod, true);
                        for (int t = 0; t + 2 < tris.Length; t += 3)
                        {
                            if (!visited[tris[t]] && !visited[tris[t + 1]] && !visited[tris[t + 2]]) continue;
                            for (int k = t; k < t + 3; k++)
                            {
                                int v = tris[k];
                                if (visited[v] || inFull[v]) continue;
                                visited[v] = true;
                                island.Add(v);
                                grew = true;
                            }
                        }
                    }
            }

            float islandMinZ = float.PositiveInfinity;
            float islandMaxR = 0f;
            foreach (int i in island)
            {
                var p = wp[i];
                if (p.z < islandMinZ) islandMinZ = p.z;
                float r = Mathf.Sqrt(p.x * p.x + (p.y - BoreY) * (p.y - BoreY));
                if (r > islandMaxR) islandMaxR = r;
            }

            if (island.Count == 0)
                throw new InvalidOperationException($"{meshPath}: empty flash-hider island.");
            if (islandMinZ < MinIslandZ || islandMaxR > MaxIslandRadius)
            {
                throw new InvalidOperationException(
                    $"{meshPath}: flash-hider island safety check failed! count={island.Count}, minZ={islandMinZ:F4} (min {MinIslandZ:F4}), maxR={islandMaxR:F4} (max {MaxIslandRadius:F4}). Aborting without modifying mesh.");
            }

            var copy = UnityEngine.Object.Instantiate(mesh);
            var deltaWorld = new Vector3(0f, 0f, shiftZ);
            for (int k = 0; k < island.Count; k++)
            {
                int idx = island[k];
                var m = EvalSkinMat(skinMats, weights, idx);
                verts[idx] += m.inverse.MultiplyVector(deltaWorld);
            }
            copy.vertices = verts;
            copy.RecalculateBounds();
            copy.name = Path.GetFileNameWithoutExtension(meshPath);
            int levels = mesh.lodCount;
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(copy, meshPath);
            UnityEngine.Object.DestroyImmediate(copy);
            int levelsNow = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath).lodCount;
            if (levelsNow != levels)
                Debug.LogWarning($"[LR2Mk18BarrelBuilder] {meshPath}: {levelsNow} levels after saving, {levels} before. Run LR2CarriedLods.BakeBatch.");

            return $"shifted {island.Count} verts by +{shiftZ:F4}m ({islandMinZ:F4}..{maxZ:F4} -> {islandMinZ + shiftZ:F4}..{TargetTipZ:F4}, maxR={islandMaxR:F4})";
        }

        private static Mesh BuildLongBarrelMesh()
        {
            var verts = new List<Vector3>(Profile.Length * (RadialSegments + 1) * 2 + 64);
            var uvs = new List<Vector2>(verts.Capacity);
            var tris = new List<int>(Profile.Length * RadialSegments * 6 + 128);

            float zMin = Profile[0].x;
            float zMax = Profile[Profile.Length - 1].x;
            float zSpan = Mathf.Max(0.001f, zMax - zMin);

            void AddRingPair(float z0, float r0, float z1, float r1)
            {
                int start = verts.Count;
                float v0 = (z0 - zMin) / zSpan;
                float v1 = (z1 - zMin) / zSpan;
                for (int s = 0; s <= RadialSegments; s++)
                {
                    float u = s / (float)RadialSegments;
                    float ang = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang);
                    float sy = Mathf.Sin(ang);
                    verts.Add(new Vector3(cx * r0, BoreY + sy * r0, z0));
                    uvs.Add(new Vector2(u, v0));
                    verts.Add(new Vector3(cx * r1, BoreY + sy * r1, z1));
                    uvs.Add(new Vector2(u, v1));
                }
                for (int s = 0; s < RadialSegments; s++)
                {
                    int a = start + s * 2;
                    int b = a + 1;
                    int c = a + 2;
                    int d = a + 3;
                    // Outward winding around +Z axis.
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            void AddCap(float z, float r, bool front)
            {
                int centerIdx = verts.Count;
                verts.Add(new Vector3(0f, BoreY, z));
                uvs.Add(new Vector2(0.5f, front ? 1f : 0f));
                int ringStart = verts.Count;
                for (int s = 0; s <= RadialSegments; s++)
                {
                    float u = s / (float)RadialSegments;
                    float ang = u * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(ang) * r, BoreY + Mathf.Sin(ang) * r, z));
                    uvs.Add(new Vector2(u, front ? 1f : 0f));
                }
                for (int s = 0; s < RadialSegments; s++)
                {
                    int i0 = ringStart + s;
                    int i1 = i0 + 1;
                    // wound like the tube's sides: the front cap faces +Z, the rear one -Z
                    if (front) { tris.Add(centerIdx); tris.Add(i0); tris.Add(i1); }
                    else { tris.Add(centerIdx); tris.Add(i1); tris.Add(i0); }
                }
            }

            // Build each segment with its own rings at sharp step shoulders (|dr| > 0.0005) so bevels catch crisp specular highlights.
            AddCap(Profile[0].x, Profile[0].y, false);
            for (int i = 0; i < Profile.Length - 1; i++)
            {
                var p0 = Profile[i];
                var p1 = Profile[i + 1];
                AddRingPair(p0.x, p0.y, p1.x, p1.y);
            }
            AddCap(Profile[Profile.Length - 1].x, Profile[Profile.Length - 1].y, true);

            var mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(LongBarrelMeshPath),
                vertices = verts.ToArray(),
                uv = uvs.ToArray(),
                triangles = tris.ToArray()
            };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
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
