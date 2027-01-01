using UnityEngine;
using LR2.Core;

namespace LR2.FX
{
    /// <summary>
    /// 12-31 (owner 12-30: "Blood mist needs to be more vidible, when players are hit/shot"): the blood a round throws. Until now each of the
    /// two bursts of a hit had between no and 17 puffs by chance: <see cref="MoreOf"/> read the least count of a burst that is one number,
    /// and Unity gives 0 there. Here every puff is given out by hand, so every hit has the whole cloud, all in the first frame: a small
    /// dense dark core, a wide thin mist out of the far side that stands round the man like a dark halo when he is shot from the front,
    /// and drops that fly and fall. It is seen by its size, its dark core and its time (most of a second), not by being bright.
    /// One object for each hit, with the light of its place. <c>-lr2OldPlume</c>: the bursts of before.
    /// </summary>
    public static partial class LR2HitFx
    {
        internal const float PlumeLife = 2.0f;

        private sealed class PlumeParts : MonoBehaviour
        {
            [System.NonSerialized] public ParticleSystem core, mist, drops;
            [System.NonSerialized] public ParticleSystemRenderer[] renderers;
            [System.NonSerialized] public float air = 1f;

            public void Bind()
            {
                if (renderers != null) return;
                mist = transform.GetChild(0).GetComponent<ParticleSystem>();
                core = transform.GetChild(1).GetComponent<ParticleSystem>();
                drops = transform.GetChild(2).GetComponent<ParticleSystem>();
                renderers = GetComponentsInChildren<ParticleSystemRenderer>(true);
            }
        }

