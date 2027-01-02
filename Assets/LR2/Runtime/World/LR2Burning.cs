using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-23 (owner: "make fire damage minimal but have a different visual effect for it"): who stands in a fire. It takes 3 health a second in the
    /// middle and 1 at the edge, straight from the health (<see cref="Health.Burn"/>), never under 5, so a fire hinders and does not kill. Nothing
    /// of a hit goes with it: no flinch, no slow down, no blood, no red, no direction marker, and bots do not think they are shot at. A soldier
    /// grunts at most every 3 s. How hot everyone is (<see cref="HeatOf"/>) is reckoned on every PC from where the soldiers stand, also in a
    /// replay, so the picture (<see cref="LR2BurnFx"/>) needs nothing from the network.
    /// <para>The match log gets the row it always got for fire, DAMAGE_TAKEN without attacker, type Environment, gun Fire: once a second instead
    /// of four times, with what the second took.</para>
    /// Every fire of the game goes through here when <see cref="LR2FireKit.Enabled"/>; scripted runs keep the old 14 a second of the barrels.
    /// </summary>
    public sealed class LR2Burning : MonoBehaviour
    {
        /// <summary>Health a second in the middle and at the edge; the health it leaves; seconds the cloth smoulders on.</summary>
        public const float Middle = 3f, Edge = 1f, Least = 5f, Smoulder = 2.6f;
        private const float Every = 0.1f;

        private struct Source { public Object owner; public Vector3 at; public float radius, height; }

        public sealed class Who
        {
            public Combatant body;
            public SoldierController soldier;
            /// <summary>0 to 1. Up within half a second, down over 2.6 s when the fire is left.</summary>
            public float heat;
            /// <summary>Stands in a fire now; how near its middle (0 at the edge to 1).</summary>
            public bool inside;
            public float near;
            internal float took, logAt, gruntAt, since;
        }

        public static LR2Burning Instance { get; private set; }
        private static readonly List<Source> s_sources = new List<Source>();
        /// <summary>Everybody who burns or smoulders now.</summary>
        public static readonly List<Who> Hot = new List<Who>();
        private static readonly Stack<Who> s_free = new Stack<Who>();
        private float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_sources.Clear(); Hot.Clear(); s_free.Clear(); }

        public static void Add(Object owner, Vector3 at, float radius, float height)
        {
            if (!LR2World.SupportsFireAt(at)) return;
            if (!LR2FireKit.Allowed && !LR2FireKit.SmallHeat) return;
            s_sources.Add(new Source { owner = owner, at = at, radius = radius, height = height });
            if (Instance != null) return;
            Instance = new GameObject("[LR2 Burning]").AddComponent<LR2Burning>();
            LR2BurnFx.Ensure();
        }

        public static void Remove(Object owner) => s_sources.RemoveAll(s => ReferenceEquals(s.owner, owner) || s.owner == null);

        /// <summary>How deep a pair of feet stands in a fire: under 0 outside, 0 at the edge, 1 in the middle.</summary>
        public static float Depth(Vector3 feet)
        {
            float best = -1f;
            foreach (var s in s_sources)
            {
                float dy = feet.y - s.at.y;
                if (dy < -1.6f || dy > Mathf.Max(0.9f, s.height * 0.75f)) continue;
                float dx = feet.x - s.at.x, dz = feet.z - s.at.z, d2 = dx * dx + dz * dz;
                if (d2 < s.radius * s.radius) best = Mathf.Max(best, 1f - Mathf.Sqrt(d2) / s.radius);
            }
            return best;
        }

        /// <summary>True when any fire is this near: time to have the pictures of <see cref="LR2BurnFx"/> ready.</summary>
        public static bool Near(Vector3 at, float reach)
        {
            foreach (var s in s_sources) if ((s.at - at).sqrMagnitude < reach * reach) return true;
            return false;
        }

        public static Who Of(Combatant c)
        {
            foreach (var w in Hot) if (w.body == c) return w;
            return null;
        }
        public static float HeatOf(Combatant c) => Of(c)?.heat ?? 0f;

        private void OnDestroy() { if (Instance == this) { Instance = null; Hot.Clear(); } }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (Time.time >= _next)
            {
                _next = Time.time + Every;
                Look();
            }
            for (int i = Hot.Count - 1; i >= 0; i--)
            {
                var w = Hot[i];
                bool gone = w.body == null || w.soldier == null;
                w.heat = w.inside && !gone ? Mathf.MoveTowards(w.heat, 0.65f + 0.35f * w.near, dt * 2.4f) : Mathf.MoveTowards(w.heat, 0f, dt / Smoulder);
                if (!gone) Take(w, dt);
                if (!gone && (w.inside || w.heat > 0.001f)) continue;
                Hot.RemoveAt(i);
                w.body = null;
                w.soldier = null;
                s_free.Push(w);
            }
        }

        private static void Look()
        {
            if (s_sources.Count == 0) { foreach (var w in Hot) w.inside = false; return; }
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null) continue;
                var w = Of(c);
                bool alive = c.Health != null && c.Health.IsAlive && c.isActiveAndEnabled;
                float deep = alive ? Depth(c.transform.position) : -1f;
                if (w == null)
                {
                    if (deep < 0f || !c.TryGetComponent<SoldierController>(out var soldier)) continue;
                    w = s_free.Count > 0 ? s_free.Pop() : new Who();
                    w.body = c;
                    w.soldier = soldier;
                    w.heat = w.took = w.since = 0f;
                    w.logAt = Time.time + 1f;
                    w.gruntAt = Mathf.Max(w.gruntAt, Time.time + 0.8f);
                    Hot.Add(w);
                }
                w.inside = deep >= 0f;
                w.near = Mathf.Max(0f, deep);
            }
        }

        private static void Take(Who w, float dt)
        {
            var hp = w.body.Health;
            if (hp == null) return;
            if (w.inside && hp.IsAlive)
            {
                w.since += dt;
                w.took += hp.Burn(Mathf.Lerp(Edge, Middle, w.near) * dt, Least);
                if (Time.time >= w.gruntAt && w.since > 0.7f) Grunt(w);
            }
            else w.since = 0f;
            if (w.took < 0.05f || Time.time < w.logAt && w.inside && hp.IsAlive) return;
            w.logAt = Time.time + 1f;
            ExperimentTelemetryRecorder.Burnt(w.body, w.took, hp.Current);
            Health.NetBurnt?.Invoke(hp, w.took);
            w.took = 0f;
        }

        private static void Grunt(Who w)
        {
            w.gruntAt = Time.time + LR2FireKit.Any(3f, 5.5f);
            var sounds = LR2CommonSounds.Instance;
            if (sounds == null || KillcamDirector.IsPlaying) return;
            LR2Audio.PlayAt(sounds.painGrunt, w.body.Position + Vector3.up * 1.5f, w.soldier.IsViewedFirstPerson ? 0.30f : 0.42f, 0f, false, LR2FireKit.Any(0.95f, 1.06f));
        }
    }
}
