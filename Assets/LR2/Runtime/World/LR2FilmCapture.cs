using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace LR2.World
{
    /// <summary>
    /// The picture and sound of a filmed shot: every picture goes through ffmpeg into one video (HDR10 when the screen is in HDR),
    /// the game's mix into one float32 file. Used by the trailer rig (replays) and the film stage (directed soldiers). With a shutter
    /// several rendered pictures are added in linear light into one filmed frame: real motion blur, at the price of that many renders.
    /// </summary>
    internal sealed class LR2FilmCapture
    {
        private readonly string _tag;
        private Process _ff;
        private BlockingCollection<byte[]> _queue;
        private Thread _writer;
        private FileStream _pcm;
        private RenderTexture _rt, _sum;
        private Material _shutter;
        private bool _hdr;
        private Func<bool, ProcessStartInfo> _start;
        private string _path;

        public long SoundSamples { get; private set; }
        public int Frames { get; private set; }
        public bool Hdr => _hdr;

        public LR2FilmCapture(string tag) { _tag = tag; }

        /// <summary>Opens <paramref name="path"/>.mp4 (and .f32 with <paramref name="sound"/>) for pictures of the screen's size.</summary>
        public void Open(string path, string ffmpeg, string codec, int fps, bool sound, bool shutter = false)
        {
            int w = Screen.width, h = Screen.height;
            _hdr = HDROutputSettings.main != null && HDROutputSettings.main.active;      // then the picture is PQ, 10 bits a colour
            _rt = _hdr ? new RenderTexture(w, h, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.A2B10G10R10_UNormPack32)
                       : new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            if (shutter)
            {
                var shader = Resources.Load<Shader>("LR2/LR2_FilmShutter");
                if (shader == null || !shader.isSupported) Debug.Log($"[LR2] {_tag} shutter shader missing: no motion blur");
                else
                {
                    _shutter = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    _shutter.SetFloat("_PQ", _hdr ? 1f : 0f);
                    _sum = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                }
            }
            _path = path;
            _start = upsideDown => new ProcessStartInfo(ffmpeg, $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt {(_hdr ? "x2bgr10le" : "rgba")} -s {w}x{h} -r {fps} -i - -vf {(upsideDown ? "vflip," : "")}scale=out_color_matrix={(_hdr ? "bt2020" : "bt709")}:out_range=tv {codec} {(_hdr ? "-color_primaries bt2020 -color_trc smpte2084 -colorspace bt2020nc" : "-color_primaries bt709 -color_trc bt709 -colorspace bt709")} -color_range tv \"{path}.mp4\"")
                { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
            if (sound) { _pcm = File.Create(path + ".f32"); AudioRenderer.Start(); }
        }

        /// <summary>ffmpeg starts with the first picture: only that tells which way up the screen's pictures come.</summary>
        private void Begin(byte[] first)
        {
            _ff = Process.Start(_start(UpsideDown(first)));
            _queue = new BlockingCollection<byte[]>(12);
            var q = _queue; var pipe = _ff.StandardInput.BaseStream; string tag = _tag;
            _writer = new Thread(() => { try { foreach (var d in q.GetConsumingEnumerable()) pipe.Write(d, 0, d.Length); pipe.Flush(); pipe.Close(); } catch (Exception e) { Debug.Log($"[LR2] {tag} pipe: " + e.Message); while (q.TryTake(out _, 2000)) { } } });
            _writer.Start();
        }

        /// <summary>
        /// Are the rows of a picture from the screen's bottom up? They were in the trailer of 12-23, and were not on 12-24, in SDR and in
        /// HDR (every take stood on its head), so it is measured: the picture is held against Unity's own screenshot of the same moment,
        /// whose rows are known.
        /// </summary>
        private bool UpsideDown(byte[] raw)
        {
            Texture2D known = null;
            try
            {
                known = ScreenCapture.CaptureScreenshotAsTexture();     // rows from the bottom
                int w = _rt.width, h = _rt.height;
                if (known == null || known.width != w || known.height != h) { Debug.Log($"[LR2] {_tag} which way up: no screenshot to hold it against"); return false; }
                const int n = 48;
                var a = new float[n * n]; var up = new float[n * n]; var down = new float[n * n];
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int x = (2 * i + 1) * w / (2 * n), y = (2 * j + 1) * h / (2 * n), k = j * n + i;
                        a[k] = known.GetPixel(x, y).g;
                        up[k] = Green(raw, (y * w + x) * 4);
                        down[k] = Green(raw, ((h - 1 - y) * w + x) * 4);
                    }
                float same = Alike(a, up), turned = Alike(a, down);
                bool flip = Mathf.Abs(same - turned) < 0.02f ? false : same > turned;
                Debug.Log(FormattableString.Invariant($"[LR2] {_tag} {Path.GetFileName(_path)}: rows from the {(flip ? "bottom" : "top")} (likeness {same:0.00} as they come, {turned:0.00} turned over)"));
                return flip;
            }
            catch (Exception e) { Debug.Log($"[LR2] {_tag} which way up: {e.Message}"); return false; }
            finally { if (known != null) UnityEngine.Object.Destroy(known); }
        }

        private float Green(byte[] raw, int at) => _hdr ? (BitConverter.ToUInt32(raw, at) >> 10 & 1023u) / 1023f : raw[at + 1] / 255f;

        /// <summary>Correlation of two pictures: brightness and contrast do not matter.</summary>
        private static float Alike(float[] a, float[] b)
        {
            float ma = 0f, mb = 0f, ab = 0f, aa = 0f, bb = 0f;
            for (int i = 0; i < a.Length; i++) { ma += a[i]; mb += b[i]; }
            ma /= a.Length; mb /= a.Length;
            for (int i = 0; i < a.Length; i++) { float x = a[i] - ma, y = b[i] - mb; ab += x * y; aa += x * x; bb += y * y; }
            return ab / Mathf.Max(1e-9f, Mathf.Sqrt(aa * bb));
        }

        /// <summary>Once in every rendered frame (at its end): the sound of that frame.</summary>
        public void Sound()
        {
            if (_pcm == null) return;
            int n = AudioRenderer.GetSampleCountForCaptureFrame() * (AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : Channels());
            if (n <= 0) return;
            var buf = new NativeArray<float>(n, Allocator.Temp);
            if (AudioRenderer.Render(buf)) { _pcm.Write(buf.Reinterpret<byte>(4).ToArray(), 0, n * 4); SoundSamples += n / Channels(); }
            buf.Dispose();
        }

        /// <summary>The screen as it is now is one frame of the film (no shutter).</summary>
        public void Picture()
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_rt);
            Send();
        }

        public bool Blurs => _shutter != null;

        /// <summary>The screen as it is now is one of the <paramref name="of"/> pictures of the frame being exposed.</summary>
        public void Expose(int sample, int of)
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_rt);
            if (sample == 0)
            {
                var was = RenderTexture.active;
                RenderTexture.active = _sum;
                GL.Clear(false, true, Color.clear);
                RenderTexture.active = was;
            }
            _shutter.SetFloat("_Weight", 1f / of);
            Graphics.Blit(_rt, _sum, _shutter, 0);
        }

        /// <summary>The exposed frame goes into the film.</summary>
        public void Develop()
        {
            Graphics.Blit(_sum, _rt, _shutter, 1);
            Send();
        }

        private void Send()
        {
            var ask = _hdr ? AsyncGPUReadback.Request(_rt, 0) : AsyncGPUReadback.Request(_rt, 0, TextureFormat.RGBA32);
            ask.WaitForCompletion();
            if (ask.hasError) return;
            var data = ask.GetData<byte>().ToArray();
            if (_queue == null) Begin(data);
            _queue.Add(data);
            Frames++;
        }

        public void Close()
        {
            if (_pcm != null) { AudioRenderer.Stop(); _pcm.Dispose(); _pcm = null; AudioListener.volume = 0f; }
            if (_queue != null) { _queue.CompleteAdding(); _writer.Join(60000); _ff.WaitForExit(120000); _queue = null; }
            if (_rt != null) { _rt.Release(); _rt = null; }
            if (_sum != null) { _sum.Release(); _sum = null; }
        }

        /// <summary>One small JPG of the screen.</summary>
        public static void Still(string path, int quality = 88)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, tex.EncodeToJPG(quality));
            UnityEngine.Object.Destroy(tex);
        }

        public static int Channels()
        {
            switch (AudioSettings.speakerMode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                default: return 2;
            }
        }

        private static readonly List<Canvas> s_off = new List<Canvas>();

        /// <summary>Every frame: the HUD and all other screen canvases out of the picture, or back.</summary>
        public static void HideCanvases(bool hide)
        {
            if (hide)
            {
                foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                    if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && c.enabled) { c.enabled = false; s_off.Add(c); }
                return;
            }
            foreach (var c in s_off) if (c != null) c.enabled = true;
            s_off.Clear();
        }
    }
}
