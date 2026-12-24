#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.HighDefinition;
using L = LR2.EditorTools.LR2SurfLook;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: baked surfaces for the guns. One texture set per gun (colour, mask, normals), made from the gun's own shape:
    /// paint, bluing or anodizing worn to bare metal on the edges and exposed flats, nicks and scratches, dirt in the
    /// hollows, soot at the muzzle. The meshes get texture coordinates of their own for it; both mesh variants of a gun
    /// (with and without iron sights) share the set. Everything written here is rebuilt by <see cref="BakeBatch"/>.
    /// Arguments: -lr2Gun AK12,Mk18 (default all), -lr2SurfSize 2048 (default 8192), -lr2SurfNoApply (textures only).
    /// </summary>
    public static class LR2GunSurface
    {
        public const string OutDir = "Assets/LR2/Generated/GunSurface";
        private static readonly string[] Guns = { "AK12", "AK74N", "Mk18", "FAL", "SVD", "Mk23" };

        public static void BakeBatch()
        {
            int code = 0;
            try
            {
                string list = Arg("-lr2Gun");
                int size = int.TryParse(Arg("-lr2SurfSize"), out int s) ? s : 8192;
                bool apply = !Environment.GetCommandLineArgs().Contains("-lr2SurfNoApply");
                foreach (string id in string.IsNullOrEmpty(list) ? Guns : list.Split(','))
                {
                    try { Bake(id.Trim(), size, apply); }
                    catch (Exception e) { Debug.LogError($"[LR2] gun surface {id} FAILED: {e}"); code = 1; }
                }
                AssetDatabase.SaveAssets();
                if (Environment.GetCommandLineArgs().Contains("-lr2SurfShots")) LR2GunSurfaceShots.Run();
                Debug.Log("[LR2] Batch: gun surfaces done");
            }
            catch (Exception e)
            {
                Debug.LogError("[LR2] Batch: gun surfaces FAILED: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        private static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        /// <summary>The finish of a part, from the name of the material it had before the bake. Keep = the part keeps that material.</summary>
        private static byte FinishOf(string gun, Material mat)
        {
            if (mat == null) return LR2SurfGeo.Keep;
            string n = mat.name.ToLowerInvariant();
            bool lit = mat.shader != null && mat.shader.name == "HDRP/Lit";
            bool glows = lit && mat.HasProperty("_EmissiveColor") && mat.GetColor("_EmissiveColor").maxColorComponent > 0.01f;
            if (!lit || glows || mat.renderQueue >= 2500 || n.Contains("lens") || n.Contains("glass") || n.Contains("reticle") || n.Contains("sticker") || n == "sight")
                return LR2SurfGeo.Keep;
            // the sight rails and the riser (LR2RailRebuild)
            if (n.Contains("railalu")) return L.RailAlu;
            if (n.Contains("railmark")) return L.MarkWhite;
            byte coat = gun == "AK12" ? L.PaintSteel : gun == "Mk18" || gun == "part" ? L.Anodized : gun == "Mk23" || gun == "can" ? L.Phosphate : L.BluedSteel;
            if (n.Contains("wood")) return L.Wood;
            if (n.Contains("bakelite")) return L.Bakelite;
            if (n.Contains("brass") || n.Contains("casing")) return L.Brass;
            if (n.Contains("bullet")) return L.Copper;
            if (n.Contains("primer")) return L.Nickel;
            if (n.Contains("spring")) return L.Spring;
            if (n.Contains("rubber") || n.Contains("button") || n.Contains("cup")) return L.Rubber;
            if (n.Contains("window") || n.Contains("translucent")) return L.Window;
            if (n.Contains("follower")) return L.Follower;
            if (n == "red") return L.MarkRed;
            if (n == "yellow") return L.MarkYellow;
            if (n == "white" || n == "sights") return L.MarkWhite;
            if (n.Contains("polymermag")) return gun == "AK74N" ? L.Bakelite : L.PolymerMag;
            if (n.Contains("polymer") || n.Contains("plastic")) return L.Polymer;
            if (n.Contains("steel") || n.Contains("ironsight") || n.Contains("metal dark")) return L.Phosphate;
            if (n.Contains("milled") || n.Contains("bright") || n.Contains("barrel")) return gun == "Mk18" ? L.Phosphate : L.BareSteel;
            return coat;
        }

        private sealed class Source
        {
            public Mesh mesh; public Func<int, Matrix4x4> toGun; public Material[] mats; public byte[] tags;
        }

        private sealed class Made
        {
            public Material surface;
            public readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();      // by mesh name
            public readonly Dictionary<string, byte[]> finishes = new Dictionary<string, byte[]>();
        }

        private static readonly Dictionary<string, Made> s_parts = new Dictionary<string, Made>();

        /// <summary>Material names other code looks for ("sight", "holo", "mask", "body" ...) must not turn up in ours.</summary>
        private static string Plain(string name)
        {
            var sb = new StringBuilder();
            foreach (char ch in name) if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            string s = sb.ToString();
            foreach (string w in new[] { "sight", "holo", "reddot", "reticle", "mask", "body", "head", "uniform", "lens", "glass", "scope", "optic", "wood", "bakelite" })
            {
                int i;
                while ((i = s.IndexOf(w, StringComparison.OrdinalIgnoreCase)) >= 0) s = s.Remove(i, w.Length).Insert(i, w.Substring(0, 1).ToUpperInvariant() + (w.Length - 1));
            }
            return s;
        }

        /// <summary>One texture set: joins the sources, lays them out, bakes, saves textures, material and meshes.</summary>
        private static Made BakeSet(string id, string dir, string gun, int size, List<Source> sources, Vector3 muzzle, Vector3 port, bool meshesToo, StringBuilder log, int asked = 0)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(dir);
            string notePath = $"{dir}/finishes.txt";
            var note = File.Exists(notePath) ? File.ReadAllLines(notePath).Select(l => l.Split('=')).Where(a => a.Length == 2).ToDictionary(a => a[0], a => a[1]) : new Dictionary<string, string>();
            var made = new Made();
            var group = new LR2SurfGeo.Group { name = id };
            Material like = null;
            foreach (var src in sources)
            {
                bool baked = src.mats != null && src.mats.Any(m => m != null && m.name.StartsWith("M_Surf_"));
                byte[] f;
                if (baked && note.TryGetValue(src.mesh.name, out string had)) f = had.Split(',').Select(byte.Parse).ToArray();
                else if (baked) throw new InvalidOperationException($"{id}/{src.mesh.name} is baked already and {notePath} does not list it.");
                else
                {
                    f = new byte[src.mesh.subMeshCount];
                    for (int i = 0; i < f.Length; i++) f[i] = FinishOf(gun, src.mats != null && i < src.mats.Length ? src.mats[i] : null);
                    note[src.mesh.name] = string.Join(",", f);
                }
                // a suppressor is a matte phosphated tube, never the semi-gloss of anodized aluminium
                if (gun == "can") { for (int i = 0; i < f.Length; i++) if (f[i] == L.Anodized) f[i] = L.Phosphate; note[src.mesh.name] = string.Join(",", f); }
                if (like == null && src.mats != null)
                    for (int i = 0; i < f.Length && i < src.mats.Length; i++) if (f[i] != LR2SurfGeo.Keep && src.mats[i] != null) { like = src.mats[i]; break; }
                made.finishes[src.mesh.name] = f;
                var read = LR2SurfGeo.Read(src.mesh, src.toGun, f);
                read.vertTag = src.tags;
                group.variants.Add(read);
            }
            // A set whose meshes, finishes, size and baker version are what they were is kept: the bake takes minutes.
            // An attachment is shared by several guns and sits at another place on each: its set is judged in its own space
            // and by the size that was asked for, so the first gun decides and the others take what is there.
            string signPath = $"{dir}/signature.txt";
            string sign = Signature(gun, asked > 0 ? asked : size, group, muzzle, port, asked > 0);
            string[] args = Environment.GetCommandLineArgs();
            bool whole = meshesToo && File.Exists($"{dir}/T_{id}_Base.png") && File.Exists($"{dir}/T_{id}_Mask.png") && File.Exists($"{dir}/T_{id}_Normal.png")
                         && File.Exists($"{dir}/M_Surf_{id}.mat") && group.variants.All(v => File.Exists($"{dir}/{v.name}.asset"));
            if (whole && !args.Contains("-lr2SurfForce") && File.Exists(signPath) && File.ReadAllText(signPath).Trim() == sign)
            {
                made.surface = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/M_Surf_{id}.mat");
                foreach (var v in group.variants) made.meshes[v.name] = AssetDatabase.LoadAssetAtPath<Mesh>($"{dir}/{v.name}.asset");
                if (made.surface != null && made.meshes.Values.All(x => x != null))
                {
                    File.WriteAllLines(notePath, note.Select(kv => kv.Key + "=" + kv.Value));
                    log.Append($" [{id}] unchanged, kept;");
                    return made;
                }
                made.meshes.Clear();
            }
            var groups = new List<LR2SurfGeo.Group> { group };
            var soup = LR2SurfGeo.Join(groups, out string joined);
            log.Append($" [{id}]" + joined);
            if (soup.Tris == 0) { log.Append(" nothing to bake;"); return null; }
            log.Append(" " + LR2SurfGeo.Unwrap(soup, 88f, 0.0035f) + ";");
            int grid = size >= 2048 ? 2048 : 1024;
            // room between the pieces: 16 texels at 8K, so that they stay apart four mip levels down
            log.Append(" " + LR2SurfPack.Repack(soup, grid, size >= 8192 ? 4 : 3) + ";");
            foreach (var v in group.variants) LR2SurfGeo.Assign(v, soup);
            soup.tan = LR2SurfGeo.Tangents(soup.p, soup.n, soup.uv);

            var bake = new LR2SurfBake(soup);
            bake.RasterAll(size, soup.area);
            log.Append($" {size} px, {bake.texel * 1000f:0.000} mm per texel; " + bake.BuildEdges(soup) + ";");
            bake.BuildOcclusion(Mathf.Clamp(size / 4, 512, 2048), 48);
            var marks = Marks.From(group.variants[0]);
            // the MK18's own barrel is a part of its own, but it is worn like the rest of that gun
            marks.gun = id.Contains("LongBarrel") ? L.GunId("Mk18") : L.GunId(gun);
            if (marks.lever) log.Append($" selector arc at {marks.pivot:F3}, radius {marks.radius * 1000f:0} mm, side {marks.side:0};");
            if (marks.mag) log.Append($" magazine top at {marks.magTop * 1000f:0} mm;");
            var maps = Fill(bake, muzzle, port, 1f, marks);
            Save($"{dir}/T_{id}_Base.png", maps.albedo, GraphicsFormat.R8G8B8_SRGB, size, 3);
            Save($"{dir}/T_{id}_Mask.png", maps.mask, GraphicsFormat.R8G8B8A8_UNorm, size, 4);
            Save($"{dir}/T_{id}_Normal.png", maps.normal, GraphicsFormat.R8G8B8_UNorm, size, 3);
            maps = null;
            File.WriteAllLines(notePath, note.Select(kv => kv.Key + "=" + kv.Value));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (meshesToo)
            {
                made.surface = SurfaceMaterial(id, dir, like);
                foreach (var v in group.variants)
                {
                    string path = $"{dir}/{v.name}.asset";
                    LR2ScopeBuilder.SaveOrReplaceMeshAsset(LR2SurfGeo.Rebuild(v), path);
                    Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    // as readable as the mesh it replaces: the ornament's outline and the blood on the gun measure readable
                    // meshes by their vertices and the others by their box, and that is to stay as it was
                    var mso = new SerializedObject(saved);
                    var readable = mso.FindProperty("m_IsReadable");
                    if (readable != null && readable.boolValue != v.mesh.isReadable) { readable.boolValue = v.mesh.isReadable; mso.ApplyModifiedPropertiesWithoutUndo(); }
                    made.meshes[v.name] = saved;
                }
                File.WriteAllText(signPath, sign);
            }
            log.Append($" {clock.Elapsed.TotalSeconds:0} s;");
            return made;
        }

        /// <summary>Raise when the layout or the look changes: every set is then baked again.</summary>
        private const int Version = 4;

        /// <summary>
        /// What a set is made from, as one number: its triangles (however the vertices are split), their finishes, the size and
        /// the version. In gun space for a body; in its own space for an attachment (<paramref name="local"/>).
        /// </summary>
        private static string Signature(string gun, int size, LR2SurfGeo.Group group, Vector3 muzzle, Vector3 port, bool local)
        {
            unchecked
            {
                ulong h = 1469598103934665603UL;
                void Add(ulong v) { h = (h ^ v) * 1099511628211UL; }
                ulong Q(float f, float step) => (ulong)(long)Mathf.RoundToInt(Mathf.Clamp(f, -20f, 20f) / step);
                ulong P(Vector3 p, float step) { ulong a = Q(p.x, step) * 73856093UL ^ Q(p.y, step) * 19349663UL ^ Q(p.z, step) * 83492791UL; a ^= a >> 29; return a * 0x9E3779B97F4A7C15UL; }
                Add((ulong)Version); Add((ulong)size);
                foreach (char c in gun) Add(c);
                // muzzle and port only place the soot: 5 mm steps, so a re-seated muzzle point does not ask for a new bake
                if (!local) { Add(P(muzzle, 0.005f)); Add(P(port, 0.005f)); }
                foreach (var v in group.variants)
                {
                    foreach (char c in v.name) Add(c);
                    Vector3[] pos = local ? v.meshPos : v.pos;
                    float step = 0.00001f;
                    if (local)
                    {
                        // meshes are stored in metres or in centimetres: steps of a hundred-thousandth of the mesh's size
                        Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f;
                        foreach (var q in pos) { lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
                        step = Mathf.Max((hi - lo).magnitude * 0.00001f, 1e-9f);
                    }
                    ulong sum = 0;
                    for (int sub = 0; sub + 1 < v.subStart.Length; sub++)
                        for (int i = v.subStart[sub]; i + 2 < v.subStart[sub + 1]; i += 3)
                        {
                            ulong t = P(pos[v.tri[i]], step) + P(pos[v.tri[i + 1]], step) + P(pos[v.tri[i + 2]], step) + v.subFinish[sub];
                            t ^= t >> 31; sum += t * 0xD6E8FEB86659FD93UL;
                        }
                    Add(sum); Add((ulong)v.tri.Length);
                }
                return h.ToString("x16");
            }
        }

        /// <summary>
        /// Builder step: every gun at full size. It runs after everything else that changes a gun prefab (weapons, sights, lasers,
        /// muzzle points, wood). Sets that did not change are kept, so it takes seconds after the first time. -lr2NoGunSurface skips it.
        /// </summary>
        public static void BakeAll()
        {
            if (Environment.GetCommandLineArgs().Contains("-lr2NoGunSurface")) { Debug.Log("[LR2] gun surfaces skipped (-lr2NoGunSurface)"); return; }
            s_parts.Clear();
            string failed = null;
            foreach (string id in Guns)
            {
                try { Bake(id, 8192, true); }
                catch (Exception e) { Debug.LogError($"[LR2] gun surface {id} FAILED: {e}"); failed = failed == null ? id : failed + ", " + id; }
            }
            AssetDatabase.SaveAssets();
            if (failed != null) throw new InvalidOperationException("Gun surfaces failed for " + failed + ".");
        }

        /// <summary>The guns whose prefab does not wear a baked surface, or wears one whose textures are missing. Empty = all good.</summary>
        public static List<string> Unbaked()
        {
            var bad = new List<string>();
            foreach (string id in Guns)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/LR2/Prefabs/Weapons/LR2_{id}.prefab");
                // any skinned part that wears the set: the Mk18 carries a second, hidden renderer that is only a mesh source
                Material m = prefab != null ? prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null)
                    .SelectMany(r => r.sharedMaterials).FirstOrDefault(x => x != null && x.name.StartsWith("M_Surf_")) : null;
                if (m == null || m.GetTexture("_BaseColorMap") == null || m.GetTexture("_MaskMap") == null || m.GetTexture("_NormalMap") == null) bad.Add(id);
            }
            return bad;
        }

        private static Material[] Dress(Material[] old, byte[] finishes, Material surface, int count)
        {
            var mats = new Material[count];
            for (int i = 0; i < count; i++)
                mats[i] = i < finishes.Length && finishes[i] == LR2SurfGeo.Keep ? (old != null && i < old.Length ? old[i] : null) : surface;
            return mats;
        }

        public static void Bake(string gun, int size, bool apply)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string prefabPath = $"Assets/LR2/Prefabs/Weapons/LR2_{gun}.prefab";
            var log = new StringBuilder($"[LR2] gun surface {gun} at {size}:");
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var fa = root.GetComponentInChildren<LR2Firearm>(true);
                var so = fa != null ? new SerializedObject(fa) : null;
                Mesh iron = so?.FindProperty("ironSightsMesh").objectReferenceValue as Mesh;
                Mesh scoped = so?.FindProperty("scopedNoIronsMesh").objectReferenceValue as Mesh;
                var body = so?.FindProperty("primaryBodyRenderer").objectReferenceValue as SkinnedMeshRenderer;
                if (body == null)
                    body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (body == null) throw new InvalidOperationException(gun + " has no body renderer.");
                if (iron == null && scoped == null && body.sharedMesh == null)
                    throw new InvalidOperationException(gun + ": the prefab has no body mesh (its baked meshes are missing). Run LR2ContentBuilder.BuildWeapons first; it rebuilds the prefab and bakes again.");
                Material[] Mats(string prop)
                {
                    var p = so?.FindProperty(prop);
                    if (p == null || p.arraySize == 0) return body.sharedMaterials;
                    var a = new Material[p.arraySize];
                    for (int i = 0; i < a.Length; i++) a[i] = p.GetArrayElementAtIndex(i).objectReferenceValue as Material;
                    return a;
                }
                Vector3 muzzle = Place(so, "muzzle", root.transform, new Vector3(0f, 0f, 9f));
                Vector3 port = Place(so, "shellEjector", root.transform, new Vector3(0f, 0f, 9f));

                // the body: both mesh variants in one set
                var sources = new List<Source>();
                if (iron != null) sources.Add(new Source { mesh = iron, toGun = LR2SurfGeo.SkinToGun(root.transform, body, iron), mats = Mats("ironSightsMaterials"), tags = LR2SurfGeo.Tags(body, iron) });
                if (scoped != null && scoped != iron) sources.Add(new Source { mesh = scoped, toGun = LR2SurfGeo.SkinToGun(root.transform, body, scoped), mats = Mats("scopedNoIronsMaterials"), tags = LR2SurfGeo.Tags(body, scoped) });
                if (sources.Count == 0) sources.Add(new Source { mesh = body.sharedMesh, toGun = LR2SurfGeo.SkinToGun(root.transform, body, body.sharedMesh), mats = body.sharedMaterials, tags = LR2SurfGeo.Tags(body, body.sharedMesh) });
                // as fine as the texture allows, but not finer than 0.11 mm: a pistol needs 4K where a rifle needs 8K
                double bodyArea = 0;
                {
                    var bm = sources[0].mesh; var bv = bm.vertices; var bt = bm.triangles;
                    for (int i = 0; i + 2 < bt.Length; i += 3)
                        bodyArea += Vector3.Cross(sources[0].toGun(bt[i]).MultiplyVector(bv[bt[i + 1]] - bv[bt[i]]), sources[0].toGun(bt[i]).MultiplyVector(bv[bt[i + 2]] - bv[bt[i]])).magnitude * 0.5;
                }
                int bodySize = size;
                while (bodySize > 1024 && Mathf.Sqrt((float)bodyArea / 0.54f) / (bodySize / 2) < 0.00014f) bodySize /= 2;
                Made m = BakeSet(gun, $"{OutDir}/{gun}", gun, bodySize, sources, muzzle, port, apply, log);
                if (apply && m != null)
                {
                    Material[] ironOld = Mats("ironSightsMaterials"), scopedOld = Mats("scopedNoIronsMaterials"), bodyOld = body.sharedMaterials;
                    string was = body.sharedMesh.name;
                    body.sharedMesh = m.meshes.TryGetValue(was, out Mesh now) ? now : m.meshes.Values.Last();
                    body.sharedMaterials = Dress(body.sharedMesh.name == was ? bodyOld : scopedOld, m.finishes[body.sharedMesh.name], m.surface, body.sharedMesh.subMeshCount);
                    void Swap(string meshProp, string matProp, Mesh old, Material[] oldMats)
                    {
                        if (so == null || old == null || !m.meshes.ContainsKey(old.name)) return;
                        so.FindProperty(meshProp).objectReferenceValue = m.meshes[old.name];
                        var dressed = Dress(oldMats, m.finishes[old.name], m.surface, m.meshes[old.name].subMeshCount);
                        var p = so.FindProperty(matProp);
                        p.arraySize = dressed.Length;
                        for (int i = 0; i < dressed.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = dressed[i];
                    }
                    Swap("ironSightsMesh", "ironSightsMaterials", iron, ironOld);
                    Swap("scopedNoIronsMesh", "scopedNoIronsMaterials", scoped, scopedOld);
                    so?.ApplyModifiedPropertiesWithoutUndo();
                }

                // everything fixed to the gun: one set per mesh, shared by all guns that carry it
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    Mesh mesh = mf != null ? mf.sharedMesh : null;
                    if (mesh == null || mesh.vertexCount < 8) continue;
                    var mats = r.sharedMaterials;
                    bool baked = mats.Any(x => x != null && x.name.StartsWith("M_Surf_"));
                    if (!baked && !mats.Any(x => FinishOf("part", x) != LR2SurfGeo.Keep)) continue;
                    string meshPath = AssetDatabase.GetAssetPath(mesh);
                    string id = meshPath.StartsWith(OutDir + "/Parts/") ? Path.GetFileName(Path.GetDirectoryName(meshPath))
                        : "P_" + Plain(mesh.name) + "_" + (Animator.StringToHash(meshPath + "|" + mesh.name) & 0xffff).ToString("x4");
                    if (!s_parts.TryGetValue(id, out Made part))
                    {
                        Matrix4x4 toGun = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                        double area = 0;
                        var vs = mesh.vertices; var ts = mesh.triangles;
                        for (int i = 0; i + 2 < ts.Length; i += 3)
                            area += Vector3.Cross(toGun.MultiplyVector(vs[ts[i + 1]] - vs[ts[i]]), toGun.MultiplyVector(vs[ts[i + 2]] - vs[ts[i]])).magnitude * 0.5;
                        // the same fineness as the body: about 0.12 mm per texel at full size
                        float wanted = Mathf.Sqrt((float)area / 0.5f) / (0.00012f * 8192f / size);
                        // what sits far in front of the eye (suppressors, front mounts) gets half of that
                        if (toGun.MultiplyPoint3x4(mesh.bounds.center).z > 0.30f) wanted *= 0.5f;
                        int partSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.CeilToInt(wanted * 0.8f)), 256, Mathf.Min(4096, size));
                        // a suppressor is sooted at its front end; nothing else here is near the blast
                        Vector3 far = new Vector3(0f, 0f, 9f), soot = far;
                        string ln = mesh.name.ToLowerInvariant();
                        bool can = ln.Contains("suppress") || ln.Contains("silenc");
                        if (can)
                        {
                            Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f;
                            foreach (var p in vs) { Vector3 q = toGun.MultiplyPoint3x4(p); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
                            soot = new Vector3((lo.x + hi.x) * 0.5f, (lo.y + hi.y) * 0.5f, hi.z + 0.02f);
                        }
                        part = BakeSet(id, $"{OutDir}/Parts/{id}", can ? "can" : "part", partSize, new List<Source> { new Source { mesh = mesh, toGun = _ => toGun, mats = mats } }, soot, far, apply, log, size);
                        s_parts[id] = part;
                    }
                    if (!apply || part == null) continue;
                    if (part.meshes.TryGetValue(mesh.name, out Mesh derived))
                    {
                        // the set was decided by the first gun that carries this part: what is glass or a mark on this gun stays so
                        byte[] fin = (byte[])part.finishes[mesh.name].Clone();
                        if (!baked)
                            for (int i = 0; i < fin.Length && i < mats.Length; i++)
                                if (fin[i] != LR2SurfGeo.Keep && FinishOf("part", mats[i]) == LR2SurfGeo.Keep)
                                {
                                    fin[i] = LR2SurfGeo.Keep;
                                    log.Append($" ({mesh.name} part {i} keeps {mats[i].name} on this gun);");
                                }
                        mf.sharedMesh = derived;
                        r.sharedMaterials = Dress(mats, fin, part.surface, derived.subMeshCount);
                    }
                }
                if (apply) PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            log.Append($" done after {clock.Elapsed.TotalSeconds:0} s");
            Debug.Log(log.ToString());
            Directory.CreateDirectory("Logs");
            File.AppendAllText("Logs/gun_surface.txt", DateTime.Now.ToString("HH:mm:ss ") + log + "\n");
        }

        private static Vector3 Place(SerializedObject so, string prop, Transform gun, Vector3 none)
        {
            var o = so?.FindProperty(prop)?.objectReferenceValue;
            Transform t = o is Component c ? c.transform : o as Transform;
            return t != null ? gun.InverseTransformPoint(t.position) : none;
        }

        internal sealed class Maps { public byte[] albedo, mask, normal; }

        /// <summary>Marks that come from the moving parts of a gun: where the selector lever sweeps, where the magazine rubs.</summary>
        internal sealed class Marks
        {
            public bool lever; public Vector3 pivot; public float radius, from, to, side;
            public bool mag; public float magTop;
            public byte gun;          // whose places of contact apply (LR2SurfLook.GunId), 0 for a part

            public static Marks From(LR2SurfGeo.Variant v)
            {
                var m = new Marks();
                if (v.vertTag == null) return m;
                // the lever: its pivot is the rear end, its tip the far end; it lies on one side of the receiver
                Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f; int n = 0; float top = -1e9f; int nm = 0;
                for (int i = 0; i < v.pos.Length; i++)
                {
                    if (v.vertTag[i] == LR2SurfGeo.TagSafety) { lo = Vector3.Min(lo, v.pos[i]); hi = Vector3.Max(hi, v.pos[i]); n++; }
                    else if (v.vertTag[i] == LR2SurfGeo.TagMag) { top = Mathf.Max(top, v.pos[i].y); nm++; }
                }
                if (nm > 20) { m.mag = true; m.magTop = top; }
                if (n < 12 || hi.z - lo.z < 0.03f) return m;
                Vector3 sum = Vector3.zero; int k = 0;
                for (int i = 0; i < v.pos.Length; i++)
                    if (v.vertTag[i] == LR2SurfGeo.TagSafety && v.pos[i].z < lo.z + 0.012f) { sum += v.pos[i]; k++; }
                m.pivot = sum / Mathf.Max(1, k);
                float far = 0f; Vector3 tip = m.pivot;
                for (int i = 0; i < v.pos.Length; i++)
                {
                    if (v.vertTag[i] != LR2SurfGeo.TagSafety) continue;
                    Vector3 d = v.pos[i] - m.pivot; d.x = 0f;
                    if (d.magnitude > far) { far = d.magnitude; tip = v.pos[i]; }
                }
                m.radius = far - 0.004f;
                float rest = Mathf.Atan2(tip.y - m.pivot.y, tip.z - m.pivot.z);
                // an AK's lever is level when safe and swings down about 26 degrees to fire. A model that rests level is on
                // safe, so its lever wears the arc below it; one that rests tilted down wears the arc above it.
                if (rest > -0.15f) { m.from = rest - 0.36f; m.to = rest + 0.03f; }
                else { m.from = rest - 0.03f; m.to = rest + 0.36f; }
                m.side = Mathf.Sign((lo.x + hi.x) * 0.5f);
                m.lever = m.radius > 0.03f;
                return m;
            }

            public void At(in Vector3 p, in Vector3 n, byte tag, out float arc, out float magRub)
            {
                arc = 0f; magRub = 0f;
                if (mag && tag == LR2SurfGeo.TagMag) magRub = Mathf.Clamp01(1f - (magTop - p.y) / 0.075f);
                if (!lever || tag == LR2SurfGeo.TagSafety || n.x * side < 0.7f) return;
                // only the wall the lever lies on: not the bolt carrier behind it nor a part that stands out further
                float deep = (p.x - pivot.x) * side;
                if (deep < -0.006f || deep > 0.0015f) return;
                float dy = p.y - pivot.y, dz = p.z - pivot.z;
                float r = Mathf.Sqrt(dy * dy + dz * dz), a = Mathf.Atan2(dy, dz);
                if (a < from - 0.05f || a > to + 0.05f) return;
                float ends = Mathf.Clamp01((a - from + 0.05f) / 0.08f) * Mathf.Clamp01((to + 0.05f - a) / 0.08f);
                // one track, where the dimple near the tip drags; a faint wide rub around it from the lever's flat
                float t1 = Mathf.Clamp01(1f - Mathf.Abs(r - radius) / 0.0009f), t2 = Mathf.Clamp01(1f - Mathf.Abs(r - radius) / 0.004f) * 0.22f;
                arc = Mathf.Max(t1, t2) * ends;
            }
        }

        private static byte ToSrgb(float c)
        {
            c = c <= 0f ? 0f : c >= 1f ? 1f : c;
            float s = c <= 0.0031308f ? 12.92f * c : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
            return (byte)(s * 255f + 0.5f);
        }

        private static byte ToByte(float c) => (byte)((c <= 0f ? 0f : c >= 1f ? 1f : c) * 255f + 0.5f);

        /// <summary>Every texel: the look first (colour, mask, height), then the normals from the heights and the rounded edges.</summary>
        internal static Maps Fill(LR2SurfBake bake, Vector3 muzzle, Vector3 port, float wear, Marks marks)
        {
            int R = bake.R;
            var maps = new Maps { albedo = new byte[R * R * 3], mask = new byte[R * R * 4], normal = new byte[R * R * 3] };
            var height = new float[R * R];
            float inv = 1f / R;
            var sums = new double[8];
            object gate = new object();
            Parallel.For(0, R, () => new double[8], (y, state, acc) =>
            {
                for (int x = 0; x < R; x++)
                {
                    int i = y * R + x, t = bake.id[i];
                    if (t < 0) continue;
                    float u = (x + 0.5f) * inv, v = (y + 0.5f) * inv;
                    bake.At(t, u, v, out LR2SurfBake.Point q);
                    var c = new L.In { p = q.p, n = q.ns, finish = bake.tris[t].finish, texel = bake.texel, wear = wear };
                    c.edge = bake.NearEdge(q.p, q.ng, out c.sharp, out c.corner);
                    c.crease = bake.NearEdge(false, q.p, q.ng, out _, out _);
                    bake.Occlusion(u, v, out c.near, out c.far);
                    float dm = (q.p - muzzle).magnitude, dp = (q.p - port).magnitude;
                    c.soot = Mathf.Max(Mathf.Clamp01(1f - dm / 0.085f), 0.6f * Mathf.Clamp01(1f - dp / 0.04f));
                    c.gun = marks.gun;
                    bake.Contact(q.p, q.ng, out c.outer, out c.proud);
                    c.heat = Mathf.Clamp01(1f - dm / 0.13f);
                    marks.At(q.p, q.ng, bake.tris[t].tag, out c.arc, out c.magRub);
                    L.Compose(c, out L.Out o);
                    maps.albedo[i * 3] = ToSrgb(o.r); maps.albedo[i * 3 + 1] = ToSrgb(o.g); maps.albedo[i * 3 + 2] = ToSrgb(o.b);
                    maps.mask[i * 4] = ToByte(o.metal); maps.mask[i * 4 + 1] = ToByte(o.ao); maps.mask[i * 4 + 2] = 255; maps.mask[i * 4 + 3] = ToByte(o.smooth);
                    height[i] = o.height;
                    acc[0] += o.r; acc[1] += o.g; acc[2] += o.b; acc[3] += o.metal; acc[4] += o.ao; acc[5] += o.smooth; acc[6] += 1;
                }
                return acc;
            }, acc => { lock (gate) for (int k = 0; k < 8; k++) sums[k] += acc[k]; });

            float bevel = Mathf.Max(0.00042f, 2.2f * bake.texel), fillet = Mathf.Max(0.00028f, 1.6f * bake.texel);
            Parallel.For(0, R, y =>
            {
                for (int x = 0; x < R; x++)
                {
                    int i = y * R + x, t = bake.id[i];
                    if (t < 0) continue;
                    ref LR2SurfBake.Tri tr = ref bake.tris[t];
                    bake.At(t, (x + 0.5f) * inv, (y + 0.5f) * inv, out LR2SurfBake.Point q);
                    // slope of the height along the texture, only inside the same piece of the layout
                    float h = height[i];
                    float hl = h, hr = h, hd = h, hu = h; int nu = 0, nv = 0;
                    if (x > 0 && bake.id[i - 1] >= 0 && bake.tris[bake.id[i - 1]].chart == tr.chart) { hl = height[i - 1]; nu++; }
                    if (x < R - 1 && bake.id[i + 1] >= 0 && bake.tris[bake.id[i + 1]].chart == tr.chart) { hr = height[i + 1]; nu++; }
                    if (y > 0 && bake.id[i - R] >= 0 && bake.tris[bake.id[i - R]].chart == tr.chart) { hd = height[i - R]; nv++; }
                    if (y < R - 1 && bake.id[i + R] >= 0 && bake.tris[bake.id[i + R]].chart == tr.chart) { hu = height[i + R]; nv++; }
                    float su = nu > 0 ? (hr - hl) / (nu * inv) : 0f, sv = nv > 0 ? (hu - hd) / (nv * inv) : 0f;
                    float a = Vector3.Dot(tr.pu, tr.pu), b = Vector3.Dot(tr.pu, tr.pv), d = Vector3.Dot(tr.pv, tr.pv);
                    float det = a * d - b * b;
                    Vector3 g = det > 1e-20f ? (tr.pu * (su * d - sv * b) + tr.pv * (sv * a - su * b)) / det : Vector3.zero;
                    float gl = g.magnitude;
                    if (gl > 1.6f) g *= 1.6f / gl;
                    // rounded edges: near a sharp edge the surface turns toward the face across it
                    Vector3 n = q.ns;
                    float e = bake.NearEdge(true, q.p, q.ng, out Vector3 across, out float sharp);
                    float round = bevel;
                    if (sharp > 0f && e < bevel * 2.1f)
                    {
                        // a knocked-about edge is rounder than one nothing ever touched
                        L.Story(q.p, bake.texel, out float story, out float along);
                        round = Mathf.Max(bevel * (0.72f + 1.1f * LR2SurfNoise.Smooth(0.10f, 0.30f, story) + 0.25f * along), 2f * bake.texel);
                    }
                    if (sharp > 0f && e < round)
                    {
                        float f = 1f - e / round;
                        n = Vector3.Slerp(n, (q.ng + across).normalized, f * f * (3f - 2f * f) * 0.9f);
                    }
                    else
                    {
                        e = bake.NearEdge(false, q.p, q.ng, out across, out sharp);
                        if (sharp > 0f && e < fillet) { float f = 1f - e / fillet; n = Vector3.Slerp(n, (q.ng + across).normalized, f * f * 0.7f); }
                    }
                    n = (n - g).normalized;
                    // into the frame the graphics card builds from the blended vertex normal and tangent
                    Vector3 T = q.tRaw, Nn = q.nRaw, B = Vector3.Cross(Nn, T) * q.tw;
                    float dt = Vector3.Dot(T, Vector3.Cross(B, Nn));
                    Vector3 ts = Mathf.Abs(dt) > 1e-9f
                        ? new Vector3(Vector3.Dot(n, Vector3.Cross(B, Nn)), Vector3.Dot(n, Vector3.Cross(Nn, T)), Vector3.Dot(n, Vector3.Cross(T, B))) / dt
                        : new Vector3(0f, 0f, 1f);
                    if (ts.z < 0.08f) ts.z = 0.08f;
                    ts.Normalize();
                    maps.normal[i * 3] = ToByte(ts.x * 0.5f + 0.5f); maps.normal[i * 3 + 1] = ToByte(ts.y * 0.5f + 0.5f); maps.normal[i * 3 + 2] = ToByte(ts.z * 0.5f + 0.5f);
                }
            });
            // texels no triangle and no margin reaches: the average, so the small mip levels do not pull in black
            double cnt = Math.Max(1, sums[6]);
            byte r0 = ToSrgb((float)(sums[0] / cnt)), g0 = ToSrgb((float)(sums[1] / cnt)), b0 = ToSrgb((float)(sums[2] / cnt));
            byte m0 = ToByte((float)(sums[3] / cnt)), a0 = ToByte((float)(sums[4] / cnt)), s0 = ToByte((float)(sums[5] / cnt));
            Parallel.For(0, R, y =>
            {
                for (int x = 0; x < R; x++)
                {
                    int i = y * R + x;
                    if (bake.id[i] >= 0) continue;
                    maps.albedo[i * 3] = r0; maps.albedo[i * 3 + 1] = g0; maps.albedo[i * 3 + 2] = b0;
                    maps.mask[i * 4] = m0; maps.mask[i * 4 + 1] = a0; maps.mask[i * 4 + 2] = 255; maps.mask[i * 4 + 3] = s0;
                    maps.normal[i * 3] = 128; maps.normal[i * 3 + 1] = 128; maps.normal[i * 3 + 2] = 255;
                }
            });
            return maps;
        }

        private static void Save(string path, byte[] data, GraphicsFormat format, int size, int channels)
        {
            byte[] png = ImageConversion.EncodeArrayToPNG(data, format, (uint)size, (uint)size, (uint)(size * channels));
            File.WriteAllBytes(path, png);
        }

        private static Material SurfaceMaterial(string id, string dir, Material like)
        {
            string path = $"{dir}/M_Surf_{id}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                // a copy of what the body wore: draw order and the marks other effects look for stay as they are
                m = like != null && like.shader != null && like.shader.name == "HDRP/Lit" ? new Material(like) : new Material(Shader.Find("HDRP/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            // nothing left over from the material it was copied from
            m.SetTextureScale("_BaseColorMap", Vector2.one); m.SetTextureOffset("_BaseColorMap", Vector2.zero);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            foreach (string tex in new[] { "_DetailMap", "_HeightMap", "_EmissiveColorMap", "_BentNormalMap", "_CoatMaskMap", "_AnisotropyMap", "_TangentMap", "_SubsurfaceMaskMap", "_ThicknessMap", "_IridescenceMaskMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            foreach (string off in new[] { "_CoatMask", "_AlphaCutoffEnable", "_DisplacementMode", "_Anisotropy" })
                if (m.HasProperty(off)) m.SetFloat(off, 0f);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/T_{id}_Base.png"));
            m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/T_{id}_Mask.png"));
            m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/T_{id}_Normal.png"));
            m.SetFloat("_NormalScale", 1f);
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_UVBase", 0f);
            m.SetFloat("_ObjectSpaceUVMapping", 0f);
            m.SetFloat("_TexWorldScale", 1f);
            m.SetFloat("_EnableGeometricSpecularAA", 1f);
            m.SetFloat("_SpecularAAScreenSpaceVariance", 0.12f);
            m.SetFloat("_SpecularAAThreshold", 0.2f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }
    }

    /// <summary>Import settings of the baked gun textures: full size, good compression, loaded by need (mip streaming).</summary>
    internal sealed class LR2GunSurfaceImport : AssetPostprocessor
    {
        /// <summary>Raise after a change to the settings below: textures that exist are then imported again.</summary>
        public override uint GetVersion() => 2;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(LR2GunSurface.OutDir + "/")) return;
            var ti = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_Normal.png"), mask = assetPath.EndsWith("_Mask.png");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal && !mask;
            ti.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.streamingMipmaps = true;
            ti.anisoLevel = 8;
            ti.filterMode = FilterMode.Trilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 8192;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var ps = ti.GetPlatformTextureSettings("Standalone");
            ps.overridden = true;
            ps.maxTextureSize = 8192;
            ps.format = normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7;
            ps.compressionQuality = 50;
            ti.SetPlatformTextureSettings(ps);
        }
    }
}
#endif
