using System;
using System.Collections.Generic;

namespace LR2.UI.Chat
{
    /// <summary>
    /// The plan of an LLM commander as a player would call it: two or three words. What is called is the order most bots really got; a side
    /// or a place is named only when the plan names exactly one. The full plan stays in the log of the commander.
    /// </summary>
    public static class ChatCall
    {
        public enum Order { None, Hold, Push, Flank, Back, Group }

        /// <summary>The words an order may have in the reply of the model (LLMCommander.Issue).</summary>
        public static Order OrderOf(string word)
        {
            switch ((word ?? "").Trim().ToLowerInvariant())
            {
                case "hold": return Order.Hold;
                case "move": case "push": case "advance": case "attack": case "hunt": case "engage": return Order.Push;
                case "flank": return Order.Flank;
                case "retreat": case "fall back": case "fallback": return Order.Back;
                case "regroup": case "follow": return Order.Group;
                default: return Order.None;
            }
        }

        private static readonly string[] Places =
        {
            "container", "crane", "warehouse", "hall", "roof", "stairs", "yard", "mid", "center", "middle", "tower", "bridge", "trench", "depot",
            "ramp", "corner", "tunnel", "tank", "shed", "pipes", "gate", "dock", "quay", "bunker", "truck"
        };

        /// <summary>The ways to say it, the most telling first. <paramref name="alone"/>: he speaks of himself, not to the others.</summary>
        public static List<string> From(string plan, Order order, bool alone)
        {
            var ways = new List<string>(6);
            if (order == Order.None) return ways;
            string side = null, place = null;
            int sides = 0, places = 0;
            foreach (string raw in (plan ?? "").ToLowerInvariant().Split(' ', ',', '.', ';', ':', '-', '/', '(', ')', '!'))
            {
                string w = raw.EndsWith("s", StringComparison.Ordinal) && raw != "stairs" && raw != "pipes" ? raw.Substring(0, raw.Length - 1) : raw;
                if (w == "center" || w == "middle") w = "mid";
                if ((w == "left" || w == "right") && w != side) { side = w; sides++; }
                else if (Array.IndexOf(Places, w) >= 0 && w != place) { place = w; places++; }
            }
            if (sides != 1) side = null;
            if (places != 1) place = null;
            string[] plain;
            string go;
            switch (order)
            {
                case Order.Hold: go = alone ? "holding" : "hold"; plain = alone ? new[] { "holding here", "im holding" } : new[] { "hold here", "stay here", "hold it" }; break;
                case Order.Push: go = alone ? "pushing" : "push"; plain = alone ? new[] { "pushing up", "im going in" } : new[] { "push up", "push now", "all in", "go now" }; break;
                case Order.Flank: go = alone ? "flanking" : "flank"; plain = alone ? new[] { "flanking", "going around" } : new[] { "flank them", "go around" }; break;
                case Order.Back: go = null; plain = alone ? new[] { "backing off", "falling back" } : new[] { "fall back", "back up" }; break;
                default: go = null; plain = alone ? new[] { "coming to you", "with you" } : new[] { "regroup", "group up", "stay together" }; break;
            }
            if (go != null && side != null) ways.Add(go + " " + side);
            if (go != null && place != null && order != Order.Flank) ways.Add(go + " " + place);
            ways.AddRange(plain);
            return ways;
        }
    }
}
