// B322 (user 12-18 11:01): "pressing v will pull up the instruction wheel, flanck, follow, cover rish instead of tuping in the chat.
// Order for the bots (or fellow players)". One path for every squad order: the order wheel (V), the chat words (T) and, in a
// network match, the server that runs the bots.
using System.Collections.Generic;
using LR2.Combat;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    /// <summary>A squad order. The numbers travel in network messages.</summary>
    public enum SquadCall : byte { None = 0, Rush = 1, FlankRight = 2, CoverMe = 3, FollowMe = 4, Hold = 5, FlankLeft = 6 }

    public static class SquadOrders
    {
        /// <summary>The wheel, clockwise from the top.</summary>
        public static readonly SquadCall[] Wheel =
            { SquadCall.Rush, SquadCall.FlankRight, SquadCall.CoverMe, SquadCall.FollowMe, SquadCall.Hold, SquadCall.FlankLeft };

        public static string Label(SquadCall c)
        {
            switch (c)
            {
                case SquadCall.Rush: return "RUSH";
                case SquadCall.FlankRight: return "FLANK RIGHT";
                case SquadCall.CoverMe: return "COVER ME";
                case SquadCall.FollowMe: return "FOLLOW ME";
                case SquadCall.Hold: return "HOLD";
                case SquadCall.FlankLeft: return "FLANK LEFT";
                default: return "";
            }
        }

        private static readonly string[] AckRush = { "omw", "going", "pushing" }, AckLeft = { "going left", "ok left", "taking left" },
            AckRight = { "going right", "ok right", "taking right" }, AckCover = { "got u", "covering", "i got you" },
            AckFollow = { "behind you", "omw", "with you" }, AckHold = { "holding", "ok", "staying here" }, AckOther = { "ok" };

        /// <summary>The answer to an order, as short as people type it in a fight. <paramref name="turn"/> counts the answers, so that the same
        /// order is not answered in the same words the next time.</summary>
        public static string Ack(SquadCall c, int turn)
        {
            var words = c switch
            {
                SquadCall.Rush => AckRush, SquadCall.FlankLeft => AckLeft, SquadCall.FlankRight => AckRight, SquadCall.CoverMe => AckCover,
                SquadCall.FollowMe => AckFollow, SquadCall.Hold => AckHold, _ => AckOther
            };
            return words[turn % words.Length];
        }

        /// <summary>Network client: sends the order to the server and returns true; the server applies it and tells everyone.</summary>
        public static System.Func<SquadCall, bool> NetSend;
        /// <summary>Network server: tells every client about an order that was given (leader, order, name of the bot that answers).</summary>
        public static System.Action<Combatant, SquadCall, string> NetBroadcast;
        /// <summary>On every PC, for every order given: leader, order, the bot that answers (null when no bot took it).</summary>
        public static event System.Action<Combatant, SquadCall, string> Called;

        /// <summary>Counts for scripted checks: orders heard on this PC, and bots that took an order here.</summary>
        public static int Heard, BotsOrdered;

        public static void RaiseCalled(Combatant leader, SquadCall call, string ackName)
        {
            Heard++;
            Debug.Log("[LR2] B322 order: " + (leader != null ? leader.DisplayName : "?") + " called " + Label(call) + (ackName != null ? ", " + ackName + " answers" : ", no bot took it"));
            Called?.Invoke(leader, call, ackName);
        }

        /// <summary>The player on this PC gives an order.</summary>
        public static void Give(Combatant leader, SquadCall call)
        {
            if (leader == null || call == SquadCall.None || !leader.IsAlive) return;
            if (NetSend != null && NetSend(call)) return;
            GiveHere(leader, call);
        }

        /// <summary>Applies an order on the PC that runs the bots and tells everyone.</summary>
        public static void GiveHere(Combatant leader, SquadCall call)
        {
            if (leader == null || call == SquadCall.None) return;
            var squad = Apply(leader, call);
            BotsOrdered += squad.Count;
            string ack = squad.Count > 0 ? squad[0].DisplayName : null;
            RaiseCalled(leader, call, ack);
            NetBroadcast?.Invoke(leader, call, ack);
        }

        /// <summary>
        /// Gives the order to the leader's living team mates whose AI runs on this PC, nearest first, spread out so that they
        /// do not stand on one spot. People are never ordered: they see the call on their screen.
        /// </summary>
        public static List<Combatant> Apply(Combatant leader, SquadCall call)
        {
            var squad = new List<Combatant>();
            if (leader == null) return squad;
            foreach (var c in Combatant.All)
            {
                if (c == null || c == leader || !c.IsAlive || TeamUtil.AreHostile(leader, c)) continue;
                var bc = c.GetComponent<BotController>();
                if (bc == null || !bc.enabled) continue;
                if (c.IsHumanControlled) continue;
                squad.Add(c);
            }
            Vector3 me = leader.Position;
            squad.Sort((x, y) => (x.Position - me).sqrMagnitude.CompareTo((y.Position - me).sqrMagnitude));

            Vector3 fwd = leader.ViewDirection;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) { fwd = leader.transform.forward; fwd.y = 0f; }
            fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            for (int i = 0; i < squad.Count; i++)
            {
                var bot = squad[i].GetComponent<BotController>();
                Vector3 spread = Quaternion.Euler(0f, i * 137.5f, 0f) * Vector3.forward * (i == 0 ? 0f : 1.8f + 0.6f * i);
                var d = new BotDirective { rationale = "squad order: " + Label(call) };
                switch (call)
                {
                    case SquadCall.Rush:
                        d.order = BotOrder.MoveTo;
                        d.position = (FlagZoneController.Instance != null ? FlagZoneController.Instance.ActiveFlagPosition : me + fwd * 22f) + spread;
                        d.aggression = 0.6f;
                        d.duration = 14f;
                        break;
                    case SquadCall.FlankRight:
                    case SquadCall.FlankLeft:
                        float side = call == SquadCall.FlankLeft ? -1f : 1f;
                        d.order = BotOrder.Flank;
                        d.position = me + right * (14f * side) + fwd * 8f + spread;
                        d.duration = 12f;
                        break;
                    case SquadCall.CoverMe:
                        // beside and a little behind the leader, watching where the leader looks
                        float s = (i % 2 == 0) ? 1f : -1f;
                        d.order = BotOrder.HoldPosition;
                        d.position = me - fwd * 2.5f + right * (s * (2.2f + 0.8f * (i / 2)));
                        d.watch = me + fwd * 20f;
                        d.duration = 20f;
                        break;
                    case SquadCall.FollowMe:
                        d.order = BotOrder.FollowLeader;
                        d.position = me;
                        d.target = leader;
                        d.duration = 30f;
                        bot.SetSquadLeader(leader);
                        break;
                    case SquadCall.Hold:
                        d.order = BotOrder.HoldPosition;
                        d.position = squad[i].Position;
                        d.duration = 20f;
                        break;
                }
                if (call != SquadCall.Hold && call != SquadCall.FollowMe && NavMesh.SamplePosition(d.position, out var hit, 4f, NavMesh.AllAreas))
                    d.position = hit.position;
                bot.IssueDirective(d);
            }
            return squad;
        }

        /// <summary>The order that a chat line asks for (B122 words), or None.</summary>
        public static SquadCall FromText(string lower)
        {
            if (string.IsNullOrEmpty(lower)) return SquadCall.None;
            if (lower.Contains("flank")) return lower.Contains("left") ? SquadCall.FlankLeft : SquadCall.FlankRight;
            if (lower.Contains("cover")) return SquadCall.CoverMe;
            if (lower.Contains("hold") || lower.Contains("stay") || lower.Contains("wait")) return SquadCall.Hold;
            if (lower.Contains("push") || lower.Contains("rush") || lower.Contains("flag") || lower.Contains("attack") || lower.Contains("go go"))
                return SquadCall.Rush;
            if (lower.Contains("regroup") || lower.Contains("on me") || lower.Contains("follow") || lower.Contains("back")) return SquadCall.FollowMe;
            return SquadCall.None;
        }
    }
}
