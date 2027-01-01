using UnityEngine;
using UnityEngine.UI;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// The eyepiece of the bolt rifle's sniper scope as its owner sees it while aiming: the scope's picture drawn at the screen's
    /// own sharpness and with a little more gain, a black eyepiece ring with a soft inner edge around it, the rest of the view dimmed,
    /// and a near-black reticle (thin cross, thick outer posts, a small lit red centre) in place of the thin grey one. The field
    /// of view, the magnification and the time to aim are the scope's own.
    /// </summary>
    public sealed class LR2RosterScope : MonoBehaviour
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int CrosshairColorId = Shader.PropertyToID("_CrosshairColor");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private const int TexSize = 1024;
        private const float Reach = 2.1f;       // the overlay's half width in lens radii

        private LR2Firearm _gun;
        private Transform _scope;
        private Renderer _lens;
        private Camera _camera;
        private RenderTexture _picture;
        private MaterialPropertyBlock _block;

        private GameObject _canvas;
        private CanvasGroup _group;
        private RectTransform _ring;
        private readonly RectTransform[] _bars = new RectTransform[4];
        private static Texture2D s_ring;

        public void Initialize(LR2Firearm gun, Transform scope, Renderer lens, Camera camera)
        {
            _gun = gun;
            _scope = scope;
            _lens = lens;
            _camera = camera;
            if (s_ring == null) s_ring = Ring();      // a million points: with the gun, not at the first look through it
        }

        private void OnDisable()
        {
            if (_canvas != null) _canvas.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_canvas != null) Destroy(_canvas);
            if (_picture != null)
            {
                if (_camera != null && _camera.targetTexture == _picture) { _camera.enabled = false; _camera.targetTexture = null; }
                _picture.Release();
                Destroy(_picture);
            }
        }

        private void LateUpdate()
        {
            if (_gun == null || _lens == null || _camera == null) return;
            var owner = _gun.Owner;
            var active = _gun.ActiveScope;
            bool looked = owner != null && owner.IsViewedFirstPerson && !owner.IsDead && active != null && active.transform == _scope;
            float alpha = looked ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 0.98f, _gun.AdsEased)) : 0f;
            if (looked) Sharpen();
            if (alpha <= 0.001f)
            {
                if (_canvas != null && _canvas.activeSelf) _canvas.SetActive(false);
                return;
            }
            var view = owner.ViewCamera;
            if (view == null) return;
            if (_canvas == null) Build();
            if (!_canvas.activeSelf) _canvas.SetActive(true);
            _group.alpha = alpha;
            // while aiming the sight line is the middle of the screen; the eyepiece's size there comes from how far the eye is from it
            Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float away = Mathf.Max(0.05f, Vector3.Distance(view.transform.position, _lens.transform.position));
            float radius = 0.0178f / away / Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad) * Screen.height * 0.5f;
            radius = Mathf.Clamp(radius, Screen.height * 0.20f, Screen.height * 0.47f);
            float half = radius * Reach;
            Place(_ring, c.x - half, c.y - half, c.x + half, c.y + half);
            float w = Screen.width, h = Screen.height;
            Place(_bars[0], 0f, 0f, c.x - half, h);
            Place(_bars[1], c.x + half, 0f, w, h);
            Place(_bars[2], c.x - half, 0f, c.x + half, c.y - half);
            Place(_bars[3], c.x - half, c.y + half, c.x + half, h);
        }

        /// <summary>A picture of the screen's height for the scope camera, and the lens told to leave its own crosshair out.</summary>
        private void Sharpen()
        {
            int size = Mathf.Min(2048, Screen.height);
            var now = _camera.targetTexture;
            if (now == null) return;
            if (_picture == null && now.width < size)
            {
                var d = now.descriptor;
                d.width = d.height = size;
                _picture = new RenderTexture(d) { name = "RosterScopePicture", hideFlags = HideFlags.HideAndDontSave };
                _camera.targetTexture = _picture;
            }
            _block ??= new MaterialPropertyBlock();
            _lens.GetPropertyBlock(_block);
            if (_picture != null) _block.SetTexture(MainTexId, _picture);
            _block.SetColor(CrosshairColorId, new Color(0f, 0f, 0f, 0f));
            _block.SetFloat(BrightnessId, 1.42f);
            _lens.SetPropertyBlock(_block);
        }

        private static void Place(RectTransform t, float x0, float y0, float x1, float y1)
        {
            t.anchoredPosition = new Vector2(x0, y0);
            t.sizeDelta = new Vector2(Mathf.Max(0f, x1 - x0), Mathf.Max(0f, y1 - y0));
        }

        private void Build()
        {
            _canvas = new GameObject("RosterScopeOverlay");
            var canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -50;       // under the HUD
            _group = _canvas.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;
            if (s_ring == null) s_ring = Ring();
            _ring = Image("Ring", s_ring, Color.white);
            for (int i = 0; i < 4; i++) _bars[i] = Image("Bar", Texture2D.whiteTexture, new Color(0f, 0f, 0f, Outer));
        }

        private RectTransform Image(string name, Texture texture, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_canvas.transform, false);
            var image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.color = colour;
            image.raycastTarget = false;
            var t = (RectTransform)go.transform;
            t.anchorMin = t.anchorMax = t.pivot = Vector2.zero;
            return t;
        }

        private const float Outer = 0.86f;     // how dark the view is outside the eyepiece

        private static Texture2D Ring()
        {
            var px = new Color32[TexSize * TexSize];
            float mid = (TexSize - 1) * 0.5f;
            float lens = mid / Reach;
            for (int y = 0; y < TexSize; y++)
                for (int x = 0; x < TexSize; x++)
                {
                    float dx = x - mid, dy = y - mid, r = Mathf.Sqrt(dx * dx + dy * dy) / lens;
                    // the eyepiece: black from just inside the lens's edge, a grey glint on its rim, then the dimmed view
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1.01f, r));
                    a = Mathf.Lerp(a, Outer, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.30f, 1.85f, r)));
                    float shade = 0.045f * Mathf.Clamp01(1f - Mathf.Abs(r - 1.20f) / 0.035f);
                    Color c = new Color(shade, shade, shade, a);
                    if (r < 1f)
                    {
                        float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy), along = Mathf.Max(ax, ay) / lens, off = Mathf.Min(ax, ay);
                        // thin cross with a gap at the middle; thick posts from the left, right and below
                        float thin = along > 0.035f ? Mathf.Clamp01(2.1f - off) : 0f;
                        bool post = along > 0.46f && !(ay > ax && dy > 0f);
                        float thick = post ? Mathf.Clamp01(7.5f - off) : 0f;
                        // range marks below the centre and to the sides
                        float mark = 0f;
                        for (int k = 1; k <= 3; k++)
                        {
                            float d = k * 0.11f * lens;
                            if (dy < 0f && Mathf.Abs(-dy - d) < 1.6f && ax < 11f - k * 2f) mark = 1f;
                            if (Mathf.Abs(ax - d) < 1.6f && ay < 7f) mark = 1f;
                        }
                        float ink = Mathf.Max(thin, Mathf.Max(thick, mark));
                        if (ink > 0f) c = Color.Lerp(c, new Color(0.008f, 0.008f, 0.008f, 1f), ink);
                        float dot = Mathf.Clamp01(5.0f - Mathf.Sqrt(dx * dx + dy * dy));
                        if (dot > 0f) c = Color.Lerp(c, new Color(1f, 0.10f, 0.05f, 1f), dot);
                    }
                    px[y * TexSize + x] = c;
                }
            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
