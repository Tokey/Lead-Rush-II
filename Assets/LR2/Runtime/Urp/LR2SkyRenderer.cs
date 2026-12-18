using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    /// <summary>
    /// Turns the sky of the volume profiles into the skybox of the scene. The ambient light follows by itself (URP photographs the skybox
    /// whenever one of its values changes); the picture that shiny things mirror is made here.
    /// </summary>
    internal sealed class LR2SkyRenderer
    {
        private const int Size = 256, Levels = 7;

        private static readonly int
            SkyCube = Shader.PropertyToID("_SkyCube"), SkyTurn = Shader.PropertyToID("_SkyTurn"), SkyTint = Shader.PropertyToID("_SkyTint"),
            SkyTintNow = Shader.PropertyToID("_LR2SkyTint"),
            Face = Shader.PropertyToID("_Face"), Sharp = Shader.PropertyToID("_Sharp");

        private readonly Shader _skyShader, _filterShader;
        private readonly LR2CloudSky _clouds;
        private LR2CloudSky.Values _heldClouds, _mirroredClouds;
        private Material _sky, _filter;
        private RenderTexture _sharp, _mirror;
        private Texture _cube;
        private float _rotation, _intensity = -1f, _mirrored = -1f;
        private double _mirrorTime, _heldTime;

        // what the scene had before, for pictures taken outside of play mode
        private Material _was;
        private Texture _wasMirror;
        private DefaultReflectionMode _wasMode;
        private AmbientMode _wasAmbient;
        private float _wasAmbientIntensity, _wasReflection;
        private bool _swapped;

        internal LR2SkyRenderer(Shader sky, Shader filter, ComputeShader noise) { _skyShader = sky; _filterShader = filter; _clouds = new LR2CloudSky(noise); }

        internal Material Material => _sky;

        /// <summary>False when the profiles ask for no sky of ours; then the scene keeps its own skybox.</summary>
        internal bool Update(VolumeStack stack, Camera camera, bool withoutClouds, bool smooths)
        {
            var photo = stack.GetComponent<HDRISky>();
            var cube = photo != null ? photo.hdriSky.value : null;
            if (cube == null || _skyShader == null || _filterShader == null) return false;
            if (_sky == null) { _sky = CoreUtils.CreateEngineMaterial(_skyShader); _sky.name = "LR2 Sky"; _intensity = -1f; }
            if (_filter == null) _filter = CoreUtils.CreateEngineMaterial(_filterShader);

            float intensity = photo.Intensity, rotation = photo.rotation.value;
            _clouds.Update(stack, camera, withoutClouds, smooths);
            // the visible sky always shows its present brightness
            Shader.SetGlobalVector(SkyTintNow, new Vector4(intensity, intensity, intensity, 1f));
            // the light of the surroundings follows as the profile says: the numbers below belong to the material, and URP photographs the sky
            // again whenever one of them changes
            double now = Time.realtimeSinceStartupAsDouble;
            bool moved = cube != _cube || !Mathf.Approximately(rotation, _rotation) || _intensity < 0f;
            var mode = photo.updateMode.value;
            bool follow = mode == EnvironmentUpdateMode.OnChanged || (mode == EnvironmentUpdateMode.Realtime && now - _heldTime >= photo.updatePeriod.value);
            // the light of the surroundings also follows the clouds, in steps and not while a lightning flashes
            bool built = mode != EnvironmentUpdateMode.OnDemand && now - _heldTime > 0.5 && (_clouds.Differs(_heldClouds, 0.04f) || (_clouds.Now.On && now - _heldTime > 12.0));
            if (moved || built || (follow && !Mathf.Approximately(intensity, _intensity)))
            {
                _heldTime = now;
                _heldClouds = _clouds.Now;
                _cube = cube; _rotation = rotation; _intensity = intensity;
                float phi = -Mathf.Deg2Rad * rotation;
                _sky.SetTexture(SkyCube, cube);
                _sky.SetVector(SkyTurn, new Vector4(Mathf.Cos(phi), Mathf.Sin(phi), 0f, 0f));
                _sky.SetVector(SkyTint, new Vector4(intensity, intensity, intensity, 1f));
                LR2CloudSky.Give(_sky, _heldClouds);
            }
            // a storm dims the sky a little with every picture: the mirrored sky follows in steps
            bool lost = _mirror == null || !_mirror.IsCreated();
            bool off = Mathf.Abs(_mirrored - _intensity) > 0.04f * Mathf.Max(_mirrored, 1e-4f) || Off(_mirroredClouds, _heldClouds) || (_heldClouds.On && now - _mirrorTime > 20.0);
            if (lost || moved || (off && now - _mirrorTime > 0.5)) { _mirroredClouds = _heldClouds; Filter(); _mirrorTime = now; _mirrored = _intensity; }
            return true;
        }

        private static bool Off(in LR2CloudSky.Values a, in LR2CloudSky.Values b) =>
            a.On != b.On || (b.On && (Mathf.Abs(a.shape.z - b.shape.z) > 0.05f || Mathf.Abs(a.shape.w - b.shape.w) > 0.004f || Mathf.Abs(a.sun.x - b.sun.x) > 0.12f * Mathf.Max(1f, a.sun.x)));

        internal void Apply()
        {
            if (!Application.isPlaying && !_swapped)
            {
                _was = RenderSettings.skybox; _wasMirror = RenderSettings.customReflectionTexture; _wasMode = RenderSettings.defaultReflectionMode;
                _wasAmbient = RenderSettings.ambientMode; _wasAmbientIntensity = RenderSettings.ambientIntensity; _wasReflection = RenderSettings.reflectionIntensity;
                _swapped = true;
            }
            if (RenderSettings.skybox != _sky) RenderSettings.skybox = _sky;
            if (RenderSettings.ambientMode != AmbientMode.Skybox) RenderSettings.ambientMode = AmbientMode.Skybox;
            if (RenderSettings.ambientIntensity != 1f) RenderSettings.ambientIntensity = 1f;
            if (RenderSettings.reflectionIntensity != 1f) RenderSettings.reflectionIntensity = 1f;
            if (RenderSettings.defaultReflectionMode != DefaultReflectionMode.Custom) RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            if (RenderSettings.customReflectionTexture != _mirror) RenderSettings.customReflectionTexture = _mirror;
        }

        /// <summary>Outside of play mode the scene gets its own settings back, so that nothing of ours is saved into it.</summary>
        internal void Restore()
        {
            if (!_swapped) return;
            _swapped = false;
            RenderSettings.skybox = _was; RenderSettings.customReflectionTexture = _wasMirror; RenderSettings.defaultReflectionMode = _wasMode;
            RenderSettings.ambientMode = _wasAmbient; RenderSettings.ambientIntensity = _wasAmbientIntensity; RenderSettings.reflectionIntensity = _wasReflection;
            _was = null; _wasMirror = null;
        }

        private static RenderTexture Cube(string name)
        {
            var t = new RenderTexture(Size, Size, 0, GraphicsFormat.R16G16B16A16_SFloat, 9)
            {
                name = name, dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            t.Create();
            return t;
        }

        private void Filter()
        {
            if (_sharp == null) _sharp = Cube("LR2 sky, sharp");
            if (_mirror == null) _mirror = Cube("LR2 sky, mirrored");
            if (!_sharp.IsCreated()) _sharp.Create();
            if (!_mirror.IsCreated()) _mirror.Create();
            var cmd = new CommandBuffer { name = "LR2 mirrored sky" };
            // the block of material values is filled from the sky, the shader is another one
            _filter.SetTexture(SkyCube, _cube);
            _filter.SetVector(SkyTurn, _sky.GetVector(SkyTurn));
            _filter.SetVector(SkyTint, _sky.GetVector(SkyTint));
            LR2CloudSky.Give(_filter, _mirroredClouds);
            var block = new MaterialPropertyBlock();
            for (int f = 0; f < 6; f++)
            {
                block.SetVector(Face, new Vector4(f, Size, Size, 0f));
                cmd.SetRenderTarget(_sharp, 0, (CubemapFace)f);
                cmd.DrawProcedural(Matrix4x4.identity, _filter, 0, MeshTopology.Triangles, 3, 1, block);
                cmd.CopyTexture(_sharp, f, 0, _mirror, f, 0);
            }
            cmd.GenerateMips(_sharp);
            for (int level = 1; level < _mirror.mipmapCount; level++)
            for (int f = 0; f < 6; f++)
            {
                block.SetVector(Face, new Vector4(f, Mathf.Max(1, Size >> level), Size, Mathf.Min(level, Levels - 1)));
                block.SetTexture(Sharp, _sharp);
                cmd.SetRenderTarget(_mirror, level, (CubemapFace)f);
                cmd.DrawProcedural(Matrix4x4.identity, _filter, 1, MeshTopology.Triangles, 3, 1, block);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
        }

        internal void Dispose()
        {
            Restore();
            _clouds.Dispose();
            if (Application.isPlaying && RenderSettings.customReflectionTexture == _mirror) RenderSettings.customReflectionTexture = null;
            CoreUtils.Destroy(_sky); CoreUtils.Destroy(_filter);
            if (_sharp != null) { _sharp.Release(); CoreUtils.Destroy(_sharp); }
            if (_mirror != null) { _mirror.Release(); CoreUtils.Destroy(_mirror); }
            _sky = _filter = null; _sharp = _mirror = null; _cube = null; _intensity = _mirrored = -1f;
        }
    }
}
