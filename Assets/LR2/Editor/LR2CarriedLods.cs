using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Levels for what people carry and wear (12-23). A gun of 12,000 triangles and a soldier of many thousands are drawn in full at 60 m, for up to 12 people and
    /// once more for each shadow. The first level is not touched, the vertices keep their numbers and new ones come after them, so bones, marks,
    /// wear and everything that reads these meshes stay as they are. Guns are rigid parts: vertices of different bones never grow together.
    /// - <c>BakeBatch</c>: guns and attachments. Changes the generated copies in Assets/LR2/Generated/GunSurface (not in git); a new bake of the gun
    ///   surfaces takes the levels away, so run it after that.
    /// - <c>SoldiersBatch</c>: copies of the two soldier meshes with levels go to GunSurface/Soldier (not in git, they come from a pack) and the two
    ///   soldier prefabs point to them. The model files are not touched.
    /// - <c>RemoveBatch</c>: puts back what was there, from _Local/LodBackup.
    /// - <c>TableBatch</c>: only counts.
    /// </summary>
    public static class LR2CarriedLods
    {
        private const string Generated = "Assets/LR2/Generated/GunSurface", Soldiers = Generated + "/Soldier", Backup = "_Local/LodBackup/";
        private const int Enough = 800, Levels = 5;
        private const float Pixels = 0.5f;           // half a pixel: people look at guns and at enemies, and a sight enlarges both
        private static readonly string[] SoldierPrefabs = { "Assets/LR2/Prefabs/Characters/LR2_Soldier_Bot.prefab", "Assets/LR2/Prefabs/Characters/LR2_Soldier_Player.prefab" };

        public static void BakeBatch() => Run("guns", Guns);
        public static void SoldiersBatch() => Run("soldiers", People);
        public static void RemoveBatch() => Run("back", Back);
        public static void TableBatch() => Run("table", t => { t.Append(Table()); return true; });

        [MenuItem("LR2/Verification/Levels: guns and attachments")]
        private static void GunsMenu() => Run("guns", Guns);

        private static void Run(string name, Func<StringBuilder, bool> work)
        {
            var text = new StringBuilder();
            bool ok = false;
            try { ok = work(text); }
            catch (Exception e) { Debug.LogError("[LR2] Levels, " + name + ": " + e); }
            Directory.CreateDirectory("Logs/LR2_Lods");
            File.WriteAllText($"Logs/LR2_Lods/Carried_{name}.txt", text.ToString());
            Debug.Log($"[LR2] Levels, {name}: {(ok ? "SUCCESS" : "FAILED")}\n{text}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // ------------------------------------------------------------------ guns

        private static bool Guns(StringBuilder text)
        {
            bool ok = true;
            var seen = new Dictionary<Mesh, (Renderer r, float scale, string by)>();
            foreach (string path in Prefabs("Assets/LR2/Prefabs/Weapons"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    var mesh = MeshOf(r);
                    if (mesh == null || !AssetDatabase.GetAssetPath(mesh).StartsWith(Generated + "/", StringComparison.Ordinal)) continue;
                    if (LR2MapLods.Triangles(mesh) < Enough) continue;
                    // the largest one decides, when a part sits on several guns
                    float scale = ToWorld(r, mesh)[0].lossyScale.x;
                    if (!seen.TryGetValue(mesh, out var had) || scale > had.scale * 1.01f) seen[mesh] = (r, scale, prefab.name);
                }
            }
            text.AppendLine("triangles\tfrom m\terror mm\tvertices\tname");
            foreach (var (mesh, use) in seen.OrderBy(x => AssetDatabase.GetAssetPath(x.Key), StringComparer.Ordinal))
            {
                string path = AssetDatabase.GetAssetPath(mesh);
                if (mesh.lodCount > 1) { text.AppendLine($"has levels already: {mesh.name}"); continue; }
                var made = Make(mesh, use.r, d => Mathf.Max(1.5f, 4.4f * d), true, text, use.by);
                if (made == null) continue;
                ok &= Replace(path, made, text);
            }
            return ok && seen.Count > 0;
        }

        /// <summary>The numbers of the file change, its identity does not: the prefabs keep their link. CopySerialized would lose the vertices.</summary>
        private static bool Replace(string path, Mesh made, StringBuilder text)
        {
            string keep = Backup + path;
            Directory.CreateDirectory(Path.GetDirectoryName(keep));
            File.Copy(path, keep, true);
            int vertices = made.vertexCount, levels = made.lodCount;
            // under the same file name in a folder of its own: CreateAsset gives the mesh the name of its file, and other steps find gun meshes by name
            string dir = Path.GetDirectoryName(path).Replace('\\', '/'), room = dir + "/LodTemp", temp = room + "/" + Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(room)) AssetDatabase.CreateFolder(dir, "LodTemp");
            AssetDatabase.CreateAsset(made, temp);
            AssetDatabase.SaveAssetIfDirty(made);
            File.Copy(temp, path, true);
            AssetDatabase.DeleteAsset(room);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var now = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (now != null && now.vertexCount == vertices && now.lodCount == levels && now.name == Path.GetFileNameWithoutExtension(path)) return true;
            text.AppendLine("PROBLEM not stored, the old file is back: " + path);
            File.Copy(keep, path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return false;
        }

        // ------------------------------------------------------------------ soldiers

        private static bool People(StringBuilder text)
        {
            if (!AssetDatabase.IsValidFolder(Generated)) { text.AppendLine("the folder of the gun surfaces is missing: bake those first"); return false; }
            if (!AssetDatabase.IsValidFolder(Soldiers)) AssetDatabase.CreateFolder(Generated, "Soldier");
            text.AppendLine("triangles\tfrom m\terror mm\tvertices\tname");
            var made = new Dictionary<(string guid, long id), string>();     // the mesh of the pack, the guid of the copy
            bool ok = true;
            foreach (string path in SoldierPrefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var change = new List<(string from, string to)>();
                foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = r.sharedMesh;
                    if (!r.enabled || mesh == null || mesh.lodCount > 1 || LR2MapLods.Triangles(mesh) < Enough) continue;
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string guid, out long id)) continue;
                    if (!made.TryGetValue((guid, id), out string copy))
                    {
                        // near enough to see seams and folds the soldier is drawn in full; the change to the second level comes at 6 m
                        var m = Make(mesh, r, d => Mathf.Max(6f, 1.3f * d), false, text, prefab.name);
                        if (m == null) continue;
                        string file = $"{Soldiers}/Mesh_{r.name}.asset";
                        AssetDatabase.DeleteAsset(file);
                        AssetDatabase.CreateAsset(m, file);
                        AssetDatabase.SaveAssetIfDirty(m);
                        made[(guid, id)] = copy = AssetDatabase.AssetPathToGUID(file);
                    }
                    change.Add(($"m_Mesh: {{fileID: {id}, guid: {guid}, type: 3}}", $"m_Mesh: {{fileID: 4300000, guid: {copy}, type: 2}}"));
                }
                if (change.Count == 0) { text.AppendLine("nothing to change: " + path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(Backup + path));
                File.Copy(path, Backup + path, true);
                // only the link to the mesh changes in the text of the prefab: no other line moves
                string old = File.ReadAllText(path), now = old;
                foreach (var (from, to) in change) now = now.Replace(from, to);
                File.WriteAllText(path, now);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                bool good = now != old && prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled).All(r => r.sharedMesh != null && r.bones.Length == r.sharedMesh.bindposes.Length);
                if (!good)
                {
                    File.WriteAllText(path, old);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    text.AppendLine("PROBLEM the prefab does not take the copies, it is as before: " + path);
                }
                ok &= good;
            }
            return ok;
        }

        private static bool Back(StringBuilder text)
        {
            if (!Directory.Exists(Backup)) { text.AppendLine("no backup"); return true; }
            foreach (string file in Directory.GetFiles(Backup, "*.*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                string path = file.Replace('\\', '/').Substring(Backup.Length);
                if (!File.Exists(path)) continue;
                File.Copy(file, path, true);
                File.Delete(file);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                text.AppendLine("as before: " + path);
            }
            return true;
        }

        // ------------------------------------------------------------------ one mesh

        private static Mesh Make(Mesh mesh, Renderer r, Func<float, float> first, bool rigid, StringBuilder text, string by)
        {
            var from = LR2LodMesh.Read(mesh);
            if (from == null || mesh.blendShapeCount > 0) { text.AppendLine($"left: {mesh.name} (blend shapes, or not triangles)"); return null; }
            int n = from.P.Length;
            var m = UnityEngine.Object.Instantiate(mesh);
            m.name = mesh.name;
            Readable(m, true);

            var to = ToWorld(r, mesh);
            var weights = r is SkinnedMeshRenderer ? m.boneWeights : null;
            if (weights != null && weights.Length != n) weights = null;
            var turn = new Matrix4x4[n];
            var s = new LR2MeshReduce.Source { P = new Vector3[n], N = new Vector3[n], Uv = from.Uv, Tris = from.Tris, Straight = 0.6f };
            if (rigid && weights != null) s.Part = new int[n];
            for (int i = 0; i < n; i++)
            {
                turn[i] = to[0];
                if (weights == null) { s.P[i] = to[0].MultiplyPoint3x4(from.P[i]); s.N[i] = to[0].MultiplyVector(from.N[i]).normalized; continue; }
                var w = weights[i];
                int bone = w.boneIndex0;
                float most = w.weight0;
                if (w.weight1 > most) { bone = w.boneIndex1; most = w.weight1; }
                if (w.weight2 > most) { bone = w.boneIndex2; most = w.weight2; }
                if (w.weight3 > most) bone = w.boneIndex3;
                turn[i] = to[bone];
                if (rigid) { s.Part[i] = bone + 1; s.P[i] = to[bone].MultiplyPoint3x4(from.P[i]); s.N[i] = to[bone].MultiplyVector(from.N[i]).normalized; continue; }
                Vector3 p = default, d = default;
                void Pull(int b, float by1) { if (by1 <= 0f) return; p += to[b].MultiplyPoint3x4(from.P[i]) * by1; d += to[b].MultiplyVector(from.N[i]) * by1; }
                Pull(w.boneIndex0, w.weight0); Pull(w.boneIndex1, w.weight1); Pull(w.boneIndex2, w.weight2); Pull(w.boneIndex3, w.weight3);
                s.P[i] = p; s.N[i] = d.normalized;
            }
            if (!rigid && weights != null) s.Apart = (a, b) => Apart(weights[a], weights[b]);

            // where a level begins follows from the box of the renderer, how far it may go from the shape itself
            Vector3 lo = s.P[0], hi = lo;
            foreach (var p in s.P) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            float size = (hi - lo).magnitude, begin = first(size), box = Box(r, mesh);
            var result = LR2MeshReduce.Run(s, LR2MapLods.Limits(begin, size, Levels, 0f, Pixels));
            int levels = LR2MeshReduce.Useful(result);
            if (levels < 2 || result.Levels[levels - 1].Count > 0.7f * from.Count) { text.AppendLine($"left: {mesh.name}, {from.Count} triangles, nothing to win"); return null; }

            var lists = new int[levels * from.Tris.Length][];
            for (int l = 0; l < levels; l++)
                for (int k = 0; k < from.Tris.Length; k++) lists[l * from.Tris.Length + k] = l == 0 ? from.Tris[k] : LR2MeshOrder.Triangles(result.Levels[l].Tris[k]);
            var boxes = Enumerable.Range(0, m.subMeshCount).Select(k => m.GetSubMesh(k).bounds).ToArray();
            Grow(m, result.Extra, turn, n);
            LR2LodMesh.Levels(m, lists, from.Tris.Length, boxes, begin, box);
            m.bounds = mesh.bounds;
            Readable(m, mesh.isReadable);

            string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            text.AppendLine($"{string.Join(" / ", result.Levels.Take(levels).Select(l => l.Count))}\t{string.Join(" / ", Enumerable.Range(1, levels - 1).Select(l => F(begin * (1 << (l - 1)))))}\t{string.Join(" / ", result.Levels.Take(levels).Select(l => F(l.Error * 1000f)))}\t{n} to {m.vertexCount}\t{mesh.name} ({by}, box {F(box)} m)");
            return m;
        }

        /// <summary>New vertices after the old ones: copies with a normal and coordinates of their own.</summary>
        private static void Grow(Mesh m, List<(int from, Vector3 normal, Vector2 uv)> extra, Matrix4x4[] turn, int n)
        {
            if (extra.Count == 0) return;
            V[] More<V>(V[] a, Func<(int from, Vector3 normal, Vector2 uv), V, V> own = null)
            {
                if (a == null || a.Length != n) return null;
                var r = new V[n + extra.Count];
                Array.Copy(a, r, n);
                for (int i = 0; i < extra.Count; i++) r[n + i] = own != null ? own(extra[i], a[extra[i].from]) : a[extra[i].from];
                return r;
            }
            Vector3 Local((int from, Vector3 normal, Vector2 uv) e) => turn[e.from].transpose.MultiplyVector(e.normal).normalized;
            var p = More(m.vertices);
            var normals = More(m.normals, (e, _) => Local(e));
            var tangents = More(m.tangents, (e, t) => { Vector3 q = Local(e), v = t; v = (v - q * Vector3.Dot(q, v)).normalized; return new Vector4(v.x, v.y, v.z, t.w); });
            var colours = More(m.colors32);
            var uv = new Vector4[8][];
            var list = new List<Vector4>();
            var wide = new int[8];
            for (int c = 0; c < 8; c++)
            {
                var channel = (UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + c);
                if (!m.HasVertexAttribute(channel)) continue;
                wide[c] = m.GetVertexAttributeDimension(channel);
                m.GetUVs(c, list);
                int k = c;
                uv[c] = More(list.ToArray(), (e, t) => k == 0 ? new Vector4(e.uv.x, e.uv.y, t.z, t.w) : t);
            }
            var weights = More(m.boneWeights);
            var binds = m.bindposes;
            m.Clear(false);
            m.indexFormat = p.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = p;
            if (normals != null) m.normals = normals;
            if (tangents != null) m.tangents = tangents;
            if (colours != null) m.colors32 = colours;
            for (int c = 0; c < 8; c++)
            {
                if (uv[c] == null) continue;
                if (wide[c] <= 2) m.SetUVs(c, uv[c].Select(v => (Vector2)v).ToArray());
                else m.SetUVs(c, uv[c]);
            }
            if (weights != null) m.boneWeights = weights;
            if (binds.Length > 0) m.bindposes = binds;
        }

        /// <summary>From the numbers of the mesh to metres: one matrix, or one for each bone.</summary>
        private static Matrix4x4[] ToWorld(Renderer r, Mesh mesh)
        {
            if (!(r is SkinnedMeshRenderer s) || s.bones.Length == 0) return new[] { r.transform.localToWorldMatrix };
            var binds = mesh.bindposes;
            var bones = s.bones;
            var to = new Matrix4x4[Mathf.Max(binds.Length, bones.Length)];
            for (int b = 0; b < to.Length; b++)
                to[b] = (b < bones.Length && bones[b] != null ? bones[b] : s.transform).localToWorldMatrix * (b < binds.Length ? binds[b] : Matrix4x4.identity);
            return to;
        }

        private static float Box(Renderer r, Mesh mesh)
        {
            if (r is SkinnedMeshRenderer s) return Vector3.Scale(s.localBounds.size, (s.rootBone != null ? s.rootBone : s.transform).lossyScale).magnitude;
            return Vector3.Scale(mesh.bounds.size, r.transform.lossyScale).magnitude;
        }

        /// <summary>0: the same bones carry both. 1: none in common.</summary>
        private static float Apart(BoneWeight a, BoneWeight b)
        {
            float Of(BoneWeight w, int bone) => (w.boneIndex0 == bone ? w.weight0 : 0f) + (w.boneIndex1 == bone ? w.weight1 : 0f) + (w.boneIndex2 == bone ? w.weight2 : 0f) + (w.boneIndex3 == bone ? w.weight3 : 0f);
            float same = Mathf.Min(a.weight0, Of(b, a.boneIndex0)) + Mathf.Min(a.weight1, Of(b, a.boneIndex1)) + Mathf.Min(a.weight2, Of(b, a.boneIndex2)) + Mathf.Min(a.weight3, Of(b, a.boneIndex3));
            return Mathf.Clamp01(1f - same);
        }

        private static void Readable(Mesh m, bool on)
        {
            var o = new SerializedObject(m);
            var flag = o.FindProperty("m_IsReadable");
            if (flag == null || flag.boolValue == on) return;
            flag.boolValue = on;
            o.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;

        private static IEnumerable<string> Prefabs(string folder) =>
            AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal);

        // ------------------------------------------------------------------ count

        /// <summary>Everything people carry, wear and throw, with its triangles and levels.</summary>
        internal static string Table()
        {
            var t = new StringBuilder("triangles, levels, size m, vertices, readable, uses, mesh, file, prefab\n");
            foreach (string folder in new[] { "Weapons", "Characters", "Enemies", "Props", "FX" })
                foreach (string path in Prefabs("Assets/LR2/Prefabs/" + folder))
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) continue;
                    var uses = new Dictionary<Mesh, (int count, float size)>();
                    int drawn = 0;
                    foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                    {
                        var mesh = MeshOf(r);
                        if (mesh == null) continue;
                        uses.TryGetValue(mesh, out var u);
                        uses[mesh] = (u.count + 1, Mathf.Max(u.size, Box(r, mesh)));
                        if (r.enabled && r.gameObject.activeSelf) drawn += Triangles0(mesh);
                    }
                    if (uses.Count == 0) continue;
                    t.AppendLine($"== {prefab.name}: {drawn} triangles in renderers that are on");
                    foreach (var (mesh, u) in uses.OrderByDescending(x => Triangles0(x.Key) * x.Value.count))
                    {
                        int n = Triangles0(mesh);
                        string levels = mesh.lodCount < 2 ? "1" : string.Join("/", Enumerable.Range(0, mesh.lodCount).Select(l => Enumerable.Range(0, mesh.subMeshCount).Sum(s => (int)mesh.GetLod(s, l).indexCount) / 3));
                        string note = n >= Enough && mesh.lodCount < 2 ? "  <- no levels" : n < 100 && u.size > 0.05f ? "  <- few triangles" : "";
                        t.AppendLine($"{n}\t{levels}\t{u.size.ToString("0.00", CultureInfo.InvariantCulture)}\t{mesh.vertexCount}\t{(mesh.isReadable ? "read" : "-")}\t{u.count}x\t{mesh.name}\t{AssetDatabase.GetAssetPath(mesh)}{note}");
                    }
                }
            return t.ToString();
        }

        private static int Triangles0(Mesh m) => LR2MapLods.Triangles(m);
    }
}
