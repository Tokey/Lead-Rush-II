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
    /// B420: the simulated fire and smoke sheets (made offline by an own 3D solver, packed by Tools/blast_sheets_pack.py), used by the blasts
    /// and by the far smoke columns, and what draws them: the shader LR2/FireSheet and its fine noise. A file holds the sizes and the lamp of
    /// every picture and then the pictures as the card reads them (BC7 with mips), all gzipped: the game only unpacks, on another thread, and
    /// hands the bytes to the card, one picture a frame. From Resources, or for a test build without new assets from the folder named by
    /// <c>-lr2SheetDir</c> (the sheets and fire_sheet.bundle with the shader). Until they are there, or without them, blasts and columns
    /// look as before.
    /// </summary>
    internal static class LR2BlastSheets
    {
        public sealed class Sheet
        {
            /// <summary>Light from the right, top, front (roots) and density / from the left, below, behind / of the fire / motion of the gas.</summary>
            public Texture2D Plus, Minus, Glow, Move;
            public int Columns, Rows, Frames;
            public float Seconds, PivotU, PivotV, Emission, Motion;
            public float[] Width, Height;
            /// <summary>Colour and strength of the light of every picture, 1 = the brightest.</summary>
            public Vector3[] Lamp;
            public bool Ready;
        }

        public static readonly Sheet FuelA = new Sheet(), FuelB = new Sheet(), Burst = new Sheet(), Column = new Sheet(), Pool = new Sheet();
        // the column first: the maps stand in it from the start
        private static readonly (string name, Sheet sheet)[] All = { ("column_black", Column), ("fuel_a", FuelA), ("burst", Burst), ("pool_fire", Pool), ("fuel_b", FuelB) };
        private static bool s_started, s_looked;
        private static Shader s_shader;
        private static AssetBundle s_bundle;
        private static bool? s_available;

        /// <summary>A tiling noise for the shader: R and G billows of two sizes, B and A a vector that bends.</summary>
        public static Texture2D Detail { get; private set; }

        public static bool Ready => FuelA.Ready && FuelB.Ready && Burst.Ready && Column.Ready && Pool.Ready && Detail != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_started = s_looked = false; s_available = null; s_shader = null;
            foreach (var (_, sheet) in All) sheet.Ready = false;
            Detail = null;
            if (s_bundle != null) s_bundle.Unload(false);
            s_bundle = null;
        }

        /// <summary>The test folder of <c>-lr2SheetDir</c>. Research edition only: it loads a shader from outside the game.</summary>
        private static string TestFolder => LR2Edition.Research ? LR2RunFlags.Text("-lr2SheetDir", "") : "";

        /// <summary>The shader, null when this build has none.</summary>
        public static Shader Shader
        {
            get
            {
                if (s_looked) return s_shader;
                s_looked = true;
                string folder = TestFolder;
                string bundle = folder.Length > 0 ? Path.Combine(folder, "fire_sheet.bundle") : null;
                // the folder first: a test build may hold an older one in its Resources
                if (bundle != null && File.Exists(bundle))
                {
                    s_bundle = AssetBundle.LoadFromFile(bundle);
                    if (s_bundle != null)
                        foreach (var s in s_bundle.LoadAllAssets<Shader>()) s_shader = s;
                }
                if (s_shader == null) s_shader = Resources.Load<Shader>("LR2/LR2_FireSheet");
                if (s_shader != null && !s_shader.isSupported) { Debug.LogError("[LR2] LR2/FireSheet is not supported here"); s_shader = null; }
                return s_shader;
            }
        }

        /// <summary>True: sheets and shader are there, in the game's Resources or in the folder of <c>-lr2SheetDir</c>.</summary>
        public static bool Available
        {
            get
            {
                if (s_available == null)
                {
                    if (!SystemInfo.SupportsTextureFormat(TextureFormat.BC7) || Shader == null) s_available = false;
                    else
                    {
                        // a small text beside the sheets, so that nobody loads 16 MB to learn that they are there
                        var marker = Resources.Load<TextAsset>("LR2/FX/smoke_columns");
                        string folder = TestFolder;
                        s_available = marker != null || (folder.Length > 0 && File.Exists(Path.Combine(folder, "blast_column_black.bytes")));
                        if (marker != null) Resources.UnloadAsset(marker);
                    }
                }
                return s_available.Value;
            }
        }

        /// <summary>Loading starts with the first scene.</summary>
        public static void Arm()
        {
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }

        private static void OnScene(Scene scene, LoadSceneMode mode) => Begin();

        public static void Begin()
        {
            if (s_started || !Application.isPlaying || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Available) return;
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
            if (r.ReadInt32() != 0x5332524c || r.ReadInt32() != 2) throw new InvalidDataException("not a blast sheet of this form");
            s.Columns = r.ReadInt32(); s.Rows = r.ReadInt32(); s.Frames = r.ReadInt32();
            s.Seconds = r.ReadSingle(); s.PivotU = r.ReadSingle(); s.PivotV = r.ReadSingle(); s.Emission = r.ReadSingle(); s.Motion = r.ReadSingle();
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

        // ------------------------------------------------------------------------------------------------ the fine noise

        private const int N = 256;

        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
        }

        private static float Value(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ix % cells, x1 = (ix + 1) % cells, y0 = iy % cells, y1 = (iy + 1) % cells;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), fx), Mathf.Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), fx), fy);
        }

        /// <summary>Cloud noise: octaves of value noise folded at their middle, so it creases as smoke does and shows no cells.</summary>
        private static float Folded(float u, float v, int cells, int seed)
        {
            float sum = 0f, part = 1f, all = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += part * Mathf.Abs(Value(u, v, cells << o, seed + o * 7) * 2f - 1f);
                all += part;
                part *= 0.55f;
            }
            return sum / all;
        }

        private static Color32[] Noise()
        {
            var at = new Color32[N * N];
            Parallel.For(0, N, new ParallelOptions { MaxDegreeOfParallelism = 4 }, y =>
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                    float bx = Value(u, v, 8, 71) * 0.65f + Value(u, v, 21, 73) * 0.35f;
                    float by = Value(u, v, 8, 83) * 0.65f + Value(u, v, 21, 89) * 0.35f;
                    // bent before it is read, so the creases curl
                    float cu = Mathf.Repeat(u + (bx - 0.5f) * 0.16f, 1f), cv = Mathf.Repeat(v + (by - 0.5f) * 0.16f, 1f);
                    float big = Folded(cu, cv, 5, 11), small_ = Folded(cu, cv, 11, 47);
                    // the values spread over the whole range, 0.5 in the middle
                    at[y * N + x] = new Color32((byte)(Mathf.Clamp01((big - 0.34f) * 2f + 0.5f) * 255f), (byte)(Mathf.Clamp01((small_ - 0.34f) * 2f + 0.5f) * 255f), (byte)(bx * 255f), (byte)(by * 255f));
                }
            });
            return at;
        }

        private sealed class Pump : MonoBehaviour
        {
            private IEnumerator Start()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string folder = TestFolder;
                int done = 0;
                double longest = 0;
                var noise = Task.Run(() => Noise());
                while (!noise.IsCompleted) yield return null;
                var detail = new Texture2D(N, N, TextureFormat.RGBA32, true, true)
                { name = "LR2 fire noise", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                detail.SetPixels32(noise.Result);
                detail.Apply(true, true);
                Detail = detail;
                foreach (var (name, sheet) in All)
                {
                    byte[] packed = null;
                    string file = folder.Length > 0 ? Path.Combine(folder, "blast_" + name + ".bytes") : null;
                    // the folder first: a test build may hold the sheets of an older form in its Resources
                    if (file == null || !File.Exists(file))
                    {
                        var request = Resources.LoadAsync<TextAsset>("LR2/FX/blast_" + name);
                        yield return request;
                        if (request.asset is TextAsset asset) { packed = asset.bytes; Resources.UnloadAsset(asset); }
                        if (packed == null) continue;
                        file = null;
                    }
                    var work = Task.Run(() => Unpack(packed ?? File.ReadAllBytes(file), sheet));
                    while (!work.IsCompleted) yield return null;
                    if (work.IsFaulted) { Debug.LogError($"[LR2] blast sheet {name}: {work.Exception.GetBaseException().Message}"); continue; }
                    var maps = work.Result;
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var m = maps[i];
                        double before = clock.Elapsed.TotalMilliseconds;
                        // not cleared first (every byte comes from the file), and the upload in the next frame. Only the fire is a colour
                        var t = new Texture2D(m.width, m.height, TextureFormat.BC7, m.mips, m.kind != 1, true)
                        { name = $"LR2 blast {name} {m.kind}", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                        t.LoadRawTextureData(m.data);
                        maps[i].data = null;
                        longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds - before);
                        yield return null;
                        before = clock.Elapsed.TotalMilliseconds;
                        t.Apply(false, true);
                        if (m.kind == 0) sheet.Plus = t; else if (m.kind == 1) sheet.Glow = t; else if (m.kind == 2) sheet.Minus = t; else sheet.Move = t;
                        longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds - before);
                        yield return null;
                    }
                    sheet.Ready = sheet.Plus != null && sheet.Move != null;
                    if (sheet.Ready) done++;
                }
                Debug.Log($"[LR2] blast sheets: {done} of {All.Length} in {clock.ElapsedMilliseconds} ms, longest upload {longest:0.0} ms");
                Destroy(gameObject);
            }
        }
    }
}
