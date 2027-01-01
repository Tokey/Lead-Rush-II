using System.Collections.Generic;
using UnityEngine;
using LR2.Core;

namespace LR2.FX
{
    /// <summary>
    /// 12-31: blood in the air read as a flat neon red cloud that glowed in the shade and in rooms. It has its own two materials now
    /// (made at run time, on the lit particle shader): puffs with torn thin edges, a denser core and fine drops in them, and round
    /// drops. Each burst is told once how much light reaches its place: rays to the sun and to the sky.
    /// </summary>
    public static partial class LR2HitFx
    {
        private static readonly int SunScaleId = Shader.PropertyToID("_SunScale"), AmbientScaleId = Shader.PropertyToID("_AmbientScale"),
            BloodColorId = Shader.PropertyToID("_Color");
        // what is left of the sun's light where a wall or a roof hides it (it comes back off the things round it), and of the sky's under a roof
        private const float BouncedSun = 0.1f, BouncedSky = 0.7f;
        private const float InSun = 0.75f;
        private static Material s_puffMat, s_dropMat;
        private static Texture2D s_puffTex, s_dropTex;
        private static MaterialPropertyBlock s_light;
        private static readonly Dictionary<GameObject, ParticleSystemRenderer[]> BloodOf = new Dictionary<GameObject, ParticleSystemRenderer[]>();
        private static readonly Vector3[] SkyWays =
        {
            Vector3.up, new Vector3(0.8f, 0.6f, 0f), new Vector3(-0.8f, 0.6f, 0f), new Vector3(0f, 0.6f, 0.8f), new Vector3(0f, 0.6f, -0.8f),
        };

        // a low-gore player keeps the old thin look
        private static bool OwnBlood => LR2RealFx.Blood && LR2RealFx.Mist && !LR2Dismember.ReducedBlood;

        // each lit set with its sun scale before the viewer's share is taken out, so that it can be set again when that share moves
        private static readonly List<(ParticleSystemRenderer[] set, float sun, float until)> Lit = new List<(ParticleSystemRenderer[], float, float)>(32);

        /// <summary>The pictures are drawn once, before the first hit needs them.</summary>
        internal static void WarmBlood()
        {
            if (s_puffTex != null || !Enabled || !OwnBlood) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            s_puffTex = PuffAtlas(128, 4);
            s_dropTex = DropTexture(32);
            Debug.Log($"[LR2] blood pictures made in {watch.ElapsedMilliseconds} ms");
        }

