using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// The vehicles one can walk up to: cab, bus, van, truck, painted or out of a fire. Their parts and pictures are made by
    /// <c>Tools/city/vehicles/export.py</c>, with them the concrete and the sacks that stand about (Resources/LR2/City/vehicles.bytes, Textures/City/v_*); here a wreck gets its state: how it is bent, which panes
    /// are whole, crazed or out, bonnet up or gone, flat tyres. Without the file the simpler bodies of <see cref="DressCars"/> stand there.
    /// </summary>
    internal static class CityVehicles
    {
        private sealed class Part { public string name, mat; public Vector3[] v, n; public Vector2[] uv; public int[] t; }
        private static Dictionary<string, List<Part>> s_kinds;

        public static bool Has(string kind) { Read(); return s_kinds.ContainsKey(kind); }
        public static void Forget() => s_kinds = null;

        private static void Read()
        {
            if (s_kinds != null) return;
            s_kinds = new Dictionary<string, List<Part>>();
            var asset = Resources.Load<TextAsset>("LR2/City/vehicles");
            byte[] b = asset != null ? asset.bytes : null;
            if (b == null)
            {
                string sky = LR2RunFlags.Text("-lr2CityData", ""), file = sky.Length > 0 ? Path.Combine(Path.GetDirectoryName(sky), "vehicles.bytes") : Path.Combine(LR2RunFlags.Text("-lr2CityTex", ""), "vehicles.bytes");
                if (File.Exists(file)) b = File.ReadAllBytes(file);
            }
            if (b == null || b.Length < 8 || b[0] != 'L' || b[1] != 'R' || b[2] != '2' || b[3] != 'V') { Debug.LogWarning("[LR2] CITY: no vehicles.bytes, the simple wrecks stand in"); return; }
            int at = 8;
            string Word() { int l = b[at++]; at += l; return System.Text.Encoding.ASCII.GetString(b, at - l, l); }
            for (int i = BitConverter.ToInt32(b, 4); i > 0; i--)
            {
                string name = Word(); var p = new Part { mat = Word() };
                int nv = BitConverter.ToInt32(b, at), nt = BitConverter.ToInt32(b, at + 4); at += 8;
                var s = new short[nv * 6]; Buffer.BlockCopy(b, at, s, 0, nv * 12); at += nv * 12;
                var f = new float[nv * 2]; Buffer.BlockCopy(b, at, f, 0, nv * 8); at += nv * 8;
                var t = new ushort[nt]; Buffer.BlockCopy(b, at, t, 0, nt * 2); at += nt * 2;
                p.v = new Vector3[nv]; p.n = new Vector3[nv]; p.uv = new Vector2[nv]; p.t = new int[nt];
                for (int k = 0; k < nv; k++) { p.v[k] = new Vector3(s[k * 3], s[k * 3 + 1], s[k * 3 + 2]) * 0.0002f; p.n[k] = new Vector3(s[(nv + k) * 3], s[(nv + k) * 3 + 1], s[(nv + k) * 3 + 2]) / 32767f; p.uv[k] = new Vector2(f[k * 2], f[k * 2 + 1]); }
                for (int k = 0; k < nt; k++) p.t[k] = t[k];
                int cut = name.IndexOf('/'); p.name = name.Substring(cut + 1); string kind = name.Substring(0, cut);
                if (!s_kinds.TryGetValue(kind, out var list)) s_kinds[kind] = list = new List<Part>();
                list.Add(p);
            }
        }

        /// <summary>One ready thing (concrete, a sack): <paramref name="kind"/>/<paramref name="name"/> and, if it has them, its bars.</summary>
        public static bool Piece(DressKit k, string kind, int name, Matrix4x4 own)
        {
            Read();
            if (!s_kinds.TryGetValue(kind, out var parts)) return false;
            string n = name.ToString(), bars = n + ".bars";
            foreach (var p in parts) if (p.name == n || p.name == bars) { k.Mat(Look(p.mat, null)); k.Add(p.v, p.n, p.uv, p.t, own, null); }
            return true;
        }

        private static DressMat Look(string mat, DressCars.State c)
        {
            switch (mat)
            {
                case "v_cab": return DressMat.VCab;
                case "v_cabburnt": return DressMat.VCabBurnt;
                case "v_bus": return DressMat.VBus;
                case "v_busburnt": return DressMat.VBusBurnt;
                case "v_van": return c.Paint == DressMat.Dark ? DressMat.VVanDark : c.Paint == DressMat.Olive ? DressMat.VVanOlive : DressMat.VVan;
                case "v_vanburnt": return DressMat.VVanBurnt;
                case "v_truck": return c.Paint == DressMat.Olive ? DressMat.VTruckOlive : DressMat.VTruck;
                case "v_wall": return DressMat.VWall;
                case "v_bag": return DressMat.VBag;
                case "trim": return DressMat.Trim;
                case "cloth": return DressMat.Cloth;
                case "rubber": return DressMat.Rubber;
                case "tyre": return DressMat.Tyre;
                case "glass": return DressMat.Glass;
                case "craze": return DressMat.Craze;
                case "edge": return DressMat.Edge;
                case "burnt": return DressMat.Burnt;
                default: return DressMat.Black;
            }
        }

        /// <summary>The shell throws the shadow; what sits in it or on it (seats, linings, handles, glass) is drawn without one and stays out of ray tracing.</summary>
        private static bool Shell(string part) => part == "body" || part == "hood" || part == "door" || part == "doors" || part == "floor" || part == "frame" || part == "cooler" || part == "wheel.tyre" || part == "wheelrim";

        private static readonly Dictionary<string, Vector3[]> s_wheels = new Dictionary<string, Vector3[]>
        {
            // places of the wheels (middle of the tread, height of the axle) and, last, the radius
            ["cab"] = new[] { new Vector3(1.46f, 0.335f, 0.805f), new Vector3(-1.42f, 0.335f, 0.805f), Vector3.one * 0.335f },
            ["bus"] = new[] { new Vector3(2.95f, 0.47f, 1.08f), new Vector3(-2.65f, 0.47f, 1.06f), Vector3.one * 0.47f },
            ["van"] = new[] { new Vector3(1.46f, 0.34f, 0.84f), new Vector3(-1.40f, 0.34f, 0.84f), Vector3.one * 0.34f },
            ["truck"] = new[] { new Vector3(2.1f, 0.40f, 0.94f), new Vector3(-1.75f, 0.40f, 0.88f), Vector3.one * 0.40f },
        };

        /// <summary>A wreck with its middle at the place of the kit, wheels on y = 0, nose to +x.</summary>
        public static void Draw(DressKit k, string kind, DressCars.State c, Func<Vector3, Vector3> bend)
        {
            Read();
            string key = c.Burnt ? kind + "burnt" : kind;
            if (!s_kinds.TryGetValue(key, out var parts)) return;
            var panes = new Dictionary<string, string>();
            string Pane(string n)
            {
                if (!panes.TryGetValue(n, out var s)) panes[n] = s = k.Chance(n == "ws" ? Mathf.Min(c.Out, 0.45f) : c.Out) ? "out" : k.Chance(c.Crazed) ? "crazed" : "whole";
                return s;
            }
            var w = s_wheels[kind];
            bool small = k.Small;
            float r = w[2].x, hinge = k.R(36f, 50f);
            foreach (var p in parts)
            {
                if (p.name.StartsWith("wheel.")) continue;
                Matrix4x4 own = Matrix4x4.identity;
                int cut = p.name.IndexOf('/');
                if (cut > 0)
                {
                    string state = p.name.Substring(cut + 1);
                    if (state.EndsWith("_edge")) state = state.Substring(0, state.Length - 5);
                    if (state != Pane(p.name.Substring(0, cut))) continue;
                }
                else if (p.name == "guard" && c.Paint != DressMat.Olive) continue;
                else if (p.name == "hood")
                {
                    if (c.HoodGone) continue;
                    if (c.HoodUp) own = Matrix4x4.Translate(new Vector3(1.09f, 0.965f, 0f)) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, hinge)) * Matrix4x4.Translate(new Vector3(-1.09f, -0.965f, 0f));
                }
                else if ((p.name == "engine" || p.name == "bay") && !c.HoodUp && !c.HoodGone) continue;
                else if ((p.name == "box" || p.name.StartsWith("sign")) && kind == "cab" && !c.TaxiSign) continue;
                k.Small = small || !Shell(p.name); k.Mat(Look(p.mat, c));
                k.Add(p.v, p.n, p.uv, p.t, own, p.name == "hood" && c.HoodUp ? q => q + new Vector3(0f, -c.Low + 0.02f * Mathf.Sin(q.x * 9f + q.z * 5f), 0f) : bend);
            }
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f; int state = c.Burnt ? 2 : c.Flat[i]; Vector3 at = w[i < 2 ? 0 : 1];
                float high = state == 2 ? r * 0.68f : state == 1 ? r * 0.86f : r, spin = k.R(0f, 360f);
                var own = Matrix4x4.TRS(new Vector3(at.x, high, at.z * side), Quaternion.Euler(0f, (i < 2 ? c.Steer : 0f) + (side > 0f ? 0f : 180f), 0f) * Quaternion.Euler(0f, 0f, spin), Vector3.one);
                // a tyre stands on a flat place; without air it is pressed wide
                Func<Vector3, Vector3> press = q => { float under = 0.012f - q.y; if (state == 1) { float near = Mathf.Clamp01((0.16f - q.y) / 0.16f); q.z += Mathf.Sign(q.z - at.z * side) * 0.035f * near * near; } if (under > 0f) q.y += under; return q; };
                foreach (var p in parts) if (p.name.StartsWith("wheel.")) { k.Small = small || !Shell(p.name) && !c.Burnt; k.Mat(Look(p.mat, c)); k.Add(p.v, p.n, p.uv, p.t, own, p.name == "wheel.disc" ? null : press); }
            }
            k.Small = small;
        }
    }
}
