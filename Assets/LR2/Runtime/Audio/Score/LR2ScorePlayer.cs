using System;
using System.IO;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Score;
using LR2.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using Happening = LR2.Score.ScoreEvent;

namespace LR2.Audio
{
    /// <summary>
    /// The music of the game since 12-22 (user: "procedural music that changes based on how the player is playing and what is happening in the match,
    /// so everytime it sounds new"): a score that is composed while it plays. This component tells <see cref="ScoreFeeder"/> what happens to the
    /// player, hands the state to <see cref="ScoreStream"/> (composer, mixer and instruments, all on threads of their own) and copies the finished
    /// sound into one AudioSource. The main thread only reads a few numbers per frame.
    ///
    /// Who is meant by "the player": the local player; in a replay the soldier who is watched; side by side both soldiers, with one score that
    /// follows the one who is in more trouble. In a network match every machine plays for its own player.
    ///
    /// The music never tells what the player cannot know: an enemy counts when he is seen, shoots or hits.
    ///
    /// Switches: <c>-lr2OldMusic</c> = the loops of <see cref="LR2MusicDirector"/>, which are also the way out when the instruments are missing.
    /// Scripted and muted runs keep the loops (their checks ask for them); <c>-lr2Score</c> plays the score there too (in a muted run it is worked out in full and stays silent).
    /// <c>-lr2ScoreSeed n</c> plays the same piece again (the number of every piece is in the log of the game).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed unsafe class LR2ScorePlayer : MonoBehaviour
    {
        // The mix is mastered to about -16 LUFS. With the music slider where it is by default (0.55) a fight plays at about -23 LUFS, as loud as the old
        // loops, and the menu at about -26. The step of an enemy is a quiet sound (-54 dBFS between 1.2 and 6 kHz at 5 m, B292), so a calm stretch, where
        // the player listens, is 4 dB lower and has a hole there: measured with music1/render/steps.py.
        private const float MatchLevel = 0.80f, MenuLevel = 0.56f, CalmLevel = 0.63f, CalmClear = 0.5f;
        private const float SeeRange = 45f, SeeCos = 0.72f;          // an enemy further away or more than 44 degrees off is not "in view" for the music
        private const float StepRange = 24f;

        public static LR2ScorePlayer Instance { get; private set; }

        private enum Kind { None, Menu, Match, Replay }

        /// <summary>One soldier the music listens to.</summary>
        private sealed class Subject
        {
            public Combatant who;
            public SoldierController soldier;
            public readonly ScoreFeeder feeder = new ScoreFeeder();
            public ScoreFacts facts;
            public Vector3 was;
            public float speed, seenUntil, inViewSince, health;
            public bool alive, reloading, placed;
            public int magazine, look;
        }

        private readonly Subject[] _subjects = { new Subject(), new Subject() };
        private readonly Happening[] _news = new Happening[32];
        private readonly ScorePair _pair = new ScorePair();
        private int _count, _leader;
        private float _nextBind, _indoors, _alone, _nextPlay;

        private AudioSource _source;
        private volatile ScoreStream _stream;
        private string _root;
        private Kind _kind;
        private string _scene = "", _kit = "";
        private ulong _seed;
        private int _piece, _said;
        private bool _sceneNew = true, _over, _audioReset, _errorSaid, _menuOpen, _prepared;
        private float _volume = 0.55f;

        // what makes the music step back
        private float _shotUntil, _hitUntil, _blastUntil, _blastDuck = 1f, _clearUntil, _clear, _busy;

        private static int s_pieces;

        // ------------------------------------------------------------------------------------------------ switch

        /// <summary>For a person who plays with sound, unless the old loops are asked for.</summary>
        public static bool Wanted =>
            !LR2RunFlags.HasFlag("-lr2OldMusic") && !LR2RunFlags.HasFlag("-lr2FilmStage") && (LR2RunFlags.HasFlag("-lr2Score") || (!LR2Settings.MuteForRun && !LR2RunFlags.IsAutomatedRun));

        private static string PackFolder => Path.Combine(Application.streamingAssetsPath, "LR2", "Score");

        /// <summary>Why the score gave up, or null while all is well.</summary>
        public string Failed { get; private set; }

        /// <summary>For a debug line: what plays.</summary>
        public string Describe => _stream == null ? "off" : $"{_kit} seed {_seed}, {_stream.Report()}";

        /// <summary>The number of the piece that plays: with -lr2ScoreSeed the same piece can be asked for again.</summary>
        public ulong Seed => _seed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_pieces = 0; }

