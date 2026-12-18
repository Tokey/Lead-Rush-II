using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Global sound slots (hit markers, kill confirms, UI, whizzes, low health). Loaded from
    /// Resources/LR2/LR2CommonSounds so any system can use it without scene wiring.
    /// </summary>
    [CreateAssetMenu(menuName = "LR2/Audio/Common Sounds", fileName = "LR2CommonSounds")]
    public class LR2CommonSounds : ScriptableObject
    {
        private static LR2CommonSounds _instance;
        private static bool _searched;

        public static LR2CommonSounds Instance
        {
            get
            {
                if (_instance == null && !_searched)
                {
                    _searched = true;
                    _instance = Resources.Load<LR2CommonSounds>("LR2/LR2CommonSounds");
                }
                return _instance;
            }
        }

        [Header("Hit feedback (2D, local player only)")]
        public SoundSet hitmarker = new SoundSet(AudioCategory.UI, 0.9f, 10f, 0f);
        public SoundSet hitmarkerHeadshot = new SoundSet(AudioCategory.UI, 1f, 10f, 0f);
        public SoundSet killConfirm = new SoundSet(AudioCategory.UI, 1f, 10f, 0f);
        public SoundSet hitmarkerArmor = new SoundSet(AudioCategory.UI, 0.8f, 10f, 0f);

        [Header("Incoming fire (local player)")]
        public SoundSet bulletWhizz = new SoundSet(AudioCategory.Weapons, 1f, 16f, 1f);
        public SoundSet bulletCrack = new SoundSet(AudioCategory.Weapons, 1f, 18f, 1f);
        public SoundSet playerHurt = new SoundSet(AudioCategory.Voice, 0.9f, 10f, 0f);
        public SoundSet lowHealthLoop = new SoundSet(AudioCategory.Sfx, 0.6f, 10f, 0f);
        public SoundSet playerDeath = new SoundSet(AudioCategory.Voice, 1f, 10f, 0f);

        [Header("Characters (3D)")]
        public SoundSet bodyFall = new SoundSet(AudioCategory.Sfx, 0.9f, 25f, 1f);
        public SoundSet painGrunt = new SoundSet(AudioCategory.Voice, 0.8f, 25f, 1f);
        public SoundSet deathGrunt = new SoundSet(AudioCategory.Voice, 0.9f, 30f, 1f);
        /// <summary>B289: recorded lightning strikes, close (under 90 m) and far; placed by LR2StormFx (distance, delay, echoes).</summary>
        public SoundSet lightningClose = new SoundSet(AudioCategory.Sfx, 1f, 900f, 0.5f);
        public SoundSet lightningFar = new SoundSet(AudioCategory.Sfx, 1f, 900f, 0.8f);
        /// <summary>B305 (user 12-18: "the lighting sound also needs to have an intense lighting electrical jolt sfx"): the crack of
        /// the bolt itself, ahead of the thunder. Until hud24 it was arc crackle of a Jacob's ladder ("your jold sounds like
        /// electrical issue not thunder"). Since hud25 it is made from the recorded close strikes: a 3 ms snap, the tearing of the
        /// recorded crack, its body, the same an octave lower and a low thump, 1.9 s (scratchpad tool jolt306.py).</summary>
        public SoundSet lightningJolt = new SoundSet(AudioCategory.Weapons, 1f, 900f, 0.6f);
        public SoundSet jump = new SoundSet(AudioCategory.Footsteps, 0.6f, 20f, 1f);
        public SoundSet land = new SoundSet(AudioCategory.Footsteps, 0.8f, 25f, 1f);
        public SoundSet slide = new SoundSet(AudioCategory.Footsteps, 0.8f, 25f, 1f);
        public SoundSet mantle = new SoundSet(AudioCategory.Footsteps, 0.8f, 20f, 1f);
        public SoundSet adsIn = new SoundSet(AudioCategory.Sfx, 0.55f, 8f, 1f);
        public SoundSet adsOut = new SoundSet(AudioCategory.Sfx, 0.45f, 8f, 1f);
        public SoundSet weaponSwap = new SoundSet(AudioCategory.Sfx, 0.7f, 12f, 1f);
        public SoundSet ammoPickup = new SoundSet(AudioCategory.Sfx, 0.9f, 12f, 1f);

        [Header("UI")]
        public SoundSet uiHover = new SoundSet(AudioCategory.UI, 0.10f, 10f, 0f);
        public SoundSet uiClick = new SoundSet(AudioCategory.UI, 0.20f, 10f, 0f);
        public SoundSet uiBack = new SoundSet(AudioCategory.UI, 0.18f, 10f, 0f);
        public SoundSet medal = new SoundSet(AudioCategory.UI, 0.9f, 10f, 0f);
        public SoundSet matchStart = new SoundSet(AudioCategory.UI, 1f, 10f, 0f);
        public SoundSet victory = new SoundSet(AudioCategory.Music, 1f, 10f, 0f);
        public SoundSet defeat = new SoundSet(AudioCategory.Music, 1f, 10f, 0f);
        public SoundSet countdownTick = new SoundSet(AudioCategory.UI, 0.8f, 10f, 0f);

        [Header("World")]
        public SoundSet orbExplode = new SoundSet(AudioCategory.Sfx, 1f, 50f, 1f);
        /// <summary>B126 (user 11-20: "add explosion sfx when the drones explode"): the blast itself; orbExplode is its debris tail.</summary>
        public SoundSet droneExplode = new SoundSet(AudioCategory.Sfx, 1f, 90f, 1f);
        /// <summary>B302 (user 12-18: "the grenade sounds weird. it should sound like an intense explosion", "look online or make one."):
        /// recorded explosions for the frag. The blast (a military charge in the open), the crack of its front, and the long roll of
        /// the echo. Placed by LR2Grenade, which keeps the old sound when these are empty.</summary>
        public SoundSet grenadeBlast = new SoundSet(AudioCategory.Weapons, 1f, 500f, 1f);
        public SoundSet grenadeCrack = new SoundSet(AudioCategory.Weapons, 1f, 220f, 1f);
        public SoundSet grenadeTail = new SoundSet(AudioCategory.Weapons, 1f, 600f, 0.7f);
        // hud24: the two charges of hud21 through a soft limiter (4 dB louder) and an 8 s echo made from each of them
        public SoundSet grenadeBody = new SoundSet(AudioCategory.Weapons, 1f, 500f, 1f);
        public SoundSet grenadeEcho = new SoundSet(AudioCategory.Weapons, 1f, 700f, 0.6f);
        public SoundSet orbAlert = new SoundSet(AudioCategory.Sfx, 0.8f, 30f, 1f);

        [Header("Ambience loops")]
        public AudioClip[] ambienceLoops;
        [Range(0f, 1f)] public float ambienceVolume = 0.35f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _searched = false;
        }

        private void OnEnable()
        {
            // Guard serialized asset defaults against harsh/loud menu click bursts and ensure wide bullet flyby reach
            if (uiHover != null) uiHover.volume = Mathf.Min(uiHover.volume, 0.14f);
            if (uiClick != null) uiClick.volume = Mathf.Min(uiClick.volume, 0.24f);
            if (uiBack != null) uiBack.volume = Mathf.Min(uiBack.volume, 0.22f);
            if (bulletWhizz != null) { bulletWhizz.minDistance = Mathf.Max(bulletWhizz.minDistance, 2.5f); bulletWhizz.maxDistance = Mathf.Max(bulletWhizz.maxDistance, 16f); }
            if (bulletCrack != null) { bulletCrack.minDistance = Mathf.Max(bulletCrack.minDistance, 2.5f); bulletCrack.maxDistance = Mathf.Max(bulletCrack.maxDistance, 18f); }
        }
    }
}
