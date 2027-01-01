using LR2.Core;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Game;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>B433: selects active spawn groups for Redrock Pit (Team, Duel, FFA) and rotates flank spawns mid-match.</summary>
    public sealed class MarsSpawnSet : MonoBehaviour
    {
        public GameObject team, back, flank, duel, ffa;
        public static bool Two { get; private set; }

        private const float BackAfter = 12f;
        private const float TurnSeconds = 40f;
        private bool _isTeam, _opened, _applied;
        private float _nextCheck;
        private readonly bool[] _away = new bool[2];
        private readonly List<SpawnPoint>[] _home = { new List<SpawnPoint>(), new List<SpawnPoint>() };
        private readonly List<SpawnPoint>[] _other = { new List<SpawnPoint>(), new List<SpawnPoint>() };

        private void Start() => Apply();

        public void Apply()
        {
            if (_applied) return;
            _applied = true;
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            bool custom = SkirmishSetup.Active || SkirmishSetup.PlayerSpectates;
            _isTeam = custom ? SkirmishSetup.IsTeamGame : s == null || s.IsTeamMode;
            int people = custom ? SkirmishSetup.Bots.Count + (SkirmishSetup.PlayerSpectates ? 0 : 1)
                : (s != null && s.mode == GameModeType.Duel ? 2 : 12);
            bool two = !_isTeam && (people <= 2 || (custom ? SkirmishSetup.Mode : s != null ? s.mode : GameModeType.TeamDeathmatch) == GameModeType.Duel);
            Two = two;
            team.SetActive(_isTeam);
            back.SetActive(false);
            flank.SetActive(false);
            duel.SetActive(two);
            ffa.SetActive(!two && !_isTeam);
            Debug.Log($"[LR2] MARS spawns: {(_isTeam ? "teams" : two ? "duel" : "ffa")}, {SpawnPoint.All.Count} points");
        }

        private void Update()
        {
            if (!_isTeam) { enabled = false; return; }
            if (!_opened)
            {
                var mm = MatchManager.Instance;
                if (mm == null || mm.State != MatchState.Playing || mm.ElapsedPlayingSeconds < BackAfter) return;
                back.SetActive(true);
                flank.SetActive(true);
                foreach (var g in new[] { team, back })
                    foreach (var sp in g.GetComponentsInChildren<SpawnPoint>(true))
                        _home[sp.team == TeamId.Alpha ? 0 : 1].Add(sp);
                foreach (var sp in flank.GetComponentsInChildren<SpawnPoint>(true))
                {
                    _other[sp.team == TeamId.Alpha ? 0 : 1].Add(sp);
                    sp.gameObject.SetActive(false);
                }
                _opened = true;
                return;
            }

            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.5f;
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing) return;
            int phase = (int)(m.ElapsedPlayingSeconds / TurnSeconds) & 3;
            for (int t = 0; t < 2; t++)
            {
                bool away = t == 0 ? (phase == 1 || phase == 2) : phase >= 2;
                if (away == _away[t]) continue;
                _away[t] = away;
                foreach (var sp in _home[t]) if (sp != null) sp.gameObject.SetActive(!away);
                foreach (var sp in _other[t]) if (sp != null) sp.gameObject.SetActive(away);
            }
        }
    }
}
