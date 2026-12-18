using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// Heat shimmer over a fire (a gun barrel has <see cref="LR2BarrelShimmer"/>): one quad that faces the camera, drawn with the LR2/HeatShimmer shader.
    /// The shader bends the picture behind the quad by a pixel or two in rising waves, and by nothing at the quad's edges.
    /// <para>B242 (user 12-15: "if all heat effects look boxy, then heat effects are not needed. do it properly"): the
    /// first version used an HDRP/Unlit distortion material. Its bend was under 0.01 px, so nothing shimmered, and its
    /// vector map carried a blur amount of 0.5 on every pixel, so the quad showed as a blurred grey rectangle (run
    /// b242_fx1). When the new shader is not there, nothing is drawn.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeatHazeEmitter : MonoBehaviour
    {
        public const string ShaderName = "LR2/HeatShimmer";
        /// <summary>The strength callers pass for a normal, clearly hot source (a burning barrel, a barrel at full heat).</summary>
        public const float FullStrength = 0.22f;

        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static Mesh _quadMesh;
        private MeshRenderer _renderer;
        private Material _material;
        private Vector2 _size = new Vector2(0.06f, 0.18f);
        private float _strength;

        /// <summary>
        /// A new heat shimmer material, or null when the shader is not in the build. The library's template is used when
        /// it carries the shader, because a material asset is what puts the shader into a player build. Also null with
        /// -lr2LegacyLighting and in scripted runs without -lr2WeaponFxV2: their picture stays comparable.
        /// </summary>
        public static Material NewMaterial(string materialName)
        {
            if (LR2.Core.LR2GraphicsCli.LegacyLighting || (LR2.Core.LR2RunFlags.IsAutomatedRun && !LR2WeaponFxSettings.Enabled)) return null;
            var lib = LR2FxLibrary.Instance;
            Material template = lib != null ? lib.heatHaze : null;
            if (template != null && template.shader != null && template.shader.name == ShaderName)
                return new Material(template) { name = materialName, hideFlags = HideFlags.HideAndDontSave };
            Shader shader = Shader.Find(ShaderName);
            return shader != null ? new Material(shader) { name = materialName, hideFlags = HideFlags.HideAndDontSave } : null;
        }

        private void Awake()
        {
            // A copied gun (dropped weapon, killcam puppet) already carries the components this adds.
            var filter = GetComponent<MeshFilter>();
            if (filter == null) filter = gameObject.AddComponent<MeshFilter>();
            _renderer = GetComponent<MeshRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh = GetQuadMesh();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            _material = NewMaterial("LR2 Heat Shimmer");
            if (_material == null) return;
            _material.SetFloat(StrengthId, 0f);
            _renderer.sharedMaterial = _material;
            transform.localScale = new Vector3(_size.x, _size.y, 1f);
        }

        /// <summary>Width and height of the plume in metres (the heat source is at the bottom middle), and its strength.</summary>
        public void Configure(Vector2 size, float strength)
        {
            _size = new Vector2(Mathf.Max(0.005f, size.x), Mathf.Max(0.005f, size.y));
            transform.localScale = new Vector3(_size.x, _size.y, 1f);
            SetStrength(strength);
        }

        /// <summary>0 = off (nothing is drawn), <see cref="FullStrength"/> = the shader's full bend.</summary>
        public void SetStrength(float strength)
        {
            _strength = Mathf.Clamp01(strength);
            bool show = _strength > 0.001f && _material != null;
            if (_renderer != null && _renderer.enabled != show) _renderer.enabled = show;
            if (_material != null) _material.SetFloat(StrengthId, Mathf.Clamp01(_strength / FullStrength));
        }

        private void LateUpdate()
        {
            if (_renderer == null || !_renderer.enabled) return;
            if (_renderer.isVisible) LR2.Rendering.LR2HeatPass.Want();
            Camera view = Camera.main;
            if (view == null) return;
            // Upright and turned toward the camera: hot air rises along the world's up, whatever the gun's roll.
            Vector3 toCamera = view.transform.position - transform.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(toCamera, Vector3.up);
        }

        private static Mesh GetQuadMesh()
        {
            if (_quadMesh != null) return _quadMesh;
            // The heat source is at the bottom middle of the quad (y from 0 to 1), so the plume stands on it.
            _quadMesh = new Mesh { name = "LR2 Heat Haze Quad", hideFlags = HideFlags.HideAndDontSave };
            _quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
                new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f)
            };
            _quadMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            _quadMesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            _quadMesh.RecalculateNormals();
            _quadMesh.RecalculateBounds();
            return _quadMesh;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
