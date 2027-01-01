using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Pooled one-shot audio with "dynamic depth": occlusion (sounds behind walls are muffled + quieter), air
    /// absorption (high frequencies fade with distance), speed-of-sound delay, listener/shooter space detection,
    /// Frostbite-style HDR loudness mixing with a 40-voice ceiling, and close-blast ear muffling.
    /// Tuned per scene by LR2AudioEnvironment.
    /// </summary>
    public static class LR2Audio
    {
        private const int MaxVoices = 40;
        private const float SpeedOfSound = 343f;
        private const float ListenerIndoorProbeInterval = 0.25f;
        private const float TailDepthUpdateInterval = 0.15f;
        private const float HdrDecayRate = 2.2f;

        // Environment tuning (overridden by LR2AudioEnvironment in the scene)
        public static float OcclusionVolume = 0.45f;

        /// <summary>
        /// B134 (user 11-20: "in the main menu dont play shooting and walking sounds"): set by the menu cinematic while it
        /// runs. Gunfire, impacts and footsteps play at zero volume; music, ambience, voices and UI clicks stay.
        /// </summary>
        public static bool MenuQuiet;
        public static float OcclusionCutoff = 1100f;
        public static float PartialOcclusionCutoff = 3200f;
        public static float AbsorptionDistance = 160f;
        public static float AbsorptionMinCutoff = 3800f;
        public static float DuckRecovery = 1.6f;

        private struct TailVoiceState
        {
            public float EndTime;
            public bool ConsumesRouterSlot;
            public bool IsPairedCrossfade;
            public bool IsInteriorClip;
            public float ShooterIndoorWeight;
            public float BaseVolume;
            public AudioCategory Category;
            public float SpatialBlend;
            public bool IgnoreOcclusion;
            public float NextDepthCheckAt;
            public float DepthVolume;
            public float DepthCutoff;
            public float CurrentCutoff;
            /// <summary>When this echo began to give way to a newer one of the listener's own gun (0 = it does not).</summary>
            public float FadeStart;
        }

        /// <summary>How long an echo takes to give way. A hard stop clicks, and a long fade piles the echoes up.</summary>
        private const float TailFadeSeconds = 0.10f;

        private static readonly List<AudioSource> Voices = new List<AudioSource>(MaxVoices);
        private static readonly Dictionary<AudioSource, AudioLowPassFilter> Filters = new Dictionary<AudioSource, AudioLowPassFilter>(MaxVoices);
        private static readonly Dictionary<AudioSource, AudioReverbFilter> ReverbFilters = new Dictionary<AudioSource, AudioReverbFilter>(MaxVoices);
        private static readonly Dictionary<AudioSource, float> StartTimes = new Dictionary<AudioSource, float>(MaxVoices);
        private static readonly Dictionary<AudioSource, float> VoiceBaseCutoffs = new Dictionary<AudioSource, float>(MaxVoices);
        private static readonly Dictionary<AudioSource, float> VoiceAudibilities = new Dictionary<AudioSource, float>(MaxVoices);
        private static readonly Dictionary<AudioSource, AudioCategory> VoiceCategories = new Dictionary<AudioSource, AudioCategory>(MaxVoices);
        private static readonly Dictionary<AudioSource, TailVoiceState> ActiveTailVoices = new Dictionary<AudioSource, TailVoiceState>(12);
        private static readonly List<AudioSource> TailKeysScratch = new List<AudioSource>(12);
        private static readonly List<AudioSource> ExpiredTailsScratch = new List<AudioSource>(12);
        private static readonly Dictionary<AudioClip, bool> KnownTailClips = new Dictionary<AudioClip, bool>(128);
        private static readonly Dictionary<AudioClip, bool> KnownInteriorClips = new Dictionary<AudioClip, bool>(128);

        private static WeaponSoundTailRouter _tailRouter;
        private static Transform _root;
        private static AnimationCurve _rolloff;
        private static AudioListener _listener;
        private static AudioListener _limiterAttachedFor;
        private static float _nextListenerSearch;

        private static bool _listenerIndoors;
        private static float _nextListenerIndoorProbe = -1f;
        private static float _listenerIndoorBlend;
        private static float _listenerAirSound = 1f;
        private static bool _listenerAirInit;
        private static int _suitOwnDepth;

        private static float _manualDuck;
        private static float _hdrImpulse;
        private static float _explosionMuffleTimer;
        private static float _explosionMufflePeak;
        private static AudioSource _explosionRingVoice;
        private static bool _wasMufflingLastFrame;
        private static bool? s_blastFix;
        public static bool BlastAudioFixEnabled => s_blastFix ??= !LR2RunFlags.HasFlag("-lr2NoBlastAudioFix");

        // B293 A1 (user 12-18: hit and kill sounds that "give the player more of a rush"): a hole for the confirm. At a kill
        // the fight gets quieter for a blink, so the confirm lands clean inside a burst without being louder itself. The
        // confirm sounds are played through PlayConfirm and are left out of it. Tails of shots follow it live; other sounds
        // that are already playing keep their level, sounds that start inside the hole start lower.
        private static float _holeDeep, _holeNow, _holeHold, _holeBack;
        private static bool s_confirm;
        /// <summary>Gain of everything but the confirm while a hole is open (1 = no hole).</summary>
        public static float HoleGain => s_confirm ? 1f : 1f - _holeNow;
        public const string NoHoleFlag = "-lr2NoKillHole";
        private static bool? s_holeOff;

        /// <summary>Opens the hole: <paramref name="db"/> down at once, held for <paramref name="hold"/> s, back over <paramref name="back"/> s.</summary>
        public static void OpenHole(float db, float hold, float back)
        {
            if (s_holeOff ??= LR2RunFlags.HasFlag(NoHoleFlag)) return;
            float deep = 1f - Mathf.Pow(10f, -Mathf.Abs(db) / 20f);
            if (deep < _holeNow) return;                    // a deeper one is open
            _holeDeep = _holeNow = deep;
            _holeHold = hold;
            _holeBack = Mathf.Max(0.02f, back);
        }

        /// <summary>A hit or kill confirm: in both ears, never left out, and not lowered by the hole it opens.</summary>
        /// <remarks>hud30 (user 12-18 06:14: "the headshot, kill sfx are way too muted compared to sfx and bullets and all. fix that.
        /// they should be as loud as bullets."): a voice stops at volume 1, while a shot is several voices (body, crack, action,
        /// echoes). Above 1 a second copy of the clip starts with it, so a confirm can reach twice the level (+6 dB).</remarks>
        public static AudioSource PlayConfirm(AudioClip clip, float volume, float pitch, float delay)
        {
            s_confirm = true;
            try
            {
                var a = PlayClip(clip, Vector3.zero, Mathf.Min(volume, 1f), pitch, 1f, 500f, 0f, AudioCategory.Weapons, 0, delay);
                if (volume > 1.01f) PlayClip(clip, Vector3.zero, Mathf.Min(volume - 1f, 1f), pitch, 1f, 500f, 0f, AudioCategory.Weapons, 0, delay);
                return a;
            }
            finally { s_confirm = false; }
        }

        /// <summary>0..1 duck amount currently applied to ambience/footsteps/sfx.</summary>
        public static float DuckFactor { get; private set; }
        public static float HdrLoudness { get; private set; }
        public static float HdrCullThreshold { get; private set; }
        public static int ActiveTailCount => ActiveTailVoices.Count;
        public static float ListenerIndoorBlend => _listenerIndoorBlend;
        /// <summary>B430: 0..1 smoothed airborne sound factor at the listener (1.0 on Earth or inside an LR2AirVolume, 0.0 in vacuum).</summary>
        public static float ListenerAirSound => _listenerAirSound;

        /// <summary>Marks subsequent audio calls on this thread as own-suit sound (own gun, breath, boots) bypassing outside vacuum attenuation.</summary>
        internal static void BeginSuitOwn() => _suitOwnDepth++;
        internal static void EndSuitOwn() { if (_suitOwnDepth > 0) _suitOwnDepth--; }

        /// <summary>Plays a close, in-helmet 2D sound (suit breathing, leak hiss, seal click) at full clarity regardless of outside vacuum.</summary>
        public static AudioSource PlaySuitOwn(AudioClip clip, float volume, float pitch = 1f, float delay = 0f)
        {
            if (clip == null) return null;
            BeginSuitOwn();
            try { return PlayClip(clip, Vector3.zero, volume, pitch, 1f, 500f, 0f, AudioCategory.Sfx, 32, delay, null, true); }
            finally { EndSuitOwn(); }
        }
        /// <summary>The ears moved to another camera: look for the listener now, not at the next search.</summary>
        public static void ListenerChanged()
        {
            _listener = null;
            _nextListenerSearch = 0f;
            _nextListenerIndoorProbe = -1f;
        }

        public static bool HasActiveListener
        {
            get
            {
                if ((_listener == null || !_listener.isActiveAndEnabled) && Time.unscaledTime >= _nextListenerSearch)
                {
                    _nextListenerSearch = Time.unscaledTime + 0.5f;
                    _listener = null;      // side by side there are two, one of them off: a search for any can return that one
                    foreach (var l in Object.FindObjectsByType<AudioListener>())
                        if (l.isActiveAndEnabled) { _listener = l; break; }
                }
                if (_listener != null && _listener != _limiterAttachedFor && _listener.isActiveAndEnabled)
                {
                    LR2MasterLimiter.EnsureAttached(_listener);
                    _limiterAttachedFor = _listener;
                }
                return _listener != null && _listener.isActiveAndEnabled;
            }
        }

        public static bool ListenerIndoors
        {
            get
            {
                float now = Time.unscaledTime;
                if (now >= _nextListenerIndoorProbe)
                {
                    _nextListenerIndoorProbe = now + ListenerIndoorProbeInterval;
                    _listenerIndoors = HasActiveListener && IsIndoors(_listener.transform.position);
                }
                return _listenerIndoors;
            }
        }

        public static int ActiveVoiceCount
        {
            get
            {
                int count = 0;
                float now = Time.unscaledTime;
                for (int i = 0; i < Voices.Count; i++)
                {
                    AudioSource v = Voices[i];
                    if (v != null && (v.isPlaying || now < StartTime(v)))
                        count++;
                }
                return count;
            }
        }

        private static float CurrentMuffleStrength()
        {
            if (_explosionMuffleTimer <= 0f || _explosionMufflePeak <= 0f) return 0f;
            float frac = Mathf.Clamp01(_explosionMuffleTimer / LR2GunAudio.ExplosionMuffleDuration);
            return Mathf.SmoothStep(0f, 1f, frac) * _explosionMufflePeak;
        }

        private static float MuffleWorldGain
        {
            get
            {
                float m = CurrentMuffleStrength();
                return m > 0.001f ? Mathf.Lerp(1f, 0.2511886f, m) : 1f;
            }
        }

        private static float MuffleCutoffFloor
        {
            get
            {
                float m = CurrentMuffleStrength();
                return m > 0.001f ? Mathf.Lerp(22000f, 880f, Mathf.Pow(m, 0.7f)) : 22000f;
            }
        }

        public static float CategoryVolume(AudioCategory category)
        {
            if (MenuQuiet && (category == AudioCategory.Weapons || category == AudioCategory.Footsteps || category == AudioCategory.Sfx))
                return 0f;
            float muffle = MuffleWorldGain * HoleGain;
            switch (category)
            {
                case AudioCategory.UI: return LR2Settings.UiVolume;
                case AudioCategory.Music: return LR2Settings.MusicVolume;
                case AudioCategory.Weapons: return LR2Settings.SfxVolume * muffle;
                case AudioCategory.Voice: return LR2Settings.SfxVolume * (1f - DuckFactor * 0.2f) * muffle;
                case AudioCategory.Ambience: return LR2Settings.SfxVolume * 0.72f * (1f - DuckFactor * 0.85f) * muffle;
                case AudioCategory.Footsteps: return LR2Settings.SfxVolume * 0.16f * (1f - DuckFactor * 0.25f) * muffle;
                case AudioCategory.Sfx: return LR2Settings.SfxVolume * (1f - DuckFactor * 0.45f) * muffle;
                default: return LR2Settings.SfxVolume * muffle;
            }
        }

        /// <summary>Momentarily ducks non-weapon sounds (call on loud local events such as the player's gunshot).</summary>
        public static void Duck(float amount)
        {
            _manualDuck = Mathf.Clamp01(Mathf.Max(_manualDuck, amount));
            DuckFactor = Mathf.Clamp01(Mathf.Max(DuckFactor, _manualDuck));
            EnsureRoot();
        }

        /// <summary>B289: lowers the highest frequency a playing voice lets through (the air takes the highs of far sounds). The
        /// muffle of explosions can still go lower; nothing raises it again for this voice.</summary>
        public static void LimitCutoff(AudioSource src, float cutoff)
        {
            if (src == null || cutoff >= 21500f) return;
            float baseCut = VoiceBaseCutoffs.TryGetValue(src, out float c) ? Mathf.Min(c, cutoff) : cutoff;
            VoiceBaseCutoffs[src] = baseCut;
            if (Filters.TryGetValue(src, out AudioLowPassFilter lpf) && lpf != null)
            {
                float eff = Mathf.Min(baseCut, MuffleCutoffFloor);
                lpf.enabled = eff < 21500f;
                lpf.cutoffFrequency = eff;
            }
        }

        /// <summary>Applies a temporary -12 dB world muffle, low-pass sweep, and quiet 3.45 kHz ear ring.</summary>
        public static void TriggerExplosionMuffle(float strength, AudioClip ringClip)
        {
            if (!LR2GunAudio.EnableExplosionEarRing || strength <= 0.01f) return;
            EnsureRoot();

            float clamped = Mathf.Clamp01(strength);
            _explosionMufflePeak = Mathf.Max(CurrentMuffleStrength(), clamped);
            _explosionMuffleTimer = LR2GunAudio.ExplosionMuffleDuration;

            if (ringClip != null && LR2GunAudio.ExplosionRingVolume > 0.0001f)
            {
                if (_explosionRingVoice != null && _explosionRingVoice.isPlaying)
                    _explosionRingVoice.Stop();
                _explosionRingVoice = PlayClipCore(
                    ringClip, "explosion.ring", Vector3.zero,
                    LR2GunAudio.ExplosionRingVolume * clamped, 1f, 1f, 500f, 0f,
                    AudioCategory.Sfx, 26, 0f, null, true,
                    forceTailRoute: false, tailIndoorsOverride: null,
                    isPairedCrossfade: false, isInteriorLayer: false, indoorWeight: 0f,
                    consumeTailRouterSlot: false, bypassExplosionMuffle: true);
            }
        }

        /// <summary>Clears any active post-explosion ear muffle and tinnitus ring (used on killcam transitions and respawn).</summary>
        public static void ClearExplosionMuffle()
        {
            if (!BlastAudioFixEnabled) return;
            _explosionMuffleTimer = 0f;
            _explosionMufflePeak = 0f;
            if (_explosionRingVoice != null)
            {
                if (_explosionRingVoice.isPlaying) _explosionRingVoice.Stop();
                _explosionRingVoice = null;
            }
        }

        internal static void TickDuck(float dt)
        {
            if (dt <= 0f) return;

            _manualDuck = Mathf.MoveTowards(_manualDuck, 0f, DuckRecovery * dt);
            if (_holeHold > 0f) _holeHold -= dt;
            else if (_holeNow > 0f) _holeNow = Mathf.MoveTowards(_holeNow, 0f, _holeDeep / _holeBack * dt);
            _hdrImpulse = Mathf.MoveTowards(_hdrImpulse, 0f, HdrDecayRate * dt);
            HdrLoudness = Mathf.Lerp(HdrLoudness, _hdrImpulse, 1f - Mathf.Exp(-14f * dt));
            float hdrDuck = LR2GunAudio.EnableHdrMixing ? Mathf.Clamp01((HdrLoudness - 0.14f) * 0.85f) : 0f;
            DuckFactor = Mathf.Clamp01(Mathf.Max(hdrDuck, _manualDuck));
            HdrCullThreshold = LR2GunAudio.EnableHdrMixing ? Mathf.Clamp01((HdrLoudness - 0.36f) * 0.34f) : 0f;

            // Cache listener indoor state at <= 4 Hz and smooth the crossfade blend.
            bool targetIndoors = ListenerIndoors;
            _listenerIndoorBlend = Mathf.MoveTowards(_listenerIndoorBlend, targetIndoors ? 1f : 0f, dt * 4f);

            // B430: smooth airlock sound transition between outside thin air/vacuum and pressurized LR2AirVolume boxes.
            if (LR2World.SoundFactor >= 0.999f && !LR2.World.LR2AirVolume.HasAny)
            {
                _listenerAirSound = 1f;
                _listenerAirInit = false;
            }
            else
            {
                float targetAirSound = LR2.World.LR2AirVolume.SoundAt(ListenerPosition);
                if (!_listenerAirInit) { _listenerAirSound = targetAirSound; _listenerAirInit = true; }
                else _listenerAirSound = Mathf.MoveTowards(_listenerAirSound, targetAirSound, dt * 1.8f);
            }

            if (_explosionMuffleTimer > 0f)
                _explosionMuffleTimer = Mathf.Max(0f, _explosionMuffleTimer - dt);

            float muffleFloor = MuffleCutoffFloor;
            bool mufflingNow = muffleFloor < 21500f;
            if (mufflingNow || _wasMufflingLastFrame)
            {
                for (int i = 0; i < Voices.Count; i++)
                {
                    AudioSource v = Voices[i];
                    if (v == null || !v.isPlaying || v == _explosionRingVoice) continue;
                    if (VoiceCategories.TryGetValue(v, out AudioCategory cat) && (cat == AudioCategory.UI || cat == AudioCategory.Music))
                        continue;
                    if (ActiveTailVoices.ContainsKey(v)) continue;
                    if (Filters.TryGetValue(v, out AudioLowPassFilter lpf) && lpf != null)
                    {
                        float baseCut = VoiceBaseCutoffs.TryGetValue(v, out float c) ? c : 22000f;
                        float eff = Mathf.Min(baseCut, muffleFloor);
                        lpf.enabled = eff < 21500f;
                        lpf.cutoffFrequency = eff;
                    }
                }
            }
            _wasMufflingLastFrame = mufflingNow;

            if (ActiveTailVoices.Count > 0)
            {
                float now = Time.unscaledTime;
                TailKeysScratch.Clear();
                ExpiredTailsScratch.Clear();
                foreach (var kv in ActiveTailVoices)
                    TailKeysScratch.Add(kv.Key);

                for (int i = 0; i < TailKeysScratch.Count; i++)
                {
                    AudioSource src = TailKeysScratch[i];
                    if (!ActiveTailVoices.TryGetValue(src, out TailVoiceState state)) continue;
                    bool finishedPlaying = src == null || (!src.isPlaying && now >= StartTime(src) + 0.05f);
                    bool faded = state.FadeStart > 0f && now >= state.FadeStart + TailFadeSeconds;
                    if (faded && src != null) src.Stop();
                    if (now >= state.EndTime && state.FadeStart <= 0f || finishedPlaying || faded)
                    {
                        ExpiredTailsScratch.Add(src);
                        continue;
                    }
                    float giveWay = state.FadeStart > 0f ? 1f - (now - state.FadeStart) / TailFadeSeconds : 1f;

                    if (!state.IgnoreOcclusion && state.SpatialBlend > 0.5f && now >= state.NextDepthCheckAt)
                    {
                        state.NextDepthCheckAt = now + TailDepthUpdateInterval;
                        float dv = 1f;
                        float dc = 22000f;
                        ApplyDepth(src.transform.position, ref dv, ref dc);
                        state.DepthVolume = dv;
                        state.DepthCutoff = dc;
                    }

                    float liveIndoor = LR2GunAudio.EnableSpaceAwareTails
                        ? Mathf.Clamp01(0.55f * state.ShooterIndoorWeight + 0.45f * _listenerIndoorBlend)
                        : state.ShooterIndoorWeight;
                    float pairGain = state.IsPairedCrossfade
                        ? (state.IsInteriorClip ? liveIndoor : (1f - liveIndoor))
                        : 1f;

                    float targetCutoff = Mathf.Min(state.DepthCutoff, muffleFloor);
                    state.CurrentCutoff = Mathf.Lerp(state.CurrentCutoff, targetCutoff, 1f - Mathf.Exp(-14f * dt));
                    ActiveTailVoices[src] = state;

                    if (Filters.TryGetValue(src, out AudioLowPassFilter lpf) && lpf != null)
                    {
                        lpf.enabled = state.CurrentCutoff < 21500f;
                        lpf.cutoffFrequency = state.CurrentCutoff;
                    }
                    if (ReverbFilters.TryGetValue(src, out AudioReverbFilter rev) && rev != null)
                        ApplyTailReverb(rev, liveIndoor);

                    src.volume = Mathf.Clamp01(state.BaseVolume * pairGain * state.DepthVolume * CategoryVolume(state.Category) * giveWay);
                }

                for (int i = 0; i < ExpiredTailsScratch.Count; i++)
                {
                    AudioSource expired = ExpiredTailsScratch[i];
                    if (ActiveTailVoices.TryGetValue(expired, out TailVoiceState st) && ActiveTailVoices.Remove(expired))
                    {
                        if (st.ConsumesRouterSlot && _tailRouter != null)
                            _tailRouter.NotifyTailEnded();
                    }
                }
                TailKeysScratch.Clear();
                ExpiredTailsScratch.Clear();
            }
        }

        public static AudioSource PlayAt(SoundSet set, Vector3 position, float volumeScale = 1f, float delay = 0f,
            bool ignoreOcclusion = false, float pitchMultiplier = 1f)
        {
            if (set == null || !set.IsValid) return null;
            return PlayClip(set.Pick(), position, set.volume * volumeScale, set.PickPitch() * pitchMultiplier, set.minDistance, set.maxDistance,
                set.spatialBlend, set.category, set.priority, delay, null, ignoreOcclusion);
        }

        /// <summary>
        /// B292 (user 12-18: "the 3d footstep sound is very faint. make it more audible, but also keep it as realistic as
        /// possible"): a step of somebody else. Measured before: a walking soldier 8 m away played 33 dB under full scale and was
        /// gone at 28 m. Now it is 2.4 times as loud at the source, falls off over 40 m in place of 28 m (about +11 dB at 8 m),
        /// keeps more of its grit close by and turns dull with distance. The footstep group itself, the own steps, the ducking
        /// under gunfire and what the bots hear are as before. Same two random draws as <see cref="PlayAt"/>.
        /// </summary>
        public static AudioSource PlayFootstepOther(SoundSet set, Vector3 position, float volumeScale)
        {
            if (set == null || !set.IsValid) return null;
            s_otherStep = true;
            try
            {
                return PlayClip(set.Pick(), position, set.volume * volumeScale * OtherStepGain, set.PickPitch(),
                    Mathf.Max(set.minDistance, OtherStepMin), Mathf.Max(set.maxDistance, OtherStepMax), set.spatialBlend, set.category, set.priority);
            }
            finally { s_otherStep = false; }
        }

        private const float OtherStepGain = 2.4f, OtherStepMin = 2.5f, OtherStepMax = 40f;
        private static bool s_otherStep;

        public static AudioSource Play2D(SoundSet set, float volumeScale = 1f, float delay = 0f)
        {
            if (set == null || !set.IsValid) return null;
            return PlayClip(set.Pick(), Vector3.zero, set.volume * volumeScale, set.PickPitch(), 1f, 500f, 0f, set.category,
                set.priority, delay, null);
        }

        public static AudioSource PlayAttached(SoundSet set, Transform parent, float volumeScale = 1f)
        {
            if (set == null || !set.IsValid || parent == null) return null;
            return PlayClip(set.Pick(), parent.position, set.volume * volumeScale, set.PickPitch(), set.minDistance, set.maxDistance,
                set.spatialBlend, set.category, set.priority, 0f, parent);
        }

        /// <summary>Plays a 3D sound delayed by its travel time to the listener (distant gunfire arrives late).</summary>
        public static AudioSource PlayAtWithTravelTime(SoundSet set, Vector3 position, Vector3 listener, float volumeScale = 1f)
        {
            float delay = Vector3.Distance(position, listener) / LR2World.SpeedOfSound;
            return PlayAt(set, position, volumeScale, delay);
        }

        /// <summary>Plays an environmental weapon tail gated and balanced through <see cref="WeaponSoundTailRouter"/>.</summary>
        public static AudioSource PlayWeaponTail(AudioClip clip, Vector3 position, float volume, float minDistance, float maxDistance, bool indoors)
        {
            return PlayClipCore(clip, "tail", position, volume, LR2GunAudio.NextFloat(0.96f, 1.04f), minDistance, maxDistance, 1f,
                AudioCategory.Weapons, 150, 0f, null, false, forceTailRoute: true, tailIndoorsOverride: indoors,
                isPairedCrossfade: false, isInteriorLayer: indoors, indoorWeight: indoors ? 1f : 0f,
                consumeTailRouterSlot: true, bypassExplosionMuffle: false);
        }

        /// <summary>Plays space-aware weapon tail (single or paired exterior/interior crossfade under one router slot).</summary>
        public static AudioSource PlayWeaponTailWithSpace(
            AudioClip primaryClip, AudioClip interiorClip, Vector3 position,
            float primaryVolume, float interiorVolume, float minDistance, float maxDistance,
            float indoorWeight, float pitch, float delay, bool isLocalPlayer)
        {
            bool paired = interiorClip != null && primaryClip != null && interiorClip != primaryClip;
            bool primaryIsInterior = !paired && indoorWeight >= 0.5f;
            int prio = isLocalPlayer ? 88 : 150;

            AudioSource primary = PlayClipCore(
                primaryClip, paired ? "shot.tail.ext" : "shot.tail", position,
                primaryVolume, pitch, minDistance, maxDistance, 1f,
                AudioCategory.Weapons, prio, delay, null, false,
                forceTailRoute: true, tailIndoorsOverride: indoorWeight >= 0.5f,
                isPairedCrossfade: paired, isInteriorLayer: primaryIsInterior,
                indoorWeight: indoorWeight, consumeTailRouterSlot: true, bypassExplosionMuffle: false, ownGun: isLocalPlayer);

            if (paired && primary != null)
            {
                PlayClipCore(
                    interiorClip, "shot.tail.int", position,
                    interiorVolume, pitch, minDistance, maxDistance, 1f,
                    AudioCategory.Weapons, prio + 2, delay, null, false,
                    forceTailRoute: true, tailIndoorsOverride: true,
                    isPairedCrossfade: true, isInteriorLayer: true,
                    indoorWeight: indoorWeight, consumeTailRouterSlot: false, bypassExplosionMuffle: false);
            }
            return primary;
        }

        public static AudioSource PlayClip(AudioClip clip, Vector3 position, float volume, float pitch, float minDistance,
            float maxDistance, float spatialBlend, AudioCategory category, int priority = 128, float delay = 0f, Transform parent = null,
            bool ignoreOcclusion = false)
        {
            return PlayClipCore(clip, null, position, volume, pitch, minDistance, maxDistance, spatialBlend, category, priority,
                delay, parent, ignoreOcclusion, forceTailRoute: false, tailIndoorsOverride: null,
                isPairedCrossfade: false, isInteriorLayer: false, indoorWeight: 0f,
                consumeTailRouterSlot: true, bypassExplosionMuffle: false);
        }

        internal static AudioSource PlayClipWithTag(AudioClip clip, string tag, Vector3 position, float volume, float pitch, float minDistance,
            float maxDistance, float spatialBlend, AudioCategory category, int priority, float delay, Transform parent, bool ignoreOcclusion)
        {
            return PlayClipCore(clip, tag, position, volume, pitch, minDistance, maxDistance, spatialBlend, category, priority,
                delay, parent, ignoreOcclusion, forceTailRoute: false, tailIndoorsOverride: null,
                isPairedCrossfade: false, isInteriorLayer: false, indoorWeight: 0f,
                consumeTailRouterSlot: true, bypassExplosionMuffle: false);
        }

        private static bool? s_soundLog;      // -lr2SoundLog: every sound that is asked for, for checks without ears

        private static AudioSource PlayClipCore(AudioClip clip, string tag, Vector3 position, float volume, float pitch, float minDistance,
            float maxDistance, float spatialBlend, AudioCategory category, int priority, float delay, Transform parent,
            bool ignoreOcclusion, bool forceTailRoute, bool? tailIndoorsOverride,
            bool isPairedCrossfade, bool isInteriorLayer, float indoorWeight, bool consumeTailRouterSlot, bool bypassExplosionMuffle,
            bool ownGun = false)
        {
            if (clip == null) return null;
            EnsureRoot();
            if (s_soundLog ??= LR2RunFlags.HasFlag("-lr2SoundLog"))
                Debug.Log(System.FormattableString.Invariant($"[LR2] SND t={Time.time:F2} {clip.name} {category} vol={volume:F2} pitch={pitch:F2} blend={spatialBlend:F2} delay={delay:F2} at={position.x:F1},{position.y:F1},{position.z:F1}"));
            Vector3 emitterPos = parent != null ? parent.position : position;
            float worldDist = spatialBlend > 0.01f ? Vector3.Distance(ListenerPosition, emitterPos) : 0f;

            bool isTail = forceTailRoute || (category == AudioCategory.Weapons && IsKnownTailClip(clip));
            float vol = volume;
            bool tailReserved = false;
            float tailEndTime = 0f;
            bool indoorsForTail = false;
            if (isTail && _tailRouter != null)
            {
                if (consumeTailRouterSlot)
                {
                    if (ownGun && _tailRouter.IsFull) FadeOldestTail();
                    if (!_tailRouter.CanPlay(Time.unscaledTime, ownGun))
                    {
                        LogCapture(clip, tag, category, vol, pitch, delay, worldDist, true, false, false);
                        return null;
                    }
                    tailReserved = true;
                }
                indoorsForTail = tailIndoorsOverride ?? (IsKnownInteriorClip(clip) || ListenerIndoors);
                vol *= _tailRouter.Gain(indoorsForTail);
                tailEndTime = Time.unscaledTime + delay + LR2AudioStats.GetAudibleTailSeconds(clip, 0.85f);
            }

            float distGain = spatialBlend <= 0.01f ? 1f : EvaluateDistanceGain(worldDist, minDistance, maxDistance);
            float perceived = Mathf.Clamp01(vol * distGain * HdrCategoryWeight(category));
            if (LR2GunAudio.EnableHdrMixing && category != AudioCategory.UI && category != AudioCategory.Music && priority >= 100)
            {
                int activeCount = ActiveVoiceCount;
                float cullFloor = HdrCullThreshold;
                if (activeCount >= 28)
                    cullFloor = Mathf.Max(cullFloor, Mathf.Lerp(0.03f, 0.24f, (activeCount - 28) / 12f));
                if (perceived < cullFloor)
                {
                    if (tailReserved && _tailRouter != null) _tailRouter.CancelReservation();
                    LogCapture(clip, tag, category, vol, pitch, delay, worldDist, isTail, false, true);
                    return null;
                }
            }

            AudioSource src = GetVoice(priority, perceived);
            if (src == null)
            {
                // B65 / D39: Release reserved tail slot immediately when voice allocation fails under pool saturation.
                if (tailReserved && _tailRouter != null) _tailRouter.CancelReservation();
                LogCapture(clip, tag, category, vol, pitch, delay, worldDist, isTail, false, true);
                return null;
            }

            var t = src.transform;
            t.SetParent(parent != null ? parent : _root, false);
            if (parent != null) t.localPosition = Vector3.zero;
            else t.position = position;

            float depthVol = 1f;
            float depthCutoff = 22000f;
            if (!ignoreOcclusion && spatialBlend > 0.5f && category != AudioCategory.UI && category != AudioCategory.Music)
                ApplyDepth(emitterPos, ref depthVol, ref depthCutoff);

            // B430: outside thin air or vacuum muffles and quiets external sounds, leaving close ground/suit vibration.
            if (_suitOwnDepth == 0 && !s_confirm && category != AudioCategory.UI && category != AudioCategory.Music
                && (LR2World.SoundFactor < 0.999f || LR2.World.LR2AirVolume.HasAny))
            {
                float emitterAir = spatialBlend > 0.01f ? LR2.World.LR2AirVolume.SoundAt(emitterPos) : _listenerAirSound;
                float airLink = Mathf.Min(_listenerAirSound, emitterAir);
                if (airLink < 0.999f)
                {
                    float groundRange = category == AudioCategory.Weapons ? 42f : category == AudioCategory.Footsteps ? 16f : 24f;
                    float g01 = Mathf.Clamp01(1f - worldDist / groundRange);
                    float groundLink = g01 * g01;
                    float groundGain = groundLink * (category == AudioCategory.Weapons ? 0.34f : category == AudioCategory.Footsteps ? 0.28f : 0.22f);
                    depthVol *= Mathf.Lerp(groundGain, 1f, airLink);
                    float vacCutoff = Mathf.Lerp(260f, 520f, groundLink);
                    float airCutoff = Mathf.Lerp(vacCutoff, 22000f, airLink * airLink);
                    depthCutoff = Mathf.Min(depthCutoff, airCutoff);
                }
            }

            float baseCutoff = depthCutoff;
            if (category == AudioCategory.Footsteps)
            {
                // Soften harsh upper-mid / treble concrete heel transients while preserving step timing
                // B292: somebody else's step keeps its grit close by (6.5 kHz) and turns into a dull thud far off (3.2 kHz at 30 m)
                baseCutoff = Mathf.Min(baseCutoff, s_otherStep ? Mathf.Lerp(6500f, 3200f, Mathf.InverseLerp(5f, 30f, worldDist)) : 4800f);
                priority = Mathf.Max(priority, s_otherStep ? 150 : 175);
            }
            else if (category == AudioCategory.Voice)
            {
                // Restrained, mask-muffled vocal presence for suppressed agony grunts
                baseCutoff = Mathf.Min(baseCutoff, 3200f);
            }

            float effectiveCutoff = bypassExplosionMuffle || category == AudioCategory.UI || category == AudioCategory.Music
                ? baseCutoff
                : Mathf.Min(baseCutoff, MuffleCutoffFloor);

            float catVol = bypassExplosionMuffle
                ? (MenuQuiet ? 0f : LR2Settings.SfxVolume)
                : CategoryVolume(category);

            if (isTail)
            {
                if (ActiveTailVoices.TryGetValue(src, out TailVoiceState prevTail) && ActiveTailVoices.Remove(src))
                {
                    if (prevTail.ConsumesRouterSlot && _tailRouter != null) _tailRouter.NotifyTailEnded();
                }
                ActiveTailVoices[src] = new TailVoiceState
                {
                    EndTime = tailEndTime,
                    ConsumesRouterSlot = tailReserved,
                    IsPairedCrossfade = isPairedCrossfade,
                    IsInteriorClip = isInteriorLayer,
                    ShooterIndoorWeight = indoorWeight,
                    BaseVolume = vol,
                    Category = category,
                    SpatialBlend = spatialBlend,
                    IgnoreOcclusion = ignoreOcclusion,
                    NextDepthCheckAt = Time.unscaledTime + TailDepthUpdateInterval,
                    DepthVolume = depthVol,
                    DepthCutoff = baseCutoff,
                    CurrentCutoff = effectiveCutoff
                };
            }
            else if (ActiveTailVoices.TryGetValue(src, out TailVoiceState oldTail) && ActiveTailVoices.Remove(src))
            {
                if (oldTail.ConsumesRouterSlot && _tailRouter != null) _tailRouter.NotifyTailEnded();
            }

            if (LR2GunAudio.EnableHdrMixing && !bypassExplosionMuffle && (category == AudioCategory.Weapons || category == AudioCategory.Sfx))
            {
                float hdrWeight = category == AudioCategory.Weapons ? 1f : 0.7f;
                float contrib = perceived * hdrWeight;
                _hdrImpulse = Mathf.Min(1.5f, Mathf.Max(_hdrImpulse, contrib) + contrib * 0.20f);
            }

            float pairFactor = isPairedCrossfade ? (isInteriorLayer ? indoorWeight : (1f - indoorWeight)) : 1f;
            float finalVol = Mathf.Clamp01(vol * pairFactor * depthVol * catVol);

            src.clip = clip;
            src.volume = finalVol;
            src.pitch = pitch;
            src.spatialBlend = spatialBlend;
            src.minDistance = minDistance;
            src.maxDistance = Mathf.Max(minDistance + 0.1f, maxDistance);
            src.priority = priority;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff);
            src.dopplerLevel = 0f;
            src.spread = spatialBlend > 0.5f ? 25f : 0f;
            src.reverbZoneMix = spatialBlend > 0.5f ? 1f : 0f;
            src.ignoreListenerPause = category == AudioCategory.UI;
            src.loop = false;

            VoiceBaseCutoffs[src] = baseCutoff;
            VoiceAudibilities[src] = perceived;
            VoiceCategories[src] = category;

            if (Filters.TryGetValue(src, out AudioLowPassFilter lpf) && lpf != null)
            {
                lpf.enabled = effectiveCutoff < 21500f;
                lpf.cutoffFrequency = effectiveCutoff;
            }
            if (ReverbFilters.TryGetValue(src, out AudioReverbFilter rev) && rev != null)
            {
                if (isTail && LR2GunAudio.EnableSpaceAwareTails)
                    ApplyTailReverb(rev, indoorWeight);
                else
                    rev.enabled = false;
            }

            if (delay > 0.001f) src.PlayDelayed(delay);
            else src.Play();
            StartTimes[src] = Time.unscaledTime + delay;
            LogCapture(clip, tag, category, finalVol, pitch, delay, worldDist, isTail, tailReserved || !consumeTailRouterSlot || !isTail, false);
            return src;
        }

        /// <summary>
        /// B240: in held fire every shot of the listener's own gun has its echo, and the oldest one gives way to it. Before this
        /// four echoes played and the next ten shots had none, so the sound of a burst fell in and out.
        /// </summary>
        private static void FadeOldestTail()
        {
            AudioSource oldest = null;
            float oldestStart = float.MaxValue;
            foreach (var kv in ActiveTailVoices)
            {
                if (!kv.Value.ConsumesRouterSlot || kv.Key == null) continue;
                float start = StartTime(kv.Key);
                if (start < oldestStart) { oldestStart = start; oldest = kv.Key; }
            }
            if (oldest == null) return;

            // the indoor and the outdoor half of one echo go together
            Vector3 at = oldest.transform.position;
            bool paired = ActiveTailVoices[oldest].IsPairedCrossfade;
            TailKeysScratch.Clear();
            TailKeysScratch.Add(oldest);
            if (paired)
                foreach (var kv in ActiveTailVoices)
                    if (kv.Key != null && kv.Key != oldest && kv.Value.IsPairedCrossfade && !kv.Value.ConsumesRouterSlot && kv.Value.FadeStart <= 0f &&
                        Mathf.Abs(StartTime(kv.Key) - oldestStart) < 0.005f && (kv.Key.transform.position - at).sqrMagnitude < 0.01f)
                        TailKeysScratch.Add(kv.Key);
            for (int i = 0; i < TailKeysScratch.Count; i++)
            {
                TailVoiceState state = ActiveTailVoices[TailKeysScratch[i]];
                if (state.ConsumesRouterSlot && _tailRouter != null) _tailRouter.NotifyTailEnded();
                state.ConsumesRouterSlot = false;
                state.FadeStart = Time.unscaledTime;
                ActiveTailVoices[TailKeysScratch[i]] = state;
            }
            TailKeysScratch.Clear();
        }

        private static void ApplyTailReverb(AudioReverbFilter rev, float indoorWeight)
        {
            if (indoorWeight < 0.20f)
            {
                rev.enabled = false;
                return;
            }
            rev.enabled = true;
            rev.reverbPreset = AudioReverbPreset.User;
            rev.dryLevel = 0f;
            rev.room = Mathf.Lerp(-2600f, -650f, indoorWeight);
            rev.roomHF = Mathf.Lerp(-1900f, -450f, indoorWeight);
            rev.decayTime = Mathf.Lerp(0.45f, 1.35f, indoorWeight);
            rev.reflectionsLevel = Mathf.Lerp(-1800f, -380f, indoorWeight);
            rev.reverbLevel = Mathf.Lerp(-2200f, -420f, indoorWeight);
        }

        private static float EvaluateDistanceGain(float distance, float minDist, float maxDist)
        {
            float span = Mathf.Max(0.1f, maxDist - minDist);
            if (distance <= minDist) return 1f;
            if (distance >= maxDist) return 0f;
            float t = Mathf.Clamp01((distance - minDist) / span);
            return Mathf.Clamp01(Rolloff.Evaluate(t));
        }

        private static float HdrCategoryWeight(AudioCategory category)
        {
            switch (category)
            {
                case AudioCategory.Weapons: return 1.0f;
                case AudioCategory.Sfx: return 0.72f;
                case AudioCategory.Voice: return 0.55f;
                case AudioCategory.Footsteps: return 0.28f;
                case AudioCategory.Ambience: return 0.22f;
                default: return 0.5f;
            }
        }

        private static bool IsKnownTailClip(AudioClip clip)
        {
            if (KnownTailClips.TryGetValue(clip, out bool cached)) return cached;
            bool isTail = clip.name.IndexOf("tail", System.StringComparison.OrdinalIgnoreCase) >= 0;
            KnownTailClips[clip] = isTail;
            return isTail;
        }

        private static bool IsKnownInteriorClip(AudioClip clip)
        {
            if (KnownInteriorClips.TryGetValue(clip, out bool cached)) return cached;
            bool isInt = clip.name.IndexOf("interior", System.StringComparison.OrdinalIgnoreCase) >= 0;
            KnownInteriorClips[clip] = isInt;
            return isInt;
        }

        private static void LogCapture(AudioClip clip, string tag, AudioCategory category, float volume, float pitch, float delay, float distance, bool isTail, bool tailAccepted, bool voiceDropped)
        {
            if (!LR2AudioCapture.IsEnabled) return;
            string setName = !string.IsNullOrEmpty(tag) ? tag : category.ToString();
            LR2AudioCapture.LogEvent(clip != null ? clip.name : string.Empty, setName, volume, pitch, delay, distance, isTail, tailAccepted, voiceDropped);
        }

        /// <summary>For a looping source outside the voice pool: the same fall-off with distance as every one-off sound.</summary>
        public static void UseDistanceCurve(AudioSource src)
        {
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff);
        }

        /// <summary>The walls and the air between the listener and a point, for such a source.</summary>
        public static void Depth(Vector3 emitter, ref float volume, ref float cutoff) => ApplyDepth(emitter, ref volume, ref cutoff);

        /// <summary>Occlusion + air absorption for a world-space emitter.</summary>
        private static void ApplyDepth(Vector3 emitter, ref float volume, ref float cutoff)
        {
            Vector3 listener = ListenerPosition;
            float dist = Vector3.Distance(listener, emitter);
            cutoff = Mathf.Lerp(22000f, AbsorptionMinCutoff, Mathf.Clamp01(dist / Mathf.Max(1f, AbsorptionDistance)));
            if (dist < 0.75f) return;

            int mask = LR2Layers.EnvironmentMask;
            bool direct = Physics.Linecast(listener, emitter, mask, QueryTriggerInteraction.Ignore);
            if (!direct) return;
            bool high = Physics.Linecast(listener + Vector3.up * 0.6f, emitter + Vector3.up * 1.2f, mask, QueryTriggerInteraction.Ignore);
            if (high)
            {
                volume *= OcclusionVolume;
                cutoff = Mathf.Min(cutoff, OcclusionCutoff);
            }
            else
            {
                volume *= Mathf.Lerp(OcclusionVolume, 1f, 0.55f);
                cutoff = Mathf.Min(cutoff, PartialOcclusionCutoff);
            }
        }

        /// <summary>
        /// True when enclosed under a roof/canopy (P1/B36/A21): direction-independent 5-ray hemisphere probe
        /// (straight up + 4 compass diagonals tilted 30 deg from vertical, 22 m) so rooms, doorways and courtyards
        /// classify consistently regardless of facing.
        /// </summary>
        public static bool IsIndoors(Vector3 position)
        {
            Vector3 p = position + Vector3.up * 0.5f;
            int mask = LR2Layers.EnvironmentMask;
            if (!Physics.Raycast(p, Vector3.up, 22f, mask, QueryTriggerInteraction.Ignore))
                return false;
            int hits = 0;
            const float tilt = 0.58f; // ~30 deg off vertical
            if (Physics.Raycast(p, (Vector3.up + Vector3.forward * tilt).normalized, 22f, mask, QueryTriggerInteraction.Ignore)) hits++;
            if (Physics.Raycast(p, (Vector3.up - Vector3.forward * tilt).normalized, 22f, mask, QueryTriggerInteraction.Ignore)) hits++;
            if (Physics.Raycast(p, (Vector3.up + Vector3.right * tilt).normalized, 22f, mask, QueryTriggerInteraction.Ignore)) hits++;
            if (Physics.Raycast(p, (Vector3.up - Vector3.right * tilt).normalized, 22f, mask, QueryTriggerInteraction.Ignore)) hits++;
            return hits >= 2;
        }

        /// <summary>World position of the active AudioListener (the local player's camera in game).</summary>
        public static Vector3 ListenerPosition
        {
            get
            {
                return HasActiveListener ? _listener.transform.position : Vector3.zero;
            }
        }

        private static AnimationCurve Rolloff
        {
            get
            {
                if (_rolloff == null)
                {
                    _rolloff = new AnimationCurve(
                        new Keyframe(0f, 1f, 0f, -3.5f),
                        new Keyframe(0.08f, 0.62f, -2.6f, -2.6f),
                        new Keyframe(0.25f, 0.3f, -1.0f, -1.0f),
                        new Keyframe(0.6f, 0.08f, -0.3f, -0.3f),
                        new Keyframe(1f, 0f, -0.1f, 0f));
                }
                return _rolloff;
            }
        }

        private static void EnsureRoot()
        {
            if (_root != null) return;
            var go = new GameObject("[LR2 Audio]");
            go.AddComponent<LR2AudioDriver>();
            _tailRouter = go.AddComponent<WeaponSoundTailRouter>();
            _root = go.transform;
            Voices.Clear();
            Filters.Clear();
            ReverbFilters.Clear();
            StartTimes.Clear();
            VoiceBaseCutoffs.Clear();
            VoiceAudibilities.Clear();
            VoiceCategories.Clear();
            ActiveTailVoices.Clear();
        }

        /// <summary>B290: makes all voices while a map loads. Each has a low pass and a reverb filter, and making a few of them at the
        /// first shots of a match took up to 47 ms.</summary>
        public static void Prewarm()
        {
            EnsureRoot();
            while (Voices.Count < MaxVoices) NewVoice();
            LR2PistolShot.Prepare();             // the open pistol shot is made here and not at its first round (12-22)
        }

        private static AudioSource NewVoice()
        {
            var go = new GameObject("Voice");
            go.SetActive(false);                 // or the new source starts to play with no clip and writes a warning
            go.transform.SetParent(_root, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            var lpf = go.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency = 22000f;
            lpf.lowpassResonanceQ = 1f;
            lpf.enabled = false;
            var rev = go.AddComponent<AudioReverbFilter>();
            rev.enabled = false;
            go.SetActive(true);
            Voices.Add(src);
            Filters[src] = lpf;
            ReverbFilters[src] = rev;
            return src;
        }

        private static AudioSource GetVoice(int priority, float perceivedAudibility)
        {
            EnsureRoot();
            for (int i = Voices.Count - 1; i >= 0; i--)
            {
                var v = Voices[i];
                if (v == null)
                {
                    Voices.RemoveAt(i);
                    continue;
                }
                if (!v.isPlaying && Time.unscaledTime >= StartTime(v)) return v;
            }

            if (Voices.Count < MaxVoices) return NewVoice();

            // Steal the lowest-priority (highest priority integer), quietest/oldest active voice eligible for preemption.
            AudioSource victim = null;
            int victimPriority = priority - 1;
            float victimScore = float.MaxValue;
            for (int i = 0; i < Voices.Count; i++)
            {
                AudioSource v = Voices[i];
                if (v == null || v.priority < priority) continue;
                float aud = VoiceAudibilities.TryGetValue(v, out float a) ? a : 0.5f;
                float age = Mathf.Max(0f, Time.unscaledTime - StartTime(v));
                float score = aud - Mathf.Min(0.25f, age * 0.12f);
                if (v.priority > victimPriority || (v.priority == victimPriority && score < victimScore))
                {
                    victimPriority = v.priority;
                    victimScore = score;
                    victim = v;
                }
            }
            if (victim != null)
            {
                if (victim == _explosionRingVoice && priority > victim.priority) return null;
                victim.Stop();
                // B61 A26: Immediately release tail slot if the stolen voice was playing a weapon tail.
                if (ActiveTailVoices.TryGetValue(victim, out TailVoiceState st) && ActiveTailVoices.Remove(victim))
                {
                    if (st.ConsumesRouterSlot && _tailRouter != null) _tailRouter.NotifyTailEnded();
                }
            }
            return victim;
        }

        /// <summary>Verifies tail reservation rollback under simulated voice-allocation failure (B65 / D39).</summary>
        public static bool VerifyTailReservationRollback(out int activeAfterReserve, out int activeAfterRollback)
        {
            var tempGo = new GameObject("[TailRollbackCheck]");
            var router = tempGo.AddComponent<WeaponSoundTailRouter>();
            int before = router.ActiveTailCount;
            bool reserved = router.CanPlay(Time.unscaledTime + 10f);
            activeAfterReserve = router.ActiveTailCount;
            if (reserved) router.CancelReservation();
            activeAfterRollback = router.ActiveTailCount;
            Object.DestroyImmediate(tempGo);
            return reserved && activeAfterReserve == before + 1 && activeAfterRollback == before;
        }

        /// <summary>Verifies P1/B36 indoor vs outdoor tail gain separation (3-6 dB) and concurrent tail overlap cap (&lt;= 4).</summary>
        public static bool VerifyIndoorOutdoorTailContrast(out float indoorGain, out float outdoorGain, out float separationDb, out int maxAccepted)
        {
            var tempGo = new GameObject("[TailContrastCheck]");
            var router = tempGo.AddComponent<WeaponSoundTailRouter>();
            indoorGain = router.Gain(true);
            outdoorGain = router.Gain(false);
            separationDb = 20f * Mathf.Log10(Mathf.Max(1e-4f, indoorGain) / Mathf.Max(1e-4f, outdoorGain));
            maxAccepted = 0;
            float t = Time.unscaledTime + 100f;
            for (int i = 0; i < 8; i++)
            {
                if (router.CanPlay(t + i * 0.1f)) maxAccepted++;
            }
            for (int i = 0; i < maxAccepted; i++) router.NotifyTailEnded();
            int afterDrain = router.ActiveTailCount;
            Object.DestroyImmediate(tempGo);
            return separationDb >= 3.0f && separationDb <= 6.0f && maxAccepted >= 3 && maxAccepted <= 4 && afterDrain == 0;
        }

        public static bool VerifyTailSustainedFire(out int acceptedPlayer, out int acceptedNpc, out bool timestampBlocked)
        {
            var tempGo = new GameObject("LR2Audio_TailSustainedTest");
            var router = tempGo.AddComponent<WeaponSoundTailRouter>();
            float t = 100f;

            // Check delayed NPC tail (0.4s delay) does not block immediate player tail (0.1s later).
            router.CanPlay(t + 0.4f);
            timestampBlocked = !router.CanPlay(t + 0.1f);
            router.CancelReservation();
            if (!timestampBlocked) router.CancelReservation();

            // 650 rpm held fire of the listener's own gun for 2.0 s (22 shots): the oldest echo gives way when all places are taken.
            acceptedPlayer = 0;
            acceptedNpc = 0;
            const float preFixHoldSec = 2.5f;
            int mostAtOnce = 0;
            var activeEnds = new List<float>(8);
            for (int i = 0; i < 22; i++)
            {
                float now = t + 2f + i * 0.0923f;
                for (int k = activeEnds.Count - 1; k >= 0; k--)
                {
                    if (activeEnds[k] <= now)
                    {
                        activeEnds.RemoveAt(k);
                        router.NotifyTailEnded();
                    }
                }
                if (router.IsFull && activeEnds.Count > 0)
                {
                    activeEnds.RemoveAt(0);
                    router.NotifyTailEnded();
                }
                if (router.CanPlay(now, true))
                {
                    acceptedPlayer++;
                    activeEnds.Add(now + preFixHoldSec);
                }
                mostAtOnce = Mathf.Max(mostAtOnce, router.ActiveTailCount);
                // someone else's shot never pushes an echo out
                if (router.IsFull && router.CanPlay(now + 0.05f)) acceptedNpc++;
            }
            while (activeEnds.Count > 0)
            {
                activeEnds.RemoveAt(activeEnds.Count - 1);
                router.NotifyTailEnded();
            }
            Object.DestroyImmediate(tempGo);
            return !timestampBlocked && acceptedPlayer >= 18 && acceptedNpc == 0 && mostAtOnce <= 4;
        }

        public static bool VerifyVoiceBudget(out int realVoices, out int statsCount)
        {
            realVoices = AudioSettings.GetConfiguration().numRealVoices;
            statsCount = LR2AudioStats.Count;
            return realVoices >= 48 && statsCount >= 200;
        }

        private static float StartTime(AudioSource v) => StartTimes.TryGetValue(v, out float t) ? t : 0f;

        // The menu's soldiers are silent from the moment their scene is loaded (before any of them can fire) until another scene
        // has loaded; a map that is still loading behind the menu does not switch them on.
        private static void QuietInMenu(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
            MenuQuiet = scene.name.Contains("MainMenu");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            MenuQuiet = false;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= QuietInMenu;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += QuietInMenu;
            Voices.Clear();
            Filters.Clear();
            ReverbFilters.Clear();
            StartTimes.Clear();
            VoiceBaseCutoffs.Clear();
            VoiceAudibilities.Clear();
            VoiceCategories.Clear();
            ActiveTailVoices.Clear();
            TailKeysScratch.Clear();
            ExpiredTailsScratch.Clear();
            KnownTailClips.Clear();
            KnownInteriorClips.Clear();
            _tailRouter = null;
            _root = null;
            _listener = null;
            _limiterAttachedFor = null;
            _nextListenerSearch = 0f;
            _listenerIndoors = false;
            _nextListenerIndoorProbe = -1f;
            _listenerIndoorBlend = 0f;
            _listenerAirSound = 1f;
            _listenerAirInit = false;
            _suitOwnDepth = 0;
            _manualDuck = 0f;
            _holeDeep = _holeNow = _holeHold = 0f; _holeBack = 0.35f; s_confirm = false; s_holeOff = null;
            _hdrImpulse = 0f;
            _explosionMuffleTimer = 0f;
            _explosionMufflePeak = 0f;
            _explosionRingVoice = null;
            _wasMufflingLastFrame = false;
            s_blastFix = null;
            DuckFactor = 0f;
            HdrLoudness = 0f;
            HdrCullThreshold = 0f;
        }
    }
}
