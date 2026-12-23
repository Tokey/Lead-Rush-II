using LR2.AI.LLM;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// The ears and the skin of an LLM bot with a mind of its own (<see cref="BotMind"/>): it does not learn where a shot or a sound
    /// really came from, only what this person makes of it. Sight is the same for every bot. All other bots never come here.
    /// </summary>
    public partial class BotPerception
    {
        private void PersonNoise(BotMind mind, NoiseEvent e, float distance)
        {
            if (!mind.Notices(e.type, distance, e.radius)) return;
            float now = Time.time;
            Vector3 at = mind.GuessSound(GroundPoint(e.position), e.type, now);
            if (e.source != null)
            {
                var rec = Get(e.source);
                if (!rec.visible)
                {
                    rec.lastKnownPosition = at;
                    rec.lastHeardTime = now;
                }
                rec.aware = true;
                if (e.type == NoiseType.Gunshot) rec.detection = Mathf.Max(rec.detection, 0.5f);
            }
            HasNoise = true;
            NoisePosition = at;
            NoiseTime = now;
        }

        /// <summary>A round hit him or passed close by.</summary>
        private void PersonFelt(BotMind mind, Combatant shooter, bool hit)
        {
            float now = Time.time;
            var rec = Get(shooter);
            rec.aware = true;
            if (hit) rec.attackedMe = true;
            rec.detection = Mathf.Max(rec.detection, hit ? 0.8f : 0.6f);
            rec.lastFeltTime = now;
            if (rec.visible) return;
            rec.lastKnownPosition = mind.GuessShot(shooter, shooter.Position, now);
            rec.lastHeardTime = now;
        }

        private void PersonCall(BotMind mind, Combatant enemy, Vector3 position)
        {
            if (!mind.TakesCall(out float delay, out Vector3 error)) return;
            _pending.Add(new PendingShare { enemy = enemy, position = position + error, applyAt = Time.time + delay });
        }
    }
}
