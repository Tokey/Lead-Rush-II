using System;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace LR2.World.Desert
{
    /// <summary>Ready meshes in the merged batches, the burnt-out van of the city set, and things that break when shot.</summary>
    public sealed partial class TownKit
    {
        public void Mesh(TM m, Vector3[] v, Vector3[] n, int[] t, Matrix4x4 at, Vector2[] uv = null)
        {
            var x = At(m);
            int first = x.v.Count;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = at.MultiplyPoint3x4(v[i]), q = at.MultiplyVector(n[i]).normalized;
                x.v.Add(p); x.n.Add(q); x.uv.Add(uv != null ? uv[i] : Uv(p, q));
            }
            for (int i = 0; i < t.Length; i++) x.t.Add(first + t[i]);
        }

        /// <summary>Everything added so far as children of <paramref name="home"/> (for one breakable thing).</summary>
        public void FlushInto(Transform home)
        {
            var inv = home.worldToLocalMatrix;
            foreach (var kv in _b)
            {
                var b = kv.Value;
                if (b.t.Count == 0) continue;
                var mesh = new Mesh { name = "town_prop" };
                for (int i = 0; i < b.v.Count; i++) { b.v[i] = inv.MultiplyPoint3x4(b.v[i]); b.n[i] = inv.MultiplyVector(b.n[i]).normalized; }
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                var go = new GameObject("part");
                go.transform.SetParent(home, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = TownMats.Get((TM)(kv.Key % 1000));
                r.rayTracingMode = RayTracingMode.Off;
                Renderers++;
                BigTris += b.t.Count / 3;
            }
            _b.Clear();
        }
    }

    public static partial class TownBuild
    {
        private static byte[] s_van;

        /// <summary>The file of the van, read on the main thread before the town is shaped on another one.</summary>
        public static void LoadVan()
        {
            var asset = Resources.Load<TextAsset>("LR2/City/vehicles");
            s_van = asset != null ? asset.bytes : null;
        }

        /// <summary>The burnt-out van of the city set, rusted: the one real vehicle mesh the build carries.</summary>
        public static void BurntVan(TownKit k, Vector3 at, float yaw)
        {
            byte[] b = s_van;
            s_van = null;
            if (b == null || b.Length < 8 || b[0] != 'L' || b[1] != 'R' || b[2] != '2' || b[3] != 'V') { Debug.LogWarning("[LR2] DESERT town: no vehicle file"); return; }
            var own = Matrix4x4.TRS(at, Yaw(yaw), Vector3.one);
            int p = 8, drawn = 0;
            string Word() { int l = b[p++]; p += l; return System.Text.Encoding.ASCII.GetString(b, p - l, l); }
            for (int i = BitConverter.ToInt32(b, 4); i > 0; i--)
            {
                string name = Word(), mat = Word();
                int nv = BitConverter.ToInt32(b, p), nt = BitConverter.ToInt32(b, p + 4); p += 8;
                int from = p;
                p += nv * 12 + nv * 8 + nt * 2;
                if (!name.StartsWith("vanburnt/") || mat == "glass" || mat == "craze" || mat == "edge") continue;
                var s = new short[nv * 6]; Buffer.BlockCopy(b, from, s, 0, nv * 12);
                var t16 = new ushort[nt]; Buffer.BlockCopy(b, from + nv * 20, t16, 0, nt * 2);
                var v = new Vector3[nv]; var n = new Vector3[nv]; var t = new int[nt];
                for (int j = 0; j < nv; j++) { v[j] = new Vector3(s[j * 3], s[j * 3 + 1], s[j * 3 + 2]) * 0.0002f; n[j] = new Vector3(s[(nv + j) * 3], s[(nv + j) * 3 + 1], s[(nv + j) * 3 + 2]) / 32767f; }
                for (int j = 0; j < nt; j++) t[j] = t16[j];
                TM m = mat == "v_vanburnt" ? TM.Rust : mat == "rubber" || mat == "tyre" ? TM.Black : TM.Iron;
                Debug.Log($"[LR2] DESERT town: van part {name} {mat} {nt / 3}");
                if (name.Contains("wheel"))
                {
                    // one wheel in the file; the city set puts it at four places
                    foreach (var w in new[] { new Vector3(1.46f, 0.34f, 0.84f), new Vector3(-1.4f, 0.34f, 0.84f), new Vector3(1.46f, 0.34f, -0.84f), new Vector3(-1.4f, 0.34f, -0.84f) })
                        k.Mesh(m, v, n, t, own * Matrix4x4.TRS(w, Quaternion.Euler(0f, w.z < 0f ? 180f : 0f, 0f), Vector3.one));
                }
                else k.Mesh(m, v, n, t, own);
                drawn += nt / 3;
            }
            if (drawn == 0) { Debug.LogWarning("[LR2] DESERT town: no van parts"); return; }
            k.Col("TownVan", at + Vector3.up * 0.8f, new Vector3(4.6f, 1.2f, 1.85f), SurfaceType.Metal, Yaw(yaw));
            k.Col("TownVanRoof", at + own.MultiplyVector(new Vector3(-0.4f, 1.7f, 0f)), new Vector3(3.2f, 0.65f, 1.8f), SurfaceType.Metal, Yaw(yaw));
        }

        /// <summary>Something that breaks when shot: its own object, mesh and health.</summary>
        public static void Breakable(TownKit k, string name, Vector3 at, float yaw, Vector3 size, SurfaceType s, float health, Action<TownKit> draw)
        {
            var own = new TownKit(k.C, null) { Small = true };
            draw(own);
            LR2Later.Do(() => MakeBreakable(k, own, name, at, yaw, size, s, health));
        }

        private static void MakeBreakable(TownKit k, TownKit own, string name, Vector3 at, float yaw, Vector3 size, SurfaceType s, float health)
        {
            var go = new GameObject(name);
            go.transform.SetParent(k.Home, false);
            go.transform.SetPositionAndRotation(at + Vector3.up * (size.y * 0.5f), Yaw(yaw));
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            go.layer = LR2Layers.Default;
            go.AddComponent<SurfaceIdentifier>().surface = s;
            own.FlushInto(go.transform);
            var prop = go.AddComponent<DestructibleProp>();
            prop.maxHealth = health;
            prop.surface = s;
            k.Renderers += own.Renderers;
            k.SmallTris += own.BigTris;
        }
    }
}