        /// <summary>Called once by the music director. Null when the score is not wanted or its instruments are not there.</summary>
        public static LR2ScorePlayer TryStart()
        {
            if (Instance != null) return Instance;
            if (!Wanted) return null;
            if (!File.Exists(Path.Combine(PackFolder, "Menu.lrk")))
            {
                Debug.LogWarning("[LR2] score: no instruments in " + PackFolder + ", the old loops play");
                return null;
            }
            var go = new GameObject("[LR2 Score]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2ScorePlayer>();
            return Instance;
        }

        // ------------------------------------------------------------------------------------------------ life

        private void Awake()
        {
            Instance = this;
            _root = PackFolder;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.volume = 1f;                         // the level is set in the stream, smoothly and per sample
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.priority = 0;
            _source.reverbZoneMix = 0f;
            _source.ignoreListenerPause = true;          // the pause menu has music, muffled
            _source.bypassEffects = false;               // OnAudioFilterRead of this component is an effect of the source
            _source.bypassListenerEffects = false;       // through the limiter of the listener (LR2MasterLimiter) with the shots: the sum of both must not clip
            _source.bypassReverbZones = true;
            OpenStream();

            LR2Settings.Changed += ReadVolume;
            SceneManager.sceneLoaded += OnSceneLoaded;
            GameEvents.ShotFired += OnShot;
            GameEvents.Hit += OnHit;
            GameEvents.Killed += OnKilled;
            GameEvents.NearMiss += OnNearMiss;
            GameEvents.Noise += OnNoise;
            GameEvents.GrenadeThrown += OnGrenade;
            GameEvents.ScoreAwarded += OnAward;
            AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
            ReadVolume();
            _scene = LR2.World.City.LR2City.Key(SceneManager.GetActiveScene());
        }

        private void OnDestroy()
        {
            LR2Settings.Changed -= ReadVolume;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GameEvents.ShotFired -= OnShot;
            GameEvents.Hit -= OnHit;
            GameEvents.Killed -= OnKilled;
            GameEvents.NearMiss -= OnNearMiss;
            GameEvents.Noise -= OnNoise;
            GameEvents.GrenadeThrown -= OnGrenade;
            GameEvents.ScoreAwarded -= OnAward;
            AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged;
            CloseStream();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationQuit() => CloseStream();

        private void OpenStream()
        {
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000) rate = 48000;
            _stream = new ScoreStream(_root, () => new ScoreComposer(), rate) { ready = 0.2f };
            var clip = _source.clip;
            // silence: it only keeps the source going, so that Unity asks for sound
            _source.clip = AudioClip.Create("LR2 score", rate / 4, 2, rate, false);
            if (clip != null) Destroy(clip);
            _source.Play();
        }

        private void CloseStream()
        {
            var s = _stream;
            _stream = null;                              // the audio thread gives silence from here on
            if (_source != null) _source.Stop();
            s?.Dispose();
        }

        private void GiveUp(string why)
        {
            if (Failed != null) return;
            Failed = why;                                // the director sees it and starts the old loops
            CloseStream();
            _kind = Kind.None;
            enabled = false;
        }

        private void ReadVolume() => _volume = LR2Settings.MusicVolume;

        private void OnAudioChanged(bool deviceWasChanged) => _audioReset = true;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            _scene = LR2.World.City.LR2City.Key(scene);
            _sceneNew = true;
            for (int i = 0; i < 2; i++) _subjects[i].who = null;
            _nextBind = 0f;
        }

