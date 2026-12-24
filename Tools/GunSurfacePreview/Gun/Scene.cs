// The converted gun (gunmesh.py), the baker for each of its texture sets, and the surface at a point of the texture: either
// computed now with the sources under test (texel for texel as the bake would), or read from the game's own baked textures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;
using LR2.EditorTools;
using L = LR2.EditorTools.LR2SurfLook;

namespace Gun
{
    internal struct Texel { public float r, g, b, metal, smooth, ao, height; public Vector3 n; public int state; }

    internal sealed class Set
    {
        public string name, dir; public int R; public Vector3 muzzle, port; public Marks marks = new Marks();
        public LR2SurfGeo.Soup soup;
        public LR2SurfBake bake;
        private Texel[][] _pages;
        private const int Page = 128;
        public byte[] baseMap, maskMap, normalMap; public int mapSize;   // baked mode

        public void Prepare(string cache, string stamp)
        {
            if (bake != null) return;
            marks.gun = name.Contains("LongBarrel") ? L.GunId("Mk18") : L.GunId(name);
            Charts(soup);
            bake = new LR2SurfBake(soup);
            bake.RasterAll(R, soup.area);
            bake.BuildEdges(soup);
            Occlusion(Path.Combine(cache, $"ao_{name}_{stamp}.bin"));
            _pages = new Texel[((R + Page - 1) / Page) * ((R + Page - 1) / Page)][];
        }

