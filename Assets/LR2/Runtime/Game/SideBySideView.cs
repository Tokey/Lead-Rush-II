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
    public class SideBySideView : MonoBehaviour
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
        private Vector2 _revealScroll;
        private float _hitL = -9f, _hitR = -9f;
        private bool _hitLKill, _hitRKill, _hitLHead, _hitRHead;
        private Vector3 _chaseVelL, _chaseVelR, _chasePosL, _chasePosR;
        private LR2.UI.GameMenuController _menu;

        private GUIStyle _box, _title, _text, _big, _small, _btn, _btnOn;
        private Texture2D _bg, _white;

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
            if (_bg != null) Destroy(_bg);
            if (_white != null) Destroy(_white);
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

        // ------------------------------------------------------------------ overlay
        private void Styles()
        {
            if (_box != null) return;
            _bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _bg.SetPixel(0, 0, new Color(0.03f, 0.04f, 0.05f, 0.86f));
            _bg.Apply();
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            _box = new GUIStyle { normal = { background = _bg }, padding = new RectOffset(18, 18, 14, 14) };
            _title = new GUIStyle { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.74f, 0.32f) } };
            _text = new GUIStyle { fontSize = 15, richText = true, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = new Color(0.9f, 0.92f, 0.94f) } };
            _big = new GUIStyle { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 1f, 1f, 0.85f) } };
            _small = new GUIStyle(_text) { fontSize = 13, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.8f, 0.83f, 0.86f) } };
            _btn = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            _btnOn = new GUIStyle(_btn) { normal = { textColor = new Color(1f, 0.74f, 0.32f) }, hover = { textColor = new Color(1f, 0.8f, 0.4f) } };
        }

        private void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        private static bool s_labelsWarm;

        /// <summary>Every style writes one line behind the curtain, far too faint to see: the first text of all took 160 ms (its fonts are
        /// made and 500 methods compiled), and that was the first frame of the first showcase.</summary>
        private void WarmLabels()
        {
            if (s_labelsWarm || Event.current.type != EventType.Repaint) return;
            s_labelsWarm = true;
            Styles();
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.002f);
            const string all = "<b>\u266a AB</b> ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz 0123456789 \u00b7 % / + - : , . ( ) [ ] ? '";
            var r = new Rect(0f, 0f, Screen.width, 60f);
            foreach (var style in new[] { _title, _text, _big, _small, _btn, _btnOn }) GUI.Label(r, all, style);
            GUI.Box(r, GUIContent.none, _box);
            GUI.color = old;
        }

        private void OnGUI()
        {
            // this is drawn over every canvas: not over the loading curtain, and not over the pause menu and its buttons
            if (LR2.UI.LR2LoadingIntro.IsOpaque) WarmLabels();
            if (_pausedNow || LR2.UI.LR2LoadingIntro.IsCoveringScreen) return;
            if (Scripted && Event.current.isMouse) { Event.current.Use(); return; }
            Styles();
            float w = Screen.width, h = Screen.height;
            Fill(new Rect(w * 0.5f - 2f, 0f, 4f, h), new Color(0f, 0f, 0f, 0.9f));
            GUI.Label(new Rect(16f, 10f, 60f, 50f), "A", _big);
            GUI.Label(new Rect(w * 0.5f + 16f, 10f, 60f, 50f), "B", _big);
            if (!_verdictOpen)
            {
                if (Cfg.crosshair && Cfg.view == SbsView.Eye)
                {
                    DrawDot(new Vector2(w * 0.25f, h * 0.5f), _scL);
                    DrawDot(new Vector2(w * 0.75f, h * 0.5f), _scR);
                }
                if (Cfg.hitMarkers)
                {
                    DrawHit(new Vector2(w * 0.25f, h * 0.5f), _hitL, _hitLKill, _hitLHead);
                    DrawHit(new Vector2(w * 0.75f, h * 0.5f), _hitR, _hitRKill, _hitRHead);
                }
            }
            // review r2: the right-pane label sat under the centre banner; it now sits at the pane's outer edge
            GUI.Label(new Rect(_audioRight ? w - 290f : 70f, 22f, 260f, 30f), "<b>♪ AUDIO</b>  (1 / 2 to switch)", _small);
            // B212: which replay path drew the bodies (POSE LOG = recorded bones, RE-SIM = rebuilt from Ticks), and the build
            if (_rep != null)
                GUI.Label(new Rect(12f, h - 26f, 360f, 22f), $"{(_rep.UsingPoseLog ? "POSE LOG" : "RE-SIM")}  ·  v{Application.version}", _small);

            var p = ReplayStudio.CurrentPair;
            string part = p != null && p.segments.Count > 1 ? $"  ·  PART {ReplayStudio.SegmentIndex + 1}/{p.segments.Count}" : "";
            string loop = ReplayStudio.LoopPass > 0 ? $"  ·  REPLAY {ReplayStudio.LoopPass}" : "";
            string head = ReplayStudio.RevealReady ? "RESULTS" : p != null ? $"SHOWCASE {p.index + 1} / {ReplayStudio.Pairs.Count}{part}{loop}" : "SHOWCASE";
            float remain = 0f;
            if (_rep != null && p != null)
            {
                remain = Mathf.Max(0f, _rep.ClipDuration - _rep.ClipElapsed);
                for (int i = ReplayStudio.SegmentIndex + 1; i < p.segments.Count; i++) remain += p.segments[i].seconds;
                remain /= Mathf.Max(0.05f, Cfg.playbackSpeed);   // review: real seconds, so ENDS IN 3 is three real seconds
            }
            bool ending = remain <= 3f && !_frozen;
            var top = new Rect(w * 0.5f - 230f, 8f, 460f, 66f);
            GUI.Box(top, GUIContent.none, _box);
            GUI.Label(new Rect(top.x, top.y + 2f, top.width, 26f), head, _title);
            // where the clip is: a bar over the whole showcase (all parts); amber in its last 3 s
            if (_rep != null && p != null && !ReplayStudio.RevealReady)
            {
                float total = 0f, done = 0f;
                for (int i = 0; i < p.segments.Count; i++)
                {
                    float segLen = i == ReplayStudio.SegmentIndex ? _rep.ClipDuration : p.segments[i].seconds;
                    total += segLen;
                    if (i < ReplayStudio.SegmentIndex) done += segLen;
                }
                done += _rep.ClipElapsed;
                float frac = total > 0.01f ? Mathf.Clamp01(done / total) : 0f;
                var bar = new Rect(top.x + 14f, top.yMax - 9f, top.width - 28f, 4f);
                Fill(bar, new Color(1f, 1f, 1f, 0.18f));
                Fill(new Rect(bar.x, bar.y, bar.width * frac, bar.height), ending ? new Color(1f, 0.74f, 0.32f, 0.95f) : new Color(1f, 1f, 1f, 0.85f));
            }
            string clock = $"{Mathf.FloorToInt(remain / 60f)}:{Mathf.FloorToInt(remain % 60f):00}";
            string speed = Mathf.Approximately(Cfg.playbackSpeed, 1f) ? "" : $"  ·  {Cfg.playbackSpeed:0.##}x";
            string moment = "";
            if (Cfg.showMoment && p != null)
            {
                moment = string.IsNullOrEmpty(ReplayStudio.ShownMoment) ? ReplayStudio.MomentLabel(p) : ReplayStudio.ShownMoment;
                moment = "<b>" + moment + "</b>  ·  ";
            }
            string ends = ending ? $"<color=#FFBD52><b>ENDS IN {Mathf.Max(1, Mathf.CeilToInt(remain))}</b></color>" : clock;
            string sub = ReplayStudio.RevealReady || _answerShown ? ""
                : _frozen ? moment + "clip ended  ·  pick A or B"
                : _verdictOpen ? moment + (Cfg.loopUntilPicked ? $"{ends}  ·  then it replays" : $"{ends}  ·  then it freezes") + speed
                : moment + $"{ends}  ·  F8 decide now  ·  Esc pause / quit" + speed;
            GUI.Label(new Rect(top.x, top.y + 28f, top.width, 22f), sub, _text);

            if (_cutAge < 0.35f && !ReplayStudio.RevealReady && !_pausedNow)
                Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, 0.8f * (1f - _cutAge / 0.35f)));

            // restart / next-part cue: a short dark flash over both panes and a line in the middle
            float ca = _cueAge;
            if (ca >= 0f && ca < 1.8f && !ReplayStudio.RevealReady && !_pausedNow)
            {
                if (ca < 0.35f) Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, 0.6f * (1f - ca / 0.35f)));
                float a = ca < 1.4f ? 1f : 1f - (ca - 1.4f) / 0.4f;
                var cr = new Rect(w * 0.5f - 320f, h * 0.30f, 640f, 46f);
                Fill(cr, new Color(0.03f, 0.04f, 0.05f, 0.86f * a));
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(cr, _cueText, _title);
                GUI.color = old;
            }

            if (ReplayStudio.RevealReady) { DrawReveal(w, h); return; }
            if (_answerShown) { DrawAnswer(w, h); return; }
            if (_verdictOpen) DrawVerdict(w, h);
        }

        private void DrawDot(Vector2 c, SoldierController sc)
        {
            if (sc == null || sc.IsDead || sc.AimBlend > 0.6f) return; // in ADS the sight is the reticle
            Fill(new Rect(c.x - 2f, c.y - 2f, 4f, 4f), new Color(0f, 0f, 0f, 0.85f));
            Fill(new Rect(c.x - 1f, c.y - 1f, 2f, 2f), new Color(1f, 1f, 1f, 0.85f));
        }

        private void DrawHit(Vector2 c, float at, bool kill, bool head)
        {
            float age = Time.unscaledTime - at;
            float life = kill ? 0.45f : 0.22f;
            if (age < 0f || age > life) return;
            float a = 1f - age / life;
            Color col = kill ? (head ? new Color(0.72f, 0.02f, 0.04f, a) : new Color(1f, 0.36f, 0.10f, a)) : head ? new Color(1f, 0.7f, 0.1f, a) : new Color(1f, 1f, 1f, a);
            float g = 7f, l = kill ? 12f : 9f;
            var m = GUI.matrix;
            foreach (float ang in new[] { 45f, 135f, 225f, 315f })
            {
                GUIUtility.RotateAroundPivot(ang, c);
                Fill(new Rect(c.x + g, c.y - 1.5f, l, 3f), col);
                GUI.matrix = m;
            }
        }

        private void DrawVerdict(float w, float h)
        {
            // while the clip still plays (loop, or no freeze) the panel docks at the bottom so both panes stay visible
            float pw = Mathf.Min(600f, w - 40f), ph = Mathf.Min(Cfg.askConfidence ? 300f : 250f, h - 40f);
            var r = _frozen ? new Rect(w * 0.5f - pw * 0.5f, h * 0.5f - ph * 0.5f, pw, ph)
                            : new Rect(w * 0.5f - pw * 0.5f, h - ph - 12f, pw, ph);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 20f, r.y + 16f, r.width - 40f, r.height - 32f));
            GUILayout.Label("WHICH ONE IS THE HUMAN?", _title);
            GUILayout.Space(6f);
            string timer = Cfg.decisionSeconds > 0f ? $"  <b>{Mathf.Max(0f, Cfg.decisionSeconds - _decideElapsed):0} s</b>" : "";
            GUILayout.Label("One side is a real player's recorded match, the other a bot from the same match." + timer, _text);
            GUILayout.Space(12f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("A  (LEFT)  IS HUMAN", _pick == 0 ? _btnOn : _btn, GUILayout.Height(52f))) _pick = 0;
            GUILayout.Space(12f);
            if (GUILayout.Button("B  (RIGHT)  IS HUMAN", _pick == 1 ? _btnOn : _btn, GUILayout.Height(52f))) _pick = 1;
            GUILayout.EndHorizontal();
            if (Cfg.askConfidence)
            {
                GUILayout.Space(12f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("CONFIDENCE", _small, GUILayout.Width(110f));
                for (int i = 1; i <= 5; i++)
                    if (GUILayout.Button(i.ToString(), i == _confidence ? _btnOn : _btn, GUILayout.Height(34f))) _confidence = i;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(14f);
            GUI.enabled = _pick >= 0;
            bool last = ReplayStudio.PairIndex >= ReplayStudio.Pairs.Count - 1;
            string label = Cfg.reveal == SbsReveal.AfterEach ? "SUBMIT & SEE THE ANSWER" : last ? "SUBMIT & SEE THE ANSWERS" : "SUBMIT & NEXT SHOWCASE";
            if (GUILayout.Button(label, _btn, GUILayout.Height(44f))) Submit();
            GUI.enabled = true;
            GUILayout.EndArea();
        }

        private void DrawAnswer(float w, float h)
        {
            var p = ReplayStudio.CurrentPair;
            if (p == null) return;
            float aw = Mathf.Min(600f, w - 40f), ah = Mathf.Min(240f, h - 40f);
            var r = new Rect(w * 0.5f - aw * 0.5f, h * 0.5f - ah * 0.5f, aw, ah);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 20f, r.y + 16f, r.width - 40f, r.height - 32f));
            bool answered = _pick >= 0;
            bool right = answered && (_pick == 0) == p.humanOnLeft;
            GUILayout.Label(!answered ? "NO ANSWER IN TIME" : right ? "CORRECT" : "WRONG", _title);
            GUILayout.Space(8f);
            GUILayout.Label($"The human was <b>{(p.humanOnLeft ? "A (left)" : "B (right)")}</b>. The bot was a <b>{p.botArchetype}</b> ({p.MatchLabel}).", _text);
            GUILayout.Space(18f);
            bool last = ReplayStudio.PairIndex >= ReplayStudio.Pairs.Count - 1;
            if (GUILayout.Button(last ? "SEE ALL RESULTS" : "NEXT SHOWCASE", _btn, GUILayout.Height(44f))) Advance();
            GUILayout.EndArea();
        }

        private void DrawReveal(float w, float h)
        {
            var res = ReplayStudio.Results;
            int correct = 0, answered = 0;
            foreach (var x in res) { if (x.correct) correct++; if (x.answered) answered++; }
            float rw = Mathf.Min(800f, w - 40f), rh = Mathf.Min(600f, h - 40f);
            var r = new Rect(w * 0.5f - rw * 0.5f, h * 0.5f - rh * 0.5f, rw, rh);
            GUI.Box(r, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(r.x + 20f, r.y + 16f, r.width - 40f, r.height - 32f));
            GUILayout.Label("THE ANSWERS", _title);
            GUILayout.Label(res.Count > 0
                ? $"You found the human in <b>{correct} of {res.Count}</b> showcases ({100f * correct / res.Count:0}%)" + (answered < res.Count ? $", {res.Count - answered} unanswered" : "") + ".  Chance is 50%."
                : "No showcases rated.", _text);
            GUILayout.Space(8f);
            _revealScroll = GUILayout.BeginScrollView(_revealScroll, GUILayout.Height(Mathf.Max(120f, rh - 160f)));
            foreach (var x in res)
            {
                string human = x.humanOnLeft ? "A (left)" : "B (right)";
                string picked = !x.answered ? "nothing" : x.pickedLeft ? "A" : "B";
                string mark = !x.answered ? "<color=#C9CED6>– unanswered</color>" : x.correct ? "<color=#5BD98F>✔ correct</color>" : "<color=#F2705C>✘ wrong</color>";
                string conf = Cfg.askConfidence && x.answered ? $" (confidence {x.confidence1to5})" : "";
                string loops = x.loops > 0 ? $" · replayed {x.loops}x" : "";
                GUILayout.Label($"{x.pairIndex + 1,2}.  human was <b>{human}</b>, you picked {picked}{conf}  {mark}   " +
                                $"<color=#8FA0B4>bot: {x.botArchetype} · {x.matchLabel} · from {x.clipStartT:0} s · {x.watchedSeconds:0} s watched{loops}</color>", _small);
            }
            GUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(ReplayStudio.ExportedCsvPath))
                GUILayout.Label($"<color=#8FA0B4>saved: {ReplayStudio.ExportedCsvPath}</color>", _small);
            if (GUILayout.Button("BACK TO MENU", _btn, GUILayout.Height(42f))) ReplayStudio.ExitToMenu();
            GUILayout.EndArea();
        }
    }
}
