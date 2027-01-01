using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// The photographed evening sky of the game, graded once to a golden hour: its blue is taken out, the horizon glows, the clouds
    /// stay as photographed. The weather of the trial map keeps blending its overcast photograph in, so the graded sky and its
    /// brightness are held over whatever it writes; a settings change brings a fresh sky, which is taken up again.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class DesertSky : MonoBehaviour
    {
        private const float Glow = 1.6f;   // a golden hour sky is bright against the ground
        private HDRISky _sky;
        private Cubemap _from, _graded;
        private float _mult;

        public void Setup(Volume volume)
        {
            if (volume != null) volume.profile.TryGet(out _sky);
            Take();
            LR2.Core.LR2RayTracingController.SkyChanged += Take;
        }

        private void Take()
        {
            if (_sky == null || !(_sky.hdriSky.value is Cubemap cube) || cube == _graded) return;
            _mult = _sky.multiplier.value;
            if (cube == _from) return;
            if (_graded != null) Destroy(_graded);
            _graded = Grade(cube);
            _from = cube;
        }

        private void LateUpdate()
        {
            if (_sky == null || _graded == null) return;
            if (_sky.hdriSky.value != _graded) _sky.hdriSky.Override(_graded);
            _sky.multiplier.Override(_mult * Glow * (1f - 0.2f * DesertSandstorm.Haze) * Mathf.Lerp(1f, 0.5f, DesertSandstorm.Strength));
        }

        private void OnDestroy()
        {
            LR2.Core.LR2RayTracingController.SkyChanged -= Take;
            if (_graded != null) Destroy(_graded);
        }

        private static Cubemap Grade(Cubemap from)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // 512 is enough for soft evening clouds, and a quarter of the work
            int mip = 0;
            while ((from.width >> mip) > 512 && mip + 1 < from.mipmapCount) mip++;
            int size = from.width >> mip;
            var to = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "desert golden sky", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var face = new Texture2D(size, size, from.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.None);
            try
            {
                for (int f = 0; f < 6; f++)
                {
                    Graphics.CopyTexture(from, f, mip, face, 0, 0);
                    Graphics.Blit(face, rt);
                    var ask = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBAFloat);
                    ask.WaitForCompletion();
                    if (ask.hasError) { Debug.LogWarning("[LR2] DESERT sky: the photograph could not be read back"); Destroy(to); return null; }
                    var px = ask.GetData<Color>().ToArray();
                    int side = f;
                    Parallel.For(0, size, y =>
                    {
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * size + x;
                            px[i] = Warm(px[i], Up(side, (x + 0.5f) / size, (y + 0.5f) / size));
                        }
                    });
                    to.SetPixels(px, (CubemapFace)f);
                }
            }
            finally { RenderTexture.ReleaseTemporary(rt); Destroy(face); }
            to.Apply(true, true);
            Debug.Log($"[LR2] DESERT sky graded to golden hour: {size} px faces in {clock.ElapsedMilliseconds} ms");
            return to;
        }

        /// <summary>How high the middle of this texel looks, -1 down to 1 straight up (cube face layout of Direct3D).</summary>
        private static float Up(int face, float u, float v)
        {
            float a = u * 2f - 1f, b = v * 2f - 1f;
            float len = Mathf.Sqrt(1f + a * a + b * b);
            if (face == 2) return 1f / len;
            if (face == 3) return -1f / len;
            return -b / len;
        }

        private static Color Warm(Color p, float up)
        {
            float r = p.r, g = p.g, b = p.b;
            float light = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float high = Mathf.Clamp01(up), low = 1f - Mathf.Clamp01(high * 2.2f);
            // from an amber horizon to a soft, dusty warm grey overhead
            float tr = Mathf.Lerp(1.04f, 1.50f, low), tg = Mathf.Lerp(0.98f, 0.93f, low), tb = Mathf.Lerp(0.94f, 0.40f, low);
            float norm = 1f / (0.2126f * tr + 0.7152f * tg + 0.0722f * tb);
            // blue sky takes the tint almost whole, the lit clouds (near grey or warm already) keep some of their own colour
            float blue = Mathf.Clamp01((b - r) / Mathf.Max(0.0001f, b) * 2.5f);
            float keep = Mathf.Lerp(0.3f, 0.06f, blue);
            float glow = 0.9f + 0.55f * low * low;
            r = (light * tr * norm * (1f - keep) + r * keep) * glow;
            g = (light * tg * norm * (1f - keep) + g * keep) * glow;
            b = (light * tb * norm * (1f - keep) + Mathf.Min(b, r) * keep) * glow;
            return new Color(r, g, b, p.a);
        }
    }
}
