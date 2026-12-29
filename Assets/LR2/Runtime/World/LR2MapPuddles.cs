using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// The puddle decals that the maps were built with drew as flat pale patches that read as fog lying on the floor. They become
    /// standing water: the floor darker and as smooth as water, so sky, lamps and fires mirror in it; in dry weather only a faint
    /// damp mark. Look only. <c>-lr2MapPuddlesOld</c> (or <c>-lr2LightOld</c>) leaves the map's own decals.
    /// </summary>
    internal sealed class LR2MapPuddles
    {
        private readonly List<DecalProjector> _decals = new List<DecalProjector>(32);
        private readonly List<Material> _was = new List<Material>(32);
        private Material _water;
        private Texture2D _mask;

        public void Collect(float wetness)
        {
            Restore();
            if (!LR2LightLook.MapPuddles) return;
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.lightningScorch == null) return;
            foreach (var d in Object.FindObjectsByType<DecalProjector>())
            {
                if (d.material == null || !d.material.name.Contains("Puddle") || d.transform.forward.y > -0.7f) continue;
                if (_water == null) Make(lib.lightningScorch);
                _decals.Add(d);
                _was.Add(d.material);
                d.material = _water;
            }
            Apply(wetness);
        }

        private void Make(Material like)
        {
            _mask = Blob(128);
            _water = new Material(like) { name = "LR2 map water (runtime)", hideFlags = HideFlags.DontSave };
            if (_water.HasProperty("_BaseColorMap")) _water.SetTexture("_BaseColorMap", _mask);
            if (_water.HasProperty("_BaseColor")) _water.SetColor("_BaseColor", new Color(0.035f, 0.035f, 0.032f, 0.6f));
            if (_water.HasProperty("_Smoothness")) _water.SetFloat("_Smoothness", 0.97f);
            if (_water.HasProperty("_Metallic")) _water.SetFloat("_Metallic", 0f);
        }

        public void Apply(float wetness)
        {
            float shown = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01((wetness - 0.2f) / 0.5f));
            for (int i = 0; i < _decals.Count; i++)
                if (_decals[i] != null) _decals[i].fadeFactor = shown;
        }

        public void Restore()
        {
            for (int i = 0; i < _decals.Count; i++)
                if (_decals[i] != null) { _decals[i].material = _was[i]; _decals[i].fadeFactor = 1f; }
            _decals.Clear();
            _was.Clear();
        }

        public void Destroy()
        {
            Restore();
            if (_water != null) Object.Destroy(_water);
            if (_mask != null) Object.Destroy(_mask);
        }

        /// <summary>An uneven sheet of water with a wandering edge, clear of the square's sides.</summary>
        internal static Texture2D Blob(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "LR2 map water mask", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                    float d = new Vector2(u, v * 1.35f).magnitude / 0.38f;
                    d += (Mathf.PerlinNoise(3.1f + u * 5f, 7.7f + v * 5f) - 0.5f) * 0.8f + (Mathf.PerlinNoise(11f + u * 19f, v * 19f) - 0.5f) * 0.3f;
                    float edge = Mathf.Clamp01((0.5f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) / 0.06f);
                    float a = Mathf.Clamp01((1f - d) / 0.18f) * edge;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
