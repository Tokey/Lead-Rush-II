using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>Low-intensity weapon laser shared by player and bot firearms.</summary>
    // LateUpdate behind everything that moves the gun, or the beam hangs in the air beside it: the body (130), its parts (350),
    // the bone mirror (550), the killcam (KillcamDirector 600 puts the killer and the gun in their recorded pose) and the replay of
    // a pose log (PoseReplayDriver 10050); before the sight mark (10060). hud28 (user 12-18 06:00: "the laser has a lag on the
    // killcam"): at 420 the killcam's beam was drawn from the gun of the frame before.
    [DefaultExecutionOrder(10055)]
    [DisallowMultipleComponent]
    public sealed class WeaponLaser : MonoBehaviour
    {
        private const float MaxDistance = 120f;
        private const float MinZeroDistance = 2.5f;   // m: nearest point of the sight line the first-person beam is zeroed to
        private const float FarZeroDistance = 60f;    // m: used when the sight line hits nothing
        private const float MaxZeroAngle = 8f;        // deg: a device this far off the sight line is not zeroed to it
        // Wider than a physically thin beam so the faction color remains readable in a busy HDRP scene.
        private const float BeamWidth = 0.0055f;
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private LR2Firearm _firearm;
        private Transform _externalMuzzle;
        private Transform _externalSight;   // B274: the copy's sight, so a killcam laser is zeroed like the live one
        private Transform _ignoreRoot;
        private bool _externalIsPlayer;
        private LineRenderer _beam;
        private Transform _dot;
        private Renderer _dotRenderer;
        private Material _beamMaterial;
        private Material _dotMaterial;
        private bool _appliedColorValid;
        private bool _appliedIsPlayer;
        private float _nextColorSync;

        /// <summary>Direction of the beam this frame, and where its dot is (for the aim audit).</summary>
        public Vector3 BeamDirection { get; private set; }
        public bool HasDot => _dotRenderer != null && _dotRenderer.enabled;
        public Vector3 DotPosition => _dot != null ? _dot.position : Vector3.zero;

        // B113 (user 11-19 "add GI to the laser, laser should light up area too when hitting a surface like real laser"): a small
        // shadowless point light just off the hit point tints the surface around the dot, so the dot lights its surroundings
        // in dark rooms and at night and fades out in daylight like a real laser. HDRP's SSGI, where a profile enables it,
        // bounces it further.
        private Light _spill;
        private const float SpillLumens = 60f;
        private const float SpillRange = 1.35f;

        private static readonly Color PlayerBeamColor = new Color(0.05f, 1f, 0.22f, 0.96f);
        private static readonly Color PlayerDotColor = new Color(0.08f, 1f, 0.28f, 0.95f);
        private static readonly Color EnemyBeamColor = new Color(1f, 0.08f, 0.025f, 0.94f);
        private static readonly Color EnemyDotColor = new Color(1f, 0.04f, 0.01f, 0.92f);

        private void Awake()
        {
            _firearm = GetComponent<LR2Firearm>();
            var beamObject = new GameObject("LaserBeam");
            beamObject.transform.SetParent(transform, false);
            _beam = beamObject.AddComponent<LineRenderer>();
            _beam.positionCount = BeamPoints;
            _width = new AnimationCurve();
            HookCameras();
            // B106 (user 11-19 "improve the look of the laser"): soft additive core instead of a solid opaque line; bright at the
            // muzzle, fading with distance like a real visible laser in haze
            _beam.textureMode = LineTextureMode.Stretch;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.18f, 1f) });   // two keys: the alpha is taken at the points of the line, and this is the same straight fall wherever they stand
            _beam.colorGradient = fade;
            _beam.numCapVertices = 2;
            _beam.numCornerVertices = 2;
            _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beam.receiveShadows = false;
            _beamMaterial = CreateGlowMaterial(EnemyBeamColor, BeamTexture(), 1.6f) ?? CreateMaterial(EnemyBeamColor);
            _beam.sharedMaterial = _beamMaterial;

            // B106: a camera-facing glow (hot core + soft halo) instead of an opaque 3 cm ball
            var dotObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dotObject.name = "LaserDot";
            dotObject.transform.SetParent(transform, false);
            dotObject.transform.localScale = Vector3.one * 0.07f;
            var collider = dotObject.GetComponent<Collider>();
            if (collider != null) DestroyImmediate(collider);
            _dot = dotObject.transform;
            _dotRenderer = dotObject.GetComponent<Renderer>();
            _dotMaterial = CreateGlowMaterial(EnemyDotColor, DotTexture(), 2.6f) ?? CreateMaterial(EnemyDotColor);
            _dotRenderer.sharedMaterial = _dotMaterial;
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (_beamMaterial != null) Destroy(_beamMaterial);
            if (_dotMaterial != null) Destroy(_dotMaterial);
        }

        // 12-31: seen from beside, a beam of a set width near the lens was a cone as wide as a hand. The line is cut into points
        // round the place nearest the eye and each gets a width that is never more than a hairline there, going to nothing in the
        // last metre before the lens. Worked out for every camera that draws it.
        private const int BeamPoints = 9;
        private const float HairlineAngle = 0.0045f;   // rad: so beyond 1.2 m from the lens the beam is as it was; nearer it never grows
        private const float LensGone = 0.25f, LensFull = 1f;   // m from the lens
        private static readonly float[] NearSteps = { 0f, -3f, -1f, -0.4f, 0f, 0.4f, 1f, 3f, 0f };
        private static readonly Vector3[] Points = new Vector3[BeamPoints];
        private static readonly Keyframe[] Widths = new Keyframe[BeamPoints];
        private static readonly System.Collections.Generic.List<WeaponLaser> Shown = new System.Collections.Generic.List<WeaponLaser>(32);
        private AnimationCurve _width;
        private Vector3 _from, _to;

        private static float LensFade(float distance) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LensGone, LensFull, distance));

        private void Shape(Vector3 eye)
        {
            Vector3 along = _to - _from;
            float length = along.magnitude;
            if (length < 0.02f) length = 0.02f;
            Vector3 dir = along / length;
            float nearest = Mathf.Clamp(Vector3.Dot(eye - _from, dir), 0f, length);
            float last = 0f;
            for (int i = 0; i < BeamPoints; i++)
            {
                float s = i == 0 ? 0f : i == BeamPoints - 1 ? length : Mathf.Clamp(nearest + NearSteps[i], last + 0.001f, length - 0.001f * (BeamPoints - 1 - i));
                s = Mathf.Max(s, last);
                last = s;
                Vector3 p = _from + dir * s;
                Points[i] = p;
                float d = Vector3.Distance(p, eye);
                float width = Mathf.Min(BeamWidth * Mathf.Lerp(1f, 0.6f, s / length), d * HairlineAngle) * LensFade(d);
                Widths[i] = new Keyframe(s / length, width);
            }
            _width.keys = Widths;
            _beam.widthCurve = _width;
            _beam.SetPositions(Points);
        }

        private static void ShapeFor(UnityEngine.Rendering.ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game) return;
            Vector3 eye = camera.transform.position;
            for (int i = 0; i < Shown.Count; i++)
            {
                var laser = Shown[i];
                if (laser != null && laser._beam != null && laser._beam.enabled) laser.Shape(eye);
            }
        }

        private static bool s_hooked;

        private static void HookCameras()
        {
            if (s_hooked) return;
            s_hooked = true;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= ShapeFor;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += ShapeFor;
        }

        public void SetExternalMuzzle(Transform muzzle, Transform ignoreRoot = null, bool isPlayerTeam = false, Transform sight = null)
        {
            _externalMuzzle = muzzle;
            _externalSight = sight;
            _ignoreRoot = ignoreRoot;
            _externalIsPlayer = isPlayerTeam;
            _appliedColorValid = false;
        }

        private bool IsPlayerTeamLaser()
        {
            if (_externalMuzzle != null) return _externalIsPlayer;
            if (_firearm == null || _firearm.Owner == null || _firearm.Owner.Combatant == null) return false;
            var c = _firearm.Owner.Combatant;
            if (c.IsLocalPlayer) return true;
            var local = Combatant.FindLocalPlayer();
            return local != null ? !c.IsHostileTo(local) : !c.IsBot;
        }

        private TeamId _appliedTeam = (TeamId)(-1);

        /// <summary>B116: the beam has its owner's team colour (blue is always your team; FFA: you blue, the rest red).</summary>
        private TeamId LaserTeam()
        {
            if (_externalMuzzle != null) return _externalIsPlayer ? TeamId.Alpha : TeamId.Bravo;
            var c = _firearm != null && _firearm.Owner != null ? _firearm.Owner.Combatant : null;
            if (c == null) return TeamId.Bravo;
            return TeamUtil.ColorTeam(Combatant.FindLocalPlayer(), c);
        }

        private void OnEnable()
        {
            _nextColorSync = 0f;
            Shown.Add(this);
        }

        // B274: a laser the killcam pauses (enabled = false) left its beam drawn at the last place, a second line in the replay
        private void OnDisable()
        {
            Shown.Remove(this);
            SetVisible(false);
        }

        private void SyncLaserColor()
        {
            float now = Time.unscaledTime;
            if (_appliedColorValid && now < _nextColorSync) return;
            _nextColorSync = now + 0.5f;
            var team = LaserTeam();
            if (_appliedColorValid && _appliedTeam == team) return;
            _appliedColorValid = true;
            _appliedTeam = team;
            _appliedIsPlayer = team == TeamId.Alpha;
            Color beam = TeamUtil.LaserColor(team);
            ApplyColor(_beamMaterial, beam);
            ApplyColor(_dotMaterial, new Color(Mathf.Min(1f, beam.r * 1.05f + 0.03f), Mathf.Min(1f, beam.g * 1.05f + 0.03f), Mathf.Min(1f, beam.b * 1.05f + 0.03f), 0.94f));
            EnsureSpill();
            if (_spill != null) _spill.color = new Color(beam.r, beam.g, beam.b, 1f);
        }

        private void EnsureSpill()
        {
            if (_spill != null) return;
            var go = new GameObject("LaserSpill");
            go.transform.SetParent(transform, false);
            _spill = go.AddComponent<Light>();
            _spill.type = LightType.Point;
            _spill.range = SpillRange;
            _spill.shadows = LightShadows.None;
            _spill.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            _spill.intensity = SpillLumens;
            if (!go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _))
                go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            _spill.enabled = false;
        }

        private static void ApplyColor(Material material, Color color)
        {
            if (material == null) return;
            if (material.HasProperty("_UnlitColor")) material.SetColor("_UnlitColor", color);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", color * 5f);
        }

        /// <summary>A filmed run: no laser beams in the picture (the player's saved setting stays).</summary>
        public static bool Hidden;

        private static bool? s_inputQol;
        private static bool InputQoLEnabled => s_inputQol ??= !LR2RunFlags.HasFlag("-lr2NoInputQoL");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_inputQol = null;
            s_hooked = false;
            Shown.Clear();
        }

        private void LateUpdate()
        {
            var owner = _externalMuzzle == null && _firearm != null ? _firearm.Owner : null;
            bool active = _externalMuzzle != null ? (_externalMuzzle.gameObject.activeInHierarchy && LR2Settings.LaserEnabled)
                : (_firearm != null && LR2Settings.LaserEnabled && _firearm.gameObject.activeInHierarchy && (owner == null || !owner.IsDead));
            if (!active || Hidden)
            {
                SetVisible(false);
                return;
            }
            SyncLaserColor();

            // B136: the beam leaves the laser device's emitter (LR2Firearm.LaserOrigin), not the muzzle
            Transform muzzle = _externalMuzzle != null ? _externalMuzzle : _firearm.LaserOrigin;
            if (muzzle == null)
            {
                SetVisible(false);
                return;
            }

            bool fromDevice = muzzle.name == "LaserEmitter";
            Vector3 start = muzzle.position + muzzle.forward * (fromDevice ? 0.003f : 0.04f);
            Vector3 beamDir = muzzle.forward;
            float rayMaxDist = MaxDistance;

            // B233 (12-15, user: "laser is weird... forces itself in the middle"): until now the first-person beam was bent every
            // frame so that it ended where the view ray hits, whatever the gun was doing; the dot was nailed to the screen centre
            // and the beam turned against the barrel. A laser is fixed to the gun, and it is zeroed to the gun's sight: the beam
            // now ends where the gun's own sight line ends. At the hip the dot goes where the gun points (sway, recoil, reload,
            // sprint all move it); while aiming it sits on the reticle, because the sight line is the line of the reticle.
            // B274: the killcam copy has no owner; it is zeroed to its own copied sight, as the live gun was
            Transform zeroSight = _externalMuzzle != null ? _externalSight
                : (owner != null && (owner.IsViewedFirstPerson || owner.Body != null) ? _firearm.ActiveAimPointTransform : null);
            if (zeroSight != null)
            {
                var sight = zeroSight;
                // only a device that points along the sight line is zeroed to it
                if (sight != null && Vector3.Angle(sight.forward, muzzle.forward) < MaxZeroAngle)
                {
                    Vector3 so = sight.position, sd = sight.forward;
                    float sightDist = FarZeroDistance;
                    int sightHits = Physics.RaycastNonAlloc(so, sd, Hits, MaxDistance, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < sightHits; i++)
                    {
                        var sh = Hits[i];
                        if (sh.collider == null || IsOwnedCollider(sh.collider.transform)) continue;
                        if (sh.distance < sightDist) sightDist = sh.distance;
                    }
                    // nearer than MinZeroDistance the beam keeps its angle (it would have to bend several degrees to follow)
                    Vector3 zero = so + sd * Mathf.Max(sightDist, MinZeroDistance) - start;
                    if (zero.sqrMagnitude > 0.01f) beamDir = zero.normalized;
                }
            }
            BeamDirection = beamDir;

            Vector3 end = start + beamDir * MaxDistance;
            Vector3 hitNormal = -beamDir;
            bool hitFound = false;
            int hitCount = Physics.RaycastNonAlloc(start, beamDir, Hits, rayMaxDist, LR2Layers.BulletMask,
                QueryTriggerInteraction.Ignore);
            float nearest = rayMaxDist;
            for (int i = 0; i < hitCount; i++)
            {
                var hit = Hits[i];
                if (hit.collider == null || IsOwnedCollider(hit.collider.transform)) continue;
                if (hit.distance < nearest)
                {
                    nearest = hit.distance;
                    end = hit.point;
                    hitNormal = hit.normal;
                    hitFound = true;
                }
            }

            _from = start;
            _to = end;
            var main = LR2Math.CachedMainCamera();
            Shape(main != null ? main.transform.position : start - beamDir * 10f);     // and again for each camera that draws it
            if (hitFound)
            {
                var viewer = LR2.Game.SideBySideView.Instance != null ? null : LR2Math.CachedMainCamera();
                if (InputQoLEnabled)
                {
                    _dot.position = end + hitNormal * 0.008f - beamDir * 0.004f;
                    float viewDist = viewer != null ? Vector3.Distance(viewer.transform.position, end) : nearest;
                    // near the lens the glow of the dot is held to a few pixels, and goes before it reaches the eye
                    _dot.localScale = Vector3.one * (Mathf.Min(Mathf.Clamp(0.032f + viewDist * 0.0028f, 0.032f, 0.22f), viewDist * 0.02f) * LensFade(viewDist));
                }
                else
                {
                    _dot.position = end - beamDir * 0.006f;
                }
                if (_spill != null) _spill.transform.position = end - beamDir * 0.07f;
                _dot.rotation = viewer != null ? Quaternion.LookRotation(viewer.transform.forward, viewer.transform.up)
                                               : Quaternion.LookRotation(-beamDir, Vector3.up);
            }
            SetVisible(true, hitFound);
        }

        private bool IsOwnedCollider(Transform colliderTransform)
        {
            if (_ignoreRoot != null && colliderTransform.IsChildOf(_ignoreRoot)) return true;
            if (_firearm == null || _firearm.Owner == null) return colliderTransform.IsChildOf(transform.root);
            return colliderTransform.IsChildOf(_firearm.Owner.transform) || colliderTransform.IsChildOf(transform.root);
        }

        private void SetVisible(bool visible, bool showDot = false)
        {
            bool dot = visible && showDot;
            if (_beam != null && _beam.enabled != visible) _beam.enabled = visible;
            if (_dotRenderer != null && _dotRenderer.enabled != dot) _dotRenderer.enabled = dot;
            if (_spill != null && _spill.enabled != dot) _spill.enabled = dot;
        }

        private static Texture2D _beamTex, _dotTex;

        private static Texture2D BeamTexture()
        {
            if (_beamTex != null) return _beamTex;
            const int w = 4, h = 32;
            _beamTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h * 2f - 1f;
                float a = Mathf.Exp(-v * v * 9f) * 0.75f + Mathf.Exp(-v * v * 60f) * 0.25f; // soft halo + thin hot core
                for (int x = 0; x < w; x++) px[y * w + x] = new Color(1f, 1f, 1f, a);
            }
            _beamTex.SetPixels(px);
            _beamTex.Apply(false, true);
            return _beamTex;
        }

        private static Texture2D DotTexture()
        {
            if (_dotTex != null) return _dotTex;
            const int n = 64;
            _dotTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r2 = u * u + v * v;
                    float a = Mathf.Clamp01(Mathf.Exp(-r2 * 60f) + Mathf.Exp(-r2 * 8f) * 0.45f + Mathf.Exp(-r2 * 2.5f) * 0.12f);
                    float white = Mathf.Exp(-r2 * 90f);                        // white-hot centre, coloured halo
                    px[y * n + x] = new Color(1f, 1f, 1f, a) * new Color(1f, 1f, 1f, 1f) + new Color(white, white, white, 0f) * 0f;
                }
            _dotTex.SetPixels(px);
            _dotTex.Apply(false, true);
            return _dotTex;
        }

        /// <summary>B106: additive glow on the keyword-free LR2/ParticleUnlit shader (safe in player builds); null if it is missing.</summary>
        private static Material CreateGlowMaterial(Color color, Texture2D tex, float intensity)
        {
            var shader = Shader.Find("LR2/ParticleUnlit");
            if (shader == null) return null;
            var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", color);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.renderQueue = 3100;
            return m;
        }

        private static Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            if (material.HasProperty("_UnlitColor")) material.SetColor("_UnlitColor", color);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", color * 4f);
            if (material.HasProperty("_EmissiveIntensity")) material.SetFloat("_EmissiveIntensity", 4f);
            return material;
        }
    }

    [DefaultExecutionOrder(-500)]
    internal sealed class WeaponLaserBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindAnyObjectByType<WeaponLaserBootstrap>() != null) return;
            var go = new GameObject("[LR2 Weapon Lasers]");
            DontDestroyOnLoad(go);
            go.AddComponent<WeaponLaserBootstrap>();
        }

        private void OnEnable()
        {
            GameEvents.CombatantSpawned += AttachToCombatant;
            AttachToAll();
        }

        private void OnDisable()
        {
            GameEvents.CombatantSpawned -= AttachToCombatant;
        }

        private static void AttachToAll()
        {
            var firearms = FindObjectsByType<LR2Firearm>(FindObjectsInactive.Include);
            for (int i = 0; i < firearms.Length; i++) Attach(firearms[i]);
        }

        private static void AttachToCombatant(Combatant combatant)
        {
            if (combatant == null) return;
            var firearms = combatant.GetComponentsInChildren<LR2Firearm>(true);
            for (int i = 0; i < firearms.Length; i++) Attach(firearms[i]);
        }

        private static void Attach(LR2Firearm firearm)
        {
            if (firearm != null && firearm.GetComponent<WeaponLaser>() == null)
                firearm.gameObject.AddComponent<WeaponLaser>();
        }
    }
}