        private static Material BloodMaterial(Material lit, bool drop)
        {
            WarmBlood();
            var m = drop ? s_dropMat : s_puffMat;
            if (m != null) return m;
            m = new Material(lit) { name = drop ? "LR2 Blood drops (runtime)" : "LR2 Blood in the air (runtime)", hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_MainTex", drop ? s_dropTex : s_puffTex);
            m.SetColor("_Color", Color.white);                  // the colour is each particle's own
            m.SetFloat("_AlphaScale", drop ? 1f : 1.5f);
            m.SetFloat("_SoftFade", drop ? 0.01f : 0.06f);
            if (drop) s_dropMat = m;
            else s_puffMat = m;
            return m;
        }

        /// <summary>How much of the sun and of the sky reaches a place (0 to 1 each).</summary>
        private static void LightAt(Vector3 at, out float sun, out float sky)
        {
            Vector3 toSun = LR2ParticleLightSync.ToSun;
            sun = Physics.Raycast(at, toSun, 250f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? BouncedSun : 1f;
            int open = 0;
            for (int i = 0; i < SkyWays.Length; i++)
                if (!Physics.Raycast(at, SkyWays[i], 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) open++;
            sky = Mathf.Lerp(BouncedSky, 1f, open / (float)SkyWays.Length);
        }

        /// <summary>The shader scales the sun by the roof over the viewer's head; that is taken out, the place of the blood counts.</summary>
        private static void SetLight(ParticleSystemRenderer[] renderers, Vector3 at, float thickness = 1f)
        {
            LightAt(at, out float sun, out float sky);
            s_light ??= new MaterialPropertyBlock();
            // on a day under the deck or a storm the eye is wide open and red reads as black: a little more is taken up there
            float dim = 1f + 1.8f * Mathf.InverseLerp(16000f, 2000f, LR2ParticleLightSync.OpenLux);
            // in the shade and in rooms the same: dark red on dark was not seen
            if (sun < 1f) dim *= 1.4f;
            // the whole cloud is seen by its size: no raise by day (it read as red paint), more and more from dusk to the storm and the night
            float dark = Mathf.InverseLerp(5500f, 1800f, LR2ParticleLightSync.OpenLux);
            // the eye goes by how dark the sky is for this map: under a storm of 5000 lux the cloud was near black, where 7000 lux of sun were right
            var weather = LR2.World.WeatherSystem.Instance;
            float deck = weather != null ? Mathf.InverseLerp(0.45f, 1f, weather.CloudStormWeight) : 0f;
            if (Plumes) dim = Mathf.Min(3.2f, Mathf.Max(1f + 2.2f * dark, 1f + 3f * deck) * (sun < 1f ? Mathf.Lerp(1.5f, 1.2f, dark) : 1f))
                // far away it was two to five times darker than what stands beside the man (measured), and a few pixels: half as much again,
                // in the dark twice (it is still darker than they are)
                * (LR2ParticleLightSync.HasView ? Mathf.Lerp(1f, 1.5f + 0.7f * Mathf.InverseLerp(3000f, 1500f, LR2ParticleLightSync.OpenLux), Mathf.InverseLerp(8f, 30f, Vector3.Distance(LR2ParticleLightSync.ViewNear(at), at))) : 1f);
            // a lamp or a fire near the man lights the cloud as it lights him and the wall beside him, and no more
            float lamps = Plumes ? 0.6f * LR2.World.LR2DustLights.LuxAt(at) / LR2ParticleLightSync.SkyLux : 0f;
            float skyward = dim * sky + lamps;
            if (Plumes) Seen(ref dim, ref skyward, sun, deck);
            s_light.SetFloat(SunScaleId, dim * sun / Mathf.Max(0.1f, LR2ParticleLightSync.SunShare));
            Keep(renderers, dim * sun);
            LastLight = (sun, sky, lamps, dim, deck);
            s_light.SetFloat(AmbientScaleId, skyward);
            // in strong direct sun the same red reads as bright paint (not under a dark sky, where the ray still finds the moon)
            float k = sun < 1f ? 1f : Mathf.Lerp(InSun, 1f, Mathf.InverseLerp(6000f, 1000f, LR2ParticleLightSync.OpenLux));
            s_light.SetColor(BloodColorId, new Color(k, k, k, thickness));
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].SetPropertyBlock(s_light);
        }

        /// <summary>How bright a white thing in the light of the last hit would be in the picture (1: about white), before and after the limits.</summary>
        internal static Vector2 LastShown;

        /// <summary>
        /// 01-01, seen in running matches: the same lux came out nearly black at Foundry and red as paint at Saltworks, because the eye stands
        /// elsewhere. So the light is held against the exposure of this moment (read back by LR2AimExposure): blood is never lit so little
        /// that it reads as smoke, and never so much that it glows. In the dark the lower limit is lower: dark, but red.
        /// </summary>
        private static void Seen(ref float dim, ref float skyward, float sun, float deck)
        {
            float ev = LR2.World.LR2AimExposure.Read;
            if (ev == 0f) return;       // not known: as the light is
            float skyLux = LR2ParticleLightSync.SkyLux, sunLux = Mathf.Max(0f, LR2ParticleLightSync.OpenLux - skyLux);
            float shown = (sunLux * sun * dim + 0.8f * skyLux * skyward) / (Mathf.PI * 1.2f * Mathf.Pow(2f, ev));
            if (shown < 1e-5f) return;
            float dark = Mathf.Max(deck, Mathf.InverseLerp(6000f, 1500f, LR2ParticleLightSync.OpenLux));
            // in a black corner less still: there it stood brighter than the man himself
            float least = Mathf.Lerp(ShownLeast, ShownLeastDark, dark) * Mathf.Clamp01(0.45f + 2.75f * shown);
            float most = sun < 1f ? ShownMostShade : ShownMost;
            float k = Mathf.Clamp(Mathf.Clamp(shown, Mathf.Min(least, most), most) / shown, 0.3f, 12f);
            LastShown = new Vector2(shown, shown * k);
            dim *= k;
            skyward *= k;
        }

        private static readonly float ShownLeast = LR2RunFlags.Number("-lr2BloodLeast", 0.5f), ShownLeastDark = LR2RunFlags.Number("-lr2BloodLeastDark", 0.48f),
            ShownMost = LR2RunFlags.Number("-lr2BloodMost", 0.95f), ShownMostShade = LR2RunFlags.Number("-lr2BloodMostShade", 0.47f);

        /// <summary>For the picture runs: sun, sky, lamps (as a share of the open sky) the raise of the last hit and how dark the weather is.</summary>
        internal static (float sun, float sky, float lamps, float dim, float deck) LastLight { get; private set; }

        private static void Keep(ParticleSystemRenderer[] set, float sun)
        {
            for (int i = Lit.Count - 1; i >= 0; i--)
                if (Lit[i].set == set || Time.time > Lit[i].until) Lit.RemoveAt(i);
            Lit.Add((set, sun, Time.time + Lifetime));
        }

        /// <summary>The shader multiplies by the viewer's roof share of this moment: when that moves (he steps out of a door), the
        /// blood in the air is set again, or it would glow for as long as it hangs.</summary>
        internal static void Relight(float share)
        {
            if (Lit.Count == 0) return;
            s_light ??= new MaterialPropertyBlock();
            for (int i = Lit.Count - 1; i >= 0; i--)
            {
                if (Time.time > Lit[i].until) { Lit.RemoveAt(i); continue; }
                var set = Lit[i].set;
                for (int r = 0; r < set.Length; r++)
                {
                    if (set[r] == null) continue;
                    set[r].GetPropertyBlock(s_light);
                    s_light.SetFloat(SunScaleId, Lit[i].sun / Mathf.Max(0.1f, share));
                    set[r].SetPropertyBlock(s_light);
                }
            }
        }

        /// <summary>For the log: what one light question costs.</summary>
        internal static string LightCost(Vector3 at)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++) LightAt(at, out _, out _);
            return System.FormattableString.Invariant($"light of a burst {watch.Elapsed.TotalMilliseconds / 1000.0 * 1000.0:0.0} us");
        }

