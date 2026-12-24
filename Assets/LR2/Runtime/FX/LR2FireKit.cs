using System.Collections.Generic;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-23 (owner: "Have some realistic pile of fire"): flames, black smoke, embers and sparks for the burning rubble (<see cref="LR2BlastSite"/>),
    /// the burning barrels (<see cref="FireHazard"/>) and burning clothes (<see cref="LR2BurnFx"/>).
    /// <para>What made the old fires look unreal: 40 small cards that all show the same soft picture, no hot core and no soot, no pulse, no lean in
    /// the wind, smoke that has nothing to do with the flame. Now one card is a whole flame out of an own simulation of burning gas (fuel, heat,
    /// soot, lift, cooling with the fourth power of the heat; after Nguyen, Fedkiw and Jensen 2002), 64 pictures long. It breathes as real fires do
    /// (1.5 / root of the width, times a second; Cetegen and Ahmed 1993), tears off at the top, and the colour follows the heat.</para>
    /// <para>A still mesh holds all cards of a fire. The shaders move them from the match time and the wind alone (LR2_SiteFire.hlsl): no particle
    /// system, no work on the processor, and a replay or a killcam shows the same flames at the same moment.</para>
    /// Off with <c>-lr2NoNewFire</c>; scripted runs keep the old fires and the old damage of fire unless <c>-lr2NewFire</c>, <c>-lr2BlastSite</c>,
    /// <c>-lr2BurnView</c> or <c>-lr2Look</c> is given.
    /// </summary>
    public static class LR2FireKit
    {
        /// <summary>This PC can draw it and nobody forbade it. Enough for a blast site: whether the match has one is decided by LR2SiteGate.</summary>
        public static bool Allowed => s_allowed ??= !LR2RunFlags.HasFlag("-lr2NoNewFire") && !Application.isMobilePlatform && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        private static bool? s_allowed;
        /// <summary>The fires that were there before (barrels) burn the new way too.</summary>
        public static bool Enabled => SmallHeat && (s_enabled ??= Allowed && LR2WeaponFxSettings.Enabled);
        private static bool? s_enabled;
        /// <summary>The rule of the match, also where nothing is drawn: a fire takes the few points of <see cref="LR2Burning"/>. A server without a
        /// player follows it as its guests do. The matches of an experiment session keep the old 14 a second, so that all its data has one rule.</summary>
        public static bool SmallHeat => !LR2.Game.ExperimentSessionRunner.IsSessionActive && (s_smallHeat ??= !LR2RunFlags.HasFlag("-lr2NoNewFire")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2NewFire") || LR2RunFlags.HasFlag("-lr2BlastSite") || LR2RunFlags.HasFlag("-lr2BurnView") || LR2RunFlags.HasFlag("-lr2Look")));
        private static bool? s_smallHeat;

        // ---------------------------------------------------------------- the pictures (numbers printed by the packer, scratchpad fire1/sim)
        /// <summary>The card of the tall fire is this wide and high in the simulation, and its flames stand this high on average.</summary>
        public const float BigWide = 1.8f, BigHigh = 3.6f, BigShown = 2.0f;
        public const float LowWide = 1.6f, LowHigh = 0.8f, LowShown = 0.42f;
        private static readonly Vector4 s_moves = new Vector4(0.035f, 0.070f, 0.015f, 0.060f);      // tall x y, low x y: see LR2_SiteFlames

        public static Material Flames { get; private set; }
        public static Material Smoke { get; private set; }
        public static Material Sparks { get; private set; }
        public static Material Embers { get; private set; }
        internal static Texture2D LowPicture { get; private set; }

        private static readonly int s_time = Shader.PropertyToID("_LR2FireTime"), s_drift = Shader.PropertyToID("_LR2FireDrift"), s_windId = Shader.PropertyToID("_LR2FireWind"), s_lean = Shader.PropertyToID("_LR2FireLean"),
            s_wetId = Shader.PropertyToID("_LR2FireWet");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = s_allowed = s_smallHeat = null;
            Flames = Smoke = Sparks = Embers = null;
            LowPicture = null;
            s_frame = -1;
            s_last = -1f;
            s_noise = null;
            s_weather = null;
            s_live = Vector3.zero;
            s_liveAt = float.NaN;
            s_kept = s_oldest = 0;
            Hold = null;
            Soak = Vector3.zero;
        }

        /// <summary>The materials, made once. False: a shader or a picture is missing, then the old fires stay.</summary>
        public static bool Ready()
        {
            if (Flames != null) return true;
            if (!Allowed) return false;
            Shader f = Shader.Find("LR2/SiteFlames"), s = Shader.Find("LR2/SiteSmoke"), k = Shader.Find("LR2/SiteSparks"), e = Shader.Find("LR2/SiteEmbers");
            Texture2D big = Picture("big"), bigMove = Picture("big_motion"), low = Picture("low"), lowMove = Picture("low_motion"), puff = Picture("puff");
            if (f == null || s == null || k == null || e == null || big == null || low == null || puff == null || bigMove == null || lowMove == null)
            {
                Debug.LogWarning("[LR2] Fire: a shader or a picture is missing, the old fires stay");
                s_enabled = s_allowed = false;
                return false;
            }
            LowPicture = low;
            Material New(Shader sh, string name) => new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
            var flames = New(f, "LR2 flames");
            flames.SetTexture("_BigTex", big);
            flames.SetTexture("_BigMove", bigMove);
            flames.SetTexture("_LowTex", low);
            flames.SetTexture("_LowMove", lowMove);
            flames.SetVector("_Moves", s_moves);
            flames.SetFloat("_Light", LR2RunFlags.Number("-lr2FlameLight", 1f));
            Smoke = New(s, "LR2 fire smoke");
            Smoke.SetTexture("_PuffTex", puff);
            Sparks = New(k, "LR2 sparks");
            Embers = New(e, "LR2 embers");
            Flames = flames;
            LR2ParticleLightSync.Ensure();
            return true;
        }

        private static Texture2D Picture(string name) => Resources.Load<Texture2D>("LR2/Site/T_LR2_Fire_" + name);

        // ---------------------------------------------------------------- the time and the wind, once a frame
        private const int Steps = 16;
        private const float Step = 0.9f;
        private static readonly Vector4[] s_carried = new Vector4[Steps];
        private static readonly Vector3[] s_history = new Vector3[96];    // time, carried x, carried z
        private static int s_frame = -1, s_head;
        private static float s_last = -1f;
        private static Vector2 s_sum, s_wind;

        /// <summary>Seconds of the match as the picture shows them: in a replay and in the killcam the moment that is shown.</summary>
        public static float Now { get; private set; }
        /// <summary>Seconds this frame moved on, 0 when the time stands still or jumped.</summary>
        public static float Delta { get; private set; }
        /// <summary>Wind in m/s (x, z), slowly changing. The same for every fire.</summary>
        public static Vector2 WindNow => s_wind;
        public static float Rain { get; private set; }

        /// <summary>Everyone who shows fire calls this in its update; the first call of a frame does the work.</summary>
        public static void Tick()
        {
            if (s_frame == Time.frameCount) return;
            s_frame = Time.frameCount;
            Now = Clock(out float live);
            var w = WeatherSystem.Instance;
            Vector3 way = w != null && w.windZone != null ? w.windZone.transform.forward : new Vector3(0.8f, 0f, 0.6f);
            way.y = 0f;
            way = way.sqrMagnitude > 1e-4f ? way.normalized : Vector3.right;
            float speed = 0.18f + 2.35f * WeatherSystem.Wind;
            Rain = w != null ? w.EffectiveRain : 0f;
            Soaking(w, live);
            Shader.SetGlobalVector(s_wetId, new Vector4(Soak.x, Soak.y, Soak.z, 0f));
            Vector2 now = WindAt(Now, way, speed);
            float dt = Now - s_last;
            bool jump = s_last < 0f || dt < -0.001f || dt > 0.6f;
            Delta = jump ? 0f : Mathf.Max(0f, dt);
            if (jump)
            {
                // as if this wind had always blown and turned: after a seek in a replay the smoke bends about as it did live
                s_wind = now;
                s_sum = Vector2.zero;
                s_head = 0;
                Vector2 before = Vector2.zero;
                for (int i = s_history.Length - 1; i >= 0; i--)
                {
                    float age = (s_history.Length - 1 - i) * 0.16f;
                    s_history[i] = new Vector3(Now - age, before.x, before.y);
                    before -= WindAt(Now - age - 0.08f, way, speed) * 0.16f;
                }
                s_last = Now;
            }
            else if (dt > 0f)
            {
                s_wind = Vector2.Lerp(s_wind, now, 1f - Mathf.Exp(-dt / 1.6f));
                s_sum += s_wind * dt;
                s_last = Now;
                int newest = (s_head + s_history.Length - 1) % s_history.Length;
                if (Now - s_history[newest].x >= 0.16f)
                {
                    s_history[s_head] = new Vector3(Now, s_sum.x, s_sum.y);
                    s_head = (s_head + 1) % s_history.Length;
                }
            }
            // how far the wind has carried what left k steps ago
            int at = (s_head + s_history.Length - 1) % s_history.Length, seen = 0;
            Vector3 young = new Vector3(Now, s_sum.x, s_sum.y), old = s_history[at];
            for (int k = 0; k < Steps; k++)
            {
                float t = Now - k * Step;
                while (old.x > t && seen < s_history.Length - 1)
                {
                    young = old;
                    at = (at + s_history.Length - 1) % s_history.Length;
                    old = s_history[at];
                    seen++;
                }
                float u = young.x - old.x > 1e-4f ? Mathf.Clamp01((t - old.x) / (young.x - old.x)) : 1f;
                s_carried[k] = new Vector4(s_sum.x - Mathf.Lerp(old.y, young.y, u), 0f, s_sum.y - Mathf.Lerp(old.z, young.z, u), 0f);
            }
            Vector2 dir = s_wind.sqrMagnitude > 1e-4f ? s_wind.normalized : Vector2.right;
            Shader.SetGlobalVector(s_time, new Vector4(Mathf.Repeat(Now, 1024f), Rain, s_wind.magnitude, WeatherSystem.Night));
            Shader.SetGlobalVector(s_windId, new Vector4(way.x, 0f, way.z, 0f));
            Shader.SetGlobalVector(s_lean, new Vector4(dir.x, 0f, dir.y, 0f));
            Shader.SetGlobalVectorArray(s_drift, s_carried);
        }

        /// <summary>The wind at a moment: the strength of now, swinging slowly about <paramref name="way"/> (under 10 degrees a second).</summary>
        private static Vector2 WindAt(float t, Vector3 way, float speed)
        {
            float yaw = ((Noise(t * 0.035f, 411) - 0.5f) * 70f + (Noise(t * 0.12f, 733) - 0.5f) * 24f) * Mathf.Deg2Rad;
            float cy = Mathf.Cos(yaw), sy = Mathf.Sin(yaw);
            return new Vector2(way.x * cy - way.z * sy, way.x * sy + way.z * cy) * speed;
        }

        // ---------------------------------------------------------------- rain on the fires (owner 12-24: "Make the fires change when it starts raining")
        /// <summary>What the rain has done to the fires at the moment shown, each 0 to 1: x = flames beaten down, y = embers dimmed, z = steam.
        /// It follows the rain slowly, so it is not the rain of this frame. A fire under a roof does not take it (the shaders and LR2FireShow).</summary>
        public static Vector3 Soak { get; private set; }
        /// <summary>For pictures: this state instead of the one the weather has made.</summary>
        internal static Vector3? Hold;
        private const int Kept = 160;
        private const float KeepEvery = 0.5f;
        private static readonly Vector4[] s_past = new Vector4[Kept];     // state x, y, z and its time
        private static int s_kept, s_oldest;
        private static WeatherSystem s_weather;
        private static Vector3 s_live;
        private static float s_liveAt = float.NaN;

        /// <summary>The state after so many seconds more of this rain. Flames take about 20 s of hard rain to be beaten down and up to 45 s to come
        /// back, embers are back sooner, steam comes with the first drops and stays longest.</summary>
        internal static Vector3 After(Vector3 s, float rain, float seconds)
        {
            float to = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.8f, rain)), steam = Mathf.Min(1f, to * 1.3f);
            s.x = Mathf.MoveTowards(s.x, to, seconds / (to > s.x ? 23f : 45f));
            s.y = Mathf.MoveTowards(s.y, to, seconds / (to > s.y ? 16f : 20f));
            s.z = Mathf.MoveTowards(s.z, steam, seconds / (steam > s.z ? 3f : 55f));
            return s;
        }

        /// <summary>A replay has reckoned the state from the rain of its log (after a seek).</summary>
        internal static void SoakFrom(Vector3 state)
        {
            s_weather = WeatherSystem.Instance;
            s_live = state;
            s_liveAt = float.NaN;
            s_kept = s_oldest = 0;
        }

        /// <param name="live">The clock of the match also while the killcam shows an earlier moment.</param>
        private static void Soaking(WeatherSystem w, float live)
        {
            if (w != s_weather)
            {
                // a new map, or somebody who joins: as if the rain of now had fallen for long
                s_weather = w;
                s_live = After(Vector3.zero, Rain, 1000f);
                s_liveAt = float.NaN;
                s_kept = s_oldest = 0;
            }
            if (float.IsNaN(s_liveAt)) s_liveAt = live;
            float dt = live - s_liveAt;
            if (dt < -1f)
            {
                // the clock was set back (the match begins, another one begins): what burns stays as wet as it was
                s_liveAt = live;
                s_kept = s_oldest = 0;
            }
            else if (dt > 0f)
            {
                s_live = After(s_live, Rain, Mathf.Min(dt, 120f));
                s_liveAt = live;
                if (s_kept == 0 || live - s_past[(s_oldest + s_kept - 1) % Kept].w >= KeepEvery)
                {
                    s_past[(s_oldest + s_kept) % Kept] = new Vector4(s_live.x, s_live.y, s_live.z, live);
                    if (s_kept < Kept) s_kept++;
                    else s_oldest = (s_oldest + 1) % Kept;
                }
            }
            Vector3 shown = s_live;
            // the killcam: what was then
            if (Now < s_liveAt - 0.3f)
                for (int i = s_kept - 1; i >= 0; i--)
                {
                    Vector4 p = s_past[(s_oldest + i) % Kept];
                    shown = p;
                    if (p.w <= Now) break;
                }
            Soak = Hold ?? shown;
        }

        /// <summary>No open sky over this place. A roof that has fallen is no roof any more, so it is asked again now and then.</summary>
        internal static bool Roofed(Vector3 at) => Physics.Raycast(at, Vector3.up, 40f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        private static float Clock(out float live)
        {
            var replay = TelemetryMatchReplayer.Instance;
            if (TelemetryMatchReplayer.IsPlaying && replay != null) return live = replay.ClipStartT + replay.ClipElapsed;
            var log = ExperimentTelemetryRecorder.Instance;
            double now = log != null ? log.MatchNow : -1.0;
            float t = now >= 0.0 ? (float)now : Time.timeSinceLevelLoad;
            live = t;
            if (KillcamDirector.IsPlaying && KillcamDirector.Instance.DebugSampleTime > 0f) t -= Mathf.Max(0f, Time.time - KillcamDirector.Instance.DebugSampleTime);
            return t;
        }

        // ---------------------------------------------------------------- numbers from a place in time, the same in every run
        internal static float Rnd(int seed, int a, int b = 0)
        {
            uint q = unchecked((uint)(seed * 73856093) ^ (uint)(a * 19349663) ^ (uint)(b * 83492791));
            q = unchecked((q ^ (q >> 13)) * 1274126177u);
            q ^= q >> 16;
            q = unchecked(q * 2246822519u);
            q ^= q >> 13;
            return (q & 0xffffff) / 16777215f;
        }
        internal static float Noise(float t, int seed)
        {
            int i = Mathf.FloorToInt(t);
            float f = t - i;
            return Mathf.Lerp(Rnd(seed, i), Rnd(seed, i + 1), f * f * (3f - 2f * f));
        }

        /// <summary>Light of a fire at a moment, about 1: slow and uneven, never a strobe. Its size sets the beat (a fire of 0.8 m breathes 1.7
        /// times a second).</summary>
        internal static float Flicker(float t, float wide, int seed)
        {
            float beat = 1.5f / Mathf.Sqrt(Mathf.Max(0.15f, wide));
            return 0.66f + 0.30f * Noise(t * 0.55f, seed) + 0.26f * Noise(t * beat, seed + 7) + 0.12f * Noise(t * beat * 2.7f, seed + 13);
        }

        /// <summary>When the last pop was and which one (a bubble of resin or a sealed can): on average one in 4.5 s.</summary>
        internal static bool LastPop(float t, int seed, out float age, out int which)
        {
            const float every = 3.1f;
            int slot = Mathf.FloorToInt(t / every);
            for (int q = slot; q >= slot - 1; q--)
            {
                float at = (q + 0.9f * Rnd(seed, q, 31)) * every;
                if (Rnd(seed, q, 29) > 0.68f || at > t) continue;
                age = t - at;
                which = q;
                return true;
            }
            age = -1f;
            which = 0;
            return false;
        }

        // ---------------------------------------------------------------- cards
        /// <summary>Corners of cards for one of the three shaders. Every card is a place and three lists of four numbers.</summary>
        internal sealed class Cards
        {
            private readonly List<Vector3> _at = new List<Vector3>();
            private readonly List<Vector4> _a = new List<Vector4>(), _b = new List<Vector4>(), _c = new List<Vector4>(), _d = new List<Vector4>();
            private readonly List<int> _i = new List<int>();
            public int Count => _at.Count / 4;

            private void Add(Vector3 at, bool fromFoot, float z, float w, Vector4 b, Vector4 c, Vector4 d)
            {
                int o = _at.Count;
                for (int k = 0; k < 4; k++)
                {
                    float x = (k & 1) == 0 ? -1f : 1f, y = (k & 2) == 0 ? (fromFoot ? 0f : -1f) : 1f;
                    _at.Add(at);
                    _a.Add(new Vector4(x, y, z, w));
                    _b.Add(b);
                    _c.Add(c);
                    _d.Add(d);
                }
                _i.Add(o); _i.Add(o + 1); _i.Add(o + 3);
                _i.Add(o); _i.Add(o + 3); _i.Add(o + 2);
            }

            /// <param name="kind">0 low flames in a row, 1 tall fire, 2 burning fuel, 3 clothes.</param>
            /// <param name="fire">Which fire of its object it is (the roof over it, up to 15).</param>
            /// <param name="goes">A low flame: the rain it goes out at (<see cref="Soak"/>.x).</param>
            /// <param name="stays">A low flame of a fire that hurts: it never goes out, so the danger is seen.</param>
            public void Flame(Vector3 at, float seed, int kind, float wide, float high, float picture, float strength, Vector2 along, int bone = 0, float wind = 1f, int fire = 0, float goes = 2f, bool stays = false) =>
                Add(at, true, seed, kind, new Vector4(wide, high, picture, strength), new Vector4(along.x, along.y, bone, wind), new Vector4(fire, stays ? 1f : 0f, goes, 0f));

            /// <summary>A whole stream of smoke: <paramref name="puffs"/> cards, the oldest first.</summary>
            /// <param name="kind">0 the column of a fire, 1 clothes, 2 steam in the rain.</param>
            public void Stream(Vector3 at, int puffs, float radius, float life, float speed, float dense, float seed, int kind, int bone = 0, float lamp = 0.6f, int fire = 0)
            {
                for (int k = 0; k < puffs; k++) Add(at, false, k, puffs, new Vector4(radius, life, speed, dense), new Vector4(seed, kind, bone, lamp), new Vector4(fire, 0f, 0f, 0f));
            }

            /// <param name="kind">0 embers that rise, 1 sparks of a pop, 2 of clothes.</param>
            public void Spark(Vector3 at, float seed, int kind, float place, float life, float speed, float wide, int bone = 0, float strength = 1f, int fire = 0) =>
                Add(at, false, seed, kind, new Vector4(place, life, speed, wide), new Vector4(bone, strength, 0f, 0f), new Vector4(fire, 0f, 0f, 0f));

            /// <summary>For the picture run: how high the flames stand now, as a share of dry (the sums of LR2_SiteFlames without its flicker).</summary>
            internal void Heights(Vector4[] roof, float soak, out float tall, out float low, out int outs, out int lows)
            {
                float t = 0f, tAll = 0f, l = 0f, lAll = 0f;
                outs = lows = 0;
                for (int i = 0; i < _a.Count; i += 4)
                {
                    float kind = _a[i].w, high = _b[i].y * _b[i].w, x = soak * (1f - roof[(int)_d[i].x].x), wet = x * x * (3f - 2f * x);
                    if (kind < 0.5f)
                    {
                        float alive = _d[i].y > 0.5f ? 1f : Mathf.Clamp01((_d[i].z - x) / 0.14f + 0.5f);
                        lows++;
                        if (alive < 0.05f) outs++;
                        l += high * alive * (1f - 0.45f * wet);
                        lAll += high;
                    }
                    else
                    {
                        t += high * (1f - (kind > 1.5f ? 0.46f : 0.52f) * wet);
                        tAll += high;
                    }
                }
                tall = tAll > 0f ? t / tAll : 1f;
                low = lAll > 0f ? l / lAll : 1f;
            }

            public Mesh Mesh(string name, Bounds bounds)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                m.SetVertices(_at);
                m.SetUVs(0, _a);
                m.SetUVs(1, _b);
                m.SetUVs(2, _c);
                m.SetUVs(3, _d);
                m.SetTriangles(_i, 0, false);
                m.bounds = bounds;
                m.UploadMeshData(true);
                return m;
            }
        }

        internal static MeshRenderer Show(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            r.allowOcclusionWhenDynamic = true;
            return r;
        }

        private static System.Random s_noise;
        /// <summary>For sounds only: never the game's own random numbers.</summary>
        internal static float Any(float a, float b) => a + (b - a) * (float)(s_noise ??= new System.Random(1223)).NextDouble();
    }
}
