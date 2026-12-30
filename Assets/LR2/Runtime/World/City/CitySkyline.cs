using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// The far city: 567 buildings of the open 3-D model of New York (Resources/LR2/City/skyline.bytes, written by Tools/city/pack_skyline.py),
    /// with sheets of windows on them, and three needle towers the survey of 2014 does not have yet. What stands on a lot of the ring is left out.
    /// </summary>
    internal static class CitySkyline
    {
        private static byte[] Read()
        {
            var asset = Resources.Load<TextAsset>("LR2/City/skyline");
            if (asset != null) return asset.bytes;
            // the trial: the finished build does not have the file, so it lies beside the pictures
            string file = LR2RunFlags.Text("-lr2CityData", Path.Combine(LR2RunFlags.Text("-lr2CityTex", ""), "skyline.bytes"));
            return File.Exists(file) ? File.ReadAllBytes(file) : null;
        }

        public static int Build(CityContext c, CityShell s, List<CityArchitecture.Lot> lots)
        {
            var bytes = Read();
            if (bytes == null) { Debug.LogWarning("[LR2] CITY: no skyline.bytes"); return 0; }
            var r = new BinaryReader(new MemoryStream(bytes));
            if (new string(r.ReadChars(4)) != "LR2S") return 0;
            int count = r.ReadInt32(), stood = 0;
            for (int b = 0; b < count; b++)
            {
                bool glass = r.ReadByte() != 0;
                float height = r.ReadSingle(), cx = r.ReadSingle(), cz = r.ReadSingle();
                int nv = r.ReadUInt16(), nt = r.ReadUInt16(), roofs = r.ReadUInt16();
                var v = new Vector3[nv];
                Vector2 lo = new Vector2(1e9f, 1e9f), hi = -lo;
                for (int i = 0; i < nv; i++)
                {
                    v[i] = new Vector3(cx + r.ReadInt16() * 0.02f, r.ReadInt16() * 0.02f, cz + r.ReadInt16() * 0.02f);
                    lo = Vector2.Min(lo, new Vector2(v[i].x, v[i].z)); hi = Vector2.Max(hi, new Vector2(v[i].x, v[i].z));
                }
                var t = new int[nt * 3];
                for (int i = 0; i < t.Length; i++) t[i] = r.ReadUInt16();
                bool clash = lo.x < 17f && hi.x > -17f || lo.y < 10f && hi.y > -10f;
                foreach (var l in lots) if (lo.x < l.x1 && hi.x > l.x0 && lo.y < l.z1 && hi.y > l.z0) { clash = true; break; }
                if (clash) continue;
                stood++;
                s.Use("Far_" + (int)((Mathf.Atan2(cz, cx) / (2f * Mathf.PI) + 0.5f) * 3.999f), c.Background, default, false);
                string wall = glass ? CityMaterials.FarGlass : CityMat.WindowFar.ToString();
                // each stands on another part of the sheet, whole storeys apart
                float du = (b * 7 % 12) * 3f, dv = (b * 5 % 12) * (glass ? 1.5f : 3f);
                for (int i = 0; i < nt; i++)
                {
                    Vector3 p0 = v[t[i * 3]], p1 = v[t[i * 3 + 1]], p2 = v[t[i * 3 + 2]], n = Vector3.Cross(p1 - p0, p2 - p0);
                    if (n.sqrMagnitude < 1e-6f) continue;
                    n.Normalize();
                    bool roof = i < roofs || Mathf.Abs(n.y) > 0.7f;
                    if (n.y < -0.5f) continue;
                    // not seen from the play area: backs
                    if (!roof && !SeenFrom(p0, n)) continue;
                    Vector3 u = roof ? Vector3.right : Vector3.Cross(Vector3.up, -n).normalized;
                    Vector2 M(Vector3 p) => roof ? new Vector2(p.x, p.z) : new Vector2(Vector3.Dot(p, u) + du, p.y * (glass ? 0.39f : 0.857f) + dv);
                    s.Triangle(roof ? CityMaterials.Roof : wall, p0, p1, p2, n, u, M(p0), M(p1), M(p2));
                }
            }
            return stood;
        }

        private static bool SeenFrom(Vector3 p, Vector3 n)
        {
            float best = -1e9f;
            for (int i = 0; i < 4; i++) best = Mathf.Max(best, ((i & 1) == 0 ? -44f : 44f) * n.x + ((i & 2) == 0 ? -48f : 48f) * n.z);
            return best - p.x * n.x - p.z * n.z > 0f;
        }
    }
}
