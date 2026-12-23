using LR2.Characters;
using LR2.Core;
using LR2.Combat;
using LR2.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Game
{
    /// <summary>
    /// 12-11 side-by-side Turing showcase (see ReplayStudio): the recorded human and one recorded bot of the same match, each
    /// in one half of the screen (through its eyes, or a chase camera). Everything is set in ReplayStudio.Config: crosshair,
    /// per-pane hit markers, audio side, speed, reveal after each or at the end, confidence, a decision timer, freeze.
    /// When the clip ends it loops (same window) until a pick, or freezes, per Config.loopUntilPicked.
    /// Keys: 1 / 2 = hear left / right, F8 = decide now, A / D or arrows = pick, Numpad 1-5 = confidence, Enter = submit,
    /// Esc = pause menu (quit there; results so far are exported).
    /// </summary>
    // B212: after PoseReplayDriver (10050), so an eye pane copies the recorded eye camera of this frame
    [DefaultExecutionOrder(10100)]
    public partial class SideBySideView : MonoBehaviour
    {
        public static SideBySideView Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

        /// <summary>True when <paramref name="cam"/> is one of the two split-screen cameras.</summary>
        public static bool IsPaneCamera(Camera cam) => Instance != null && cam != null && (cam == Instance._camL || cam == Instance._camR);

        /// <summary>Where the right pane looks from; the left pane is Camera.main.</summary>
        public static bool TryRightEye(out Vector3 at)
        {
            bool on = Instance != null && Instance._camR != null;
            at = on ? Instance._camR.transform.position : default;
            return on;
        }

        /// <summary>The camera of the right pane (null without this view); the left one is Camera.main.</summary>
        public static Camera RightCamera => Instance != null ? Instance._camR : null;

        /// <summary>True for the two soldiers watched through their eyes (SoldierController.IsViewedFirstPerson).</summary>
        public static bool IsEyeSubject(Combatant c) =>
            Instance != null && c != null && ReplayStudio.Config.view == SbsView.Eye && (c == Instance._left || c == Instance._right);

        /// <summary>The two soldiers on screen (the music follows the one it is hotter for).</summary>
        public static bool TrySubjects(out Combatant left, out Combatant right)
        {
            left = Instance != null ? Instance._left : null;
            right = Instance != null ? Instance._right : null;
            return left != null;
        }

        /// <summary>The watched soldier of the half that is not heard. Both are seen through their eyes, but only one has the viewer's
        /// ears: the shots, steps and reloads of the other come from where he is (SoldierController.IsHeardFirstPerson).</summary>
        public static bool IsMutedSubject(Combatant c) => Instance != null && c != null && c == (Instance._audioRight ? Instance._left : Instance._right);

        /// <summary>The camera of the half that is not heard: no sound is judged from there.</summary>
        public static bool IsMutedCamera(Camera cam) => Instance != null && cam != null && cam == (Instance._audioRight ? Instance._camL : Instance._camR);

        /// <summary>Where the ears are (the warning of a grenade that lands near).</summary>
        public static bool TryEars(out Vector3 at)
        {
            var cam = Instance == null ? null : Instance._audioRight ? Instance._camR : Instance._camL;
            at = cam != null ? cam.transform.position : default;
            return cam != null;
        }

        // ---- the automatic check (LR2.World.SideBySideCheck) does here what a judge does with the keys and the mouse
        /// <summary>The check is at the controls: whatever comes from the keyboard and the mouse of this PC does nothing here.</summary>
        internal static bool Scripted;
        internal Camera LeftCamera => _camL;
        internal bool VerdictOpen => _verdictOpen;
        internal bool AnswerShown => _answerShown;
        internal void Hear(bool right) => SetAudio(right);
        internal void DecideNow() { if (!_verdictOpen) OpenVerdict(early: true); }
        internal void Choose(int side, int confidence) { _pick = side; _confidence = confidence; }
        internal void PressEnter() { if (_answerShown) Advance(); else if (_verdictOpen && _pick >= 0) Submit(); }

        private TelemetryMatchReplayer _rep;
        private Combatant _left, _right;
        private SoldierController _scL, _scR;
        private Camera _camL, _camR;
        private AudioListener _listenerL, _listenerR;
        private bool _audioRight;
        private bool _verdictOpen, _answerShown;
        private int _confidence = 3;
        private int _pick = -1; // -1 none, 0 left, 1 right
        private float _watched, _decideElapsed;
        private bool _frozen;   // the decision froze the clip (F8 with freeze, or the clip ended without looping)
        private float _cueAge = 99f;  // 12-11: "the viewer knows when the clip ends and restarts"; review: counts unpaused time
        private bool _pausedNow;
        private string _cueText = "";
        private int _cutsSeen;        // the clip left out the wait after a death: a short dark flash, as in a film cut
        private float _cutAge = 99f;
        private float _hitL = -9f, _hitR = -9f;
        private bool _hitLKill, _hitRKill, _hitLHead, _hitRHead;
        private Vector3 _chaseVelL, _chaseVelR, _chasePosL, _chasePosR;
        private LR2.UI.GameMenuController _menu;


        private static SideBySideConfig Cfg => ReplayStudio.Config ?? new SideBySideConfig();

        public static void Create(TelemetryMatchReplayer rep, Combatant left, Combatant right)
        {
            if (Instance != null) Destroy(Instance.gameObject);
            var go = new GameObject("[LR2 SideBySide]");
            go.AddComponent<SideBySideView>().Init(rep, left, right);
        }

        private void Init(TelemetryMatchReplayer rep, Combatant left, Combatant right)
        {
            _rep = rep;
            _left = left;
            _right = right;
            _scL = left != null ? left.GetComponent<SoldierController>() : null;
            _scR = right != null ? right.GetComponent<SoldierController>() : null;
            _camL = MakeCam("[SxS Left]", new Rect(0f, 0f, 0.5f, 1f), out _listenerL);
            _camR = MakeCam("[SxS Right]", new Rect(0.5f, 0f, 0.5f, 1f), out _listenerR);
            _camL.tag = "MainCamera";
            SetAudio(Cfg.audioPane == 1);
            ReplayStudio.NoteSegmentStart(rep != null ? rep.ClipStartT : 0f);
            var pr = ReplayStudio.CurrentPair;
            // review: the replayer can shorten a part (match too short); the clock and bar then use what really plays
            if (rep != null && pr != null && ReplayStudio.SegmentIndex < pr.segments.Count && rep.ClipDuration > 0.5f)
                pr.segments[ReplayStudio.SegmentIndex].seconds = rep.ClipDuration;
            if (pr != null && ReplayStudio.SegmentIndex == 0 && string.IsNullOrEmpty(ReplayStudio.ShownMoment))
            {
                var mm = Cfg.moments;
                ReplayStudio.ShownMoment = mm == TuringMomentMode.MatchStart || mm == TuringMomentMode.Random
                    ? ReplayStudio.MomentLabel(pr) : TuringMoments.Shown(pr.moment, rep);
            }
            if (ReplayStudio.LoopPass > 0 && ReplayStudio.SegmentIndex == 0) Cue($"CLIP ENDED  ·  REPLAYING FROM THE START  ·  REPLAY {ReplayStudio.LoopPass}");
            else if (pr != null && ReplayStudio.SegmentIndex > 0) Cue($"PART {ReplayStudio.SegmentIndex + 1} / {pr.segments.Count}  ·  THE SAME TWO KINDS OF PLAYER, NEXT MATCH");
            // a loop or the next part of a long showcase reloads the scene: carry the open decision over
            if (ReplayStudio.RevealReady && ReplayStudio.PairIndex < ReplayStudio.Pairs.Count)
                ReplayStudio.ClearReveal();
            if (ReplayStudio.LoopVerdictOpen)
            {
                _verdictOpen = true;
                _pick = ReplayStudio.LoopPick;
                _confidence = ReplayStudio.LoopConfidence;
                _decideElapsed = ReplayStudio.LoopDecideElapsed;
            }
            BuildPanels();
            Time.timeScale = Cfg.playbackSpeed;
            AudioListener.pause = false;      // the pause menu of the showcase before may have been open while this map was loading
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private Camera MakeCam(string name, Rect rect, out AudioListener listener)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var cam = go.AddComponent<Camera>();
            cam.rect = rect;
            cam.fieldOfView = 68f;
            cam.nearClipPlane = 0.015f;
            cam.farClipPlane = 1500f;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            hd.stopNaNs = true;
            hd.dithering = true;
            listener = go.AddComponent<AudioListener>();
            return cam;
        }

        private void SetAudio(bool right)
        {
            _audioRight = right;
            if (_listenerL != null) _listenerL.enabled = !right;
            if (_listenerR != null) _listenerR.enabled = right;
            LR2.Audio.LR2Audio.ListenerChanged();
        }

        /// <summary>Called by the replayer for every HIT / KILL event (per-pane hit markers when Config.hitMarkers).</summary>
        public static void NotifyHit(Combatant shooter, bool headshot, bool kill)
        {
            if (!kill) LR2.Audio.LR2ScorePlayer.NoteReplayHit(shooter);
            var v = Instance;
            if (v == null || shooter == null) return;
            if (shooter == v._left) { v._hitL = Time.unscaledTime; v._hitLKill = kill; v._hitLHead = headshot; }
            else if (shooter == v._right) { v._hitR = Time.unscaledTime; v._hitRKill = kill; v._hitRHead = headshot; }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (_scL != null) _scL.SetHeadHidden(false);
            if (_scR != null) _scR.SetHeadHidden(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // Each pane hides only its own soldier's head in eye view (the other pane may be looking at that soldier).
        private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            bool eye = Cfg.view == SbsView.Eye;
            if (cam == _camL) { Hide(_scL, eye); Hide(_scR, false); }
            else if (cam == _camR) { Hide(_scL, false); Hide(_scR, eye); }
            else return;
            LR2RainImpacts.ShowTo(cam == _camR);
        }

        private static void Hide(SoldierController sc, bool hidden)
        {
            if (sc == null) return;
            if (hidden && sc.IsDead) hidden = false;
            if (sc.IsHeadHidden != hidden) sc.SetHeadHidden(hidden);
        }

        private bool MenuPaused()
        {
            if (_menu == null) _menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            return _menu != null && _menu.IsPaused;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            bool paused = MenuPaused();
            _pausedNow = paused;
            if (paused) return;
            if (_rep != null && _rep.Holding)      // behind the loading curtain: nothing to judge yet, no clock runs
            {
                if (!Mathf.Approximately(Time.timeScale, Cfg.playbackSpeed)) Time.timeScale = Cfg.playbackSpeed;
                return;
            }
            _cueAge += Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // a scene-load hitch does not eat the cue
            _cutAge += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_rep != null && _rep.CutsPassed != _cutsSeen)
            {
                _cutsSeen = _rep.CutsPassed;
                _cutAge = 0f;
            }
            // review r2: the pause menu re-locks the cursor when it closes; every panel here needs the mouse
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            bool answering = _answerShown || ReplayStudio.RevealReady;
            if (kb != null && !Scripted)
            {
                if (kb.digit1Key.wasPressedThisFrame) SetAudio(false);
                if (kb.digit2Key.wasPressedThisFrame) SetAudio(true);
                if (kb.f8Key.wasPressedThisFrame && !_verdictOpen) OpenVerdict(early: true);
                // Esc is the pause menu's (its Quit routes through MatchManager.QuitToMenu -> ReplayStudio.ExitToMenu)
                bool enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
                if (_verdictOpen && !answering)
                {
                    if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) _pick = 0;
                    if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) _pick = 1;
                    for (int i = 1; i <= 5; i++)
                        if (kb[(Key)((int)Key.Numpad1 + i - 1)].wasPressedThisFrame) _confidence = i;
                    if (enter && _pick >= 0) { Submit(); return; }
                }
                else if (_answerShown && enter) { Advance(); return; }
            }
            if (_verdictOpen && !answering)
            {
                // review r2: the timer counts only unpaused time, and a pick already made is kept when it runs out
                _decideElapsed += Time.unscaledDeltaTime;
                if (Cfg.decisionSeconds > 0f && _decideElapsed > Cfg.decisionSeconds) { Submit(); return; }
            }
            bool clipRuns = !answering && !_frozen;
            if (clipRuns)
            {
                _watched += Time.deltaTime;
                if (_rep != null && _rep.Finished)
                {
                    if (ReplayStudio.HasNextSegment)
                    {
                        SaveCarry();
                        ReplayStudio.NextSegment(_watched, _rep.ClipStartT);
                        enabled = false;
                        return;
                    }
                    if (!_verdictOpen) OpenVerdict(early: false);
                    if (Cfg.loopUntilPicked)
                    {
                        var p = ReplayStudio.CurrentPair;
                        if (p != null && p.segments.Count > 1)
                        {
                            SaveCarry();
                            ReplayStudio.RestartPair(_watched);   // back to the first match of this showcase
                            enabled = false;
                            return;
                        }
                        if (_rep.ClipDuration > 1f) Again("CLIP ENDED");
                        else { _frozen = true; clipRuns = false; }     // review: a clip under 1 s would restart every frame
                    }
                    else
                    {
                        _frozen = true;
                        clipRuns = false;
                    }
                }
            }
            // the pause menu resets the time scale when it closes; keep the chosen speed (or the freeze)
            float want = clipRuns ? Cfg.playbackSpeed : 0f;
            if (!Mathf.Approximately(Time.timeScale, want)) Time.timeScale = want;
        }

        /// <summary>The same window again, without a load.</summary>
        private void Again(string why)
        {
            ReplayStudio.NoteInPlaceLoop();
            _rep.SeekTo(_rep.ClipStartT);
            Cue($"{why}  ·  REPLAYING FROM THE START  ·  REPLAY {ReplayStudio.LoopPass}");
        }

        /// <summary>RESTART in the pause menu: this showcase from its beginning, with the same seconds of the match, and what was watched
        /// stays counted. (Until 12-22 the map was loaded again, with other seconds of the match drawn by lot.)</summary>
        public static bool RestartShowcase()
        {
            var v = Instance;
            if (v == null || ReplayStudio.Mode != ReplayStudioMode.SideBySide) return false;
            var p = ReplayStudio.CurrentPair;
            if (p == null || ReplayStudio.RevealReady || v._answerShown || v._rep == null || v._rep.Holding) return true;   // the answer is known, or it has not begun
            v._verdictOpen = v._frozen = false;
            v._pick = -1;
            v._decideElapsed = 0f;
            if (p.segments.Count > 1)
            {
                v.SaveCarry();
                ReplayStudio.RestartPair(v._watched);
            }
            else if (v._rep.ClipDuration > 1f) v.Again("RESTART");
            return true;
        }

        private void Cue(string text)
        {
            _cueAge = 0f;
            _cueText = text;
        }

        private void SaveCarry()
        {
            ReplayStudio.LoopVerdictOpen = _verdictOpen;
            ReplayStudio.LoopPick = _pick;
            ReplayStudio.LoopConfidence = _confidence;
            ReplayStudio.LoopDecideElapsed = _decideElapsed;
        }

        private void OpenVerdict(bool early)
        {
            _verdictOpen = true;
            _answerShown = false;
            _pick = -1;
            _decideElapsed = 0f;
            _frozen = early && Cfg.freezeOnDecision;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Submit()
        {
            if (Cfg.reveal == SbsReveal.AfterEach) { _answerShown = true; return; }
            Advance();
        }

        private void Advance()
        {
            float start = _rep != null ? _rep.ClipStartT : 0f;
            int conf = Cfg.askConfidence ? _confidence : 3;
            Time.timeScale = 1f;
            bool done = ReplayStudio.RecordVerdict(_pick, conf, start, _watched, _decideElapsed);
            _answerShown = false;
            if (done) Time.timeScale = 0f; // stay here and show the reveal
        }

        private void LateUpdate()
        {
            Follow(_camL, _scL, _left, ref _chasePosL, ref _chaseVelL);
            Follow(_camR, _scR, _right, ref _chasePosR, ref _chaseVelR);
            DrawPanels();
        }

        private static void Follow(Camera cam, SoldierController sc, Combatant c, ref Vector3 chasePos, ref Vector3 chaseVel)
        {
            if (cam == null || c == null) return;
            bool alive = sc != null && !sc.IsDead;
            if (alive && Cfg.view == SbsView.Eye && sc.ViewCamera != null)
            {
                Transform t = sc.ViewCamera.transform;
                cam.transform.SetPositionAndRotation(t.position, t.rotation);
                // a half-width pane keeps the soldier's vertical FOV, so each side sees what that soldier saw, cropped at the sides
                cam.fieldOfView = sc.ViewCamera.fieldOfView > 1f ? sc.ViewCamera.fieldOfView : 68f;
                cam.nearClipPlane = 0.015f;
                return;
            }
            if (alive)
            {
                // chase: behind the right shoulder along the soldier's aim, pushed in by walls
                Vector3 pivot = c.transform.position + Vector3.up * 1.55f;
                Quaternion rot = Quaternion.Euler(Mathf.Clamp(sc.Pitch, -40f, 50f), sc.Yaw, 0f);
                Vector3 want = pivot + rot * new Vector3(0.45f, 0.22f, -2.6f);
                Vector3 to = want - pivot;
                float dist = to.magnitude;
                if (dist > 0.01f && Physics.SphereCast(pivot, 0.22f, to / dist, out var hit, dist, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    want = pivot + to / dist * Mathf.Max(0.75f, hit.distance - 0.12f);
                chasePos = (chasePos - want).sqrMagnitude > 25f ? want : Vector3.SmoothDamp(chasePos, want, ref chaseVel, 0.07f, Mathf.Infinity, Time.unscaledDeltaTime);
                cam.transform.SetPositionAndRotation(chasePos, Quaternion.LookRotation(pivot + rot * Vector3.forward * 6f - chasePos));
                cam.fieldOfView = 62f;
                cam.nearClipPlane = 0.05f;
                return;
            }
            // dead: look down at the body from behind until the clip goes on after the respawn (TelemetryMatchReplayer.Clip.cs)
            Vector3 focus = c.transform.position + Vector3.up * 0.6f;
            float yaw = c.transform.eulerAngles.y;
            Vector3 pos = focus - Quaternion.Euler(22f, yaw, 0f) * Vector3.forward * 2.8f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((focus - pos).normalized));
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 68f;
        }
    }
}