        // ------------------------------------------------------------------------------------------------ audio thread

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var s = _stream;
            int frames = channels > 0 ? data.Length / channels : 0;
            if (s == null || frames == 0) { Array.Clear(data, 0, data.Length); return; }
            if (channels == 2)
            {
                fixed (float* d = data) s.Read(d, frames);
                return;
            }
            // mono or a surround setup: left and right go to the first two loudspeakers
            const int Part = 256;
            float* part = stackalloc float[Part * 2];
            for (int from = 0; from < frames; from += Part)
            {
                int n = Math.Min(Part, frames - from);
                s.Read(part, n);
                for (int i = 0; i < n; i++)
                {
                    int at = (from + i) * channels;
                    if (channels == 1) { data[at] = (part[i * 2] + part[i * 2 + 1]) * 0.5f; continue; }
                    data[at] = part[i * 2];
                    data[at + 1] = part[i * 2 + 1];
                    for (int c = 2; c < channels; c++) data[at + c] = 0f;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ main thread

        private void Update()
        {
            var stream = _stream;
            if (stream == null) return;
            if (stream.Failed != null) { GiveUp(stream.Failed); return; }
            if (_audioReset)
            {
                _audioReset = false;
                if (AudioSettings.outputSampleRate != stream.rate)
                {
                    // another device with another rate: the mixer is built for one rate, so the piece starts again
                    CloseStream();
                    OpenStream();
                    _kind = Kind.None;
                    _sceneNew = true;
                    stream = _stream;
                }
            }

            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            if (!_source.isPlaying && now >= _nextPlay) { _nextPlay = now + 1f; _source.Play(); }
            ChoosePiece();
            if (_kind == Kind.Match || _kind == Kind.Replay) Follow(stream, dt, now);
            Levels(stream, dt, now);
            Tell(stream);
        }

        /// <summary>The menu has a piece of its own, and every match gets a new one.</summary>
        private void ChoosePiece()
        {
            var match = MatchManager.Instance;
            bool nobody = match == null && Combatant.FindLocalPlayer() == null;
            _alone = nobody ? _alone + Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
            // while one map gives way to the next there is no match for a moment either: that is not the menu yet
            if (nobody && _alone < 0.3f && _kind != Kind.Menu && !_scene.Contains("MainMenu")) return;
            if (nobody || _scene.Contains("MainMenu"))
            {
                if (_kind == Kind.Menu)
                {
                    // the curtain falls over an open menu: a map loads, and its instruments with it
                    bool covered = LR2.UI.LR2LoadingIntro.IsCoveringScreen && !LR2.UI.LR2LoadingIntro.IsShowingTitleScreen;
                    if (!covered) _menuOpen = true;
                    else if (_menuOpen && !_prepared) { _prepared = true; _stream.Prepare(KitOf(LR2Session.CurrentMapScene)); }
                    return;
                }
                _kind = Kind.Menu;
                _sceneNew = _menuOpen = _prepared = false;
                Begin("Menu", 0f, new ScoreState { phase = ScorePhase.Menu, alive = true, health = 1f, intensity = 0.3f, aggression = 0.4f, flow = 0.4f, secondsLeft = 9999f }, 0.9f, 1.2f);
                return;
            }
            if (match != null && match.Settings == null) return;          // its Start has not run yet
            bool replay = ReplayStudio.IsActive || TelemetryMatchReplayer.IsPlaying;
            bool again = _over && match != null && (match.State == MatchState.Countdown || match.State == MatchState.Playing);
            if (!_sceneNew && !again) return;
            _sceneNew = false;
            _over = false;
            string kit = KitOf(_scene);
            // the clips of a replay session load the map again and again: the music goes on
            if (replay && _kind == Kind.Replay && _kit == kit) return;
            _kind = replay ? Kind.Replay : Kind.Match;
            _count = 0;
            _leader = 0;
            _pair.Reset();
            _busy = 0f;
            for (int i = 0; i < 2; i++) { _subjects[i].feeder.Reset(); _subjects[i].who = null; }
            _nextBind = 0f;
            var first = new ScoreState { phase = PhaseOf(match, replay), alive = true, health = 1f, intensity = 0.05f, aggression = 0.4f, flow = 0.35f, secondsLeft = 9999f };
            Begin(kit, match != null ? match.Settings.timeLimitSeconds : 0f, first, 1f, 0.05f);
        }

        private static string KitOf(string scene)
        {
            if (scene.IndexOf("Deadsector", StringComparison.OrdinalIgnoreCase) >= 0) return "Deadsector";
            if (scene.IndexOf("Manhattan", StringComparison.OrdinalIgnoreCase) >= 0) return "Deadsector";   // B426: its instruments; the pieces are Manhattan's own (Begin)
            if (scene.IndexOf("Jungle", StringComparison.OrdinalIgnoreCase) >= 0) return "Saltworks";
            if (scene.IndexOf("Desert", StringComparison.OrdinalIgnoreCase) >= 0) return "Saltworks";
            if (scene.IndexOf("Foundry", StringComparison.OrdinalIgnoreCase) >= 0) return "Foundry";
            if (scene.IndexOf("Range", StringComparison.OrdinalIgnoreCase) >= 0) return "TestRange";
            return "Saltworks";
        }

        private void Begin(string kit, float matchSeconds, in ScoreState state, float fadeOut, float fadeIn)
        {
            string cost = _stream.Report();
            if (_piece > 0 && cost.Length > 0) Debug.Log($"[LR2] score: {_kit} seed {_seed} is over: {cost}");
            _kit = kit;
            _seed = NewSeed(_kind == Kind.Replay && ReplayStudio.PendingSpec != null ? ReplayStudio.PendingSpec.logMatchDir : null);
            string map = kit != "Menu" && _scene.IndexOf("Manhattan", StringComparison.OrdinalIgnoreCase) >= 0 ? "Manhattan" : kit != "Menu" && _scene.IndexOf("Jungle", StringComparison.OrdinalIgnoreCase) >= 0 ? "Jungle" : kit != "Menu" && _scene.IndexOf("Desert", StringComparison.OrdinalIgnoreCase) >= 0 ? "Desert" : kit;
            if (map != kit) Debug.Log($"[LR2] score: a piece of {map} with the instruments of {kit}, seed {_seed}");
            _piece = _stream.Play(kit, new ScoreSetup { seed = _seed, map = map, matchSeconds = matchSeconds, sampleRate = _stream.rate }, state, fadeOut, fadeIn);
        }

        /// <summary>A new number for every piece; a recorded match always gets the same one, so that everybody who watches or judges it hears the same music.</summary>
        private static ulong NewSeed(string recording)
        {
            string wish = LR2RunFlags.Text("-lr2ScoreSeed", null);
            if (wish != null && ulong.TryParse(wish, out ulong fixedSeed)) return fixedSeed;
            ulong x = (ulong)DateTime.UtcNow.Ticks + (ulong)(++s_pieces) * 0x9E3779B97F4A7C15UL;
            if (!string.IsNullOrEmpty(recording))
            {
                // session and match folder, wherever the logs lie on this machine
                x = 14695981039346656037UL;
                var parts = recording.Replace('\\', '/').TrimEnd('/').Split('/');
                for (int i = Math.Max(0, parts.Length - 2); i < parts.Length; i++)
                    foreach (char c in parts[i]) x = (x ^ c) * 1099511628211UL;
            }
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return (x ^ (x >> 31)) % 1000000000UL;       // nine digits: short enough to be read out and typed again
        }

        /// <summary>One line in the log when a piece starts, and one if the composer made a mistake (the music goes on without that bar).</summary>
        private void Tell(ScoreStream stream)
        {
            if (stream.Now == _piece && _said != _piece)
            {
                _said = _piece;
                Debug.Log($"[LR2] score: {_kit} seed {_seed} starts; {stream.KitLine}; {stream.rate} Hz");
            }
            if (!_errorSaid && stream.LastError.Length > 0)
            {
                _errorSaid = true;
                Debug.LogWarning("[LR2] score: the composer lost a bar: " + stream.LastError);
            }
        }

        // ------------------------------------------------------------------------------------------------ who is followed

        private void Bind(float now)
        {
            if (now < _nextBind) return;
            _nextBind = now + 0.5f;
            if (SideBySideView.TrySubjects(out var left, out var right))
            {
                Set(_subjects[0], left);
                Set(_subjects[1], right);
                _count = right != null ? 2 : 1;
                return;
            }
            Combatant who = Combatant.FindLocalPlayer();
            if (TelemetryMatchReplayer.IsPlaying || who == null)
            {
                var watched = SpectatorCamera.Target;
                if (watched == null && TelemetryMatchReplayer.Instance != null) watched = TelemetryMatchReplayer.Instance.FocalCombatant;
                if (watched != null) who = watched;
            }
            Set(_subjects[0], who);
            _count = who != null ? 1 : 0;
            _leader = 0;
        }

        private static void Set(Subject s, Combatant who)
        {
            if (s.who == who) return;
            s.who = who;
            s.soldier = who != null ? who.GetComponentInParent<SoldierController>() : null;
            s.placed = false;
            s.seenUntil = 0f;
            s.inViewSince = -1f;
            s.reloading = false;
            s.magazine = -1;
            s.alive = who != null && who.IsAlive;
            s.health = who != null && who.Health != null ? who.Health.Normalized : 1f;
        }

        private static ScorePhase PhaseOf(MatchManager match, bool replay)
        {
            if (match == null || replay) return ScorePhase.Play;
            switch (match.State)
            {
                case MatchState.Playing: return match.IsSuddenDeath ? ScorePhase.SuddenDeath : ScorePhase.Play;
                case MatchState.Ended: return match.LocalPlayerWon ? ScorePhase.Won : match.IsDraw ? ScorePhase.Draw : ScorePhase.Lost;
                default: return ScorePhase.Countdown;
            }
        }

        private void Follow(ScoreStream stream, float dt, float now)
        {
            var match = MatchManager.Instance;
            bool replay = _kind == Kind.Replay;
            var phase = PhaseOf(match, replay);
            if (phase >= ScorePhase.Won) _over = true;
            Bind(now);
            if (AudioListener.pause || dt <= 0f) return;                   // the pause menu: the match stands still, and so does its state

            bool in2 = LR2Audio.ListenerIndoors;
            _indoors = Mathf.MoveTowards(_indoors, in2 ? 1f : 0f, dt * 1.5f);
            var weather = WeatherSystem.Instance;
            for (int i = 0; i < Math.Max(1, _count); i++)
            {
                var s = _subjects[i];
                ref var f = ref s.facts;
                f = default;
                f.phase = phase;
                f.scoreLimit = 1;
                if (match != null)
                {
                    f.scoreLimit = match.ScoreLimit;
                    f.timeLeft = match.TimeRemaining;
                    f.timeLimit = match.Settings != null ? match.Settings.timeLimitSeconds : 0f;
                    f.myScore = match.GetDisplayScore(s.who);
                    f.bestOther = s.who != null ? match.GetBestOpponentScore(s.who) : 0;
                }
                if (weather != null) { f.dark = weather.Darkness; f.storm = weather.StormDeep; }
                f.indoors = _indoors;
                if (s.who != null) Look(s, dt, now, replay);
                else { f.alive = true; f.health = 1f; }
                s.feeder.Tick(dt, f);
            }
            Hand(stream, dt);
        }

        /// <summary>What can be read from the soldier himself.</summary>
        private void Look(Subject s, float dt, float now, bool replay)
        {
            ref var f = ref s.facts;
            var c = s.who;
            var soldier = s.soldier;
            bool alive = c.IsAlive;
            float health = c.Health != null ? c.Health.Normalized : 1f;
            f.alive = alive;
            f.health = health;
            if (alive && !s.alive) s.feeder.Respawn();
            // a replay plays shots and kills, but hits only change the numbers
            if (replay && alive && s.alive && health < s.health - 0.02f) s.feeder.HitTaken((s.health - health) * 100f);
            s.alive = alive;
            s.health = health;

            Vector3 at = c.Position, gone = at - s.was;
            gone.y = 0f;
            float step = Time.deltaTime > 0.0001f ? gone.magnitude / Time.deltaTime : 0f;
            if (!s.placed || step > 14f) step = s.placed ? s.speed : 0f;   // a respawn is no sprint
            s.placed = true;
            s.was = at;
            s.speed += (step - s.speed) * Mathf.Clamp01(dt * 8f);
            f.speed = s.speed;

            if (soldier == null) return;
            f.sprinting = soldier.IsSprinting;
            f.aiming = soldier.IsAiming;
            f.crouching = soldier.IsCrouching;
            bool reloading = soldier.IsReloading;
            if (reloading && !s.reloading && alive) s.feeder.Reload();
            s.reloading = reloading;
            var gun = soldier.ActiveFirearm;
            int left = gun != null ? gun.AmmoInMagazine : -1;
            if (left == 0 && s.magazine > 0 && alive) s.feeder.LastRound();
            s.magazine = left;
            if (alive) f.enemySeen = Sees(s, now);
        }

        /// <summary>
        /// One enemy per frame is looked for. He counts when he has been in the middle of the picture for a quarter of a second, near enough to be noticed,
        /// with nothing in between: the music may know what the player sees, and no more.
        /// </summary>
        private static bool Sees(Subject s, float now)
        {
            var all = Combatant.All;
            int n = all.Count;
            for (int tries = 0; tries < n; tries++)
            {
                if (++s.look >= n) s.look = 0;
                var e = all[s.look];
                if (e == null || e == s.who || !e.IsAlive || !s.who.IsHostileTo(e)) continue;
                Vector3 eye = s.soldier.AimOrigin, to = e.ChestPosition - eye;
                float d = to.magnitude;
                if (d > 0.1f && d < SeeRange && Vector3.Dot(to, s.soldier.AimDirection) > SeeCos * d &&
                    (!Physics.Linecast(eye, e.ChestPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore) ||
                     !Physics.Linecast(eye, e.HeadPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)))
                {
                    if (now > s.seenUntil) s.inViewSince = now;
                    s.seenUntil = now + 0.3f;
                }
                break;
            }
            return now < s.seenUntil && now - s.inViewSince > 0.25f;
        }

        /// <summary>State and events go to the composer: those of the only soldier, or side by side those of the one it is hotter for.</summary>
        private void Hand(ScoreStream stream, float dt)
        {
            bool two = _count > 1;
            stream.SetState(two ? _pair.Blend(_subjects[0].feeder.State, _subjects[1].feeder.State, dt) : _subjects[0].feeder.State);
            _leader = two ? _pair.Leader : 0;
            for (int i = 0; i < (two ? 2 : 1); i++)
            {
                int n = _subjects[i].feeder.Take(_news);
                for (int k = 0; k < n; k++)
                    if (!two || _pair.Hears(i, ref _news[k])) stream.Push(_news[k].kind, _news[k].size);
            }
        }

        // ------------------------------------------------------------------------------------------------ how loud

        /// <summary>Volume, and everything that makes the music step back: shots, hits, blasts, the steps of an enemy, death, killcam, pause.</summary>
        private void Levels(ScoreStream stream, float dt, float now)
        {
            bool menu = _kind == Kind.Menu;
            float gain = _volume * (menu ? MenuLevel : MatchLevel), muffle = 0f, clear = 0f;
            if (!menu)
            {
                // calm = room to listen; a fight fills the room within a second, and leaves it slowly
                var state = _subjects[_leader].feeder.State;
                float busy = _over ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.55f, state.intensity));
                _busy = Mathf.MoveTowards(_busy, busy, dt * (busy > _busy ? 1.2f : 0.35f));
                gain *= Mathf.Lerp(CalmLevel, 1f, _busy);
                clear = CalmClear * (1f - _busy);
                if (now < _shotUntil) gain *= 0.86f;
                if (now < _hitUntil) gain *= 0.72f;
                if (now < _blastUntil) gain *= _blastDuck;
                if (now < _clearUntil) clear = Mathf.Max(clear, _clear);
                bool over = _over;
                var s = _subjects[_leader];
                if (KillcamDirector.IsPlaying) { gain *= over ? 0.85f : 0.62f; muffle = over ? 0f : 0.5f; }
                else if (!over && _count > 0 && !s.alive) { gain *= 0.8f; muffle = 0.42f; }
            }
            if (AudioListener.pause) { gain *= 0.55f; muffle = Mathf.Max(muffle, 0.72f); }
            stream.post.gain = gain;
            stream.hold = _volume < 0.004f && stream.post.GainNow < 0.0005f;
            stream.post.muffle = muffle;
            stream.post.clear = clear;
            // little sound ahead = quick answers; more of it where nothing has to be answered and the machine is busy loading
            var match = MatchManager.Instance;
            bool waiting = match != null && match.State == MatchState.Countdown && match.CountdownRemaining > 1.5f;
            stream.ready = menu || waiting || LR2.UI.LR2LoadingIntro.IsCoveringScreen ? 0.2f : 0.07f;
        }

