using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LR2.World.Detail;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// 12-23: the CC0 models of Poly Haven in Assets/LR2/Props/CC0/&lt;id&gt; (list: <see cref="DetailModel.All"/>, sources and licence:
    /// THIRD_PARTY_ASSETS.md). Sets how the files are read and makes from them one mesh with its Mesh LOD levels each, HDRP/Lit materials and the catalogue Resources/LR2/LR2DetailModelSet.asset that the game reads.
    /// The size of every model is measured against the list, so a wrong scale or axis stops the build here and not on the map.
    /// <para>The levels come with the file as objects id_L1 to id_L4. Closed bodies (<see cref="DetailModel.Whole"/>) get theirs from Unity's own
    /// generator, the one behind ModelImporter.generateMeshLods; <c>-lr2Cc0Generated</c> uses it for all, to compare.</para>
    /// Batch: -executeMethod LR2.EditorTools.LR2Cc0Import.BuildBatch (exit code 0 or 1, table in Logs/LR2_Lods/Cc0Models.txt).
    /// </summary>
    public static class LR2Cc0Import
    {
        private const string Folder = "Assets/LR2/Props/CC0/", Made = Folder + "Made", SetPath = "Assets/LR2/Resources/" + LR2DetailModelSet.Path + ".asset";
        /// <summary>Most that a side of the box may differ from the list.</summary>
        private const float Slack = 0.012f;

        /// <summary>Raise when the settings below change.</summary>
        private const string Set = "lr2cc0-1";

        /// <summary>How the files of a model are read. Set from here and not by an AssetPostprocessor: a new one of those makes Unity import every
        /// picture and model of the project again.</summary>
        private static void Settings(DetailModel m)
        {
            string folder = Folder + m.Id;
            foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid), mark = Set + ":" + m.Texture;
                var importer = AssetImporter.GetAtPath(path);
                if (importer == null || importer.userData == mark) continue;
                if (importer is ModelImporter model) Model(model);
                else if (importer is TextureImporter texture) Texture(texture, Path.GetFileNameWithoutExtension(path), m.Texture);
                else continue;
                importer.userData = mark;
                importer.SaveAndReimport();
            }
        }

        private static void Model(ModelImporter i)
        {
            i.globalScale = 1f;
            i.useFileScale = true;
            i.importAnimation = false;
            i.animationType = ModelImporterAnimationType.None;
            i.importCameras = i.importLights = i.importBlendShapes = i.importVisibility = i.importConstraints = false;
            i.addCollider = false;
            i.isReadable = false;
            i.generateSecondaryUV = false;
            i.importNormals = ModelImporterNormals.Import;
            i.importTangents = ModelImporterTangents.None;
            i.meshCompression = ModelImporterMeshCompression.Off;
            i.weldVertices = true;
            // only for the names of the parts, the real materials are made below
            i.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            i.materialLocation = ModelImporterMaterialLocation.InPrefab;
            i.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            i.materialSearch = ModelImporterMaterialSearch.Local;
        }

        private static void Texture(TextureImporter i, string name, int size)
        {
            bool normal = name.EndsWith("_N", StringComparison.Ordinal), mask = name.EndsWith("_M", StringComparison.Ordinal);
            i.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            i.sRGBTexture = !normal && !mask;
            i.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            i.alphaIsTransparency = false;
            i.isReadable = false;
            i.mipmapEnabled = true;
            i.anisoLevel = 4;
            i.maxTextureSize = mask ? Mathf.Max(256, size / 2) : size;
            i.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        // ------------------------------------------------------------------------------------------------ building

        [MenuItem("LR2/Detail/Import CC0 models")]
        private static void Menu() => Build();

        public static void BuildBatch()
        {
            bool ok = false;
            try { ok = Build(); }
            catch (Exception e) { Debug.LogError("[LR2] CC0 models failed: " + e); }
            Debug.Log("[LR2] CC0 models: " + (ok ? "SUCCESS" : "FAILED"));
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool Build()
        {
            bool generated = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2Cc0Generated") >= 0;
            AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(Made)) AssetDatabase.CreateFolder(Folder.TrimEnd('/'), "Made");
            var entries = new List<LR2DetailModelSet.Entry>();
            var problems = new List<string>();
            var table = new StringBuilder("id          triangles per level                 corners  size in metres          turned  scale    KB  pictures\n");
            double megabytes = 0;
            foreach (var m in DetailModel.All)
            {
                try
                {
                    Settings(m);
                    var mesh = MakeMesh(m, generated, out string note);
                    var mats = new Material[m.Two ? 2 : 1];
                    for (int k = 0; k < mats.Length; k++) mats[k] = MakeMaterial(m, k);
                    entries.Add(new LR2DetailModelSet.Entry { id = m.Id, mesh = mesh, materials = mats });
                    double pictures = Pictures(mats);
                    megabytes += pictures;
                    table.Append(m.Id.PadRight(12)).Append(note).Append(FormattableString.Invariant($"  {pictures:0.0} MB")).Append('\n');
                }
                catch (Exception e) { problems.Add(m.Id + ": " + e.Message); }
            }

            var set = AssetDatabase.LoadAssetAtPath<LR2DetailModelSet>(SetPath);
            if (set == null) { set = ScriptableObject.CreateInstance<LR2DetailModelSet>(); AssetDatabase.CreateAsset(set, SetPath); }
            set.models = entries.ToArray();
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();

            // read it back the way the game does
            set = Resources.Load<LR2DetailModelSet>(LR2DetailModelSet.Path);
            foreach (var m in DetailModel.All)
            {
                var e = set != null ? set.Of(m.Id) : null;
                if (e == null || e.mesh == null || e.materials.Any(x => x == null)) problems.Add(m.Id + ": not in the catalogue");
                else if (e.mesh.isReadable) problems.Add(m.Id + ": the mesh is readable");
                else if (e.mesh.lodCount < 2) problems.Add(m.Id + ": no levels");
            }
            table.Append(FormattableString.Invariant($"{entries.Count} of {DetailModel.All.Length} models, pictures {megabytes:0.0} MB\n"));
            foreach (string p in problems) table.Append("PROBLEM ").Append(p).Append('\n');
            Directory.CreateDirectory("Logs/LR2_Lods");
            File.WriteAllText("Logs/LR2_Lods/Cc0Models.txt", table.ToString());
            if (problems.Count > 0) Debug.LogError("[LR2] CC0 models\n" + table); else Debug.Log("[LR2] CC0 models\n" + table);
            return problems.Count == 0;
        }

        // ------------------------------------------------------------------------------------------------ meshes

        private sealed class Part
        {
            public Vector3[] P, N;
            public Vector2[] U;
            /// <summary>Corners of the triangles for the first and the second material.</summary>
            public readonly List<int>[] T = { new List<int>(), new List<int>() };
        }

        private static Mesh MakeMesh(DetailModel m, bool generated, out string note)
        {
            string path = Folder + m.Id + "/" + m.Id + ".fbx";
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null) throw new Exception(path + " is missing");
            bool make = m.Whole || generated;
            var parts = new List<Part>();
            for (int l = 0; l < (make ? 1 : m.Levels); l++) parts.Add(Read(root, l == 0 ? m.Id : m.Id + "_L" + l));

            // axes and scale: the box has to be the one of the list, else it is turned and scaled until it is
            Box(parts[0], Quaternion.identity, out Vector3 lo, out Vector3 hi);
            float scale = Mathf.Max(m.Size.x, Mathf.Max(m.Size.y, m.Size.z)) / Mathf.Max(1e-6f, Mathf.Max(hi.x - lo.x, Mathf.Max(hi.y - lo.y, hi.z - lo.z)));
            if (Mathf.Abs(scale - 1f) < 0.01f) scale = 1f;
            int turn = -1;
            for (int k = 0; k < 4 && turn < 0; k++)
            {
                Box(parts[0], Quaternion.Euler(0f, k * 90f, 0f), out lo, out hi);
                if (Near(lo * scale, m.Min) && Near(hi * scale, m.Max)) turn = k;
            }
            if (turn < 0) throw new Exception($"its box is {lo:F3} to {hi:F3}, the list says {m.Min:F3} to {m.Max:F3}");
            var q = Quaternion.Euler(0f, turn * 90f, 0f);

            int subs = m.Two ? 2 : 1;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var firsts = new int[parts.Count];
            for (int l = 0; l < parts.Count; l++)
            {
                firsts[l] = points.Count;
                foreach (var p in parts[l].P) points.Add(q * p * scale);
                foreach (var n in parts[l].N) normals.Add((q * n).normalized);
                uvs.AddRange(parts[l].U);
                if (!m.Two && parts[l].T[1].Count > 0) throw new Exception("it has a second material, the list does not know of it");
            }
            var index = new List<int>();
            var ranges = new MeshLodRange[subs][];
            var from = new int[subs + 1];
            for (int s = 0; s < subs; s++)
            {
                from[s] = index.Count;
                ranges[s] = new MeshLodRange[parts.Count];
                for (int l = 0; l < parts.Count; l++)
                {
                    int start = index.Count;
                    foreach (int i in parts[l].T[s]) index.Add(firsts[l] + i);
                    ranges[s][l] = new MeshLodRange((uint)(start - from[s]), (uint)(index.Count - start));
                }
            }
            from[subs] = index.Count;

            string target = Made + "/" + m.Id + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(target);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            else { Readable(mesh, true); mesh.Clear(false); }
            mesh.name = "LR2D " + m.Id;
            mesh.indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            // tangents from plain triangles of all levels, before the levels are named
            mesh.subMeshCount = 1;
            mesh.SetIndices(index, MeshTopology.Triangles, 0, false);
            mesh.RecalculateTangents();
            var box = new Bounds((m.Min + m.Max) * 0.5f, m.Size);
            mesh.subMeshCount = subs;
            for (int s = 0; s < subs; s++)
                mesh.SetSubMesh(s, new SubMeshDescriptor(from[s], from[s + 1] - from[s]) { bounds = box, firstVertex = 0, vertexCount = points.Count }, MeshUpdateFlags.DontRecalculateBounds);
            if (make) MeshLodUtility.GenerateMeshLods(mesh, m.Levels - 1);
            else
            {
                mesh.lodCount = parts.Count;
                for (int s = 0; s < subs; s++) mesh.SetLods(ranges[s], s, MeshUpdateFlags.DontRecalculateBounds);
            }
            mesh.bounds = box;
            // level 1 at DetailModel.First, each further one at twice the distance (as DetailMesh.Curve)
            mesh.lodSelectionCurve = new Mesh.LodSelectionCurve(1f, 1f - Mathf.Log(m.First / (DetailLod.PixelsPerRadian * m.Size.magnitude), 2f));

            var levels = new long[mesh.lodCount];
            for (int l = 0; l < levels.Length; l++) for (int s = 0; s < subs; s++) levels[l] += mesh.GetIndexCount(s, l) / 3;
            for (int l = 1; l < levels.Length; l++) if (levels[l] > levels[l - 1]) throw new Exception("level " + l + " has more triangles than the one before");
            if (Mathf.Abs(levels[0] - m.Triangles) > 2 + m.Triangles / 100) throw new Exception(levels[0] + " triangles, the list says " + m.Triangles);
            float kb = (points.Count * 48f + index.Count * 2f) / 1024f;
            if (isNew) AssetDatabase.CreateAsset(mesh, target);
            Readable(mesh, false);
            EditorUtility.SetDirty(mesh);
            note = string.Join(" / ", levels).PadRight(36) + points.Count.ToString().PadLeft(7) + "  " + FormattableString.Invariant($"{m.Size.x:0.00} x {m.Size.y:0.00} x {m.Size.z:0.00}").PadRight(22)
                + (turn * 90).ToString().PadLeft(6) + FormattableString.Invariant($"  {scale:0.000}  {kb,6:0}");
            return mesh;
        }

        private static void Readable(Mesh mesh, bool on)
        {
            var o = new SerializedObject(mesh);
            var p = o.FindProperty("m_IsReadable");
            if (p == null || p.boolValue == on) return;
            p.boolValue = on;
            o.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool Near(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) < Slack && Mathf.Abs(a.y - b.y) < Slack && Mathf.Abs(a.z - b.z) < Slack;

        private static void Box(Part p, Quaternion q, out Vector3 lo, out Vector3 hi)
        {
            lo = Vector3.one * 1e9f; hi = -lo;
            foreach (var v in p.P) { Vector3 w = q * v; lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w); }
        }

        /// <summary>One object of the file, in the space of the file.</summary>
        private static Part Read(GameObject root, string name)
        {
            // a file with one object has no child: the object is the root
            var filter = root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == name || f.sharedMesh != null && f.sharedMesh.name == name);
            if (filter == null || filter.sharedMesh == null) throw new Exception("no object " + name + " in the file");
            var mesh = filter.sharedMesh;
            Matrix4x4 at = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            if (filter.transform == root.transform) at = Matrix4x4.TRS(Vector3.zero, root.transform.localRotation, root.transform.localScale);
            var turned = at.inverse.transpose;
            var mats = filter.GetComponent<MeshRenderer>().sharedMaterials;
            var part = new Part();
            using (var data = MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                var d = data[0];
                using (var p = new NativeArray<Vector3>(d.vertexCount, Allocator.Temp)) { d.GetVertices(p); part.P = p.ToArray(); }
                using (var n = new NativeArray<Vector3>(d.vertexCount, Allocator.Temp)) { d.GetNormals(n); part.N = n.ToArray(); }
                using (var u = new NativeArray<Vector2>(d.vertexCount, Allocator.Temp)) { d.GetUVs(0, u); part.U = u.ToArray(); }
                for (int s = 0; s < d.subMeshCount; s++)
                {
                    using var t = new NativeArray<int>(d.GetSubMesh(s).indexCount, Allocator.Temp);
                    d.GetIndices(t, s);
                    // the materials of the files are called m0 and m1
                    string mat = s < mats.Length && mats[s] != null ? mats[s].name : "";
                    part.T[mat.StartsWith("m1", StringComparison.Ordinal) || mat.EndsWith("m1", StringComparison.Ordinal) ? 1 : 0].AddRange(t);
                }
            }
            for (int i = 0; i < part.P.Length; i++) { part.P[i] = at.MultiplyPoint3x4(part.P[i]); part.N[i] = turned.MultiplyVector(part.N[i]).normalized; }
            return part;
        }

        // ------------------------------------------------------------------------------------------------ materials

        private static Material MakeMaterial(DetailModel m, int no)
        {
            string id = no == 0 ? m.Id : m.Id + "_2", target = Made + "/M_LR2D_" + id + ".mat";
            var shader = Shader.Find("HDRP/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(target);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, target); }
            mat.shader = shader;
            mat.SetTexture("_BaseColorMap", Picture(m, id + "_D.jpg"));
            mat.SetColor("_BaseColor", new Color(m.Tint.x, m.Tint.y, m.Tint.z, 1f));
            mat.SetTexture("_NormalMap", Picture(m, id + "_N.png"));
            mat.SetFloat("_NormalScale", 1f);
            mat.SetTexture("_MaskMap", Picture(m, id + "_M.png"));
            mat.SetFloat("_MetallicRemapMin", 0f);
            mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f);
            mat.SetFloat("_SmoothnessRemapMax", m.Smooth);
            mat.SetFloat("_AORemapMin", 0.15f);
            mat.SetFloat("_AORemapMax", 1f);
            // thin sheets lost their inner side when they were reduced
            mat.SetFloat("_DoubleSidedEnable", 1f);
            mat.SetFloat("_DoubleSidedNormalMode", 0f);
            mat.enableInstancing = true;
            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D Picture(DetailModel m, string file)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + m.Id + "/" + file);
            if (t == null) throw new Exception(file + " is missing");
            return t;
        }

        private static double Pictures(Material[] mats)
        {
            double mb = 0;
            foreach (var m in mats) foreach (string n in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) { var t = m.GetTexture(n); if (t != null) mb += t.width * (double)t.height * 4 / 3 / 1048576; }
            return mb;
        }
    }
}
