using System;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// What the rounds of a replay leave: blood where the log has a hit; dust, splinters and holes where a shot ended and in the walls it
    /// went through. For the eye and the ear only: nobody takes damage from it, and what breaks is in the log (ReplayWorld). Until 12-22
    /// a gunfight in a replay had none of it. As many bursts as the match had, so it costs what live play costs (a ray and one or two
    /// bursts for a shot, about 0.1 ms). <c>-lr2NoReplayMarks</c> leaves it out; scripted runs have it with <c>-lr2ReplayMarks</c>.
    /// </summary>
    public partial class TelemetryMatchReplayer
    {
        private static bool? s_marks;
        private static bool Marks => s_marks ??= !LR2RunFlags.HasFlag("-lr2NoReplayMarks") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ReplayMarks"));
        private static readonly RaycastHit[] s_met = new RaycastHit[12];
        private const float OldLogRange = 150f;

        private static void MarkHit(in ReplayEvent hit, ActorMeta by)
        {
            string type = ExtraField(hit.extra, "type");       // logs before schema 7 say it with a word or by the weapon
            bool blast = type != null ? type != nameof(DamageType.Bullet) && type != nameof(DamageType.Melee)
                : hit.weapon.IndexOf("frag", StringComparison.OrdinalIgnoreCase) >= 0 || hit.weapon.IndexOf("explo", StringComparison.OrdinalIgnoreCase) >= 0;
            if (blast || by == null || by.soldier == null) return;
            Vector3 way = hit.pos - by.soldier.AimOrigin;
            if (way.sqrMagnitude < 0.01f) return;
            way.Normalize();
            ImpactSystem.SpawnBlood(hit.pos, -way, way, hit.zone == HitZone.Head);
        }

        /// <param name="row">The place of the shot in the events.</param>
        /// <param name="logged">The log says where the round ended. Else it is the first wall in the line of the aim.</param>
        private void MarkShot(int row, Vector3 end, bool logged, LR2.Characters.SoldierController by)
        {
            var shot = _events[row];
            Vector3 from = logged ? shot.pos : by.AimOrigin, way = end - from;
            float length = way.magnitude;
            if (length < 0.2f) return;
            way /= length;
            bool inBody = InBody(row);
            float reach = inBody ? length - 0.3f : logged ? length + 0.25f : OldLogRange;
            if (reach <= 0.05f) return;
            int n = Physics.RaycastNonAlloc(from, way, s_met, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            Array.Sort(s_met, 0, n, NearFirst.Instance);
            for (int i = 0; i < n; i++)
            {
                var met = s_met[i];
                if (met.collider == null || met.distance <= 0f) continue;
                var look = DestructibleProp.LookOf(met.collider, SurfaceDetector.Detect(met.collider));
                ImpactSystem.SpawnBulletImpact(met.point, met.normal, way, look, false, null, true, met.transform);
                if (!logged || met.distance > length - 0.3f) break;
                float on = Mathf.Min(1.5f, length - met.distance);      // it went through: the hole on the other side
                if (met.collider.Raycast(new Ray(met.point + way * on, -way), out var exit, on - 0.005f))
                    ImpactSystem.SpawnBulletImpact(exit.point, exit.normal, way, look, true, null, true, met.transform);
            }
        }

        /// <summary>The round ended in a soldier: the log has a hit of the same shooter at the same moment, just before the shot.</summary>
        private bool InBody(int row)
        {
            var shot = _events[row];
            for (int i = row - 1; i >= 0 && i >= row - 6 && shot.t - _events[i].t < 0.02f; i--)
                if (_events[i].actorId == shot.actorId && _events[i].type == "HIT") return true;
            return false;
        }

        private sealed class NearFirst : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly NearFirst Instance = new NearFirst();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
