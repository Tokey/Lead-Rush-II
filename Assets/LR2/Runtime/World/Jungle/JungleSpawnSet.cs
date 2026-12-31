using LR2.Core;
using LR2.Combat;
using LR2.Game;
using LR2.UI;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Saved MonoBehaviour matching its filename: enables team/back/duel/FFA spawns for Jungle.</summary>
    [DefaultExecutionOrder(-900)]
    public sealed class JungleSpawnSet : MonoBehaviour
    {
        public GameObject team, back, duel, ffa;
        public static bool Two { get; private set; }
        private bool _team, _open, _applied;

        private void Start() => Apply();

        public void Apply()
        {
            if (_applied) return;
            _applied = true;
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            bool own = SkirmishSetup.Active || SkirmishSetup.PlayerSpectates;
            _team = own ? SkirmishSetup.IsTeamGame : s == null || s.IsTeamMode;
            int people = own ? SkirmishSetup.Bots.Count + (SkirmishSetup.PlayerSpectates ? 0 : 1) : s != null && s.mode == GameModeType.Duel ? 2 : 12;
            bool two = !_team && (people <= 2 || (own ? SkirmishSetup.Mode : s != null ? s.mode : GameModeType.TeamDeathmatch) == GameModeType.Duel);
            Two = two;
            if (team != null) team.SetActive(_team);
            if (back != null) back.SetActive(false);
            if (duel != null) duel.SetActive(two);
            if (ffa != null) ffa.SetActive(!two && !_team);
        }

        private void Update()
        {
            if (!_team || _open) { enabled = false; return; }
            var m = MatchManager.Instance;
            if (m == null || m.State != MatchState.Playing || m.ElapsedPlayingSeconds < 12f) return;
            if (back != null) back.SetActive(true);
            _open = true;
        }
    }
}
