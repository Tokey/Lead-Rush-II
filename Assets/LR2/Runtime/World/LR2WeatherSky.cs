using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// A photographed sky for the grey weathers: the map's own photo under an open sky, the overcast stratocumulus photo under
    /// cloud, rain and storm (the deck of soft volumetric puffs that used to be drawn over a blue sky read as brown paint). The two
    /// are blended into one cube while the weather turns, so the sky never jumps. That cube (2048 px faces) exists only during the
    /// turn. The deadsector photo is the overcast one already.
    /// </summary>
    internal sealed class LR2WeatherSky
    {
        private Cubemap _clear, _grey;
        private RenderTexture _mix;
        private float _clearMult, _greyMult, _rotation, _share = -1f, _shown = -1f;
        private bool _failed;
        // picture runs: -lr2SkyShare 0.5 holds the sky part way between the two photos
        private static float? s_pin;
        private static float Pin => s_pin ??= LR2RunFlags.Number("-lr2SkyShare", -1f);
        /// <summary>What the sky's multiplier is without the storm's dimming, for the sky that is shown now.</summary>
        public float BaseMultiplier { get; private set; }
        /// <summary>0 the map's own sky, 1 the overcast one.</summary>
        public float Share => Mathf.Max(0f, _share);
        /// <summary>The overcast sky lights more from above than the open one, where the sun gives most of the light.</summary>
        private const float GreyGain = 1.7f;

        /// <summary>The controller has just set the map's own sky into the profile.</summary>
        public void Bind(HDRISky hs, float multiplier)
        {
            _clear = hs != null ? hs.hdriSky.value as Cubemap : null;
            BaseMultiplier = _clearMult = multiplier;
            _grey = null;
            _shown = -1f;
            var mine = LR2SkyCatalog.ForScene(City.LR2City.Key(UnityEngine.SceneManagement.SceneManager.GetActiveScene()));
            if (hs == null || mine == null || mine == LR2SkyCatalog.OvercastSoil || !LR2LightLook.Sky) return;
            var over = LR2SkyCatalog.OvercastSoil;
            _grey = LR2.Core.LR2RayTracingController.LoadWeatherCube(over);
            if (_grey == _clear) _grey = null;
            _rotation = hs.rotation.value;
            // the same light from above as the map's own sky had, times the gain
            _greyMult = Mathf.Max(0.01f, multiplier * mine.skyLuxAtUnit / Mathf.Max(0.05f, over.skyLuxAtUnit) * GreyGain);
        }

        /// <param name="want">0 open sky, 1 overcast.</param>
        /// <param name="jump">Film shots and replays start with the sky as it is.</param>
        public void Tick(HDRISky hs, float want, bool jump)
        {
            if (hs == null || _grey == null || _clear == null) { _share = 0f; return; }
            if (Pin >= 0f) { want = Mathf.Clamp01(Pin); jump = true; }
            _share = jump || _share < 0f ? want : Mathf.MoveTowards(_share, want, Time.deltaTime / 25f);
            float t = Mathf.SmoothStep(0f, 1f, _share);
            BaseMultiplier = Mathf.Lerp(_clearMult, _greyMult, t);
            // 40 steps over the turn: every step makes HDRP work out the ambient light again
            float step = Mathf.Round(t * 40f) / 40f;
            if (_failed) step = t > 0.5f ? 1f : 0f;
            if (step == _shown) return;
            if (step <= 0f || step >= 1f)
            {
                hs.hdriSky.Override(step <= 0f ? _clear : _grey);
                Release();
            }
            else
            {
                if (_mix == null)
                {
                    _mix = new RenderTexture(2048, 2048, 0, RenderTextureFormat.RGB111110Float)
                    { dimension = UnityEngine.Rendering.TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, name = "LR2 weather sky", hideFlags = HideFlags.HideAndDontSave };
                    _mix.Create();
                }
                // linear in light: each photo has its own multiplier
                float m = Mathf.Lerp(_clearMult, _greyMult, step);
                if (!ReflectionProbe.BlendCubemap(_clear, _grey, step * _greyMult / m, _mix))
                {
                    _failed = true;
                    Debug.Log("[LR2] Weather sky: the two photos cannot be blended here, the sky changes at once");
                    Release();
                    return;
                }
                _mix.GenerateMips();
                _mix.IncrementUpdateCount();
                BaseMultiplier = m;
                hs.hdriSky.Override(_mix);
            }
            _shown = step;
        }

        public void Release()
        {
            if (_mix == null) return;
            _mix.Release();
            Object.Destroy(_mix);
            _mix = null;
        }
    }
}
