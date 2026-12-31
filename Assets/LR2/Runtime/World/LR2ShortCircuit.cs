using System.Collections.Generic;
using LR2.Audio;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B304 (user 12-18: "maybe a lot more broken flickering lights, and maybe broken electrical wires that are shoritng out creating
    /// flashes. for all maps. i want the maps to feel alive and iteractive."). The torn feed cable of a lamp: it hangs from the
    /// wall beside the lamp, sways a little, and its bare end shorts against the wall now and then. A short is a few blue-white
    /// arcs within a fraction of a second (each a flash of light that lights the wall and the floor around it), a spray of sparks
    /// that fall, bounce and die, and the crack and buzz of the arc. A cable whose lamp was shot out shorts much more often, and
    /// a soldier who comes close sets it off. Placed at runtime beside every second worn lamp and some others (all maps), so the
    /// maps' scenes stay as they are. Off in automated runs unless <c>-lr2Sparks</c>; <c>-lr2NoSparks</c> turns it off.
    /// No UnityEngine.Random: every cable has its own number sequence from its position.
    ///
    /// hud26 (user 12-18 05:39: "the exposed wires look like shit.. the should be on the sidewalls or the ground  , and should also
    /// show visible electric bolt, not just spark."): the cable no longer hangs in the air. It runs down the wall beside the
    /// lamp, its clips torn here and there, and either lies out across the floor (seven in ten) or ends on the wall at hip
    /// height. A short throws jagged blue-white arcs from the bare end to the floor or the wall, a new shape every frame of
    /// the flash, now and then a long one that crawls up the wall.
    ///
    /// B351 (user 12-20: "The wire spark sfx too loud and visual effects are too less . Make sparks fall off."): the crack played at
    /// up to 0.9 on every flick of a short (1 to 6 a short) and was clipped hard; it is now at most 0.4, quieter on the later flicks
    /// of the same short, gone by 18 m, and softer in itself. A short throws two to three times the sparks, larger and with longer
    /// streaks, and molten drops fall off the bare end: they drop, bounce on the floor and lie glowing a moment before they go out
    /// (more of them from a cable whose lamp was shot out). Between shorts the end drips more often.
    /// </summary>
    public sealed class LR2ShortCircuit : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoSparks", OnFlag = "-lr2Sparks";
        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag(OffFlag) && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag(OnFlag));
        private static bool? s_on;
        private static readonly List<LR2ShortCircuit> All = new List<LR2ShortCircuit>();
        public static int Count => All.Count;
        /// <summary>Shorts so far (checks).</summary>
        public static int Shorts { get; private set; }
        /// <summary>The cables of the map (checks).</summary>
        public static IReadOnlyList<LR2ShortCircuit> Cables => All;
        /// <summary>Where the bare end lies, and the way from the wall into the room.</summary>
        public Vector3 BareEnd => _end;
        public Vector3 WallNormal => _wallN;
        public bool OnFloor => _onFloor;
        /// <summary>A short now, as strong as one set off by a soldier (checks).</summary>
        public void ForceShort() { StartBurst(1.4f); Flick(); UpdateCable(0f); }
        /// <summary>B351: sparks and molten drops alive now (checks).</summary>
        public string Describe()
        {
            string s = $"sparks {(_sparks != null ? _sparks.particleCount : -1)}, drops {(_drops != null ? _drops.particleCount : -1)}";
            if (_drops == null || _drops.particleCount == 0) return s;
            s_buf ??= new ParticleSystem.Particle[256];
            int n = _drops.GetParticles(s_buf);
            float lo = float.MaxValue, hi = float.MinValue; int still = 0;
            for (int i = 0; i < n; i++)
            {
                float y = s_buf[i].position.y;
                lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
                if (s_buf[i].velocity.sqrMagnitude < 0.04f) still++;
            }
            return s + System.FormattableString.Invariant($" (height {lo:0.00} to {hi:0.00} m, bare end at {_end.y:0.00}; {still} of {n} at rest)");
        }
        private static ParticleSystem.Particle[] s_buf;
        private static Material s_cable, s_arc;
        private static Texture2D s_arcTex;
        private static AudioClip[] s_zaps;
        private static Material s_dropMat;
        private static Texture2D s_dropTex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; All.Clear(); Shorts = 0; s_cable = null; s_arc = null; s_arcTex = null; s_zaps = null; s_dropMat = null; s_dropTex = null; }

        private LR2Lamp _lamp;
        private LineRenderer _line;
        private Light _light;
        private ParticleSystem _sparks, _drops;
        private Vector3 _top, _end;                // where the cable leaves the lamp, and its bare end
        private Vector3 _wallN, _floorUp = Vector3.up;
        private bool _onFloor;                     // the end lies on the floor (else it ends on the wall)
        private Vector3[] _rest = new Vector3[20], _points = new Vector3[20];
        private const int Arcs = 3, ArcPoints = 11;
        private readonly LineRenderer[] _arcs = new LineRenderer[Arcs];
        private readonly Vector3[] _arcPts = new Vector3[ArcPoints];
        private uint _state;
        private float _next, _burstEnd, _flickAt, _flash, _sway, _cooldown, _dripAt;
        private int _flicksLeft, _flickNo;
        private float _strength = 1f;

        /// <summary>Puts cables beside the lamps of the map. Called once by the lamp set when the map starts.</summary>
        public static void Populate()
        {
            if (!Enabled) return;
            var lamps = LR2Lamp.Lamps;
            int made = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                var l = lamps[i];
                if (l == null) continue;
                Vector3 p = l.Place;
                uint h = Hash(p);
                // every worn lamp has a 60 % chance of a torn cable, a steady one 25 %
                float share = l.Faulty ? 0.6f : 0.25f;
                if ((h % 1000u) / 1000f >= share) continue;
                if (Attach(l, h)) made++;
            }
            Debug.Log($"[LR2] B304 shorting cables: {made} beside {lamps.Count} lamps");
        }

        private static uint Hash(Vector3 p) =>
            (uint)(Mathf.RoundToInt(p.x * 131f) * 73856093 ^ Mathf.RoundToInt(p.y * 137f) * 19349663 ^ Mathf.RoundToInt(p.z * 139f) * 83492791) | 1u;

        private static bool Attach(LR2Lamp lamp, uint h)
        {
            Transform t = lamp.transform;
            // the wall behind the lamp: the lamp looks along its forward axis away from it
            Vector3 back = -t.forward;
            Vector3 from = lamp.Place + Vector3.up * 0.05f;
            int mask = LR2Layers.EnvironmentMask;
            if (!Physics.Raycast(from - back * 0.1f, back, out var wall, 0.8f, mask, QueryTriggerInteraction.Ignore)) return false;   // a cable needs a wall
            Vector3 wallN = wall.normal;
            wallN.y = 0f;
            if (wallN.sqrMagnitude < 0.2f) return false;
            wallN.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, wallN).normalized;
            float s = ((h >> 8) & 1u) == 0 ? 1f : -1f;
            Vector3 top = wall.point + wallN * 0.02f + side * (s * (0.25f + ((h >> 10) & 7u) * 0.025f));
            // the floor at the foot of the wall
            if (!Physics.Raycast(top + wallN * 0.06f, Vector3.down, out var floor, 9f, mask, QueryTriggerInteraction.Ignore)) return false;
            if (floor.distance < 0.5f) return false;
            var go = new GameObject("Shorting Cable");
            go.transform.SetParent(t, true);
            go.transform.position = top;
            var c = go.AddComponent<LR2ShortCircuit>();
            c._lamp = lamp;
            c._state = h * 2654435761u | 1u;
            c._wallN = wallN;
            c._floorUp = floor.normal;
            c._onFloor = ((h >> 4) % 10u) < 7u;
            c.Route(top, floor.point, side * s);
            c._next = Time.time + 2f + c.Draw() * 8f;
            c._dripAt = Time.time + c.Draw();
            c.Build(wallN);
            return true;
        }

        /// <summary>The way of the cable: down the wall (held by clips that gave way here and there), then out over the floor, or
        /// ending on the wall at hip height with its last hand's width bent out from it.</summary>
        private void Route(Vector3 top, Vector3 floorPoint, Vector3 side)
        {
            int mask = LR2Layers.EnvironmentMask;
            _top = top;
            float floorY = floorPoint.y + 0.012f;
            int down = _onFloor ? 11 : _rest.Length;
            float endY = _onFloor ? floorY : floorY + 0.45f + Draw() * 0.7f;
            float drift = (Draw() - 0.5f) * 0.35f;
            for (int i = 0; i < down; i++)
            {
                float u = i / (down - 1f);
                float off = 0.015f + 0.035f * Mathf.Abs(Mathf.Sin(u * 7.3f + Draw())) * (Draw() < 0.4f ? 1f : 0.2f);   // bulges where a clip let go
                Vector3 p = top + side * (drift * u * u) + _wallN * off;
                p.y = Mathf.Lerp(top.y, endY + (_onFloor ? 0.03f : 0f), u);
                _rest[i] = p;
            }
            if (_onFloor)
            {
                // out over the floor in a lazy curve, 0.6 to 1.4 m, the end lying on it
                Vector3 dir = Quaternion.AngleAxis((Draw() - 0.5f) * 80f, Vector3.up) * _wallN;
                float len = 0.6f + Draw() * 0.8f, bend = (Draw() - 0.5f) * 0.6f;
                Vector3 start = _rest[down - 1];
                start.y = floorY;
                for (int i = down; i < _rest.Length; i++)
                {
                    float u = (i - down + 1f) / (_rest.Length - down);
                    Vector3 p = start + dir * (len * u) + Vector3.Cross(Vector3.up, dir) * (bend * Mathf.Sin(u * Mathf.PI) * len * 0.5f);
                    if (Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, out var f, 0.8f, mask, QueryTriggerInteraction.Ignore)) p.y = f.point.y + 0.012f;
                    else p.y = floorY;
                    _rest[i] = p;
                }
            }
            else
            {
                // the bare end bends a hand's width out from the wall
                for (int i = _rest.Length - 4; i < _rest.Length; i++)
                    _rest[i] += _wallN * (0.02f * (i - (_rest.Length - 5)));
            }
            _end = _rest[_rest.Length - 1];
            System.Array.Copy(_rest, _points, _rest.Length);
        }

        private float Draw()
        {
            _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
            return (_state >> 8) * (1f / 16777216f);
        }

        /// <summary>The rubber of a cable (also of the ones that a large fall tears out).</summary>
        internal static Material CableMaterial()
        {
            if (s_cable != null) return s_cable;
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            s_cable = new Material(sh) { name = "LR2 cable (runtime)" };
            s_cable.SetColor("_BaseColor", new Color(0.035f, 0.035f, 0.04f, 1f));
            s_cable.SetFloat("_Smoothness", 0.55f);
            s_cable.SetFloat("_Metallic", 0f);
            return s_cable;
        }

        internal static Material ArcMaterial()
        {
            if (s_arc != null) return s_arc;
            var sh = Shader.Find("LR2/ParticleUnlit");
            if (sh == null) return null;
            s_arcTex = ArcTexture();
            s_arc = new Material(sh) { name = "LR2 arc (runtime)", hideFlags = HideFlags.HideAndDontSave };
            s_arc.SetTexture("_MainTex", s_arcTex);
            s_arc.SetColor("_Color", new Color(0.62f, 0.76f, 1f, 1f));
            s_arc.SetFloat("_Intensity", 40f);
            s_arc.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            s_arc.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            s_arc.renderQueue = 3100;
            return s_arc;
        }

        internal static AudioClip Zap() { var z = Zaps(); return z != null && z.Length > 1 ? z[1] : null; }

        private void Build(Vector3 wallN)
        {
            _line = gameObject.AddComponent<LineRenderer>();
            _line.positionCount = _points.Length;
            _line.useWorldSpace = true;
            _line.numCapVertices = 2;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _line.sharedMaterial = CableMaterial();
            _line.widthMultiplier = 0.012f;

            ArcMaterial();
            for (int i = 0; i < Arcs; i++)
            {
                var ag = new GameObject("Arc " + i);
                ag.transform.SetParent(transform, false);
                var lr = ag.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.alignment = LineAlignment.View;
                lr.textureMode = LineTextureMode.Stretch;
                lr.numCornerVertices = 0;
                lr.numCapVertices = 0;
                lr.positionCount = ArcPoints;
                lr.sharedMaterial = s_arc;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                _arcs[i] = lr;
            }

            var lg = new GameObject("Arc Light");
            lg.transform.SetParent(transform, false);
            _light = lg.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.useColorTemperature = true;
            _light.colorTemperature = 7600f;
            _light.color = new Color(0.82f, 0.9f, 1f);
            _light.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            _light.intensity = 0f;
            _light.range = 7f;
            _light.shadows = LightShadows.None;
            var hd = lg.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 40f;
            _light.enabled = false;

            var sg = new GameObject("Sparks");
            sg.transform.SetParent(transform, false);
            _sparks = sg.AddComponent<ParticleSystem>();
            _sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = _sparks.main;
            m.playOnAwake = false;
            m.loop = false;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 1.1f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.034f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.75f), new Color(1f, 0.62f, 0.25f));
            m.gravityModifier = 1f;
            m.maxParticles = 600;
            var em = _sparks.emission; em.enabled = false;
            var shp = _sparks.shape; shp.enabled = true; shp.shapeType = ParticleSystemShapeType.Sphere; shp.radius = 0.015f;
            var col = _sparks.collision;
            col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
            col.bounce = new ParticleSystem.MinMaxCurve(0.25f, 0.5f); col.dampen = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            // B351: High (a ray for each particle): at Medium (a coarse cache) small fast particles went through the floor (q152: drops
            // found 3 to 7 m under it); the counts here are small and fall with distance
            col.lifetimeLoss = 0.25f; col.quality = ParticleSystemCollisionQuality.High; col.collidesWith = LR2Layers.EnvironmentMask;
            var cl = _sparks.colorOverLifetime; cl.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.18f), 0.45f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            cl.color = g;
            var pr = sg.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.075f;      // B351: longer streaks
            pr.lengthScale = 2.4f;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib != null && lib.embers != null) pr.sharedMaterial = lib.embers;

            // B351: molten drops that fall off the bare end, bounce and lie glowing on the floor before they go out
            var dg = new GameObject("Molten Drops");
            dg.transform.SetParent(sg.transform, false);
            _drops = dg.AddComponent<ParticleSystem>();
            _drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var dm = _drops.main;
            dm.playOnAwake = false;
            dm.loop = false;
            dm.simulationSpace = ParticleSystemSimulationSpace.World;
            dm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.55f), new Color(1f, 0.55f, 0.2f));
            dm.gravityModifier = 1f;
            dm.maxParticles = 240;
            var dem = _drops.emission; dem.enabled = false;
            var dsh = _drops.shape; dsh.enabled = true; dsh.shapeType = ParticleSystemShapeType.Sphere; dsh.radius = 0.01f;
            var dcol = _drops.collision;
            dcol.enabled = true; dcol.type = ParticleSystemCollisionType.World; dcol.mode = ParticleSystemCollisionMode.Collision3D;
            dcol.bounce = new ParticleSystem.MinMaxCurve(0.18f, 0.4f); dcol.dampen = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            dcol.lifetimeLoss = 0f; dcol.quality = ParticleSystemCollisionQuality.High; dcol.collidesWith = LR2Layers.EnvironmentMask;
            dcol.radiusScale = 0.5f;
            var dcl = _drops.colorOverLifetime; dcl.enabled = true;
            var dgr = new Gradient();
            // white hot as it falls, orange on the floor, a dull red ember at the end
            dgr.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.93f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.6f, 0.2f), 0.25f), new GradientColorKey(new Color(1f, 0.42f, 0.1f), 0.6f), new GradientColorKey(new Color(0.7f, 0.12f, 0.03f), 1f) },
                        new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0.6f, 0.85f), new GradientAlphaKey(0f, 1f) });
            dcl.color = dgr;
            var dso = _drops.sizeOverLifetime; dso.enabled = true;
            dso.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.55f));
            var dpr = dg.GetComponent<ParticleSystemRenderer>();
            dpr.renderMode = ParticleSystemRenderMode.Billboard;   // a stretched particle at rest can vanish; a drop is round anyway
            dpr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // the spark texture is a thin line made to be stretched along the flight; a drop at rest needs a round dot (q151: drawn
            // with the spark texture as a billboard, the drops were 1-2 px dashes nobody could see)
            if (lib != null && lib.embers != null)
            {
                if (s_dropMat == null)
                {
                    s_dropMat = new Material(lib.embers) { name = "LR2 molten drop", hideFlags = HideFlags.HideAndDontSave };
                    s_dropMat.SetTexture("_MainTex", DropTexture());
                }
                dpr.sharedMaterial = s_dropMat;
            }
            UpdateCable(0f);
            All.Add(this);
        }

        private void OnDestroy() => All.Remove(this);

        private void UpdateCable(float dt)
        {
            _sway += dt * 40f;
            int n = _points.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = _rest[i];
                float u = Mathf.Clamp01((i - (n - 5)) / 4f);           // the last hand's width of the cable jumps with the arc
                if (u > 0f && _flash > 0.01f)
                    p += (_onFloor ? Vector3.up * 0.6f + _wallN * 0.3f : _wallN) * (u * u * _flash * 0.03f * (0.6f + 0.4f * Mathf.Sin(_sway + i)));
                _points[i] = p;
            }
            _line.SetPositions(_points);
            Vector3 end = _points[n - 1];
            if (_light != null) _light.transform.position = end + (_onFloor ? Vector3.up : _wallN) * 0.08f;
            if (_sparks != null) _sparks.transform.position = end;
            UpdateArcs();
        }

        /// <summary>The arcs: jagged lines from the bare end to the floor or the wall close by, a new shape every frame of the
        /// flash; the strongest now and then crawls up to a metre and a half along the wall.</summary>
        private void UpdateArcs()
        {
            bool on = _flash > 0.06f && s_arc != null;
            for (int a = 0; a < Arcs; a++)
            {
                var lr = _arcs[a];
                if (lr == null) continue;
                if (!on || (a > 0 && Draw() < 0.35f)) { if (lr.enabled) lr.enabled = false; continue; }
                Vector3 from = _points[_points.Length - 1];
                bool crawl = a == 0 && _strength > 1.05f && Draw() < 0.3f;
                float reach = crawl ? 0.9f + Draw() * 0.7f : 0.12f + Draw() * (a == 0 ? 0.5f : 0.3f);
                Vector3 to;
                if (crawl) to = _top + (from - _top) * (0.2f + Draw() * 0.4f) + _wallN * 0.01f;
                else
                {
                    Vector3 dir = new Vector3(Draw() - 0.5f, 0f, Draw() - 0.5f);
                    if (dir.sqrMagnitude < 0.01f) dir = _wallN;
                    dir = dir.normalized;
                    to = _onFloor ? from + dir * reach - _floorUp * 0.01f
                                  : from + Vector3.ProjectOnPlane(dir + Vector3.up * (Draw() - 0.5f), _wallN).normalized * reach - _wallN * 0.03f;
                    // onto the surface itself
                    Vector3 toward = _onFloor ? -_floorUp : -_wallN;
                    if (Physics.Raycast(to - toward * 0.15f, toward, out var hit, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) to = hit.point;
                }
                Vector3 span = to - from;
                Vector3 across = Vector3.Cross(span, _onFloor ? _floorUp : _wallN).normalized;
                Vector3 lift = _onFloor ? _floorUp : _wallN;
                float jag = span.magnitude * 0.16f;
                for (int i = 0; i < ArcPoints; i++)
                {
                    float u = i / (ArcPoints - 1f), keep = Mathf.Sin(u * Mathf.PI);
                    Vector3 p = from + span * u + (across * (Draw() - 0.5f) * 2f * jag + lift * Draw() * jag * 0.8f) * keep;
                    _arcPts[i] = p;
                }
                lr.SetPositions(_arcPts);
                float w = (a == 0 ? 0.018f : 0.01f) * (0.6f + 0.5f * _flash) * (crawl ? 1.3f : 1f);   // B351: a little wider
                lr.startWidth = w;
                lr.endWidth = w * 0.5f;
                if (!lr.enabled) lr.enabled = true;
            }
        }

        /// <summary>B351: a molten drop: a hot round core with a short glow round it.</summary>
        private static Texture2D DropTexture()
        {
            if (s_dropTex != null) return s_dropTex;
            const int n = 32;
            s_dropTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LR2 drop", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f, r2 = dx * dx + dy * dy;
                    float a = Mathf.Clamp01(Mathf.Clamp01(1.4f - r2 * 6f) + 0.35f * Mathf.Exp(-r2 * 7f) * (1f - Mathf.Sqrt(Mathf.Min(r2, 1f))));
                    byte b = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * n + x] = new Color32(b, b, b, b);
                }
            s_dropTex.SetPixels32(px);
            s_dropTex.Apply(false, true);
            return s_dropTex;
        }

        /// <summary>Across the arc: a hot white core with a blue glow either side.</summary>
        private static Texture2D ArcTexture()
        {
            const int h = 32;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LR2 arc", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                float a = Mathf.Clamp01(Mathf.Exp(-v * v * 26f) + 0.4f * Mathf.Exp(-v * v * 4f) * (1f - v));
                byte b = (byte)Mathf.RoundToInt(a * 255f);
                px[y * 2] = px[y * 2 + 1] = new Color32(255, 255, 255, b);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private void Update()
        {
            float dt = Time.deltaTime, now = Time.time;
            bool dead = _lamp == null;
            bool broken = !dead && _lamp.Broken;
            _cooldown -= dt;
            // a soldier who walks into the bare end sets it off
            if (_cooldown <= 0f && now >= _burstEnd)
            {
                if (LR2.Core.LR2Tweaks.On("CableAlive"))
                {
                    // 22: any living soldier sets it off, not only the player, and no longer his corpse
                    var all = LR2.Combat.Combatant.All;
                    for (int i = 0; i < all.Count; i++)
                    {
                        var c = all[i];
                        if (c == null || !c.IsAlive || (c.transform.position + Vector3.up * 0.3f - _end).sqrMagnitude >= 1.4f * 1.4f) continue;
                        StartBurst(1.4f); _cooldown = 2.5f;
                        LR2.Core.LR2Tweaks.Log("CableAlive", "set off by " + c.name);
                        break;
                    }
                }
                else
                {
                    var me = LR2.Combat.Combatant.FindLocalPlayer();
                    if (me != null && (me.transform.position + Vector3.up * 0.3f - _end).sqrMagnitude < 1.4f * 1.4f) { StartBurst(1.4f); _cooldown = 2.5f; }
                }
            }
            if (now >= _next && now >= _burstEnd)
            {
                StartBurst(broken ? 1.3f : 1f);
                // a shot-out lamp's cable lies bare against the metal and shorts every second or two
                _next = now + (broken ? 0.8f + Draw() * 2.2f : 3f + Draw() * 9f);
            }
            if (now < _burstEnd && now >= _flickAt && _flicksLeft > 0) Flick();
            if (now >= _dripAt)
            {
                // 12-19 (user: "open wires should also show falling particle of spark"): between the shorts the bare end keeps
                // spitting a spark or two that falls and bounces; a cable whose lamp was shot out spits faster
                _dripAt = now + (broken ? 0.05f + Draw() * 0.15f : 0.1f + Draw() * 0.35f);   // B351: more often
                Drip();
            }
            _flash = Mathf.MoveTowards(_flash, 0f, dt / 0.045f);
            if (_light != null)
            {
                bool on = _flash > 0.01f;
                if (_light.enabled != on) _light.enabled = on;
                if (on) _light.intensity = 26000f * _strength * _flash * _flash;
            }
            UpdateCable(dt);
        }

        /// <summary>One or two sparks off the bare end that drop to the floor, bounce and die. Only within 40 m of the camera.</summary>
        private void Drip()
        {
            if (_sparks == null) return;
            if (!LR2Math.NearestEye(_end, out Vector3 eye) || (eye - _end).sqrMagnitude > 1600f) return;
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = true };
            int n = Draw() < 0.3f ? 2 : 1;
            for (int i = 0; i < n; i++)
            {
                // a little off the end, mostly down: on the wall they fall about a metre, on the floor they hop
                Vector3 side = new Vector3(Draw() - 0.5f, 0f, Draw() - 0.5f) * 0.9f + _wallN * (0.15f + Draw() * 0.35f);
                ep.velocity = side + Vector3.up * (_onFloor ? 0.6f + Draw() * 1.1f : -0.2f + Draw() * 0.5f);
                ep.startLifetime = 0.5f + Draw() * 0.9f;
                ep.startSize = 0.02f + Draw() * 0.022f;
                _sparks.Emit(ep, 1);
            }
            // B351: now and then a molten drop lets go of the end and falls
            if (_drops != null && Draw() < 0.45f) Drop(ep, 1f);
        }

        /// <summary>B351: a molten drop off the bare end: it falls nearly straight, bounces once or twice and lies glowing.</summary>
        private void Drop(ParticleSystem.EmitParams ep, float push)
        {
            ep.position = _end + (_onFloor ? Vector3.up * 0.02f : _wallN * 0.02f);
            ep.applyShapeToPosition = true;
            ep.velocity = new Vector3(Draw() - 0.5f, 0f, Draw() - 0.5f) * (0.5f * push) + _wallN * (Draw() * 0.3f * push)
                          + Vector3.up * (_onFloor ? 0.4f + Draw() * 1.2f * push : -0.1f - Draw() * 0.3f);
            ep.startLifetime = 1.4f + Draw() * 1.6f;
            ep.startSize = 0.028f + Draw() * 0.03f;
            _drops.Emit(ep, 1);
        }

        private void StartBurst(float strength)
        {
            _strength = strength * (0.7f + Draw() * 0.5f);
            _flicksLeft = 1 + (int)(Draw() * 5f);
            _burstEnd = Time.time + 0.06f + Draw() * 0.5f;
            _flickAt = Time.time;
            _flickNo = 0;
            Shorts++;
        }

        private void Flick()
        {
            _flicksLeft--;
            _flickNo++;
            _flickAt = Time.time + 0.025f + Draw() * 0.11f;
            _flash = 0.6f + Draw() * 0.4f;
            Vector3 at = _end;
            float far = LR2Math.NearestEye(_end, out Vector3 eye) ? (eye - _end).magnitude : 999f;
            // B351: the sparks only within 60 m of the camera (a short far away is the flash alone), all of them up to 25 m and down
            // to a third at 60 m, where each is a pixel or two; the molten drops only within 40 m, as the drips between shorts
            if (_sparks != null && far < 60f)
            {
                float share = Mathf.Lerp(1f, 0.33f, Mathf.InverseLerp(25f, 60f, far));
                var ep = new ParticleSystem.EmitParams { applyShapeToPosition = true };
                // B351: two to three times the sparks, larger; most fly out and down and fall off (they went mostly up before)
                int n = (int)((16f + Draw() * 44f * _strength) * share);
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = new Vector3(Draw() - 0.5f, Draw() * 1.1f - 0.6f, Draw() - 0.5f).normalized * (1.2f + Draw() * 4.6f);
                    ep.velocity = v + (_onFloor ? Vector3.zero : _wallN * 0.6f);
                    ep.startLifetime = 0.35f + Draw() * 1.1f;
                    ep.startSize = 0.02f + Draw() * 0.03f;
                    _sparks.Emit(ep, 1);
                }
                if (_drops != null && far < 40f)
                    for (int i = 3 + (int)(Draw() * 6f * _strength); i > 0; i--) Drop(ep, 1.6f);
            }
            var zaps = Zaps();
            if (zaps != null)
            {
                var clip = zaps[(int)(Draw() * zaps.Length) % zaps.Length];
                // B351: was up to 0.9 on every flick; now at most 0.4, the later flicks of the same short quieter, gone by 18 m
                float vol = Mathf.Clamp01(0.22f + 0.13f * _strength * _flash) * (_flickNo <= 1 ? 1f : 0.6f);
                LR2Audio.PlayClip(clip, at, vol, 0.9f + Draw() * 0.25f, 0.9f, 18f, 1f, AudioCategory.Sfx, 90);
            }
            // the lamp beside it drops for the instant of the short
            if (_lamp != null) _lamp.Dip(0.12f);
        }

        /// <summary>The crack of an arc: a train of sharp clicks in hiss, with the 100 Hz buzz of the mains under it. Four takes.</summary>
        private static AudioClip[] Zaps()
        {
            if (s_zaps != null) return s_zaps;
            const int sr = 44100;
            s_zaps = new AudioClip[4];
            for (int k = 0; k < s_zaps.Length; k++)
            {
                var rng = new System.Random(7700 + k);
                float dur = 0.18f + 0.1f * k;
                int n = (int)(sr * dur);
                var d = new float[n];
                float hp = 0f, lp = 0f, prev = 0f, env = 0f;
                float nextClick = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)sr;
                    float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                    hp = 0.86f * (hp + w - prev); prev = w;              // hiss above 1 kHz
                    if (t >= nextClick) { env = 0.7f + (float)rng.NextDouble() * 0.3f; nextClick = t + 0.002f + (float)rng.NextDouble() * 0.022f; }
                    env *= 0.9965f;
                    lp += 0.35f * (w - lp);
                    float buzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 100f * t)) * 0.18f + Mathf.Sin(2f * Mathf.PI * 300f * t) * 0.08f;
                    float shape = Mathf.Clamp01(t / 0.002f) * Mathf.Clamp01((dur - t) / 0.04f);
                    // B351: softer (was driven into tanh at 1.3 and scaled 0.9: a hard, clipped crack)
                    d[i] = Mathf.Clamp((float)System.Math.Tanh((hp * env * 1.1f + lp * env * 0.45f + buzz * (0.3f + 0.8f * env)) * 0.9f) * shape * 0.6f, -0.9f, 0.9f);
                }
                s_zaps[k] = AudioClip.Create("LR2_ArcZap" + k, n, 1, sr, false);
                s_zaps[k].SetData(d, 0);
            }
            return s_zaps;
        }
    }
}
