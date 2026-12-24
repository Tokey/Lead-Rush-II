using System.Collections;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>
    /// User 12-24 ("F to melee"): <c>-lr2NetKnife</c> on every PC of a scripted match. The server puts another soldier in front of a player from another
    /// PC every six seconds; that player's PC presses F. The logs say who saw which soldier stab, whether the stab was with F, and whom the server let die by a knife.
    /// </summary>
    internal static class NetKnifeTest
    {
        /// <summary>Stands still, turns to the nearest other soldier within reach and presses F once.</summary>
        private sealed class Presses : ISoldierInputSource
        {
            public int pressed;
            private float _near, _yaw;
            private bool _done;

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = SoldierInput.Empty;
                Combatant target = null;
                float best = 1.7f;
                foreach (var c in Combatant.All)
                {
                    if (c == null || c == soldier.Combatant || !c.IsAlive || Mathf.Abs(c.Position.y - soldier.transform.position.y) > 1f) continue;
                    float d = Vector3.Distance(c.Position, soldier.transform.position);
                    if (d < best) { best = d; target = c; }
                }
                if (target == null) { _near = 0f; _done = false; if (_yaw == 0f) _yaw = soldier.Yaw; }
                else
                {
                    Vector3 to = target.Position - soldier.transform.position;
                    _yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    _near += Time.deltaTime;
                    if (_near > 0.35f && !_done && !soldier.IsQuickMelee) { input.melee = _done = true; pressed++; Say($"F pressed, {target.DisplayName} at {best:0.00} m"); }
                }
                input.absoluteLook = true;
                input.aimYaw = _yaw;
            }
        }

        public static IEnumerator Run()
        {
            var keys = new Presses();
            int kills = 0, seen = 0;
            void OnKill(KillEvent k)
            {
                if (k.weaponName != "Knife") return;
                kills++;
                Say($"{(k.killer != null ? k.killer.DisplayName : "?")} killed {(k.victim != null ? k.victim.DisplayName : "?")} with the knife");
            }
            GameEvents.Killed += OnKill;
            var stabbing = new System.Collections.Generic.HashSet<int>();
            float next = Time.realtimeSinceStartup + 6f;
            while (NetGame.Instance != null)
            {
                var g = NetGame.Instance;
                foreach (var e in g.Ents)
                {
                    if (e.sc == null) continue;
                    if (e.local && !g.IsServer && e.sc.InputSource != keys && e.ready) e.sc.InputSource = keys;
                    bool now = e.sc.IsStabbing;
                    if (now && stabbing.Add(e.id)) { seen++; Say($"{(g.IsServer ? "server" : e.local ? "own PC" : "another PC")} sees soldier {e.id} stab, item {(e.sc.ActiveItem != null ? e.sc.ActiveItem.DisplayName : "-")} (seen {seen}, killed {kills}, pressed {keys.pressed})"); }
                    else if (!now) stabbing.Remove(e.id);
                }
                if (g.IsServer && Time.realtimeSinceStartup > next)
                {
                    next = Time.realtimeSinceStartup + 6f;
                    NetGame.Ent player = null, other = null;
                    foreach (var e in g.Ents)
                    {
                        if (e.c == null || !e.c.IsAlive || e.sc == null) continue;
                        if (e.remoteHuman) player ??= e;
                        else other ??= e;
                    }
                    if (player != null && other != null)
                    {
                        Vector3 from = player.sc.transform.position + Vector3.up * 1.0f, way = Vector3.forward;
                        for (int i = 0; i < 8; i++)
                        {
                            way = Quaternion.Euler(0f, player.sc.Yaw + 45f * i, 0f) * Vector3.forward;
                            if (!Physics.SphereCast(from, 0.35f, way, out _, 1.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
                        }
                        other.sc.Teleport(player.sc.transform.position + way * 1.25f, Quaternion.LookRotation(-way).eulerAngles.y);
                        Say($"server put soldier {other.id} in front of soldier {player.id}");
                    }
                }
                yield return null;
            }
            GameEvents.Killed -= OnKill;
        }

        private static void Say(string what) => Debug.Log("[LR2] net knife test: " + what);
    }
}