        /// <summary>Room between 1.4 and 5.3 kHz, where steps and shots live; 1 = 12 dB less music in the middle of it.</summary>
        private void Clear(float amount, float seconds)
        {
            float now = Time.unscaledTime;
            _clear = now < _clearUntil ? Mathf.Max(_clear, amount) : amount;
            _clearUntil = Mathf.Max(_clearUntil, now + seconds);
        }

        // ------------------------------------------------------------------------------------------------ what happens

        private bool Listening => _kind == Kind.Match || _kind == Kind.Replay;

        private void OnShot(ShotEvent e)
        {
            if (!Listening) return;
            for (int i = 0; i < _count; i++)
            {
                var s = _subjects[i];
                if (s.who == null) continue;
                if (e.shooter == s.who)
                {
                    s.feeder.Shot();
                    if (i == _leader) { _shotUntil = Time.unscaledTime + 0.14f; Clear(0.5f, 0.2f); }
                    continue;
                }
                float d = Vector3.Distance(s.who.Position, e.origin);
                s.feeder.ShotNearby(d);
                if (i == _leader && d < 80f) Clear(e.suppressed ? 0.9f : 0.6f, 0.25f);
            }
        }

        private void OnHit(HitEvent e)
        {
            if (!Listening || e.blockedBySpawnShield || e.damage <= 0f) return;
            for (int i = 0; i < _count; i++)
            {
                var s = _subjects[i];
                if (s.who == null) continue;
                if (e.victim == s.who)
                {
                    s.feeder.HitTaken(e.damage);
                    if (i == _leader) _hitUntil = Time.unscaledTime + 0.4f;
                }
                else if (e.attacker == s.who && !e.killed) s.feeder.HitDealt(e.damage);
            }
        }

