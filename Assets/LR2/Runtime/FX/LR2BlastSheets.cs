using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.FX
{
    /// <summary>
    /// B420: the simulated fire and smoke sheets of the blasts (made offline by an own 3D solver, packed by Logs/grit/blast3/pack.py).
    /// A file holds the sizes and the lamp of every picture and then the pictures as the card reads them (BC7 with mips), all gzipped:
    /// the game only unpacks, on another thread, and hands the bytes to the card, one picture a frame. From Resources/LR2/FX, or for a
    /// test build without new assets from the folder named by <c>-lr2SheetDir</c>. Until they are there, or without them, the blasts
    /// look as before.
    /// </summary>
    internal static class LR2BlastSheets
    {
        public sealed class Sheet
        {
            /// <summary>R, G, B = light from the right, above, the front; A = density (the form LR2/ParticleLit reads).</summary>
            public Texture2D Body;
            /// <summary>Light the fire gives (share of <see cref="Emission"/>).</summary>
            public Texture2D Fire;
            /// <summary>Smoke as lit from below (the column only).</summary>
            public Texture2D Below;
            public int Columns, Rows, Frames;
            public float Seconds, PivotU, PivotV, Emission;
            public float[] Width, Height;
            /// <summary>Colour and strength of the light of every picture, 1 = the brightest.</summary>
            public Vector3[] Lamp;
            public bool Ready;
        }

        public static readonly Sheet FuelA = new Sheet(), FuelB = new Sheet(), Burst = new Sheet(), Column = new Sheet(), Pool = new Sheet();
        private static readonly (string name, Sheet sheet)[] All = { ("fuel_a", FuelA), ("burst", Burst), ("pool_fire", Pool), ("fuel_b", FuelB), ("column_black", Column) };
        private static bool s_started;

        public static bool Ready => FuelA.Ready && FuelB.Ready && Burst.Ready && Column.Ready && Pool.Ready;

        /// <summary>Loading starts with the first scene.</summary>
        public static void Arm()
        {
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }

        private static void OnScene(Scene scene, LoadSceneMode mode) => Begin();

        public static void Begin()
        {
            if (s_started || !Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            s_started = true;
            var go = new GameObject("LR2 blast sheets") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Pump>();
        }

        private struct Map { public int kind, width, height, mips; public byte[] data; }

        private static Map[] Unpack(byte[] packed, Sheet s)
        {
            using var zip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var r = new BinaryReader(zip);
            if (r.ReadInt32() != 0x5332524c || r.ReadInt32() != 1) throw new InvalidDataException("not a blast sheet");
            s.Columns = r.ReadInt32(); s.Rows = r.ReadInt32(); s.Frames = r.ReadInt32();
            s.Seconds = r.ReadSingle(); s.PivotU = r.ReadSingle(); s.PivotV = r.ReadSingle(); s.Emission = r.ReadSingle();
            s.Width = new float[s.Frames]; s.Height = new float[s.Frames]; s.Lamp = new Vector3[s.Frames];
            for (int i = 0; i < s.Frames; i++) s.Width[i] = r.ReadSingle();
            for (int i = 0; i < s.Frames; i++) s.Height[i] = r.ReadSingle();
            for (int i = 0; i < s.Frames; i++) s.Lamp[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            r.ReadSingle();
            var maps = new Map[r.ReadInt32()];
            for (int i = 0; i < maps.Length; i++)
            {
                maps[i] = new Map { kind = r.ReadInt32(), width = r.ReadInt32(), height = r.ReadInt32(), mips = r.ReadInt32() };
                int length = r.ReadInt32();
                maps[i].data = r.ReadBytes(length);
                if (maps[i].data.Length != length) throw new InvalidDataException("blast sheet cut short");
            }
            return maps;
        }

        private sealed class Pump : MonoBehaviour
        {
            private IEnumerator Start()
            {
                if (!SystemInfo.SupportsTextureFormat(TextureFormat.BC7)) { Destroy(gameObject); yield break; }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string folder = LR2RunFlags.Text("-lr2SheetDir", "");
                int done = 0;
                double longest = 0;
                foreach (var (name, sheet) in All)
                {
                    var request = Resources.LoadAsync<TextAsset>("LR2/FX/blast_" + name);
                    yield return request;
                    byte[] packed = null;
                    if (request.asset is TextAsset asset) { packed = asset.bytes; Resources.UnloadAsset(asset); }
                    string file = folder.Length > 0 ? Path.Combine(folder, "blast_" + name + ".bytes") : null;
                    if (packed == null && (file == null || !File.Exists(file))) continue;
                    var work = Task.Run(() => Unpack(packed ?? File.ReadAllBytes(file), sheet));
                    while (!work.IsCompleted) yield return null;
                    if (work.IsFaulted) { Debug.LogError($"[LR2] blast sheet {name}: {work.Exception.GetBaseException().Message}"); continue; }
                    var maps = work.Result;
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var m = maps[i];
                        double before = clock.Elapsed.TotalMilliseconds;
                        // not cleared first (every byte comes from the file), and the upload in the next frame
                        var t = new Texture2D(m.width, m.height, TextureFormat.BC7, m.mips, m.kind == 0, true)
                        { name = $"LR2 blast {name} {m.kind}", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                        t.LoadRawTextureData(m.data);
                        maps[i].data = null;
                        longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds - before);
                        yield return null;
                        before = clock.Elapsed.TotalMilliseconds;
                        t.Apply(false, true);
                        if (m.kind == 0) sheet.Body = t; else if (m.kind == 1) sheet.Fire = t; else sheet.Below = t;
                        longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds - before);
                        yield return null;
                    }
                    sheet.Ready = sheet.Body != null;
                    if (sheet.Ready) done++;
                }
                Debug.Log($"[LR2] blast sheets: {done} of {All.Length} in {clock.ElapsedMilliseconds} ms, longest upload {longest:0.0} ms");
                Destroy(gameObject);
            }
        }
    }
}
