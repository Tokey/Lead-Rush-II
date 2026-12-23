using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Game
{
    /// <summary>
    /// B244 and B252: the visuals of the capture zone that <see cref="FlagZoneController"/> runs. While they are on, the
    /// controller hides its old flag, mast, plinth, decal rings and beacon, and keeps only its light and sparks:
    /// <list type="bullet">
    /// <item>the tower (<see cref="CaptureTower"/>, user 12-15: "instead of flag, make it something like a sci fi tower"),</item>
    /// <item>the border of the zone and of its core as lines on the ground. They replace the projected decals, which also
    /// painted the walls and pillars around the zone, because this project has decal layers off and HDRP then ignores the
    /// decal's angle fade,</item>
    /// <item>a progress ring on the ground that fills with the capture progress in the colour of the side that leads,
    /// with a dim track under it,</item>
    /// <item>a rotation timer ring inside the core ring that drains until the zone moves to the next plaza,</item>
    /// <item>a light column over the tower whose height follows the progress,</item>
    /// <item>a world marker that faces the camera and keeps a constant angular size, with one glyph per state, so the zone is
    /// readable at 80 m,</item>
    /// <item>a short shock ring at the old place when the zone moves.</item>
    /// </list>
    /// Everything but the tower's metal uses the <c>LR2/ParticleUnlit</c> shader, which is already used this way at runtime. Bots
    /// use only the public state of <see cref="FlagZoneController"/>; the one collider is the tower's column. Does nothing when
    /// <see cref="LR2GraphicsCli.LegacyLighting"/> is true or <see cref="LR2Settings.FlagVisuals"/> is off.
    /// </summary>
    public sealed class FlagZoneVisuals : MonoBehaviour
    {
        // Same rule as LR2LookDirector: scripted runs (captures, QA bot, batch) keep the picture and frame cost they had.
        public static bool IsAllowed => !LR2GraphicsCli.LegacyLighting && LR2Settings.FlagVisuals &&
                                        (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look"));

        [Header("Marker")]
        [Tooltip("Marker size as a fraction of the distance to the camera (0.03 is about 1.7 degrees).")]
        [SerializeField, Range(0.01f, 0.08f)] private float markerAngularSize = 0.032f;
        [SerializeField] private float markerMinDistance = 7f;
        [SerializeField] private float markerHeight = 0.9f;   // over the top of the tower
        [Tooltip("Draw the marker through walls. The compass and minimap already show the same position.")]
        [SerializeField] private bool markerThroughWalls = true;

        [Header("Rings")]
        [SerializeField] private float progressRadiusFraction = 0.90f;
        [SerializeField] private float progressWidth = 0.55f;
        [SerializeField] private float timerWidth = 0.26f;
        [SerializeField] private float borderWidth = 0.20f;
        [SerializeField] private float warningSeconds = 8f;

        private const int ArcSegments = 144;
        private const float GroundBias = 0.07f;

        private static readonly int IdMain = Shader.PropertyToID("_MainTex");
        private static readonly int IdColor = Shader.PropertyToID("_Color");
        private static readonly int IdIntensity = Shader.PropertyToID("_Intensity");
        private static readonly int IdSrc = Shader.PropertyToID("_SrcBlend");
        private static readonly int IdDst = Shader.PropertyToID("_DstBlend");
        private static readonly int IdCull = Shader.PropertyToID("_Cull");
        private static readonly int IdZTest = Shader.PropertyToID("_ZTest");

        private static readonly RaycastHit[] s_hits = new RaycastHit[8];

        // ground arcs
        private Arc _track, _fill, _timer, _border, _coreBorder;
        private Material _trackMat, _fillMat, _timerMat, _borderMat;

        private CaptureTower _tower;

        // column
        private Transform[] _columnQuads;
        private Material _columnMat;

        // marker
        private Transform _markerTf;
        private MeshRenderer _markerRenderer;
        private Material _markerMat;
        private Texture2D[] _glyphs;
        private int _glyph = -1;
        private Camera _cam;

        // shock ring (a world object outside the rig, so it stays where the zone was)
        private Transform _shockTf;
        private Material _shockMat;
        private float _shockT = 1f;
        private Color _ownerNow = new Color(1f, 0.75f, 0.2f);
        private Color _shockColor = new Color(1f, 0.75f, 0.2f);

        private Texture2D _barTex, _beamTex, _ringTex;
        private Vector3 _lastWorldPos;
        private bool _built;
        private float _outer = 11.5f, _core = 2.6f;

        // ------------------------------------------------------------------ build

        /// <summary>Builds the objects under this component's transform (the zone rig). False when the shader is missing.</summary>
        public bool Build(Shader unlit)
        {
            if (unlit == null || unlit.name != "LR2/ParticleUnlit") return false;
            var rig = transform;

            _barTex = BuildBarTex();
            _beamTex = BuildBeamTex();
            _ringTex = BuildShockTex();

            _trackMat = NewMat(unlit, _barTex, Color.white, 1f, additive: false, zAlways: false);
            _fillMat = NewMat(unlit, _barTex, Color.white, 1.8f, additive: true, zAlways: false);
            _timerMat = NewMat(unlit, _barTex, Color.white, 1.5f, additive: true, zAlways: false);
            _borderMat = NewMat(unlit, _barTex, Color.white, 1.5f, additive: true, zAlways: false);
            _columnMat = NewMat(unlit, _beamTex, Color.white, 1.6f, additive: true, zAlways: false);
            _shockMat = NewMat(unlit, _ringTex, Color.white, 2f, additive: true, zAlways: false);
            _markerMat = NewMat(unlit, null, Color.white, 1.5f, additive: false, zAlways: markerThroughWalls);

            _track = new Arc("ProgressTrack", rig, _trackMat);
            _fill = new Arc("ProgressFill", rig, _fillMat);
            _timer = new Arc("RotationTimer", rig, _timerMat);
            _border = new Arc("ZoneBorder", rig, _borderMat);
            _coreBorder = new Arc("CoreBorder", rig, _borderMat);

            _tower = CaptureTower.Create(rig.parent, unlit, _beamTex);   // beside the rig: the rig jumps to the new place, the old tower sinks at the old one
            BuildColumn(rig);
            BuildMarker(rig);

            var shock = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shock.name = "FlagZoneShock";
            Destroy(shock.GetComponent<Collider>());
            shock.transform.SetParent(rig.parent, false);
            shock.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            shock.GetComponent<Renderer>().sharedMaterial = _shockMat;
            shock.SetActive(false);
            _shockTf = shock.transform;

            _lastWorldPos = rig.position;
            _built = true;
            return true;
        }

        private void BuildColumn(Transform rig)
        {
            _columnQuads = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "FlagFillColumn_" + i;
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(rig, false);
                q.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                q.GetComponent<Renderer>().sharedMaterial = _columnMat;
                _columnQuads[i] = q.transform;
            }
        }

        private void BuildMarker(Transform rig)
        {
            _glyphs = new Texture2D[4];
            for (int i = 0; i < _glyphs.Length; i++) _glyphs[i] = BuildGlyphTex(i);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "FlagWorldMarker";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(rig, false);
            q.transform.localPosition = new Vector3(0f, markerHeight, 0f);
            _markerRenderer = q.GetComponent<MeshRenderer>();
            _markerRenderer.sharedMaterial = _markerMat;
            _markerRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _markerRenderer.receiveShadows = false;
            _markerTf = q.transform;
        }

        private static Material NewMat(Shader sh, Texture tex, Color c, float intensity, bool additive, bool zAlways)
        {
            var m = new Material(sh);
            if (tex != null) m.SetTexture(IdMain, tex);
            m.SetColor(IdColor, c);
            m.SetFloat(IdIntensity, intensity);
            m.SetFloat(IdSrc, (float)BlendMode.SrcAlpha);
            m.SetFloat(IdDst, additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat(IdCull, 0f);
            m.SetFloat(IdZTest, zAlways ? (float)CompareFunction.Always : (float)CompareFunction.LessEqual);
            m.renderQueue = zAlways ? 3100 : 3000;
            return m;
        }

        public bool Visible { get; private set; } = true;

        /// <summary>True when the tower is shown. It has its own sounds, so the controller keeps its 2D ticks quiet.</summary>
        public bool HasTower => _built && Visible && _tower != null;

        /// <summary>How bright the tower's lights are together, 0 to about 1.5.</summary>
        public float LightLevel => _tower != null ? _tower.LightLevel : 0f;

        /// <summary>The setting FLAG VISUALS, live: everything this component made is switched on or off together.</summary>
        public void SetVisible(bool on)
        {
            if (!_built || on == Visible) return;
            Visible = on;
            _track.SetActive(on);
            _fill.SetActive(on);
            _timer.SetActive(on);
            _border.SetActive(on);
            _coreBorder.SetActive(on);
            if (_tower != null) _tower.SetVisible(on);
            if (_columnQuads != null) foreach (var q in _columnQuads) if (q != null) q.gameObject.SetActive(on);
            if (_markerTf != null) _markerTf.gameObject.SetActive(on);
            if (!on && _shockTf != null) { _shockT = 1f; _shockTf.gameObject.SetActive(false); }
        }

        private void OnDestroy()
        {
            if (_track != null) _track.Dispose();
            if (_fill != null) _fill.Dispose();
            if (_timer != null) _timer.Dispose();
            if (_border != null) _border.Dispose();
            if (_coreBorder != null) _coreBorder.Dispose();
            if (_tower != null) Destroy(_tower.gameObject);
            if (_shockTf != null) Destroy(_shockTf.gameObject);
            DestroyAll(_trackMat, _fillMat, _timerMat, _borderMat, _columnMat, _shockMat, _markerMat);
            DestroyAll(_barTex, _beamTex, _ringTex);
            if (_glyphs != null) for (int i = 0; i < _glyphs.Length; i++) if (_glyphs[i] != null) Destroy(_glyphs[i]);
        }

        private static void DestroyAll(params Object[] objs)
        {
            for (int i = 0; i < objs.Length; i++) if (objs[i] != null) Destroy(objs[i]);
        }

        // ------------------------------------------------------------------ zone moved

        /// <summary>Called by the controller after the rig moved to the new anchor (also once at the start, with initial = true).</summary>
        public void Relocated(Vector3 newPos, float outerRadius, float coreRadius, bool initial)
        {
            if (!_built) return;
            _outer = outerRadius;
            _core = coreRadius;
            float baseY = newPos.y;
            _track.Configure(newPos, outerRadius * progressRadiusFraction, progressWidth, baseY);
            _fill.Configure(newPos, outerRadius * progressRadiusFraction, progressWidth, baseY, _track);   // same circle
            _timer.Configure(newPos, coreRadius + 0.6f, timerWidth, baseY);
            _border.Configure(newPos, outerRadius, borderWidth, baseY);
            _coreBorder.Configure(newPos, coreRadius, borderWidth * 0.7f, baseY);
            _border.SetFill(1f, true);
            _coreBorder.SetFill(1f, true);
            if (_tower != null) _tower.Place(newPos, initial);
            _track.SetFill(1f, true);
            _fill.SetFill(0f, true);
            _timer.SetFill(1f, true);
            if (!initial)
            {
                if (_shockTf != null && Visible)
                {
                    _shockTf.position = _lastWorldPos + Vector3.up * GroundBias;
                    _shockT = 0f;
                    _shockColor = _ownerNow;   // the colour the zone had when it left this place
                    _shockTf.gameObject.SetActive(true);
                }
            }
            _lastWorldPos = newPos;
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>
        /// Called by the controller once per frame. <paramref name="col"/> is the controller's blended zone colour (neutral amber
        /// to the leading side's colour). The ring and column use the full side colour so the owner reads at once.
        /// </summary>
        public void Tick(float prog, FlagZoneController.ZoneState state, Color col, float rotationRemaining, float rotationTotal)
        {
            if (!_built) return;
            // The zone does not rotate before the match starts or after it ends: the timer ring stays full and does not blink.
            var mm = MatchManager.Instance;
            if (mm != null && mm.State != MatchState.Playing) rotationRemaining = rotationTotal;
            float dt = Time.deltaTime;
            float t = Time.time;
            _lastWorldPos = transform.position;
            float absProg = Mathf.Abs(prog);
            Color owner = OwnerColor(prog);
            bool contested = state == FlagZoneController.ZoneState.Contested;
            float warn = rotationRemaining < warningSeconds ? 1f : 0f;
            float blink = warn > 0f ? 0.55f + 0.45f * Mathf.Sin(t * Mathf.Lerp(6f, 14f, 1f - rotationRemaining / warningSeconds)) : 1f;
            float pulse = contested ? 0.7f + 0.3f * Mathf.Sin(t * 10f) : 1f;

            // progress ring and track
            _fill.SetFill(absProg, false);
            _trackMat.SetColor(IdColor, new Color(owner.r, owner.g, owner.b, 0.16f));
            _borderMat.SetColor(IdColor, new Color(col.r, col.g, col.b, 0.62f * pulse));
            _fillMat.SetColor(IdColor, new Color(owner.r, owner.g, owner.b, 0.9f * pulse));

            // rotation timer: white while there is time, amber and then red as it runs out, blinks in the last seconds
            float left = Mathf.Clamp01(rotationRemaining / Mathf.Max(1f, rotationTotal));
            _timer.SetFill(left, false);
            Color tc = rotationRemaining > warningSeconds * 2f ? new Color(0.9f, 0.92f, 0.95f)
                     : Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(1f, 0.75f, 0.2f), Mathf.Clamp01((rotationRemaining - warningSeconds * 0.5f) / warningSeconds));
            _timerMat.SetColor(IdColor, new Color(tc.r, tc.g, tc.b, 0.7f * blink));

            if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main;
            if (_tower != null) _tower.Tick(prog, state, rotationRemaining, _cam);

            // the column of light stands on the tower; its height follows the progress
            float foot = TowerTop - 0.35f;
            float h = Mathf.Lerp(1.5f, 11f, absProg);
            float w = Mathf.Lerp(0.45f, 0.8f, absProg);
            for (int i = 0; i < _columnQuads.Length; i++)
            {
                _columnQuads[i].localPosition = new Vector3(0f, foot + h * 0.5f, 0f);
                _columnQuads[i].localScale = new Vector3(w, h, 1f);
            }
            _columnMat.SetColor(IdColor, new Color(owner.r, owner.g, owner.b, (0.18f + 0.3f * absProg) * pulse));

            // shock ring at the old place
            if (_shockT < 1f)
            {
                _shockT = Mathf.Min(1f, _shockT + dt / 0.9f);
                float r = Mathf.Lerp(1.5f, _outer * 1.1f, 1f - (1f - _shockT) * (1f - _shockT));
                _shockTf.localScale = new Vector3(r * 2f, r * 2f, 1f);
                _shockMat.SetColor(IdColor, new Color(_shockColor.r, _shockColor.g, _shockColor.b, 0.8f * (1f - _shockT)));
                if (_shockT >= 1f) _shockTf.gameObject.SetActive(false);
            }

            UpdateMarker(prog, state, owner, blink, pulse);
            _ownerNow = owner;
        }

        private float TowerTop => _tower != null ? _tower.TopHeight : 4.5f;

        private void UpdateMarker(float prog, FlagZoneController.ZoneState state, Color owner, float blink, float pulse)
        {
            if (_cam == null || LR2.World.LR2TrailerRig.NoMarks) { _markerRenderer.enabled = false; return; }
            Vector3 camPos = _cam.transform.position;
            Vector3 mp = transform.position + Vector3.up * (TowerTop + markerHeight);
            _markerTf.position = mp;
            float dist = Vector3.Distance(camPos, mp);
            bool show = dist > markerMinDistance;
            _markerRenderer.enabled = show;
            if (!show) return;

            int glyph = state == FlagZoneController.ZoneState.Contested ? 3
                      : (state == FlagZoneController.ZoneState.Capturing || prog > 0.05f) ? 1
                      : (state == FlagZoneController.ZoneState.Losing || prog < -0.05f) ? 2 : 0;
            if (glyph != _glyph)
            {
                _glyph = glyph;
                _markerMat.SetTexture(IdMain, _glyphs[glyph]);
            }
            Color c = glyph == 0 ? TeamUtil.NeutralColor : glyph == 3 ? Color.white : owner;
            _markerMat.SetColor(IdColor, new Color(c.r, c.g, c.b, Mathf.Clamp01(0.9f * blink * pulse)));
            float size = Mathf.Clamp(dist * markerAngularSize, 0.7f, 10f);
            _markerTf.localScale = new Vector3(size, size, 1f);
            _markerTf.rotation = _cam.transform.rotation;
        }

        /// <summary>Full side colour for a capture progress: friendly blue above 0, enemy red (orange in colour-blind mode) below.</summary>
        public static Color OwnerColor(float prog)
        {
            if (prog > 0.02f) return TeamUtil.FriendlyColor;
            if (prog < -0.02f) return LR2Settings.ColorBlindMode > 0 ? new Color(1f, 0.62f, 0.10f) : TeamUtil.EnemyColor;
            return TeamUtil.NeutralColor;
        }

        // ------------------------------------------------------------------ ground arc

        /// <summary>A flat annular sector lying on the ground; the angle that is drawn is the fill (clockwise from north).</summary>
        private sealed class Arc
        {
            private readonly GameObject _go;
            private readonly Mesh _mesh;
            private readonly Vector3[] _v = new Vector3[ArcSegments * 4];      // every piece has its own corners: a piece over a drop is left out
            private readonly float[] _groundY = new float[ArcSegments + 1];
            private float _radius = 5f, _width = 0.5f, _last = -1f;

            public Arc(string name, Transform rig, Material mat)
            {
                _go = new GameObject(name);
                _go.transform.SetParent(rig, false);
                _mesh = new Mesh { name = name };
                _mesh.MarkDynamic();
                var uv = new Vector2[_v.Length];
                var tris = new int[ArcSegments * 6];
                for (int i = 0; i <= ArcSegments; i++) _groundY[i] = GroundBias;
                for (int i = 0, t = 0; i < ArcSegments; i++)
                {
                    int a = i * 4, b = a + 1, c = a + 2, d = a + 3;
                    uv[a] = uv[c] = Vector2.zero;
                    uv[b] = uv[d] = Vector2.up;
                    tris[t++] = a; tris[t++] = b; tris[t++] = c;
                    tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
                _mesh.vertices = _v;
                _mesh.uv = uv;
                _mesh.triangles = tris;
                _mesh.bounds = new Bounds(Vector3.zero, new Vector3(60f, 4f, 60f));
                _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var mr = _go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            /// <summary>Sets the radius and width and samples the ground height along the ring (once per move, not per frame).</summary>
            public void Configure(Vector3 centre, float radius, float width, float baseY, Arc sameCircle = null)
            {
                _radius = radius;
                _width = width;
                _go.transform.localPosition = Vector3.zero;
                if (sameCircle != null)
                {
                    System.Array.Copy(sameCircle._groundY, _groundY, _groundY.Length);
                    _last = -1f;
                    return;
                }
                for (int i = 0; i <= ArcSegments; i++)
                {
                    float phi = i / (float)ArcSegments * Mathf.PI * 2f;
                    var o = new Vector3(centre.x + Mathf.Sin(phi) * radius, baseY + 2.8f, centre.z + Mathf.Cos(phi) * radius);
                    _groundY[i] = SampleGround(o, baseY) - baseY + GroundBias;
                }
                _last = -1f;
            }

            private static float SampleGround(Vector3 from, float baseY)
            {
                int n = Physics.RaycastNonAlloc(from, Vector3.down, s_hits, 8f, ~0, QueryTriggerInteraction.Ignore);
                // The surface nearest to the level of the zone, not the highest one: the line then runs on the floor and is hidden
                // by a crate or a barrier that stands on it, and it climbs stairs and goes down into a trench.
                float best = 2.9f, y = baseY;
                for (int i = 0; i < n; i++)
                {
                    var h = s_hits[i];
                    float off = Mathf.Abs(h.point.y - baseY);
                    if (off >= best || h.normal.y < 0.5f) continue;
                    if (h.collider.GetComponentInParent<Combatant>() != null) continue;   // a soldier standing on the ring
                    best = off;
                    y = h.point.y;
                }
                return y;
            }

            /// <summary>Draws the first <paramref name="t"/> of the circle. Skips the mesh update when the change is under 0.5 %.</summary>
            public void SetFill(float t, bool force)
            {
                t = Mathf.Clamp01(t);
                if (!force && Mathf.Abs(t - _last) < 0.005f) return;
                _last = t;
                float r0 = _radius - _width * 0.5f, r1 = _radius + _width * 0.5f;
                Vector3 in0 = new Vector3(0f, _groundY[0], r0), out0 = new Vector3(0f, _groundY[0], r1);
                for (int i = 0; i < ArcSegments; i++)
                {
                    float f = Mathf.Min((i + 1) / (float)ArcSegments, t);
                    float phi = f * Mathf.PI * 2f;
                    float s = Mathf.Sin(phi), c = Mathf.Cos(phi);
                    // the last piece ends between two samples; its height does too
                    float part = Mathf.Clamp01(f * ArcSegments - i);
                    bool drop = Mathf.Abs(_groundY[i + 1] - _groundY[i]) > 0.45f;       // an edge: no line hangs between two levels
                    float y = Mathf.Lerp(_groundY[i], _groundY[i + 1], part);
                    Vector3 in1 = new Vector3(s * r0, y, c * r0), out1 = new Vector3(s * r1, y, c * r1);
                    bool skip = drop || part <= 0f;
                    _v[i * 4] = in0;
                    _v[i * 4 + 1] = skip ? in0 : out0;
                    _v[i * 4 + 2] = skip ? in0 : in1;
                    _v[i * 4 + 3] = skip ? in0 : out1;
                    in0 = in1;
                    out0 = out1;
                }
                _mesh.SetVertices(_v, 0, _v.Length, MeshUpdateFlags.DontRecalculateBounds);
            }

            public void SetActive(bool on) => _go.SetActive(on);

            public void Dispose()
            {
                if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            }
        }

        // ------------------------------------------------------------------ generated textures (built once)

        /// <summary>Soft edge across the width of a ring, bright core: 8 px along, 32 px across.</summary>
        private static Texture2D BuildBarTex()
        {
            const int w = 8, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlagBar" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(1.25f * (1f - v * v * v)) * 255f);
                for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Column: fades out towards the top and towards the sides of the quad.</summary>
        private static Texture2D BuildBeamTex()
        {
            const int w = 32, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlagBeam" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float vf = Mathf.Pow(1f - v, 1.4f) * Edge(0f, 0.04f, v);
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (float)(w - 1) * 2f - 1f);
                    float uf = Mathf.Pow(Mathf.Clamp01(1f - u), 1.6f);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(vf * uf) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Thin ring with a soft halo for the shock wave when the zone moves.</summary>
        private static Texture2D BuildShockTex()
        {
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlagShock" };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.9f) / 0.035f, 2f)) + 0.25f * Mathf.Exp(-Mathf.Pow((r - 0.9f) / 0.12f, 2f));
                    px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(ring) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Marker glyphs: 0 neutral diamond, 1 chevrons up (friendly leads), 2 chevrons down (enemy leads), 3 cross (contested).</summary>
        private static Texture2D BuildGlyphTex(int kind)
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "FlagGlyph" + kind };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                    float a = Soft(Mathf.Abs(Mathf.Abs(u) + Mathf.Abs(v) - 0.84f), 0.07f);   // diamond outline
                    if (kind == 0) a = Mathf.Max(a, Soft(Mathf.Sqrt(u * u + v * v), 0.16f));
                    else if (kind == 1 || kind == 2)
                    {
                        float sgn = kind == 1 ? 1f : -1f;
                        float d0 = Mathf.Abs(v * sgn - (0.18f - Mathf.Abs(u) * 0.9f));
                        float d1 = Mathf.Abs(v * sgn - (-0.22f - Mathf.Abs(u) * 0.9f));
                        if (Mathf.Abs(u) < 0.42f) a = Mathf.Max(a, Mathf.Max(Soft(d0, 0.075f), Soft(d1, 0.075f)));
                    }
                    else
                    {
                        float d = Mathf.Abs(Mathf.Abs(u) - Mathf.Abs(v));
                        if (Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) < 0.5f) a = Mathf.Max(a, Soft(d, 0.08f));
                    }
                    px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>1 inside the half-width, falling to 0 over the next third of it.</summary>
        private static float Soft(float distance, float halfWidth)
        {
            return 1f - Edge(halfWidth, halfWidth * 1.35f, distance);
        }

        /// <summary>0 below <paramref name="from"/>, 1 above <paramref name="to"/>. Mathf.SmoothStep is not this function: it blends
        /// between its first two values, so the glyphs had an alpha of 0.8 everywhere and showed as a plain square (12-15).</summary>
        private static float Edge(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