        private static Vector3 s_jetLitAt;
        private static float s_jetLitTime = -10f;

        /// <summary>The one system of the cut arteries: its light is asked again when the drops come from another place.</summary>
        internal static void LightJets(ParticleSystemRenderer[] jets, Vector3 at)
        {
            if (!Enabled || !OwnBlood || (Time.time - s_jetLitTime < 0.5f && (at - s_jetLitAt).sqrMagnitude < 2f)) return;
            s_jetLitTime = Time.time;
            s_jetLitAt = at;
            SetLight(jets, at);
        }

        // ------------------------------------------------------------------ the pictures

        /// <summary>Sixteen puffs of blood: clumps with torn edges, dense in places, with fine drops in and round them. R, G and B
        /// are how much light a texel takes from the right, from above and from the front, as the smoke shader reads them.</summary>
        private static Texture2D PuffAtlas(int tile, int tiles, bool thin = false)
        {
            int size = tile * tiles;
            var alpha = new float[size * size];
            var dense = new float[size * size];
            var rng = new System.Random(20261231);
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            var lumps = new Vector3[9];
            for (int k = 0; k < tiles * tiles; k++)
            {
                int ox = k % tiles * tile, oy = k / tiles * tile;
                for (int i = 0; i < lumps.Length; i++)
                {
                    float a = R(0f, 6.283f), d = R(0f, 0.42f);
                    lumps[i] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d * 0.8f, i == 0 ? 0.34f : R(0.10f, 0.26f));
                    if (thin) { lumps[i].x *= 0.7f; lumps[i].y *= 0.8f; lumps[i].z = i == 0 ? 0.72f : R(0.28f, 0.5f); }
                }
                float nx = R(0f, 100f), ny = R(0f, 100f);
                for (int y = 0; y < tile; y++)
                    for (int x = 0; x < tile; x++)
                    {
                        float u = (x + 0.5f) / tile * 2f - 1f, v = (y + 0.5f) / tile * 2f - 1f;
                        float n1 = Mathf.PerlinNoise(nx + u * 3.2f, ny + v * 3.2f), n2 = Mathf.PerlinNoise(ny + u * 9f, nx + v * 9f);
                        float wu = u + (n1 - 0.5f) * 0.42f + (n2 - 0.5f) * 0.14f, wv = v + (n2 - 0.5f) * 0.28f + (n1 - 0.5f) * 0.2f;
                        float f = 0f;
                        for (int i = 0; i < lumps.Length; i++)
                        {
                            float dx = wu - lumps[i].x, dy = wv - lumps[i].y;
                            float q = 1f - Mathf.Sqrt(dx * dx + dy * dy) / lumps[i].z;
                            if (q > 0f) f += q * q * 1.1f;
                        }
                        f = Mathf.Clamp01(f);
                        float grain = Mathf.PerlinNoise(nx + u * 22f, ny + v * 22f);
                        float body = Mathf.Min(0.86f, f * 1.5f * (0.7f + 0.6f * n2) * (0.75f + 0.5f * grain));
                        // mist: no clumps with an end, it thins out to nothing
                        if (thin) body = Mathf.Min(0.7f, f * 0.62f * (0.55f + 0.9f * n1) * (0.8f + 0.4f * grain));
                        float edge = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 6f);
                        int p = (oy + y) * size + ox + x;
                        alpha[p] = body * edge;
                        dense[p] = thin ? f * 0.5f : f;
                    }
                // the drops: many of a pixel or two, a few larger, thinning outward
                for (int s = 0; s < (thin ? 60 : 150); s++)
                {
                    float a = R(0f, 6.283f), d = 0.12f + 0.78f * Mathf.Pow(R(0f, 1f), 1.4f);
                    float cx = (Mathf.Cos(a) * d * 0.5f + 0.5f) * tile, cy = (Mathf.Sin(a) * d * 0.5f + 0.5f) * tile;
                    float r = 0.55f + Mathf.Pow(R(0f, 1f), 3f) * 2.1f;
                    for (int y = Mathf.Max(1, (int)(cy - r - 1f)); y <= Mathf.Min(tile - 2, (int)(cy + r + 1f)); y++)
                        for (int x = Mathf.Max(1, (int)(cx - r - 1f)); x <= Mathf.Min(tile - 2, (int)(cx + r + 1f)); x++)
                        {
                            float c = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)));
                            int p = (oy + y) * size + ox + x;
                            if (c * 0.95f > alpha[p]) { alpha[p] = c * 0.95f; dense[p] = Mathf.Max(dense[p], 0.7f); }
                        }
                }
            }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int p = y * size + x;
                    float u = (x % tile + 0.5f) / tile * 2f - 1f, v = (y % tile + 0.5f) / tile * 2f - 1f;
                    // the thick middle is darker than the thin edge, and it is clotted: dark and lighter places, not one flat colour
                    float clot = Mathf.PerlinNoise(31.7f + x * 0.085f, 5.3f + y * 0.085f);
                    float self = (1f - 0.3f * dense[p]) * (0.45f + 1.1f * clot);
                    px[p] = new Color32(Byte((0.62f + 0.24f * u) * self), Byte((0.66f + 0.3f * v) * self), Byte(0.78f * self), Byte(alpha[p]));
                }
            return Picture(px, size, "LR2 blood puffs");
        }

        /// <summary>One round drop.</summary>
        private static Texture2D DropTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01((0.8f - Mathf.Sqrt(u * u + v * v)) * 3.2f);
                    px[y * size + x] = new Color32(Byte(0.65f + 0.3f * u), Byte(0.7f + 0.3f * v), Byte(0.8f), Byte(a));
                }
            return Picture(px, size, "LR2 blood drop");
        }

        private static byte Byte(float v) => (byte)(Mathf.Clamp01(v) * 255f);

        private static Texture2D Picture(Color32[] px, int size, string name)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