        /// <summary>From a replay, which shows a shot without the event of a real one.</summary>
        public static void NoteReplayShot(Combatant shooter, bool suppressed)
        {
            if (Instance != null && shooter != null) Instance.OnShot(new ShotEvent { shooter = shooter, origin = shooter.EyePosition, suppressed = suppressed });
        }

        /// <summary>From a side by side replay, where hits are only marks: a hit that did not kill.</summary>
        public static void NoteReplayHit(Combatant shooter)
        {
            var p = Instance;
            if (p == null || !p.Listening) return;
            for (int i = 0; i < p._count; i++)
                if (p._subjects[i].who == shooter && shooter != null) p._subjects[i].feeder.HitDealt(28f);
        }

        /// <summary>Part of a wall came down here; area in square metres.</summary>
        public static void NoteCollapse(Vector3 at, float area)
        {
            var p = Instance;
            if (p == null || !p.Listening) return;
            for (int i = 0; i < p._count; i++)
                if (p._subjects[i].who != null) p._subjects[i].feeder.Collapse(Vector3.Distance(p._subjects[i].who.Position, at), area);
        }

        private void OnKilled(KillEvent e)
        {
            if (!Listening) return;
            for (int i = 0; i < _count; i++)
            {
                var s = _subjects[i];
                if (s.who == null) continue;
                if (e.victim == s.who) s.feeder.Death();
                else if (e.killer != s.who) continue;
                else if (e.victim != null && e.victim.Team == TeamId.Hostile) s.feeder.Drone();
                else s.feeder.Kill(e.headshot, e.distance);
            }
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (!Listening) return;
            for (int i = 0; i < _count; i++)
                if (_subjects[i].who != null && e.listener == _subjects[i].who) _subjects[i].feeder.NearMiss(e.distance);
        }

