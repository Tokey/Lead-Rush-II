using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// Furniture and small things of the rooms: photographed CC0 models of Poly Haven, made light and joined on two sheets of pictures by
    /// <c>Tools/city/pack_models.py</c> (Resources/LR2/City/models.bytes; the run-time trial reads the file beside skyline.bytes). They are
    /// written into the merged meshes of <see cref="CityShell"/>: no object, no renderer and no collider of their own.
    /// </summary>
    internal static class CityModels
    {
        public sealed class Model
        {
            public bool small; public Vector3 size, mid;
            public Vector3[] p, n; public Vector4[] t; public Vector2[] uv; public ushort[] tri;
        }
        private static Dictionary<string, Model> s_all;

        public static void Forget() => s_all = null;
        public static Model Get(string name)
        {
            if (s_all == null) Read();
            return s_all.TryGetValue(name, out var m) ? m : null;
        }

        private static void Read()
        {
            s_all = new Dictionary<string, Model>();
            var asset = Resources.Load<TextAsset>("LR2/City/models");
            byte[] b = asset != null ? asset.bytes : null;
            if (b == null)
            {
                string sky = LR2RunFlags.Text("-lr2CityData", ""), file = sky.Length == 0 ? "" : Path.Combine(Path.GetDirectoryName(sky) ?? "", "models.bytes");
                if (File.Exists(file)) b = File.ReadAllBytes(file);
            }
            if (b == null) { Debug.LogWarning("[LR2] CITY: no models.bytes, the rooms stay without furniture"); return; }
            var r = new BinaryReader(new MemoryStream(b));
            if (new string(r.ReadChars(4)) != "LR2M") return;
            for (int k = r.ReadInt32(); k > 0; k--)
            {
                string name = System.Text.Encoding.ASCII.GetString(r.ReadBytes(32)).TrimEnd('\0');
                var m = new Model { small = r.ReadInt32() == 1 };
                int nv = r.ReadInt32(), ni = r.ReadInt32();
                Vector3 V() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                m.size = V(); m.mid = V();
                m.p = new Vector3[nv]; m.n = new Vector3[nv]; m.t = new Vector4[nv]; m.uv = new Vector2[nv]; m.tri = new ushort[ni];
                for (int i = 0; i < nv; i++)
                {
                    m.p[i] = m.mid + new Vector3(r.ReadInt16() * m.size.x, r.ReadInt16() * m.size.y, r.ReadInt16() * m.size.z) / 65534f; r.ReadInt16();
                    m.n[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f; r.ReadSByte();
                    m.t[i] = new Vector4(r.ReadSByte(), r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f;
                    m.uv[i] = new Vector2(r.ReadUInt16(), r.ReadUInt16()) / 65535f;
                }
                for (int i = 0; i < ni; i++) m.tri[i] = r.ReadUInt16();
                s_all[name] = m;
            }
        }
    }
}