        // an own sequence: play code shares UnityEngine.Random
        private static class Dice
        {
            private static readonly System.Random s_r = new System.Random(20261230);
            public static float value => (float)s_r.NextDouble();
            public static float Range(float a, float b) => a + (b - a) * value;
            public static Vector3 insideUnitSphere
            {
                get
                {
                    while (true)
                    {
                        var v = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));
                        if (v.sqrMagnitude <= 1f) return v;
                    }
                }
            }
        }

        private static GameObject s_plume;
        // 01-01, seen in a running match: with the colours of before (made for the thin puff) three rounds closed to a still, nearly black
        // curtain behind the man. Fine mist gives more light back than a pool, and it is less pure a red
        private static readonly Color AirLight = new Color(0.56f, 0.095f, 0.090f), AirDeep = new Color(0.44f, 0.060f, 0.060f),
            ClotLight = new Color(0.45f, 0.045f, 0.045f), ClotDeep = new Color(0.24f, 0.018f, 0.022f);
        private static Vector3 s_lastAt;
        private static float s_lastTime = -9f, s_thick;
        private static float s_thin = 1f;       // rounds in quick succession: each cloud thinner, they lie over each other
        private static Material s_mistMat, s_coreMat;
        private static Texture2D s_mistTex;
        private static ParticleSystem.EmitParams s_p;
        private const float MistGravity = 0.16f, MistDrag = 5.5f, CoreGravity = 0.5f, CoreDrag = 5.0f;
        private static float s_hang = 1f, s_keep = 1f;      // how long a puff stays in the air of this place, and what share of the puffs there is

        /// <summary>Drops fly longer where they fall slowly: 1 on Earth, 1.6 on Mars, 2.4 on the moon.</summary>
        internal static float DropTime => LR2World.IsEarthDefault ? 1f : Mathf.Clamp(1f / Mathf.Sqrt(Mathf.Max(0.05f, LR2World.GravityScale)), 1f, 2.4f);

        /// <summary>Mist is held up by air. In Mars' thin air it is gone in half the time; in vacuum there is no cloud: for a fifth of a second
        /// the spray flies apart and falls with the drops. Inside a dome or a room with air it is as on Earth.</summary>
        private static void AirOf(PlumeParts p, Vector3 at)
        {
            float air = LR2World.IsEarthDefault ? 1f : Mathf.Clamp01(LR2.World.LR2AirVolume.AirAt(at));
            bool none = air < 0.005f;
            float held = Mathf.Clamp01(air * 2f);
            s_hang = none ? 0.22f : Mathf.Lerp(0.5f, 1f, held);
            s_keep = none ? 0.55f : 1f;
            if (p.air == air) return;
            p.air = air;
            float drag = none ? 0f : Mathf.Lerp(0.45f, 1f, held);
            Hold(p.mist, Mathf.Lerp(1f, MistGravity, held), MistDrag * drag);
            Hold(p.core, Mathf.Lerp(1f, CoreGravity, held), CoreDrag * drag);
        }

        private static void Hold(ParticleSystem ps, float gravity, float drag)
        {
            var main = ps.main;
            main.gravityModifier = gravity;
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = drag > 0f;
            lv.drag = drag;
        }

        internal static bool Plumes => Enabled && OwnBlood && LR2RealFx.Plume && LR2FxLibrary.Instance != null && LR2FxLibrary.Instance.smokeLit != null;

        /// <summary>Larger in measure when far: 1.15 to 4 m, 1.7 at 12 m, 2.35 from 40 m.</summary>
        private static float PlumeSize(float far) => 1.15f + 0.55f * Mathf.InverseLerp(4f, 12f, far) + 0.65f * Mathf.InverseLerp(12f, 40f, far);

        /// <summary>A round goes through a man: <paramref name="way"/> is its way. <paramref name="entry"/> off: only what leaves on the far side.</summary>
        internal static void PlumeHit(Vector3 at, Vector3 way, bool head, bool entry = true)
        {
            float far = LR2ParticleLightSync.HasView ? Vector3.Distance(LR2ParticleLightSync.ViewNear(at), at) : 5f;
            float size = PlumeSize(far) * (head ? 1.12f : 1f);
            // a wall close behind him: the cloud stays before it
            float room = Physics.Raycast(at, way, out var wall, 1.3f * size, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? Mathf.Max(0.2f, wall.distance - 0.12f) : 1.3f * size;
            var p = TakePlume(at);
            if (p == null) return;
            Vector3 side = Vector3.Cross(way, Vector3.up);
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            Vector3 up = Vector3.Cross(side, way);
            Crowd(at);
            if (entry)
            {
                // the near side is what the shooter sees first: it bursts past the man's outline and is gone in a third of a second
                for (int i = 0; i < 12; i++)
                    Puff(p.mist, at - way * Dice.Range(0.06f, 0.2f) + Disc(side, up, 0.12f) * size, (Disc(side, up, 1f) * 1.5f - way * 0.6f + Vector3.up * 0.25f) * Dice.Range(1.2f, 3.4f),
                        Dice.Range(0.20f, 0.36f) * size, Dice.Range(0.32f, 0.58f), AirLight, AirDeep, 0.52f);
                for (int i = 0; i < 7; i++)
                    Puff(p.core, at - way * Dice.Range(0.03f, 0.10f) + Disc(side, up, 0.06f) * size, (Disc(side, up, 1f) * 1.4f - way * 0.6f) * Dice.Range(0.8f, 2.6f),
                        Dice.Range(0.11f, 0.22f) * size, Dice.Range(0.22f, 0.40f), ClotLight, ClotDeep, 0.85f);
                Drops(p.drops, at - way * 0.06f, -way, 40, 1.4f, 5.5f, 1.2f, size);
            }
            for (int i = 0; i < 22; i++)
            {
                float along = (i + Dice.value) / 22f;
                Vector3 off = Disc(side, up, Mathf.Lerp(0.20f, 0.44f, along)) * size;
                Puff(p.mist, at + way * Mathf.Min(room, Mathf.Lerp(0.26f, 0.80f, along) * size) + off + Vector3.up * (0.06f * size),
                    way * Dice.Range(1.0f, 4.0f) + off * Dice.Range(3.5f, 7.5f) + Vector3.up * Dice.Range(0.2f, 1.3f),
                    Dice.Range(0.30f, 0.58f) * size, Dice.Range(0.70f, 1.25f), AirLight, AirDeep, 0.50f);
            }
            for (int i = 0; i < 16; i++)
            {
                float along = (i + Dice.value) / 16f;
                Vector3 off = Disc(side, up, Mathf.Lerp(0.12f, 0.34f, along)) * size;
                Puff(p.core, at + way * Mathf.Min(room, Mathf.Lerp(0.24f, 0.62f, along) * size) + off, way * Dice.Range(1.2f, 5.0f) + off * Dice.Range(4f, 10f) + Vector3.up * Dice.Range(0f, 1.2f),
                    Dice.Range(0.14f, 0.30f) * size, Dice.Range(0.38f, 0.70f), ClotLight, ClotDeep, 0.85f);
            }
            Drops(p.drops, at + way * Mathf.Min(room, 0.28f), way, 90, 1.5f, 7.5f, 0.95f, size);
        }

        /// <summary>A beat of the heart out of a torn limb; 1 is a strong one, the tear itself 1.6.</summary>
        internal static void PlumeStump(Vector3 at, Vector3 outward, float strength)
        {
            float far = LR2ParticleLightSync.HasView ? Vector3.Distance(LR2ParticleLightSync.ViewNear(at), at) : 5f;
            float size = PlumeSize(far) * Mathf.Lerp(0.75f, 1.1f, Mathf.InverseLerp(0.3f, 1.6f, strength));
            var p = TakePlume(at);
            if (p == null) return;
            s_thin = 1f;
            bool tear = strength > 1.3f;
            int mist = tear ? 38 : Mathf.RoundToInt(6f + 8f * strength), core = tear ? 34 : Mathf.RoundToInt(8f + 10f * strength);
            for (int i = 0; i < mist; i++)
            {
                Vector3 off = Dice.insideUnitSphere * (tear ? 0.5f : 0.2f) * size;
                Puff(p.mist, at + outward * Dice.Range(0.05f, tear ? 0.6f : 0.35f) * size + off, outward * Dice.Range(0.8f, 4.0f) + off * (tear ? 5f : 3f) + Vector3.up * Dice.Range(0f, 0.9f),
                    Dice.Range(0.26f, 0.50f) * size, Dice.Range(0.65f, tear ? 1.3f : 1.05f), AirLight, AirDeep, tear ? 0.42f : 0.46f);
            }
            for (int i = 0; i < core; i++)
            {
                Vector3 off = Dice.insideUnitSphere * (tear ? 0.28f : 0.10f) * size;
                Puff(p.core, at + outward * Dice.Range(0.02f, 0.4f) * size + off, outward * Dice.Range(1.2f, tear ? 5.5f : 6f) + off * 6f + Vector3.up * Dice.Range(0f, 0.9f),
                    Dice.Range(0.12f, 0.28f) * size, Dice.Range(0.35f, 0.7f), ClotLight, ClotDeep, 0.85f);
            }
            Drops(p.drops, at, (outward + Vector3.up * 0.25f).normalized, tear ? 220 : Mathf.RoundToInt(20f + 50f * strength), 0.8f, tear ? 6.5f : 4f, 0.7f, size);
        }

        private static void Crowd(Vector3 at)
        {
            s_thick *= Mathf.Exp(-(Time.time - s_lastTime) / 0.45f);
            if ((at - s_lastAt).sqrMagnitude > 2f) s_thick = 0f;
            s_thin = 1f / (1f + 0.4f * s_thick);
            s_thick += 1f;
            s_lastAt = at;
            s_lastTime = Time.time;
        }

        private static Vector3 Disc(Vector3 side, Vector3 up, float radius)
        {
            float a = Dice.Range(0f, 6.2832f), r = radius * Mathf.Sqrt(Dice.value);
            return side * (Mathf.Cos(a) * r) + up * (Mathf.Sin(a) * r);
        }

        private static void Puff(ParticleSystem ps, Vector3 at, Vector3 velocity, float size, float life, Color a, Color b, float alpha)
        {
            if (s_keep < 1f && Dice.value > s_keep) return;
            s_p.position = at;
            s_p.velocity = velocity;
            s_p.startSize = size;
            s_p.startLifetime = life * s_hang;
            s_p.rotation = 0f;
            s_p.startColor = Thinned(Color.Lerp(a, b, Dice.value) * Dice.Range(0.6f, 1.1f), alpha * s_thin * Dice.Range(0.75f, 1.15f));     // thick and thin places, not one flat red
            ps.Emit(s_p, 1);
        }

        private static void Drops(ParticleSystem ps, Vector3 at, Vector3 way, int count, float slow, float fast, float spread, float size)
        {
            float thick = Mathf.Lerp(1f, size, 0.6f);
            for (int i = 0; i < count; i++)
            {
                float t = Dice.value;
                s_p.position = at + Dice.insideUnitSphere * 0.04f;
                s_p.velocity = (way + Dice.insideUnitSphere * spread).normalized * Mathf.Lerp(slow, fast, t) + Vector3.up * Dice.Range(0f, 1.5f);
                s_p.startSize = Mathf.Lerp(0.010f, 0.042f, Mathf.Pow(Dice.value, 3f)) * thick;     // most are fine: large ones in the air read as flakes
                s_p.startLifetime = Dice.Range(0.7f, 1.35f) * DropTime;
                s_p.rotation = 0f;
                s_p.startColor = Color.Lerp(ClotLight, ClotDeep, Dice.value);
                ps.Emit(s_p, 1);
            }
        }

        private static PlumeParts TakePlume(Vector3 at)
        {
            var go = LR2Pool.Spawn(PlumeModel(), at, Quaternion.identity, PlumeLife * DropTime);
            if (go == null || !go.TryGetComponent(out PlumeParts parts)) return null;
            parts.Bind();
            AirOf(parts, at);
            _hits++;
            SetLight(parts.renderers, at, 1f);
            return parts;
        }

        private static GameObject PlumeModel()
        {
            if (s_plume != null) return s_plume;
            WarmBlood();
            var lit = LR2FxLibrary.Instance.smokeLit;
            if (s_mistMat == null)
            {
                s_mistTex = PuffAtlas(128, 4, true);
                s_mistMat = new Material(lit) { name = "LR2 Blood mist (runtime)", hideFlags = HideFlags.HideAndDontSave };
                s_mistMat.SetTexture("_MainTex", s_mistTex);
                s_mistMat.SetColor("_Color", Color.white);
                s_mistMat.SetFloat("_AlphaScale", 1.5f);
                s_mistMat.SetFloat("_SoftFade", 0.18f);
                s_mistMat.SetFloat("_NearFade", 0.5f);        // none of it on the lens (over 0.5 the smoke's bullet tunnels would be cut in it)
            }
            if (s_coreMat == null)
            {
                s_coreMat = new Material(BloodMaterial(lit, false)) { name = "LR2 Blood core (runtime)", hideFlags = HideFlags.HideAndDontSave };
                s_coreMat.SetFloat("_NearFade", 0.5f);
            }
            s_plume = new GameObject("[LR2 blood of a hit]");
            Object.DontDestroyOnLoad(s_plume);
            s_plume.AddComponent<PlumeParts>();
            Part("Mist", s_mistMat, 72, MistGravity, MistDrag, true);
            var core = Part("Core", s_coreMat, 48, CoreGravity, CoreDrag, true);
            Part("Drops", BloodMaterial(lit, true), 260, 1f, 0f, false);
            core.GetComponent<ParticleSystemRenderer>().sortingFudge = -0.3f;       // over the mist
            LR2Pool.Prewarm(s_plume, 6);
            return s_plume;
        }

        /// <summary>Picture, materials and some copies are made while he walks: in the first hit they took 50 ms.</summary>
        internal static void WarmPlume() { if (s_plume == null && Plumes) PlumeModel(); }

        private static ParticleSystem Part(string name, Material material, int most, float gravity, float drag, bool puffs)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_plume.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.gravityModifier = gravity;
            main.startRotation = 0f;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (puffs)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                // whole in the first frames, then it thins all the time: a cloud that stands still and dense reads as a stain in the air
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.72f, 0.38f), new GradientAlphaKey(0.33f, 0.68f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f, 0f, 9f), new Keyframe(0.06f, 1.0f, 4f, 2.2f), new Keyframe(0.3f, 1.4f, 1.1f, 0.9f), new Keyframe(1f, 1.95f, 0.5f, 0f)));
                var lv = ps.limitVelocityOverLifetime;
                lv.enabled = true;
                lv.drag = drag;
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = sheet.numTilesY = 4;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);      // one picture of the sixteen for each puff (as MakeDust)
                r.sortMode = ParticleSystemSortMode.Distance;
                r.maxParticleSize = 0.45f;
            }
            else
            {
                Bounce(ps, 0.04f, 0.92f, 0.5f);
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.014f;
                r.lengthScale = 1f;
                r.minParticleSize = 0.0011f;       // a drop 20 m away is still a pixel
            }
            return ps;
        }
    }
}