        private void OnNoise(NoiseEvent e)
        {
            if (!Listening || (e.type != NoiseType.Explosion && e.type != NoiseType.Footstep)) return;
            for (int i = 0; i < _count; i++)
            {
                var s = _subjects[i];
                if (s.who == null) continue;
                float d = Vector3.Distance(s.who.Position, e.position);
                if (e.type == NoiseType.Explosion)
                {
                    s.feeder.Explosion(d);
                    if (i == _leader && d < 45f) { _blastUntil = Time.unscaledTime + 0.7f; _blastDuck = Mathf.Lerp(0.5f, 0.95f, d / 45f); }
                }
                else if (i == _leader && e.source != null && e.source != s.who && d < Mathf.Min(StepRange, e.radius * 1.5f) && s.who.IsHostileTo(e.source))
                    Clear(Mathf.Lerp(1f, 0.5f, d / StepRange), 0.5f);
            }
        }

        private void OnGrenade(GrenadeThrownEvent e)
        {
            if (!Listening) return;
            for (int i = 0; i < _count; i++)
                if (_subjects[i].who != null && e.thrower == _subjects[i].who) _subjects[i].feeder.GrenadeThrown();
        }

        private void OnAward(LR2.Core.ScoreEvent e)
        {
            if (!Listening || e.combatant == null || string.IsNullOrEmpty(e.reason)) return;
            if (e.reason.IndexOf("TOWER", StringComparison.OrdinalIgnoreCase) < 0) return;
            for (int i = 0; i < _count; i++)
                if (e.combatant == _subjects[i].who) _subjects[i].feeder.Objective(0.7f);
        }
    }
}
