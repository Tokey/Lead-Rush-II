using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    // In a file of its own with its own name: the bake saves this component in the scene, and Unity links a saved script by the name of its file.
    public sealed class CitySpawnSet : MonoBehaviour
    {
        public GameObject team, back, flank, duel, ffa;
        /// <summary>The match is a duel.</summary>
        public static bool Two { get; private set; }
        private const float BackAfter = 12f, Turn = 40f;
        private bool _team, _open, _applied;
        private float _nextLook;
        private readonly bool[] _away = new bool[2];
        private readonly System.Collections.Generic.List<SpawnPoint>[] _home = { new System.Collections.Generic.List<SpawnPoint>(), new System.Collections.Generic.List<SpawnPoint>() },
            _other = { new System.Collections.Generic.List<SpawnPoint>(), new System.Collections.Generic.List<SpawnPoint>() };

        private void Start() => Apply();

        /// <summary>The run-time city calls it itself: a component made during the Start round has no sure turn before the match manager's.</summary>
        public void Apply()
        {
            if (_applied) return;
            _applied = true;
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            bool own = SkirmishSetup.Active || SkirmishSetup.PlayerSpectates;
            _team = own ? SkirmishSetup.IsTeamGame : s == null || s.IsTeamMode;
            int extra = 0;
            if (own) foreach (var b in SkirmishSetup.Bots) if (b.team == TeamId.Charlie || b.team == TeamId.Delta) extra++;
            int people = own ? SkirmishSetup.Bots.Count + (SkirmishSetup.PlayerSpectates ? 0 : 1) : s != null && s.mode == GameModeType.Duel ? 2 : 12;
            bool two = !_team && (people <= 2 || (own ? SkirmishSetup.Mode : s != null ? s.mode : GameModeType.TeamDeathmatch) == GameModeType.Duel);
            Two = two;
            team.SetActive(_team);
            back.SetActive(false);
            flank.SetActive(false);
            duel.SetActive(two);
            ffa.SetActive(!two && (!_team || extra > 0));      // a third and a fourth team have no side of their own
            if (two)
            {
                // two people look for each other on the crossing and at its edges, on the street and on the ends of the deck (12-30:
                // two bots met after 92 s with points everywhere, after 38 to 90 s with the blocks round the crossing; Saltworks 23 s)
                foreach (var t in transform.parent.GetComponentsInChildren<TacticalPoint>(true))
                {
                    Vector3 p = t.transform.position;
                    if (Mathf.Abs(p.x) > 22f || Mathf.Abs(p.z) > 17f || p.y < -1f || p.y > 1f && Mathf.Abs(p.z) > 3f) t.gameObject.SetActive(false);
                }
            }
            Debug.Log($"[LR2] CITY spawns: {(_team ? "teams" : two ? "duel" : "free for all")}{(extra > 0 ? " and more teams" : "")}, {SpawnPoint.All.Count} points");
        }

        private void Update()
        {
            if (!_team) { enabled = false; return; }
            if (_open) { Turns(); return; }
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing || m.ElapsedPlayingSeconds < BackAfter) return;
            back.SetActive(true);
            flank.SetActive(true);
            foreach (var g in new[] { team, back }) foreach (var s in g.GetComponentsInChildren<SpawnPoint>(true)) _home[s.team == TeamId.Alpha ? 0 : 1].Add(s);
            foreach (var s in flank.GetComponentsInChildren<SpawnPoint>(true)) { _other[s.team == TeamId.Alpha ? 0 : 1].Add(s); s.gameObject.SetActive(false); }
            _open = true;
        }

        /// <summary>Respawns change sides of the avenue every 80 s, the two teams 40 s apart, so that all four corners see fights. A side with
        /// an enemy among its points is not used. Only who decides the respawns (here, or the server) makes use of it.</summary>
        private void Turns()
        {
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.5f;
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing) return;
            int phase = (int)(m.ElapsedPlayingSeconds / Turn) & 3;       // home home, away home, away away, home away
            for (int t = 0; t < 2; t++)
            {
                bool away = t == 0 ? phase == 1 || phase == 2 : phase >= 2;
                if (Crowded(away ? _other[t] : _home[t], t == 0 ? TeamId.Alpha : TeamId.Bravo) && !Crowded(away ? _home[t] : _other[t], t == 0 ? TeamId.Alpha : TeamId.Bravo)) away = !away;
                if (away == _away[t]) continue;
                _away[t] = away;
                foreach (var s in _home[t]) s.gameObject.SetActive(!away);
                foreach (var s in _other[t]) s.gameObject.SetActive(away);
            }
        }

        private static bool Crowded(System.Collections.Generic.List<SpawnPoint> at, TeamId own)
        {
            int near = 0;
            foreach (var s in at)
                foreach (var c in Combatant.All)
                    if (c != null && c.IsAlive && TeamUtil.AreHostile(own, c.Team) && (c.Position - s.transform.position).sqrMagnitude < 144f) { near++; break; }
            return near * 3 >= at.Count;
        }
    }
}
