using LR2.Combat;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-25 (user, on the trailer: "Show killcamn and grenade cam as well"): the film stage asks for the replay of one actor's death.
    /// It is the game's own replay (the killer's eyes, the ride behind the bullet or the grenade), seen through the stage's camera and
    /// without the letterbox and the text: those are added in the edit, where the picture is cut to its shape.
    /// </summary>
    public sealed partial class KillcamDirector
    {
        private static Combatant s_filmVictim;
        private static Camera s_filmLens;
        private static float s_filmWait;
        private static Vector2 s_playTimes;     // the replay's own times (before the kill, whole length) while a film has set others

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFilmStatics() { s_filmVictim = null; s_filmLens = null; s_filmWait = 0f; s_playTimes = Vector2.zero; }

        /// <summary>The camera a replay is drawn with: the victim's own, or the film stage's.</summary>
        private Camera Lens => s_filmLens != null ? s_filmLens : _victim != null ? _victim.ViewCamera : null;
        private static bool Filmed(Combatant victim) => victim != null && s_filmVictim == victim;

        /// <summary>Replay this actor's death when it comes: <paramref name="before"/> game seconds of the killer's view up to the
        /// round, begun <paramref name="wait"/> game seconds after it (the fall must be recorded first: at least a second).</summary>
        internal static bool Film(Combatant victim, Camera lens, float before, float wait)
        {
            if (Instance == null || victim == null || lens == null) return false;
            s_filmVictim = victim;
            s_filmLens = lens;
            if (s_playTimes == Vector2.zero) s_playTimes = new Vector2(Instance.preKillWindow, Instance.duration);
            Instance.preKillWindow = Mathf.Clamp(before, 0.3f, 4f);
            Instance.duration = Instance.preKillWindow + Instance.postKillWindow;   // at the game's own speed: the shot's speed keys do the rest
            s_filmWait = Mathf.Max(wait, Instance.postKillWindow + 0.05f);
            return true;
        }

        /// <summary>The shot is over: nothing of it goes on in the next one.</summary>
        internal static void FilmOver()
        {
            if (Instance != null) { Instance._pending = false; Instance.DropReady(); Instance.End(); }
            if (Instance != null && s_playTimes != Vector2.zero) { Instance.preKillWindow = s_playTimes.x; Instance.duration = s_playTimes.y; }
            s_playTimes = Vector2.zero;
            s_filmWait = 0f;
            s_filmVictim = null;
            s_filmLens = null;
        }

        /// <summary>For the stage's list of what happened: "" (nothing), "eyes", "bullet", "hit", "grenade", "blast".</summary>
        internal static string FilmPart
        {
            get
            {
                var k = Instance;
                if (k == null || !k._playing || s_filmLens == null) return "";
                if (k._gcActive) return k._gcBlastDone ? "blast" : "grenade";
                if (k._hsActive) return k._hsBloodDone ? "hit" : "bullet";
                return "eyes";
            }
        }
    }
}
