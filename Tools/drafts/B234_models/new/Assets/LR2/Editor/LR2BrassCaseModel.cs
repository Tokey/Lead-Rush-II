using System.Collections.Generic;
using LR2.FX;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// B249: lathe-modelled empty fired cartridge cases (5.56x45, 5.45x39, 7.62x51, .45 ACP) with open 6 mm mouth,
    /// dark inner bottom, extractor groove, rim, and primer pocket with firing-pin dent. Scale 1, <= 400 verts each.
    /// </summary>
    internal static class LR2BrassCaseModel
    {
        private const string MeshDir = "Assets/LR2/Data/Weapons/Meshes";
        private const string MatDir = "Assets/LR2/Materials/FX";
        private const string PrefabDir = "Assets/LR2/Prefabs/FX";
        private const string WeaponPrefabDir = "Assets/LR2/Prefabs/Weapons";
        private const string WeaponDataDir = "Assets/LR2/Data/Weapons";
        private const int Sides = 16;

        private struct CaseSpec
        {
            public string id;
            public float lengthMm, rimMm, bodyBaseMm, bodyTopMm, shoulderStartMm, shoulderEndMm, neckMm;
            public bool steelLacquer;
        }

        private static readonly CaseSpec[] Specs =
        {
            new CaseSpec { id = "556", lengthMm = 44.7f, rimMm = 9.6f,  bodyBaseMm = 9.55f, bodyTopMm = 9.00f, shoulderStartMm = 36.5f, shoulderEndMm = 39.5f, neckMm = 6.4f,  steelLacquer = false },
            new CaseSpec { id = "545", lengthMm = 39.8f, rimMm = 10.0f, bodyBaseMm = 10.0f, bodyTopMm = 9.25f, shoulderStartMm = 31.0f, shoulderEndMm = 33.5f, neckMm = 6.3f,  steelLacquer = true },
            new CaseSpec { id = "762", lengthMm = 51.2f, rimMm = 12.0f, bodyBaseMm = 11.9f, bodyTopMm = 11.5f, shoulderStartMm = 39.6f, shoulderEndMm = 43.5f, neckMm = 8.8f,  steelLacquer = false },
            new CaseSpec { id = "45",  lengthMm = 22.8f, rimMm = 12.2f, bodyBaseMm = 12.1f, bodyTopMm = 12.0f, shoulderStartMm = 22.8f, shoulderEndMm = 22.8f, neckMm = 12.0f, steelLacquer = false },
        };

        private static readonly (string gun, string calibre)[] GunCalibres =
        {
            ("Mk18",  "556"),
            ("AK12",  "545"),
            ("AK74N", "545"),
            ("FAL",   "762"),
            ("Mk23",  "45"),
        };

        public static void BuildPrefabs()
        {
            var mBrass = GetOrCreateLitMaterial(MatDir + "/M_Case_Brass.mat", new Color(0.80f, 0.60f, 0.30f), 1f, 0.62f);
            var mSteel545 = GetOrCreateLitMaterial(MatDir + "/M_Case_Steel545.mat", new Color(0.20f, 0.19f, 0.13f), 0.6f, 0.5f);
            var mInner = GetOrCreateLitMaterial(MatDir + "/M_Case_Inner.mat", new Color(0.05f, 0.05f, 0.05f), 0f, 0.2f);
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/FX_Shell_Rifle.prefab");

            var prefabsByCalibre = new Dictionary<string, GameObject>();
            EnsureFolder(PrefabDir);

            foreach (var s in Specs)
            {
                Mesh mesh = SaveOrReplaceMesh(BuildCaseMesh(s), $"{MeshDir}/Mesh_Case_{s.id}.asset");
                Material caseMat = s.steelLacquer ? mSteel545 : mBrass;

                string prefabName = $"FX_Shell_{s.id}";
                string prefabPath = $"{PrefabDir}/{prefabName}.prefab";
                var go = new GameObject(prefabName);
                go.transform.localScale = Vector3.one;
                go.layer = template != null ? template.layer : LayerMask.NameToLayer("Default");

                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { caseMat, mInner };
                mr.shadowCastingMode = ShadowCastingMode.Off;

                var col = go.AddComponent<CapsuleCollider>();
                col.direction = 1; // along +y
                col.radius = s.bodyBaseMm * 0.0005f;
                col.height = s.lengthMm * 0.001f;
                col.center = Vector3.zero;

                var rb = go.AddComponent<Rigidbody>();
                var tmplRb = template != null ? template.GetComponent<Rigidbody>() : null;
                if (tmplRb != null)
                {
                    rb.mass = tmplRb.mass;
                    rb.linearDamping = tmplRb.linearDamping;
                    rb.angularDamping = tmplRb.angularDamping;
                    rb.interpolation = tmplRb.interpolation;
                    rb.collisionDetectionMode = tmplRb.collisionDetectionMode;
                    rb.useGravity = tmplRb.useGravity;
                    rb.isKinematic = tmplRb.isKinematic;
                }
                else
                {
                    rb.mass = 0.012f;
                    rb.linearDamping = 0.1f;
                    rb.angularDamping = 0.05f;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                }

                var casing = go.AddComponent<ShellCasing>();
                var tmplCasing = template != null ? template.GetComponent<ShellCasing>() : null;
                if (tmplCasing != null) casing.impactSound = tmplCasing.impactSound;

                var saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                Object.DestroyImmediate(go);
                prefabsByCalibre[s.id] = saved;
            }

            foreach (var (gun, cal) in GunCalibres)
            {
                if (!prefabsByCalibre.TryGetValue(cal, out var shellPrefab) || shellPrefab == null) continue;

                string gunPrefabPath = $"{WeaponPrefabDir}/LR2_{gun}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(gunPrefabPath) != null)
                {
                    var root = PrefabUtility.LoadPrefabContents(gunPrefabPath);
                    var ejector = root.GetComponentInChildren<ShellEjector>(true);
                    if (ejector != null)
                    {
                        ejector.ShellPrefab = shellPrefab;
                        EditorUtility.SetDirty(ejector);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, gunPrefabPath);
                    PrefabUtility.UnloadPrefabContents(root);
                }

                string wdPath = $"{WeaponDataDir}/WD_{gun}.asset";
                var wd = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(wdPath);
                if (wd != null)
                {
                    var so = new SerializedObject(wd);
                    var prop = so.FindProperty("shellPrefab");
                    if (prop != null)
                    {
                        prop.objectReferenceValue = shellPrefab;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    EditorUtility.SetDirty(wd);
                }

                Debug.Log($"[LR2] B249 shell case assigned to {gun}: FX_Shell_{cal} ({prefabsByCalibre[cal].GetComponent<MeshFilter>().sharedMesh.vertexCount} verts)");
            }

            AssetDatabase.SaveAssets();
        }

        private static Mesh BuildCaseMesh(CaseSpec s)
        {
            const float mm = 0.001f;
            float len = s.lengthMm * mm;
            float yShift = -len * 0.5f;
            float rRim = s.rimMm * 0.5f * mm;
            float rBody0 = s.bodyBaseMm * 0.5f * mm;
            float rBody1 = s.bodyTopMm * 0.5f * mm;
            float ySh0 = s.shoulderStartMm * mm;
            float ySh1 = s.shoulderEndMm * mm;
            float rNeck = s.neckMm * 0.5f * mm;
            float rGroove = rBody0 - 0.85f * mm;
            float rInner = rNeck - 0.45f * mm;
            float yInnerBottom = len - 6.0f * mm;

            const float rDent = 0.55f * mm;
            const float rPrimer = 2.20f * mm;
            const float yPrimer = 0.15f * mm;
            const float yDent = 0.50f * mm;

            var b = new CaseMeshBuilder();

            // 1. Primer dent + primer face (submesh 0)
            b.CapFanY(0f, yDent + yShift, rDent, yPrimer + yShift, -1f, 0);
            b.RingStrip(new[]
            {
                (rDent, yPrimer + yShift, new Vector2(0f, -1f)),
                (rPrimer, yPrimer + yShift, new Vector2(0f, -1f)),
            }, 0);

            // 2. Primer pocket wall (hard edge, facing inward -r)
            b.RingStrip(new[]
            {
                (rPrimer, yPrimer + yShift, new Vector2(-1f, 0f)),
                (rPrimer, 0f + yShift, new Vector2(-1f, 0f)),
            }, 0);

            // 3. Base flat (hard edge, facing -y)
            b.RingStrip(new[]
            {
                (rPrimer, 0f + yShift, new Vector2(0f, -1f)),
                (rRim - 0.2f * mm, 0f + yShift, new Vector2(0f, -1f)),
            }, 0);

            // 4. Rim + Extractor groove + Body + Shoulder + Neck (smooth normals around, hard edges at corners)
            b.RingStrip(new[]
            {
                (rRim - 0.2f * mm, 0f + yShift, new Vector2(0.707f, -0.707f)),
                (rRim, 0.2f * mm + yShift, new Vector2(1f, 0f)),
                (rRim, 1.2f * mm + yShift, new Vector2(1f, 0f)),
                (rRim - 0.2f * mm, 1.4f * mm + yShift, new Vector2(0.707f, 0.707f)),
                (rGroove, 1.9f * mm + yShift, new Vector2(0.8f, 0.6f)),
                (rGroove, 2.9f * mm + yShift, new Vector2(0.8f, -0.6f)),
                (rBody0, 3.5f * mm + yShift, new Vector2(1f, 0f)),
                (rBody1, ySh0 + yShift, new Vector2(1f, 0f)),
            }, 0);

            if (ySh1 > ySh0 + 0.05f * mm)
            {
                Vector2 shDir = new Vector2(rNeck - rBody1, ySh1 - ySh0).normalized;
                var shN = new Vector2(shDir.y, -shDir.x);
                b.RingStrip(new[]
                {
                    (rBody1, ySh0 + yShift, shN),
                    (rNeck, ySh1 + yShift, shN),
                }, 0);
                b.RingStrip(new[]
                {
                    (rNeck, ySh1 + yShift, new Vector2(1f, 0f)),
                    (rNeck, len + yShift, new Vector2(1f, 0f)),
                }, 0);
            }

            // 5. Mouth top rim (hard edge, facing +y)
            b.RingStrip(new[]
            {
                (rNeck, len + yShift, new Vector2(0f, 1f)),
                (rInner, len + yShift, new Vector2(0f, 1f)),
            }, 0);

            // 6. Visible inner wall 6 mm deep (hard edge, facing inward -r)
            b.RingStrip(new[]
            {
                (rInner, len + yShift, new Vector2(-1f, 0f)),
                (rInner, yInnerBottom + yShift, new Vector2(-1f, 0f)),
            }, 0);

            // 7. Dark bottom inside mouth (submesh 1, facing +y)
            b.CapFanY(0f, yInnerBottom + yShift, rInner, yInnerBottom + yShift, 1f, 1);

            return b.ToMesh($"Mesh_Case_{s.id}");
        }

        private sealed class CaseMeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<int>[] _tris = { new List<int>(), new List<int>() };

            public void RingStrip((float r, float y, Vector2 n2)[] rings, int sub)
            {
                int firstRingStart = _verts.Count;
                for (int k = 0; k < rings.Length; k++)
                {
                    var (r, y, n2) = rings[k];
                    n2.Normalize();
                    for (int i = 0; i < Sides; i++)
                    {
                        float a = i * (2f * Mathf.PI / Sides);
                        float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                        _verts.Add(new Vector3(r * cs, y, r * sn));
                        _normals.Add(new Vector3(n2.x * cs, n2.y, n2.x * sn));
                    }
                }
                for (int k = 0; k < rings.Length - 1; k++)
                {
                    int r0 = firstRingStart + k * Sides;
                    int r1 = r0 + Sides;
                    for (int i = 0; i < Sides; i++)
                    {
                        int next = (i + 1) % Sides;
                        int a = r0 + i, b = r0 + next, c = r1 + next, d = r1 + i;
                        AddTriFacing(a, b, c, sub);
                        AddTriFacing(a, c, d, sub);
                    }
                }
            }

            public void CapFanY(float rCenter, float yCenter, float rEdge, float yEdge, float ny, int sub)
            {
                int centerIdx = _verts.Count;
                _verts.Add(new Vector3(rCenter, yCenter, 0f));
                _normals.Add(new Vector3(0f, ny, 0f));
                int ringStart = _verts.Count;
                for (int i = 0; i < Sides; i++)
                {
                    float a = i * (2f * Mathf.PI / Sides);
                    _verts.Add(new Vector3(rEdge * Mathf.Cos(a), yEdge, rEdge * Mathf.Sin(a)));
                    _normals.Add(new Vector3(0f, ny, 0f));
                }
                for (int i = 0; i < Sides; i++)
                {
                    int next = (i + 1) % Sides;
                    AddTriFacing(centerIdx, ringStart + i, ringStart + next, sub);
                }
            }

            private void AddTriFacing(int a, int b, int c, int sub)
            {
                Vector3 face = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                Vector3 want = _normals[a] + _normals[b] + _normals[c];
                var list = _tris[sub];
                if (Vector3.Dot(face, want) >= 0f) { list.Add(a); list.Add(b); list.Add(c); }
                else { list.Add(a); list.Add(c); list.Add(b); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(_tris[0], 0);
                mesh.SetTriangles(_tris[1], 1);
                var uv = new List<Vector2>(_verts.Count);
                for (int i = 0; i < _verts.Count; i++) uv.Add(new Vector2(_verts[i].x * 40f + 0.5f, _verts[i].y * 40f + 0.5f));
                mesh.SetUVs(0, uv);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static Material GetOrCreateLitMaterial(string path, Color baseColor, float metallic, float smoothness)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            var mat = new Material(Shader.Find("HDRP/Lit"));
            mat.color = baseColor;
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Mesh SaveOrReplaceMesh(Mesh mesh, string path)
        {
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                string keepName = existing.name;
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = keepName;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            if (slash > 0) EnsureFolder(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}
