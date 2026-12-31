using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Game;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Moon
{
    /// <summary>Low gravity lets a bot land on the edge of a wall or a case; its path finder then believes it stands on the floor
    /// below and it never moves again. Such a bot, idle for some seconds above the walkable ground, is put back onto it.</summary>
    public sealed class MoonUnstick : MonoBehaviour
    {
        private readonly Dictionary<Combatant, (Vector3 pos, float since)> _still = new Dictionary<Combatant, (Vector3, float)>();
        private float _next;

        private void Update()
        {
            if (Time.time < _next || NetWorld.Shows) return;
            _next = Time.time + 1f;
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return;
            foreach (var c in Combatant.All)
            {
                if (c == null || !c.IsAlive || !c.IsBot) continue;
                Vector3 p = c.Position;
                if (!_still.TryGetValue(c, out var st) || (st.pos - p).sqrMagnitude > 0.5f)
                {
                    _still[c] = (p, Time.time);
                    continue;
                }
                if (Time.time - st.since < 5f) continue;
                var bot = c.GetComponent<BotController>();
                var soldier = bot != null ? bot.Soldier : null;
                if (soldier == null || bot.Blackboard.targetVisible) continue;
                // the floor under it, not the nearest walkable thing of any height
                if (!NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) continue;
                if (p.y - hit.position.y < 0.45f) continue;
                soldier.Teleport(hit.position + Vector3.up * 0.05f, soldier.Yaw);
                _still.Remove(c);
                Debug.Log($"[LR2] MOON bot put back on the floor: {c.DisplayName} from {p.ToString("F1")}");
                break;
            }
        }
    }
}
