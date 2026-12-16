using System;
using System.Collections.Generic;
using System.IO;
using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.FX;
using LR2.Weapons;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// B247: Generates side-view silhouette PNG sprites from the weapon prefabs in <c>Assets/LR2/Prefabs/Weapons</c>
    /// using an orthographic 4x4 supersampled software rasteriser (no camera or render pipeline needed).
    /// </summary>
    public static class LR2HudIconBuilder
    {
        private const string WeaponsPrefabDir = "Assets/LR2/Prefabs/Weapons";
        private const string OutputDir = "Assets/LR2/Resources/LR2/UI/Icons";
        private const int GunWidth = 512;
        private const int GunMargin = 8;
        private const int ItemMaxSide = 192;
        private const int ItemMargin = 6;
        private const int SubSamples = 4;

        private struct Tri2D
        {
            public float u0, v0, u1, v1, u2, v2;
        }

        [MenuItem("LR2/UI/Build HUD icons", priority = 222)]
        public static void BuildIcons()
        {
            Directory.CreateDirectory(OutputDir);
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { WeaponsPrefabDir });
            if (guids == null || guids.Length == 0)
            {
                Debug.LogWarning("[LR2HudIconBuilder] No weapon prefabs found under " + WeaponsPrefabDir);
                return;
            }

            int built = 0;
            foreach (string guid in guids)
            {
                string prefabPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(prefabPath)) continue;

                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null) continue;
                try
                {
                    // Keep any prefab root scale (e.g. knife 100x centimetre mesh), zero only position and rotation.
                    root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                    var firearm = root.GetComponent<LR2Firearm>();
                    if (firearm != null)
                    {
                        string key = ResolveFirearmKey(firearm, root.name);
                        PrepareFirearmForIcons(root, firearm);

                        BaseAttachment suppressor = FindSuppressorAttachment(root, firearm);
                        SetBarrelAttachmentState(firearm, suppressor, false);
                        if (RenderAndSave(root, firearm, false, true, OutputDir + $"/Icon_{key}.png"))
                            built++;

                        if (suppressor != null)
                        {
                            SetBarrelAttachmentState(firearm, suppressor, true);
                            if (RenderAndSave(root, firearm, false, true, OutputDir + $"/Icon_{key}_S.png"))
                                built++;
                        }
                        continue;
                    }

                    // The grenade model is a plain capsule with a lever. The HUD's own drawn grenade is easier to recognise, and
                    // HudIcons uses it when there is no Icon_FRAG.
                    if (root.GetComponent<LR2Grenade>() != null)
                    {
                        AssetDatabase.DeleteAsset(OutputDir + "/Icon_FRAG.png");
                        continue;
                    }

                    var melee = root.GetComponent<LR2Melee>();
                    if (melee != null)
                    {
                        string key = NormalizeKey(melee.DisplayName);
                        if (RenderAndSave(root, null, false, false, OutputDir + $"/Icon_{key}.png"))
                            built++;
                        continue;
                    }

                    var torch = root.GetComponent<LR2Torch>();
                    if (torch != null)
                    {
                        string key = NormalizeKey(torch.DisplayName);
                        if (RenderAndSave(root, null, false, false, OutputDir + $"/Icon_{key}.png"))
                            built++;
                        continue;
                    }

                    var item = root.GetComponent<LR2Item>();
                    if (item != null)
                    {
                        string key = NormalizeKey(item.DisplayName);
                        if (RenderAndSave(root, null, false, false, OutputDir + $"/Icon_{key}.png"))
                            built++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[LR2HudIconBuilder] Built {built} HUD icon sprite(s) in {OutputDir}");
        }

        private static string ResolveFirearmKey(LR2Firearm firearm, string fallbackName)
        {
            string raw = firearm.Definition != null && !string.IsNullOrEmpty(firearm.Definition.displayName)
                ? firearm.Definition.displayName
                : firearm.DisplayName;
            if (string.IsNullOrEmpty(raw)) raw = fallbackName;
            return NormalizeKey(raw);
        }

        private static string NormalizeKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "UNKNOWN";
            var chars = new char[raw.Length];
            int count = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == ' ' || c == '-') continue;
                chars[count++] = char.ToUpperInvariant(c);
            }
            return count > 0 ? new string(chars, 0, count) : "UNKNOWN";
        }

        private static void PrepareFirearmForIcons(GameObject root, LR2Firearm firearm)
        {
            var so = new SerializedObject(firearm);

            // Switch to iron sights mesh and show iron-sight-only parts (e.g. LR2_IronRearSight).
            var primarySmr = so.FindProperty("primaryBodyRenderer")?.objectReferenceValue as SkinnedMeshRenderer;
            var ironMesh = so.FindProperty("ironSightsMesh")?.objectReferenceValue as Mesh;
            var ironMatsProp = so.FindProperty("ironSightsMaterials");
            if (primarySmr != null && ironMesh != null)
            {
                primarySmr.sharedMesh = ironMesh;
                if (ironMatsProp != null && ironMatsProp.isArray && ironMatsProp.arraySize == ironMesh.subMeshCount && ironMesh.subMeshCount > 0)
                {
                    var mats = new Material[ironMatsProp.arraySize];
                    for (int i = 0; i < mats.Length; i++)
                        mats[i] = ironMatsProp.GetArrayElementAtIndex(i).objectReferenceValue as Material;
                    primarySmr.sharedMaterials = mats;
                }
            }

            var ironOnlyProp = so.FindProperty("ironSightOnlyObjects");
            if (ironOnlyProp != null && ironOnlyProp.isArray)
            {
                for (int i = 0; i < ironOnlyProp.arraySize; i++)
                {
                    var go = ironOnlyProp.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                    if (go != null) go.SetActive(true);
                }
            }

            // Hide all optional optics / sights (iron sights stay visible).
            foreach (var sa in root.GetComponentsInChildren<ScopeAttachment>(true))
                if (sa != null) sa.gameObject.SetActive(false);

            foreach (var tf in root.GetComponentsInChildren<Transform>(true))
            {
                if (tf == null || tf == root.transform) continue;
                string n = tf.name;
                if (n == "LR2_UnifiedScopes" || n == "1P29" || n == "SideScope" || n == "RMRMount" ||
                    n == "LR2_SightGlass" || n == "LR2_Crosshair" || n.StartsWith("LR2_Scope_", StringComparison.Ordinal))
                    tf.gameObject.SetActive(false);
            }

            // The laser unit is on every gun and says nothing about which one it is.
            var laser = root.transform.Find("LR2_LaserDevice");
            if (laser != null) laser.gameObject.SetActive(false);

            // Keep only the active grip attachment (usually index 0 = Empty).
            ApplyActiveGroupIndex(so.FindProperty("gripAttachments"));
        }

        private static void ApplyActiveGroupIndex(SerializedProperty groupProp)
        {
            if (groupProp == null) return;
            var listProp = groupProp.FindPropertyRelative("attachments");
            if (listProp == null || !listProp.isArray || listProp.arraySize == 0) return;
            var idxProp = groupProp.FindPropertyRelative("_activeIndex");
            int activeIdx = idxProp != null ? Mathf.Clamp(idxProp.intValue, 0, listProp.arraySize - 1) : 0;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                var att = listProp.GetArrayElementAtIndex(i).objectReferenceValue as BaseAttachment;
                if (att != null) att.gameObject.SetActive(i == activeIdx);
            }
        }

        private static bool IsSuppressorName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            if (n.StartsWith("empty")) return false;
            return n.Contains("suppress") || n.Contains("supperss") || n.Contains("silenc");
        }

        private static BaseAttachment FindSuppressorAttachment(GameObject root, LR2Firearm firearm)
        {
            var so = new SerializedObject(firearm);
            var barrelProp = so.FindProperty("barrelAttachments");
            var listProp = barrelProp?.FindPropertyRelative("attachments");
            if (listProp != null && listProp.isArray)
            {
                for (int i = 0; i < listProp.arraySize; i++)
                {
                    var att = listProp.GetArrayElementAtIndex(i).objectReferenceValue as BaseAttachment;
                    if (att != null && IsSuppressorName(att.name)) return att;
                }
            }
            foreach (var att in root.GetComponentsInChildren<BaseAttachment>(true))
            {
                if (att != null && !(att is ScopeAttachment) && IsSuppressorName(att.name))
                    return att;
            }
            return null;
        }

        private static void SetBarrelAttachmentState(LR2Firearm firearm, BaseAttachment suppressor, bool enableSuppressor)
        {
            var so = new SerializedObject(firearm);
            var barrelProp = so.FindProperty("barrelAttachments");
            var listProp = barrelProp?.FindPropertyRelative("attachments");
            if (listProp == null || !listProp.isArray || listProp.arraySize == 0)
            {
                if (suppressor != null) suppressor.gameObject.SetActive(enableSuppressor);
                return;
            }

            int activeIdx = barrelProp.FindPropertyRelative("_activeIndex")?.intValue ?? 0;
            BaseAttachment nonSup = null;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                var att = listProp.GetArrayElementAtIndex(i).objectReferenceValue as BaseAttachment;
                if (att == null || IsSuppressorName(att.name)) continue;
                if (i == activeIdx || nonSup == null) nonSup = att;
            }

            for (int i = 0; i < listProp.arraySize; i++)
            {
                var att = listProp.GetArrayElementAtIndex(i).objectReferenceValue as BaseAttachment;
                if (att == null) continue;
                att.gameObject.SetActive(enableSuppressor ? att == suppressor : att == nonSup);
            }
            if (suppressor != null) suppressor.gameObject.SetActive(enableSuppressor);
        }

        private static bool RenderAndSave(GameObject root, LR2Firearm firearm, bool profileFrontXY, bool isGun, string outPath)
        {
            bool flipZ = false;
            if (firearm != null && firearm.Muzzle != null && firearm.Muzzle != firearm.transform)
                flipZ = firearm.Muzzle.forward.z < -0.5f;

            var tris = new List<Tri2D>(16384);
            CollectTriangles(root, profileFrontXY, flipZ, tris);
            if (tris.Count == 0)
            {
                Debug.LogWarning($"[LR2HudIconBuilder] No visible triangles for {root.name} ({outPath})");
                return false;
            }

            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            for (int i = 0; i < tris.Count; i++)
            {
                var t = tris[i];
                if (t.u0 < minU) minU = t.u0; if (t.u0 > maxU) maxU = t.u0;
                if (t.u1 < minU) minU = t.u1; if (t.u1 > maxU) maxU = t.u1;
                if (t.u2 < minU) minU = t.u2; if (t.u2 > maxU) maxU = t.u2;
                if (t.v0 < minV) minV = t.v0; if (t.v0 > maxV) maxV = t.v0;
                if (t.v1 < minV) minV = t.v1; if (t.v1 > maxV) maxV = t.v1;
                if (t.v2 < minV) minV = t.v2; if (t.v2 > maxV) maxV = t.v2;
            }

            // Items stand upright in their prefabs. Beside a rifle a lying knife is read faster, so tall ones are laid on their
            // side with the tip to the left, where the guns point.
            if (!isGun && maxV - minV > maxU - minU)
            {
                for (int i = 0; i < tris.Count; i++)
                {
                    var t = tris[i];
                    (t.u0, t.v0) = (-t.v0, t.u0);
                    (t.u1, t.v1) = (-t.v1, t.u1);
                    (t.u2, t.v2) = (-t.v2, t.u2);
                    tris[i] = t;
                }
                (minU, maxU, minV, maxV) = (-maxV, -minV, minU, maxU);
            }

            float bw = Mathf.Max(1e-5f, maxU - minU);
            float bh = Mathf.Max(1e-5f, maxV - minV);

            int width, height;
            float scale;
            if (isGun)
            {
                width = GunWidth;
                scale = (GunWidth - 2f * GunMargin) / bw;
                height = Mathf.Clamp(Mathf.CeilToInt(bh * scale + 2f * GunMargin), 24, GunWidth);
            }
            else if (bw >= bh)
            {
                width = ItemMaxSide;
                scale = (ItemMaxSide - 2f * ItemMargin) / bw;
                height = Mathf.Clamp(Mathf.CeilToInt(bh * scale + 2f * ItemMargin), 24, ItemMaxSide);
            }
            else
            {
                height = ItemMaxSide;
                scale = (ItemMaxSide - 2f * ItemMargin) / bh;
                width = Mathf.Clamp(Mathf.CeilToInt(bw * scale + 2f * ItemMargin), 24, ItemMaxSide);
            }

            float padX = (width - bw * scale) * 0.5f;
            float padY = (height - bh * scale) * 0.5f;

            int sw = width * SubSamples;
            int sh = height * SubSamples;
            var grid = new bool[sw * sh];

            for (int i = 0; i < tris.Count; i++)
            {
                var t = tris[i];
                float ax = (padX + (t.u0 - minU) * scale) * SubSamples;
                float ay = (padY + (t.v0 - minV) * scale) * SubSamples;
                float bx = (padX + (t.u1 - minU) * scale) * SubSamples;
                float by = (padY + (t.v1 - minV) * scale) * SubSamples;
                float cx = (padX + (t.u2 - minU) * scale) * SubSamples;
                float cy = (padY + (t.v2 - minV) * scale) * SubSamples;
                RasterizeTriangle(grid, sw, sh, ax, ay, bx, by, cx, cy);
            }

            // Widen features thinner than 1.5 px (6 subpixels) while keeping thin gaps open.
            grid = WidenThinFeatures(grid, sw, sh);

            var pixels = new Color32[width * height];
            for (int py = 0; py < height; py++)
            {
                int sy0 = py * SubSamples;
                for (int px = 0; px < width; px++)
                {
                    int sx0 = px * SubSamples;
                    int covered = 0;
                    for (int dy = 0; dy < SubSamples; dy++)
                    {
                        int rowOffset = (sy0 + dy) * sw + sx0;
                        if (grid[rowOffset]) covered++;
                        if (grid[rowOffset + 1]) covered++;
                        if (grid[rowOffset + 2]) covered++;
                        if (grid[rowOffset + 3]) covered++;
                    }
                    byte alpha = (byte)Mathf.RoundToInt(covered * (255f / (SubSamples * SubSamples)));
                    pixels[py * width + px] = new Color32(255, 255, 255, alpha);
                }
            }

            SaveIconSprite(pixels, width, height, outPath);
            return true;
        }

        private static void CollectTriangles(GameObject root, bool profileFrontXY, bool flipZ, List<Tri2D> into)
        {
            Transform muzzle = root.transform.Find("Muzzle");
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                if (r.GetComponentInParent<ScopeAttachment>(true) != null) continue;
                if (r.GetComponentInParent<MuzzleFlash>(true) != null) continue;
                if (r.GetComponentInParent<HeatHazeEmitter>(true) != null) continue;
                if (r.GetComponentInParent<ShellEjector>(true) != null) continue;
                if (muzzle != null && r.transform.IsChildOf(muzzle)) continue;
                if (IsExcludedHierarchy(r.transform, root.transform)) continue;

                try
                {
                    if (r is SkinnedMeshRenderer smr)
                    {
                        if (smr.sharedMesh == null) continue;
                        var bake = new Mesh();
                        try
                        {
                            smr.BakeMesh(bake, true);
                            Vector3[] verts = bake.vertices;
                            Matrix4x4 l2w = smr.transform.localToWorldMatrix;
                            var wVerts = new Vector3[verts.Length];
                            for (int i = 0; i < verts.Length; i++)
                                wVerts[i] = l2w.MultiplyPoint3x4(verts[i]);

                            Material[] mats = smr.sharedMaterials;
                            for (int s = 0; s < bake.subMeshCount; s++)
                            {
                                if (mats != null && s < mats.Length && IsExcludedMaterial(mats[s])) continue;
                                var sub = bake.GetSubMesh(s);
                                if (sub.topology != MeshTopology.Triangles || sub.indexCount < 3) continue;
                                int[] indices = bake.GetTriangles(s);
                                AppendTriangles(wVerts, indices, indices.Length, profileFrontXY, flipZ, into);
                            }
                        }
                        finally
                        {
                            UnityEngine.Object.DestroyImmediate(bake);
                        }
                    }
                    else
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        Matrix4x4 l2w = r.transform.localToWorldMatrix;
                        Material[] mats = r.sharedMaterials;

                        using (var data = Mesh.AcquireReadOnlyMeshData(mf.sharedMesh))
                        {
                            var md = data[0];
                            var verts = new NativeArray<Vector3>(md.vertexCount, Allocator.Temp);
                            try
                            {
                                md.GetVertices(verts);
                                var wVerts = new Vector3[verts.Length];
                                for (int i = 0; i < verts.Length; i++)
                                    wVerts[i] = l2w.MultiplyPoint3x4(verts[i]);

                                for (int s = 0; s < md.subMeshCount; s++)
                                {
                                    if (mats != null && s < mats.Length && IsExcludedMaterial(mats[s])) continue;
                                    var sub = md.GetSubMesh(s);
                                    if (sub.topology != MeshTopology.Triangles || sub.indexCount < 3) continue;
                                    var idx = new NativeArray<int>(sub.indexCount, Allocator.Temp);
                                    try
                                    {
                                        md.GetIndices(idx, s);
                                        AppendTriangles(wVerts, idx, sub.indexCount, profileFrontXY, flipZ, into);
                                    }
                                    finally
                                    {
                                        idx.Dispose();
                                    }
                                }
                            }
                            finally
                            {
                                verts.Dispose();
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[LR2HudIconBuilder] Skipping renderer {r.name} on {root.name}: {e.Message}");
                }
            }
        }

        private static void AppendTriangles(Vector3[] wVerts, int[] indices, int indexCount, bool profileFrontXY, bool flipZ, List<Tri2D> into)
        {
            for (int i = 0; i + 2 < indexCount; i += 3)
            {
                Vector3 p0 = wVerts[indices[i]];
                Vector3 p1 = wVerts[indices[i + 1]];
                Vector3 p2 = wVerts[indices[i + 2]];
                into.Add(ProjectTri(p0, p1, p2, profileFrontXY, flipZ));
            }
        }

        private static void AppendTriangles(Vector3[] wVerts, NativeArray<int> indices, int indexCount, bool profileFrontXY, bool flipZ, List<Tri2D> into)
        {
            for (int i = 0; i + 2 < indexCount; i += 3)
            {
                Vector3 p0 = wVerts[indices[i]];
                Vector3 p1 = wVerts[indices[i + 1]];
                Vector3 p2 = wVerts[indices[i + 2]];
                into.Add(ProjectTri(p0, p1, p2, profileFrontXY, flipZ));
            }
        }

        private static Tri2D ProjectTri(Vector3 p0, Vector3 p1, Vector3 p2, bool profileFrontXY, bool flipZ)
        {
            if (profileFrontXY)
            {
                return new Tri2D
                {
                    u0 = p0.x, v0 = p0.y,
                    u1 = p1.x, v1 = p1.y,
                    u2 = p2.x, v2 = p2.y
                };
            }
            float s = flipZ ? 1f : -1f;
            return new Tri2D
            {
                u0 = p0.z * s, v0 = p0.y,
                u1 = p1.z * s, v1 = p1.y,
                u2 = p2.z * s, v2 = p2.y
            };
        }

        private static bool IsExcludedHierarchy(Transform t, Transform root)
        {
            for (Transform cur = t; cur != null && cur != root; cur = cur.parent)
            {
                string n = cur.name;
                if (n.IndexOf("MuzzleFlash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("LaserBeam", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("LaserDot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("SightGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Crosshair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("HeatHaze", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("BarrelGlow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("UnifiedScopes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    string.Equals(n, "Muzzle", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "Flame", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "FlashLight", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsExcludedMaterial(Material mat)
        {
            if (mat == null) return false;
            if (mat.shader != null)
            {
                string sn = mat.shader.name;
                if (sn == "LR2/SightGlass" || sn == "LR2/ReflexDot" || sn == "LR2/PipScope" ||
                    sn == "LR2/HeatGlow" || sn == "LR2/HeatShimmer" ||
                    sn == "LR2/ParticleLit" || sn == "LR2/ParticleUnlit")
                    return true;
            }
            string mn = mat.name;
            return mn.IndexOf("SightGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   mn.IndexOf("Crosshair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   mn.IndexOf("ReflexMark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   mn.IndexOf("MuzzleFlash", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void RasterizeTriangle(bool[] grid, int sw, int sh,
            float ax, float ay, float bx, float by, float cx, float cy)
        {
            float area2 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (Mathf.Abs(area2) <= 1e-6f) return;
            if (area2 < 0f)
            {
                float tx = bx, ty = by;
                bx = cx; by = cy;
                cx = tx; cy = ty;
            }

            int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx))), 0, sw - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx))), 0, sw - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy))), 0, sh - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))), 0, sh - 1);

            float abx = bx - ax, aby = by - ay;
            float bcx = cx - bx, bcy = cy - by;
            float cax = ax - cx, cay = ay - cy;

            bool hit = false;
            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                int row = y * sw;
                for (int x = x0; x <= x1; x++)
                {
                    if (grid[row + x]) continue;
                    float px = x + 0.5f;
                    if (abx * (py - ay) - aby * (px - ax) >= 0f &&
                        bcx * (py - by) - bcy * (px - bx) >= 0f &&
                        cax * (py - cy) - cay * (px - cx) >= 0f)
                    {
                        grid[row + x] = true;
                        hit = true;
                    }
                }
            }

            // Ensure sub-subpixel thin struts or front sight blades still mark a trace for widening.
            if (!hit)
            {
                float lenAB = Mathf.Sqrt(abx * abx + aby * aby);
                float lenBC = Mathf.Sqrt(bcx * bcx + bcy * bcy);
                float lenCA = Mathf.Sqrt(cax * cax + cay * cay);
                float maxLen = Mathf.Max(lenAB, Mathf.Max(lenBC, lenCA));
                if (maxLen >= 0.8f)
                {
                    float ex0 = ax, ey0 = ay, ex1 = bx, ey1 = by;
                    if (lenBC >= lenAB && lenBC >= lenCA) { ex0 = bx; ey0 = by; ex1 = cx; ey1 = cy; }
                    else if (lenCA >= lenAB && lenCA >= lenBC) { ex0 = cx; ey0 = cy; ex1 = ax; ey1 = ay; }
                    int steps = Mathf.Clamp(Mathf.CeilToInt(maxLen), 1, 256);
                    for (int s = 0; s <= steps; s++)
                    {
                        float t = s / (float)steps;
                        int sx = Mathf.Clamp(Mathf.FloorToInt(Mathf.Lerp(ex0, ex1, t)), 0, sw - 1);
                        int sy = Mathf.Clamp(Mathf.FloorToInt(Mathf.Lerp(ey0, ey1, t)), 0, sh - 1);
                        grid[sy * sw + sx] = true;
                    }
                }
            }
        }

        private static bool[] WidenThinFeatures(bool[] src, int sw, int sh)
        {
            // Two 1-subpixel passes widen features thinner than 1.5 px (6 subpixels) up to ~1.5 px
            // while checking 3 subpixels ahead into empty space so thin gaps (>= 0.75 px) stay open.
            const int targetSubWidth = 6;
            const int gapGuard = 3;
            bool[] cur = src;
            var next = new bool[src.Length];

            for (int pass = 0; pass < 2; pass++)
            {
                Array.Copy(cur, next, cur.Length);
                for (int y = 0; y < sh; y++)
                {
                    int row = y * sw;
                    for (int x = 0; x < sw; x++)
                    {
                        if (cur[row + x]) continue;
                        if (ShouldGrowFrom(cur, sw, sh, x, y, 1, 0, targetSubWidth, gapGuard) ||
                            ShouldGrowFrom(cur, sw, sh, x, y, -1, 0, targetSubWidth, gapGuard) ||
                            ShouldGrowFrom(cur, sw, sh, x, y, 0, 1, targetSubWidth, gapGuard) ||
                            ShouldGrowFrom(cur, sw, sh, x, y, 0, -1, targetSubWidth, gapGuard))
                        {
                            next[row + x] = true;
                        }
                    }
                }
                Array.Copy(next, cur, cur.Length);
            }
            return cur;
        }

        private static bool ShouldGrowFrom(bool[] grid, int sw, int sh, int x, int y, int dx, int dy, int targetSubWidth, int gapGuard)
        {
            int nx = x + dx, ny = y + dy;
            if (nx < 0 || nx >= sw || ny < 0 || ny >= sh || !grid[ny * sw + nx]) return false;

            int run = 0;
            for (int k = 1; k <= targetSubWidth; k++)
            {
                int rx = x + dx * k, ry = y + dy * k;
                if (rx < 0 || rx >= sw || ry < 0 || ry >= sh || !grid[ry * sw + rx]) break;
                run++;
            }
            if (run >= targetSubWidth) return false;

            for (int k = 1; k <= gapGuard; k++)
            {
                int gx = x - dx * k, gy = y - dy * k;
                if (gx >= 0 && gx < sw && gy >= 0 && gy < sh && grid[gy * sw + gx]) return false;
            }
            return true;
        }

        private static void SaveIconSprite(Color32[] pixels, int width, int height, string outPath)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(outPath) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
        }
    }
}