        // the rays against the gun do not depend on the look: kept on disk
        private void Occlusion(string path)
        {
            var idField = typeof(LR2SurfBake).GetField("_aoId", BindingFlags.NonPublic | BindingFlags.Instance);
            int size = Math.Clamp(R / 4, 512, 2048);
            if (idField != null && File.Exists(path))
            {
                using var r = new BinaryReader(File.OpenRead(path));
                int s = r.ReadInt32();
                if (s == size)
                {
                    var id = new int[s * s]; bake.aoR = s; bake.aoNear = new float[s * s]; bake.aoFar = new float[s * s];
                    r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(id.AsSpan()));
                    r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(bake.aoNear.AsSpan()));
                    r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(bake.aoFar.AsSpan()));
                    idField.SetValue(bake, id);
                    return;
                }
            }
            bake.BuildOcclusion(size, 48);
            if (idField == null) return;
            var ids = (int[])idField.GetValue(bake);
            string tmp = path + "." + Environment.ProcessId;
            using (var w = new BinaryWriter(File.Create(tmp)))
            {
                w.Write(size);
                w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(ids.AsSpan()));
                w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(bake.aoNear.AsSpan()));
                w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(bake.aoFar.AsSpan()));
            }
            try { File.Move(tmp, path, true); } catch (IOException) { File.Delete(tmp); }
        }

        // LR2SurfGeo.Charts: triangles that meet in a corner with the same place in the texture belong together
        private static void Charts(LR2SurfGeo.Soup s)
        {
            int n = s.Tris;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            var first = new Dictionary<(int, int, int, int, int), int>();
            for (int t = 0; t < n; t++)
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = s.p[3 * t + c]; Vector2 q = s.uv[3 * t + c];
                    var k = (Mathf.RoundToInt(p.x / 1e-5f), Mathf.RoundToInt(p.y / 1e-5f), Mathf.RoundToInt(p.z / 1e-5f), Mathf.RoundToInt(q.x * 131071f), Mathf.RoundToInt(q.y * 131071f));
                    if (first.TryGetValue(k, out int o)) { int a = Root(t), b = Root(o); if (a != b) parent[a] = b; }
                    else first[k] = t;
                }
            s.chart = new int[n];
            for (int t = 0; t < n; t++) s.chart[t] = Root(t);
        }

        private void LookAt(int t, int x, int y, ref Texel q)
        {
            Fill.Look(bake, t, x, y, muzzle, port, marks, out L.Out o);
            q.r = o.r; q.g = o.g; q.b = o.b; q.metal = o.metal; q.smooth = o.smooth; q.ao = o.ao; q.height = o.height;
        }

        private float Height(int x, int y, bool keep)
        {
            var page = keep ? PageOf(x, y) : null;
            int k = (y % Page) * Page + x % Page;
            if (keep && Volatile.Read(ref page[k].state) >= 1) return page[k].height;
            var q = new Texel();
            int t = bake.id[y * R + x];
            LookAt(t, x, y, ref q);
            if (keep) { q.state = 0; Store(page, k, q, 1); }
            return q.height;
        }

        private static void Store(Texel[] page, int k, in Texel q, int state)
        {
            ref Texel d = ref page[k];
            d.r = q.r; d.g = q.g; d.b = q.b; d.metal = q.metal; d.smooth = q.smooth; d.ao = q.ao; d.height = q.height; d.n = q.n;
            if (state > Volatile.Read(ref d.state)) Volatile.Write(ref d.state, state);
        }

        private Texel[] PageOf(int x, int y)
        {
            int i = (y / Page) * ((R + Page - 1) / Page) + x / Page;
            var p = Volatile.Read(ref _pages[i]);
            if (p != null) return p;
            Interlocked.CompareExchange(ref _pages[i], new Texel[Page * Page], null);
            return _pages[i];
        }

        /// <summary>The finished texel. keep: remember it (close-ups, where many samples fall on one texel).</summary>
        public Texel Get(int x, int y, int fallback, bool keep)
        {
            Texel[] page = null; int k = (y % Page) * Page + x % Page;
            if (keep) { page = PageOf(x, y); if (Volatile.Read(ref page[k].state) == 2) return page[k]; }
            int i = y * R + x, t = bake.id[i];
            if (t < 0) t = fallback;
            var q = new Texel();
            LookAt(t, x, y, ref q);
            int chart = bake.tris[t].chart;
            float h = q.height, hl = h, hr = h, hd = h, hu = h; int nu = 0, nv = 0;
            if (x > 0 && bake.id[i - 1] >= 0 && bake.tris[bake.id[i - 1]].chart == chart) { hl = Height(x - 1, y, keep); nu++; }
            if (x < R - 1 && bake.id[i + 1] >= 0 && bake.tris[bake.id[i + 1]].chart == chart) { hr = Height(x + 1, y, keep); nu++; }
            if (y > 0 && bake.id[i - R] >= 0 && bake.tris[bake.id[i - R]].chart == chart) { hd = Height(x, y - 1, keep); nv++; }
            if (y < R - 1 && bake.id[i + R] >= 0 && bake.tris[bake.id[i + R]].chart == chart) { hu = Height(x, y + 1, keep); nv++; }
            q.n = Fill.Normal(bake, t, x, y, h, hl, hr, hd, hu, nu, nv);
            if (keep) Store(page, k, q, 2);
            return q;
        }

        public void LoadBaked(string cache)
        {
            if (baseMap != null) return;
            baseMap = Raw(Path.Combine(cache, $"baked_{name}_Base.raw"), out mapSize, 3);
            maskMap = Raw(Path.Combine(cache, $"baked_{name}_Mask.raw"), out _, 4);
            normalMap = Raw(Path.Combine(cache, $"baked_{name}_Normal.raw"), out _, 3);
        }

        private static byte[] Raw(string path, out int size, int channels)
        {
            var data = File.ReadAllBytes(path);
            size = (int)Math.Round(Math.Sqrt(data.Length / (double)channels));
            return data;
        }
    }

    internal sealed class Inst
    {
        public string name; public bool active; public Set set;
        public Vector3[] rot;                 // columns: bake space to this gun
        public int[] map;                     // triangle of the set
        public Vector3[] p, n; public Vector2[] uv; public Vector4[] tan;
        public Vector3 Turn(Vector3 v) => rot[0] * v.x + rot[1] * v.y + rot[2] * v.z;
    }

    internal sealed class GunData
    {
        public readonly List<Set> sets = new List<Set>();
        public readonly List<Inst> insts = new List<Inst>();

        public static GunData Load(string path)
        {
            var g = new GunData();
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(path), 1 << 20));
            float F() => r.ReadSingle();
            Vector3 V() { float x = F(), y = F(), z = F(); return new Vector3(x, y, z); }
            string S() => System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
            Vector3[] V3(int n) { var a = new Vector3[n]; for (int i = 0; i < n; i++) a[i] = V(); return a; }
            Vector2[] V2(int n) { var a = new Vector2[n]; for (int i = 0; i < n; i++) { float x = F(), y = F(); a[i] = new Vector2(x, y); } return a; }
            Vector4[] V4(int n) { var a = new Vector4[n]; for (int i = 0; i < n; i++) { float x = F(), y = F(), z = F(), w = F(); a[i] = new Vector4(x, y, z, w); } return a; }
            if (r.ReadInt32() != 0x324E5547) throw new InvalidDataException(path + " is not a converted gun");
            int ns = r.ReadInt32();
            for (int k = 0; k < ns; k++)
            {
                var s = new Set { name = S(), dir = S(), R = r.ReadInt32(), muzzle = V(), port = V() };
                var m = s.marks;
                m.lever = r.ReadInt32() != 0; m.mag = r.ReadInt32() != 0;
                m.pivot = V(); m.radius = F(); m.from = F(); m.to = F(); m.side = F(); m.magTop = F();
                int nt = r.ReadInt32();
                var soup = new LR2SurfGeo.Soup { p = V3(nt * 3), n = V3(nt * 3), uv = V2(nt * 3), tan = V4(nt * 3), finish = r.ReadBytes(nt), tag = r.ReadBytes(nt) };
                for (int t = 0; t < nt; t++) soup.area += Vector3.Cross(soup.p[3 * t + 1] - soup.p[3 * t], soup.p[3 * t + 2] - soup.p[3 * t]).magnitude * 0.5;
                s.soup = soup;
                g.sets.Add(s);
            }
            int ni = r.ReadInt32();
            for (int k = 0; k < ni; k++)
            {
                var it = new Inst { name = S(), active = r.ReadInt32() != 0, set = g.sets[r.ReadInt32()] };
                int nt = r.ReadInt32();
                it.rot = V3(3);
                // written row by row: take the columns
                it.rot = new[] { new Vector3(it.rot[0].x, it.rot[1].x, it.rot[2].x), new Vector3(it.rot[0].y, it.rot[1].y, it.rot[2].y), new Vector3(it.rot[0].z, it.rot[1].z, it.rot[2].z) };
                it.map = new int[nt];
                for (int t = 0; t < nt; t++) it.map[t] = r.ReadInt32();
                it.p = V3(nt * 3); it.n = V3(nt * 3); it.uv = V2(nt * 3); it.tan = V4(nt * 3);
                g.insts.Add(it);
            }
            return g;
        }
    }
}
