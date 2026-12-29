using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B420: the simulated smoke column sheet (an own 3D solver, packed by Tools/smoke_columns_pack.py): sizes first, then the pictures
    /// as the card reads them (BC7 with mips), all gzipped. From Resources/LR2/FX, or for a test build without new assets from the folder
    /// named by <c>-lr2SheetDir</c>. Unpacked on another thread and handed to the card one picture a frame. A column that leans the other
    /// way is drawn mirrored; its picture is made here from the first one (the light from the sides swaps). Without the files the game
    /// draws its old smoke. The pictures stay for the next map.
    /// </summary>
    internal static class LR2SmokeSheet
    {
        public sealed class Sheet
        {
            /// <summary>R, G, B = light from the right, above, the front (LR2/ParticleLit reads it so); A = density.</summary>
            public Texture2D Body, Mirrored;
            /// <summary>Smoke as lit from below.</summary>
            public Texture2D Below;
            public int Columns, Rows, Frames;
            public float Seconds, PivotU, PivotV;
            public float[] Width, Height;
            public bool Ready;
        }

        // one sheet for every column: the thinner grey one of the simulation comes apart half way up in part of its loop, so the
        // grey columns are this one, paler and thinner
        public static readonly Sheet Black = new Sheet();
        private static readonly (string name, Sheet sheet)[] All = { ("column_black", Black) };
        private static bool s_started;
        private static bool? s_available;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_started = false;
            s_available = null;
            Black.Ready = false;
        }

        /// <summary>True: the sheets are there, in the game's Resources or in the folder of <c>-lr2SheetDir</c>.</summary>
        public static bool Available
        {
            get
            {
                if (s_available == null)
                {
                    if (!SystemInfo.SupportsTextureFormat(TextureFormat.BC7)) s_available = false;
                    else
                    {
                        var marker = Resources.Load<TextAsset>("LR2/FX/smoke_columns");
                        string folder = LR2RunFlags.Text("-lr2SheetDir", "");
                        s_available = marker != null || (folder.Length > 0 && File.Exists(Path.Combine(folder, "smoke_column_black.bytes")));
                        if (marker != null) Resources.UnloadAsset(marker);
                    }
                }
                return s_available.Value;
            }
        }

        public static bool Ready => Black.Ready;

        /// <summary>Loads them once, over some frames.</summary>
        public static void Begin()
        {
            if (s_started || !Application.isPlaying || !Available) return;
            s_started = true;
            var go = new GameObject("LR2 smoke sheets") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Pump>();
        }

        private struct Map { public int kind, width, height, mips; public byte[] data, mirrored; }

        private static Map[] Unpack(byte[] packed, Sheet s)
        {
            using var zip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var r = new BinaryReader(zip);
            if (r.ReadInt32() != 0x5332524c || r.ReadInt32() != 1) throw new InvalidDataException("not a smoke sheet");
            s.Columns = r.ReadInt32(); s.Rows = r.ReadInt32(); s.Frames = r.ReadInt32();
            s.Seconds = r.ReadSingle(); s.PivotU = r.ReadSingle(); s.PivotV = r.ReadSingle(); r.ReadSingle();
            s.Width = new float[s.Frames]; s.Height = new float[s.Frames];
            for (int i = 0; i < s.Frames; i++) s.Width[i] = r.ReadSingle();
            for (int i = 0; i < s.Frames; i++) s.Height[i] = r.ReadSingle();
            for (int i = 0; i < s.Frames * 3; i++) r.ReadSingle();
            r.ReadSingle();
            var maps = new Map[r.ReadInt32()];
            for (int i = 0; i < maps.Length; i++)
            {
                maps[i] = new Map { kind = r.ReadInt32(), width = r.ReadInt32(), height = r.ReadInt32(), mips = r.ReadInt32() };
                int length = r.ReadInt32();
                maps[i].data = r.ReadBytes(length);
                if (maps[i].data.Length != length) throw new InvalidDataException("smoke sheet cut short");
                if (maps[i].kind == 0) maps[i].mirrored = Mirror(maps[i].data);
            }
            return maps;
        }

        /// <summary>The atlas for a mirrored column: red (light from the right) turns round its middle, 1.1 - red, as the shader
        /// takes the other side. All blocks are BC7 mode 6: the two ends of red are 7 bits from bit 7 and from bit 14, their lowest
        /// bit is bit 63 and bit 64.</summary>
        private static byte[] Mirror(byte[] data)
        {
            var to = (byte[])data.Clone();
            for (int at = 0; at + 16 <= to.Length; at += 16)
            {
                ulong lo = System.BitConverter.ToUInt64(to, at);
                int p0 = (int)(lo >> 63), p1 = to[at + 8] & 1;
                int a = (int)(lo >> 7) & 127, b = (int)(lo >> 14) & 127;
                a = Mathf.Clamp((280 - (a * 2 + p0) - p0 + 1) / 2, 0, 127);
                b = Mathf.Clamp((280 - (b * 2 + p1) - p1 + 1) / 2, 0, 127);
                lo = (lo & ~((127UL << 7) | (127UL << 14))) | ((ulong)a << 7) | ((ulong)b << 14);
                for (int k = 0; k < 8; k++) to[at + k] = (byte)(lo >> (8 * k));
            }
            return to;
        }

        private sealed class Pump : MonoBehaviour
        {
            private IEnumerator Start()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string folder = LR2RunFlags.Text("-lr2SheetDir", "");
                int done = 0;
                double longest = 0;
                foreach (var (name, sheet) in All)
                {
                    var request = Resources.LoadAsync<TextAsset>("LR2/FX/smoke_" + name);
                    yield return request;
                    byte[] packed = null;
                    if (request.asset is TextAsset asset) { packed = asset.bytes; Resources.UnloadAsset(asset); }
                    string file = folder.Length > 0 ? Path.Combine(folder, "smoke_" + name + ".bytes") : null;
                    if (packed == null && (file == null || !File.Exists(file))) continue;
                    var work = Task.Run(() => Unpack(packed ?? File.ReadAllBytes(file), sheet));
                    while (!work.IsCompleted) yield return null;
                    if (work.IsFaulted) { Debug.LogError($"[LR2] smoke sheet {name}: {work.Exception.GetBaseException().Message}"); continue; }
                    var maps = work.Result;
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var m = maps[i];
                        for (int side = 0; side < (m.mirrored != null ? 2 : 1); side++)
                        {
                            double before = clock.Elapsed.TotalMilliseconds;
                            var t = new Texture2D(m.width, m.height, TextureFormat.BC7, m.mips, true)
                            { name = $"LR2 smoke {name} {m.kind} {side}", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                            t.LoadRawTextureData(side == 0 ? m.data : m.mirrored);
                            t.Apply(false, true);
                            if (m.kind != 0) sheet.Below = t; else if (side == 0) sheet.Body = t; else sheet.Mirrored = t;
                            longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds - before);
                            yield return null;
                        }
                        maps[i].data = maps[i].mirrored = null;
                    }
                    sheet.Ready = sheet.Body != null && sheet.Mirrored != null;
                    if (sheet.Ready) done++;
                }
                Debug.Log($"[LR2] smoke sheets: {done} of {All.Length} in {clock.ElapsedMilliseconds} ms, longest upload {longest:0.0} ms");
                Destroy(gameObject);
            }
        }
    }
}
