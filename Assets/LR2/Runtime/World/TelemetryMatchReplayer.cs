using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 1:1 log telemetry replayer for LR2 Turing Test trials: parses recorded Ticks_*.csv, Events_*.csv,
    /// and Summary_*.csv windows, drives real SoldierControllers (position, yaw, pitch, weapon, optic,
    /// ADS, crouch, prone, sprint, firing tracers/recoil/audio, grenades, hits/damage popups, deaths &amp; respawns),
    /// and locks SpectatorCamera onto the recorded focal human actor.
    /// </summary>
    [DefaultExecutionOrder(560)]
    public partial class TelemetryMatchReplayer : MonoBehaviour
    {
        public static TelemetryMatchReplayer Instance { get; private set; }
        public static bool IsPlaying => Instance != null && Instance._active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_shown.Clear(); }

        private struct TickFrame
        {
            public float t;
            public bool alive;
            public Vector3 pos;
            public Vector3 vel;
            public float yaw;
            public float pitch;
            public float moveX;
            public float moveY;
            public bool sprint;
            public bool crouch;
            public bool prone;
            public bool aim;
            public int ammoMag;
            public float hp;
            public float armor;
            public bool reloading;
            public int weaponIdx;
            public int scopeIdx;
            public bool sliding;   // 12-11: slide, lean and weapon slot are replayed too
            public float lean;
            public int slot;       // 0 primary, 1 sidearm, 2 knife / melee
            public bool suppressed;
        }

        private struct ReplayEvent
        {
            public float t;
            public string type;
            public int actorId;
            public int targetId;
            public Vector3 pos;
            public float yaw;
            public float pitch;
            public float distM;
            public float damage;
            public HitZone zone;
            public string weapon;
            public string extra;
        }

        private class ActorMeta
        {
            public int id;
            public string name;
            public bool isHuman;
            public TeamId team;
            public int weaponIdx = 1;
            public int scopeIdx = 1;
            public int lastAppliedScope = -1;
            public bool hasPrimaryLoadout;
            public readonly List<TickFrame> frames = new List<TickFrame>(256);
            public int cursor;
            public SoldierController soldier;
            public Combatant combatant;
            public ReplayInputSource input;
            public bool spawnedAlive;
            public bool prevFiring;
            public bool prevReloading;
            public bool prevSliding;
            public float nextStanceToggleAt;
            public float nextSlotSwitchAt;
            public float stabAt = -1f;     // a logged swing of the knife that is still to be shown
            public float killedAt = -1f;   // time of his last KILL row that was played
            public float kickStop;         // when the recoil of the last shown round is stopped; 0: none going
            public LR2Firearm muzzleGun;   // the gun whose muzzle was set last, and to what
            public bool muzzle;
            public string gunText, sightText;   // of the row read last, and what they stand for
            public int gunIs, slotIs, sightIs;
        }

        private class ReplayInputSource : ISoldierInputSource
        {
            public Vector2 move;
            public bool sprint;
            public bool jump;
            public bool crouch;
            public bool prone;
            public bool aim;
            public bool reload;
            public bool grenade;
            public bool slide;
            public float lean;
            public int weaponSlot = -1;

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input.ClearAll();
                input.move = move;
                input.sprint = sprint;
                input.jump = jump;
                // crouch and prone are TOGGLE requests (SoldierController.RequestCrouchToggle): UpdateActor sets them for one
                // frame when the logged stance differs. Before 12-11 the logged state was fed every frame, so a crouched or
                // prone subject toggled its stance every frame and replayed as constant crouch / stand animations.
                input.crouch = crouch;
                input.prone = prone;
                input.aim = aim;
                input.reload = reload;
                input.grenade = grenade;
                input.slide = slide;
                input.lean = lean;
                input.weaponSlot = weaponSlot;
                jump = false;
                reload = false;
                grenade = false;
                crouch = false;
                prone = false;
                slide = false;
                weaponSlot = -1;
            }
        }

        private TuringTrialSpec _spec;
        private readonly Dictionary<int, ActorMeta> _actors = new Dictionary<int, ActorMeta>();
        private readonly List<ActorMeta> _actorList = new List<ActorMeta>();
        private readonly List<ReplayEvent> _events = new List<ReplayEvent>();
        private int _eventCursor;
        private float _clipStartT;
        private float _clipElapsed;
        private float _clipDuration;
        private float _logStartT, _logEndT;
        private bool _active;
        private bool _jumped = true;   // the clip starts, or the clock was set: whoever is dead now died earlier
        private int _spawnFrame;
        private bool _viewerTargetSet;
        private bool _logsMuzzle;      // the Ticks say whether a suppressor is on
        private PoseReplayDriver _poses;

        public float ClipElapsed => _clipElapsed;
        public float ClipDuration => _clipDuration;
        public float ClipStartT => _clipStartT;
        public bool Finished => _active && _clipElapsed >= _clipDuration;
        public TuringTrialSpec Spec => _spec;
        /// <summary>The two replayed soldiers of a side-by-side pair (null otherwise).</summary>
        public Combatant PairLeft { get; private set; }
        public Combatant PairRight { get; private set; }
        public int FocalActorId { get; private set; } = -1;
        public Combatant FocalCombatant { get; private set; }
        public bool IsLoadedCleanly { get; private set; }
        /// <summary>B212: the replay plays recorded full-body poses (else it re-simulates from the Ticks CSV).</summary>
        public bool UsingPoseLog { get; private set; }

        public static TelemetryMatchReplayer StartReplay(TuringTrialSpec spec)
        {
            if (spec == null) return null;
            var go = new GameObject("[LR2 TelemetryReplayer]");
            var r = go.AddComponent<TelemetryMatchReplayer>();
            r.Initialize(spec);
            return r;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            _world?.End();
            if (Holding) LR2.Audio.LR2Audio.MenuQuiet = false;
            if (Instance == this) Instance = null;
            _active = false;
        }

        private void Initialize(TuringTrialSpec spec)
        {
            _spec = spec;
            _clipDuration = Mathf.Max(5f, spec.durationSeconds);

            if (string.IsNullOrEmpty(spec.ticksCsvPath) || !File.Exists(spec.ticksCsvPath) || !File.Exists(spec.summaryCsvPath))
            {
                Debug.LogWarning("[LR2 Replay] Missing recorded CSV files; replay unavailable.");
                return;
            }

            LoadSummary(spec);
            _world = new ReplayWorld(this, spec);
            LoadEvents(spec);
            // a match shorter than the clip: the clip ends with it, instead of showing soldiers that stand still
            if (!spec.fullMatchViewer && _logEndT > _logStartT + 5f) _clipDuration = Mathf.Min(_clipDuration, _logEndT - _logStartT);
            FindClipWindow(spec);
            if (spec.fixedClipStartT >= 0f) _clipStartT = spec.fixedClipStartT;   // a loop replays the same window
            if (spec.fullMatchViewer) _clipDuration = Mathf.Max(spec.durationSeconds, _logEndT - _clipStartT + 0.5f);
            float clipEnd = CutFrom(_clipStartT);
            if (!spec.fullMatchViewer) EndWithTheMatch(ref clipEnd);
            NoteShown(spec, clipEnd);
            LoadTicksWindow(spec, clipEnd);
            _world.Window(_clipStartT, clipEnd + 1f, _logEndT);
            SpawnReplayActors();

            _eventCursor = 0;
            while (_eventCursor < _events.Count && _events[_eventCursor].t < _clipStartT)
                _eventCursor++;
            FindThrows(_clipStartT);

            _clipElapsed = 0f;
            _active = _actorList.Count > 0;
            IsLoadedCleanly = _active;
            Holding = _active && WaitsForCurtain;     // from here on: the match clock would run in the very first frame
        }

        private void LoadSummary(TuringTrialSpec spec)
        {
            _actors.Clear();
            _actorList.Clear();
            FocalActorId = spec.humanActorId;

            string[] lines = File.ReadAllLines(spec.summaryCsvPath);
            if (lines.Length < 2) return;
            var hdr = lines[0].Split(',');
            int idxId = Array.IndexOf(hdr, "participant_id");
            int idxName = Array.IndexOf(hdr, "display_name");
            int idxHuman = Array.IndexOf(hdr, "is_human");
            int idxTeam = Array.IndexOf(hdr, "team");

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cols = lines[i].Split(',');
                if (cols.Length <= idxId) continue;
                if (!int.TryParse(cols[idxId].Trim(), out int pid)) continue;
                bool isHuman = idxHuman >= 0 && idxHuman < cols.Length && cols[idxHuman].Trim() == "1";
                string disp = idxName >= 0 && idxName < cols.Length ? cols[idxName].Trim() : $"Actor_{pid}";
                TeamId team = TeamId.None;
                if (idxTeam >= 0 && idxTeam < cols.Length && Enum.TryParse<TeamId>(cols[idxTeam].Trim(), true, out var pt))
                    team = pt;

                var m = new ActorMeta
                {
                    id = pid,
                    name = string.IsNullOrEmpty(disp) ? $"Subject_{pid}" : disp,
                    isHuman = isHuman,
                    team = team,
                    weaponIdx = spec.weaponIndex,
                    scopeIdx = spec.scopeIndex
                };
                _actors[pid] = m;
                _actorList.Add(m);
                if (isHuman && FocalActorId <= 0) FocalActorId = pid;
            }
        }

        private void LoadTicksWindow(TuringTrialSpec spec, float clipEnd)
        {
            float winLo = _clipStartT - 0.5f;
            float winHi = clipEnd + 1.0f;

            using (var row = new TicksWindow(spec.ticksCsvPath, winLo))
            {
                int cPid = row.Column("participant_id");
                int cAlive = row.Column("alive");
                int cPx = row.Column("pos_x");
                int cPy = row.Column("pos_y");
                int cPz = row.Column("pos_z");
                int cVx = row.Column("vel_x");
                int cVy = row.Column("vel_y");
                int cVz = row.Column("vel_z");
                int cYaw = row.Column("yaw");
                int cPit = row.Column("pitch");
                int cMx = row.Column("move_x");
                int cMy = row.Column("move_y");
                int cSpr = row.Column("is_sprinting");
                int cCr = row.Column("is_crouching");
                int cPr = row.Column("is_proning");
                int cAim = row.Column("is_aiming");
                int cRel = row.Column("is_reloading");
                int cWep = row.Column("weapon");
                int cAmmo = row.Column("ammo_mag");
                int cHp = row.Column("hp");
                int cArm = row.Column("armor");
                int cOpt = row.Column("optic");
                int cSlide = row.Column("is_sliding");
                int cLean = row.Column("lean");
                int cSup = row.Column("is_suppressed");
                _logsMuzzle = cSup >= 0;

                while (row.Next())
                {
                    float t = row.Time;
                    if (t > winHi) break;
                    if (!row.TryWhole(cPid, out int pid)) continue;
                    if (!_actors.TryGetValue(pid, out var meta)) continue;
                    string gun = row.Text(cWep, meta.gunText), sight = row.Text(cOpt, meta.sightText);
                    if (gun != meta.gunText) { meta.gunText = gun; meta.gunIs = TuringTestRunner.MapWeaponIndex(gun); if (meta.gunIs >= LR2.Game.LR2Session.PrimaryWeaponNames.Length) meta.gunIs = 1; meta.slotIs = WeaponSlotOf(gun); }
                    if (sight != meta.sightText) { meta.sightText = sight; meta.sightIs = TuringTestRunner.MapScopeIndex(sight); }

                    var f = new TickFrame
                    {
                        t = t,
                        alive = row.Yes(cAlive),
                        pos = new Vector3(row.Number(cPx), row.Number(cPy), row.Number(cPz)),
                        vel = new Vector3(row.Number(cVx), row.Number(cVy), row.Number(cVz)),
                        yaw = row.Number(cYaw),
                        pitch = row.Number(cPit),
                        moveX = row.Number(cMx),
                        moveY = row.Number(cMy),
                        sprint = row.Yes(cSpr),
                        crouch = row.Yes(cCr),
                        prone = row.Yes(cPr),
                        aim = row.Yes(cAim),
                        reloading = row.Yes(cRel),
                        ammoMag = row.TryWhole(cAmmo, out int am) ? am : 30,
                        hp = row.Number(cHp, 100f),
                        armor = row.Number(cArm, 50f),
                        weaponIdx = gun != null ? meta.gunIs : meta.weaponIdx,
                        scopeIdx = sight != null ? meta.sightIs : meta.scopeIdx,
                        sliding = row.Yes(cSlide),
                        lean = row.Number(cLean),
                        slot = gun != null ? meta.slotIs : 0,
                        suppressed = row.Yes(cSup)
                    };
                    if (meta.frames.Count == 0)
                    {
                        meta.weaponIdx = f.weaponIdx;
                        meta.scopeIdx = f.scopeIdx;
                        if (f.slot == 0) meta.hasPrimaryLoadout = true;
                    }
                    else if (!meta.hasPrimaryLoadout && f.slot == 0)
                    {
                        meta.weaponIdx = f.weaponIdx;
                        meta.scopeIdx = f.scopeIdx;
                        meta.hasPrimaryLoadout = true;
                    }
                    meta.frames.Add(f);
                }
            }
        }

        /// <summary>The event rows a replay uses, of the whole match: the choice of the clip needs them, and what happened before the
        /// clip has left its marks on the world.</summary>
        private void LoadEvents(TuringTrialSpec spec)
        {
            _events.Clear();
            LR2SiteGate.ReplayBegin(spec.metaJsonPath, spec.eventsCsvPath);      // the map as it was in that match
            LR2DustSim.ReplayBegin(spec.metaJsonPath, spec.eventsCsvPath);
            LR2BentMetal.ReplayBegin(spec.metaJsonPath, spec.eventsCsvPath);
            _logStartT = -1f;
            _logEndT = 0f;
            if (string.IsNullOrEmpty(spec.eventsCsvPath) || !File.Exists(spec.eventsCsvPath)) return;

            using (var sr = new StreamReader(spec.eventsCsvPath))
            {
                string hdrLine = sr.ReadLine();
                if (string.IsNullOrEmpty(hdrLine)) return;
                var h = hdrLine.Split(',');
                int cT = Array.IndexOf(h, "match_time");
                int cType = Array.IndexOf(h, "event_type");
                int cAct = Array.IndexOf(h, "actor_id");
                int cTgt = Array.IndexOf(h, "target_id");
                int cPx = Array.IndexOf(h, "pos_x");
                int cPy = Array.IndexOf(h, "pos_y");
                int cPz = Array.IndexOf(h, "pos_z");
                int cYaw = Array.IndexOf(h, "yaw");
                int cPit = Array.IndexOf(h, "pitch");
                int cDist = Array.IndexOf(h, "dist_m");
                int cDmg = Array.IndexOf(h, "damage");
                int cZone = Array.IndexOf(h, "zone");
                int cWep = Array.IndexOf(h, "weapon");
                int cExt = Array.IndexOf(h, "extra");

                while (!sr.EndOfStream)
                {
                    string line = sr.ReadLine();
                    if (string.IsNullOrEmpty(line)) continue;
                    var cols = line.Split(',');
                    if (cols.Length <= Mathf.Max(cT, cType)) continue;
                    if (!TryFloat(cols[cT], out float t)) continue;
                    if (_logStartT < 0f) _logStartT = t;
                    _logEndT = Mathf.Max(_logEndT, t);
                    string raw = cols[cType].Trim(), type = UsedType(raw);
                    int aid = cAct >= 0 && int.TryParse(cols[cAct], out int a) ? a : 0;
                    LR2BentMetal.ReplayRow(raw, t, new Vector3(GetF(cols, cPx), GetF(cols, cPy), GetF(cols, cPz)), cWep >= 0 && cWep < cols.Length ? cols[cWep].Trim() : "", cExt >= 0 && cExt < cols.Length ? cols[cExt].Trim() : "");
                    int tid = cTgt >= 0 && int.TryParse(cols[cTgt], out int tg) ? tg : 0;
                    if (type == null)
                    {
                        if (ReplayWorld.Wants(raw))
                            _world.Add(raw, t, aid, new Vector3(GetF(cols, cPx), GetF(cols, cPy), GetF(cols, cPz)), GetF(cols, cDist),
                                       cWep >= 0 && cWep < cols.Length ? cols[cWep].Trim() : "", cExt >= 0 && cExt < cols.Length ? cols[cExt].Trim() : "", tid);
                        continue;
                    }

                    HitZone hz = HitZone.UpperTorso;
                    if (cZone >= 0 && cZone < cols.Length) Enum.TryParse<HitZone>(cols[cZone].Trim(), true, out hz);

                    _events.Add(new ReplayEvent
                    {
                        t = t,
                        type = type,
                        actorId = aid,
                        targetId = tid,
                        pos = new Vector3(GetF(cols, cPx), GetF(cols, cPy), GetF(cols, cPz)),
                        yaw = GetF(cols, cYaw),
                        pitch = GetF(cols, cPit),
                        distM = GetF(cols, cDist, 45f),
                        damage = GetF(cols, cDmg),
                        zone = hz,
                        weapon = cWep >= 0 && cWep < cols.Length ? cols[cWep].Trim() : "",
                        extra = cExt >= 0 && cExt < cols.Length ? cols[cExt].Trim() : ""
                    });
                    if (type == "GRENADE_THROW") _world.NoteThrow(_events[_events.Count - 1].extra);
                    // rows written inside a physics step can carry a slightly earlier time than the row before
                    for (int i = _events.Count - 1; i > 0 && _events[i].t < _events[i - 1].t; i--)
                        (_events[i], _events[i - 1]) = (_events[i - 1], _events[i]);
                }
            }
        }

        /// <summary>The rows a replay plays or chooses its clip by; the others (sounds, near misses, sight, marks) are left in the file.</summary>
        private static readonly string[] UsedTypes = { "SHOT", "HIT", "KILL", "RESPAWN", "JUMP", "GRENADE_THROW", "MELEE_SWING" };
        private static string UsedType(string type)
        {
            foreach (string u in UsedTypes) if (u == type) return u;
            return null;
        }

        private void SpawnReplayActors()
        {
            var mm = MatchManager.Instance;
            if (mm == null) return;
            FocalCombatant = null;

            // Blind: the watched soldier comes first and is Subject_1, whoever he is, as in the live trials (side by side A is 1 and B
            // is 2). By their numbers in the log the person was always 1, and the kill feed, the score line and the chat said so.
            var order = new List<ActorMeta>(_actorList);
            bool blind = !_spec.isPractice && !_spec.fullMatchViewer;
            if (blind)
            {
                foreach (int id in _spec.sideBySide ? new[] { _spec.pairRightActorId, _spec.pairLeftActorId } : new[] { FocalActorId })
                {
                    int first = order.FindIndex(a => a.id == id);
                    if (first > 0) { var watched = order[first]; order.RemoveAt(first); order.Insert(0, watched); }
                }
            }
            int subject = 0;
            foreach (var actor in order)
            {
                if (actor.frames.Count == 0) continue;
                var f0 = actor.frames[0];
                string disp = _spec.isPractice
                    ? (actor.isHuman ? actor.name + " [HUMAN]" : actor.name)
                    : $"Subject_{(blind ? ++subject : actor.id)}";
                var c = mm.SpawnReplayParticipant(disp, actor.team, f0.pos, f0.yaw, actor.weaponIdx, actor.scopeIdx);
                if (c == null) continue;
                var sc = c.GetComponent<SoldierController>();
                if (sc == null) continue;
                var input = new ReplayInputSource();
                sc.InputSource = input;
                sc.ControlsEnabled = true;
                sc.ReplayPoseBypass = true;
                sc.SyncPositionImmediate(f0.pos, f0.yaw, f0.pitch);
                if (sc.Health != null) sc.Health.SetHealthAndArmorForReplay(f0.hp, f0.armor);

                actor.soldier = sc;
                actor.combatant = c;
                actor.input = input;
                actor.spawnedAlive = true;
                actor.lastAppliedScope = actor.scopeIdx;
                // Only the soldier the trial names. (Until 12-22 a person in the recording, always the first row, took the place
                // of the recorded bot that was asked for: such a blind trial showed the person.)
                if (actor.id == FocalActorId) FocalCombatant = c;
            }

            if (FocalCombatant == null)
            {
                var other = _actorList.Find(a => a.isHuman && a.combatant != null) ?? _actorList.Find(a => a.combatant != null);
                if (other != null)
                {
                    Debug.LogWarning($"[LR2 Replay] Participant {FocalActorId} is not in this recording; {(other.isHuman ? "the person" : "participant " + other.id)} is watched");
                    FocalCombatant = other.combatant;
                    FocalActorId = other.id;
                }
            }

            // B212: a match recorded with the pose log replays exactly what was drawn: the driver writes every soldier's
            // recorded transforms last in the frame, over this re-simulation (kept for timing, sounds and old logs)
            string posePath = ReplayStudio.Config.usePoseLogs && !ReplayCheck.NoPoseReplay ? PoseReplayDriver.PosePathFor(_spec.ticksCsvPath) : null;
            _poses = PoseReplayDriver.Attach(this, posePath, _spec.ticksCsvPath);
            if (_poses != null)
                foreach (var actor in _actorList)
                    if (actor.soldier != null) _poses.Bind(actor.id, actor.soldier);
            UsingPoseLog = _poses != null && _poses.BoundActors > 0;

            _spawnFrame = Time.frameCount;
            if (_spec.sideBySide)
            {
                _actors.TryGetValue(_spec.pairLeftActorId, out var la);
                _actors.TryGetValue(_spec.pairRightActorId, out var ra);
                PairLeft = la != null ? la.combatant : null;
                PairRight = ra != null ? ra.combatant : null;
                SideBySideView.Create(this, PairLeft, PairRight);
                return;
            }
            if (!_spec.fullMatchViewer) TuringTestRunner.FocalSubject = FocalCombatant;
            SpectatorCamera.Ensure();
            if (SpectatorCamera.Instance != null && FocalCombatant != null)
                SpectatorCamera.Instance.SetTarget(FocalCombatant);
            if (_spec.fullMatchViewer) ReplayViewerHUD.Create(this);
        }

        /// <summary>The soldier whose hit markers and kill skulls are shown: the focal human in a Turing trial, whoever is
        /// watched through their eyes in the viewer, nobody side by side (neither pane gets HUD feedback).</summary>
        private Combatant HudSubject
        {
            get
            {
                if (_spec == null) return FocalCombatant;
                if (_spec.sideBySide) return null;
                if (_spec.fullMatchViewer)
                    return ReplayStudio.Config.viewerHitMarkers && SpectatorCamera.Instance != null
                           && SpectatorCamera.Instance.CurrentView == SpectatorCamera.ViewMode.Eye
                        ? SpectatorCamera.Target : null;
                return FocalCombatant;
            }
        }

        private bool ViewedThroughEyes(Combatant c)
        {
            if (c == null) return false;
            if (SideBySideView.IsEyeSubject(c)) return true;
            return SpectatorCamera.Instance != null && SpectatorCamera.Instance.CurrentView == SpectatorCamera.ViewMode.Eye
                   && c == SpectatorCamera.Target;
        }

        /// <summary>Jump to a match time (viewer seek). Cursors are re-found by binary search; events in between are skipped,
        /// and deaths / respawns follow the logged alive flag on the next update.</summary>
        public void SeekTo(float matchTime)
        {
            if (!_active) return;
            _clipElapsed = ElapsedAt(matchTime);
            JumpTo(MatchTime, news: false);
        }

        /// <summary>Everything as it was at this time of the log. <paramref name="news"/>: the clip itself leaves out a dead time, so
        /// who died in it is told; after a seek or at the start of a loop it is not.</summary>
        private void JumpTo(float t, bool news)
        {
            foreach (var m in _actorList)
            {
                if (m.frames.Count == 0) continue;
                int lo = 0, hi = m.frames.Count - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (m.frames[mid].t <= t) lo = mid; else hi = mid - 1;
                }
                m.cursor = lo;
                m.prevReloading = m.frames[lo].reloading;
                m.prevSliding = m.frames[lo].sliding;
                m.killedAt = -1f;
            }
            int elo = 0, ehi = _events.Count;
            while (elo < ehi)
            {
                int mid = (elo + ehi) >> 1;
                if (_events[mid].t <= t) elo = mid + 1; else ehi = mid;
            }
            _eventCursor = elo;
            if (!news) ImpactSystem.ClearMarks();       // another moment: its holes are not made yet, or long faded
            FindThrows(t);
            _jumped = !news;
            for (int i = 0; i < _actorList.Count; i++) UpdateActor(_actorList[i], t, applyTransform: true);
            _jumped = false;
            RecountScore(t);
            if (_world != null && _world.Ready) WorldStep(t, jump: true);
        }

        /// <summary>Kills and deaths of the clip up to now. Set after every jump: a clip that starts over would count its kills
        /// again in every round.</summary>
        private void RecountScore(float t)
        {
            var mm = MatchManager.Instance;
            foreach (var m in _actorList) if (m.combatant != null) m.combatant.stats.Reset();
            var teams = new Dictionary<TeamId, int>();
            foreach (var m in _actorList) if (m.combatant != null && m.combatant.Team != TeamId.None) teams[m.combatant.Team] = 0;
            for (int i = 0; i < _events.Count && _events[i].t <= t; i++)
            {
                var ev = _events[i];
                if (ev.type != "KILL" || ev.t < _clipStartT) continue;
                if (!_actors.TryGetValue(ev.targetId, out var victim) || victim.combatant == null) continue;
                victim.combatant.stats.deaths++;
                victim.combatant.stats.currentStreak = 0;
                if (ev.actorId == ev.targetId || !_actors.TryGetValue(ev.actorId, out var by) || by.combatant == null) continue;
                var st = by.combatant.stats;
                st.kills++;
                st.currentStreak++;
                st.bestStreak = Mathf.Max(st.bestStreak, st.currentStreak);
                if (by.combatant.Team != TeamId.None) teams[by.combatant.Team]++;
            }
            // in a flag match the captures count too, and those are not in the kills
            if (mm != null && mm.IsTeamMode && mm.Settings != null && !mm.Settings.IsFlagMode)
                foreach (var team in teams) mm.NetSetTeamScore(team.Key, team.Value);
        }

        private static int WeaponSlotOf(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string s = raw.ToUpperInvariant();
            if (s.Contains("MK23") || s.Contains("PISTOL") || s.Contains("GLOCK") || s.Contains("M1911")) return 1;
            if (s.Contains("KNIFE") || s.Contains("TORCH")) return 2;
            return 0;
        }

        private void Update()
        {
            if (!_active) return;
            // the viewer follows the recorded human once the spectator camera has started (its Start picks a soldier itself)
            if (_spec != null && _spec.fullMatchViewer && !_viewerTargetSet && Time.frameCount > _spawnFrame + 2 && SpectatorCamera.Instance != null)
            {
                _viewerTargetSet = true;
                // viewer settings (Replay Studio dialog): start on the recorded human, in the chosen view, director on or off
                var vc = ReplayStudio.Config;
                SpectatorCamera.Instance.AutoDirector = !vc.viewerFollowHuman;
                SpectatorCamera.Instance.SetViewTransient(vc.viewerStartView);
                if (FocalCombatant != null) SpectatorCamera.Instance.SetTarget(FocalCombatant);
            }
            float before = MatchTime;
            bool held = Holding;
            Hold();
            if (held && !Holding && _world != null && _world.Ready) WorldFall(before);
            if (!Holding) _clipElapsed = Mathf.Min(_clipElapsed + Time.deltaTime, _clipDuration);
            float targetT = MatchTime;
            if (CrossesCut(before, targetT))
            {
                CutsPassed++;
                JumpTo(targetT, news: true);
            }

            for (int i = 0; i < _actorList.Count; i++)
                UpdateActor(_actorList[i], targetT, applyTransform: true);
            if (_jumped) { _jumped = false; RecountScore(targetT); }

            bool set = _world != null && !_world.Ready && Time.frameCount >= _spawnFrame + WorldSetUpFrames;
            if (_world != null && _world.Ready && _world.Grenades) StartThrows(targetT);
            ProcessEvents(targetT);
            StopKicks();
            if (set || _world != null && _world.Ready) WorldStep(targetT, jump: set);
        }

        /// <summary>
        /// A shown round of an automatic rifle starts a recoil that goes round until it is stopped, and no trigger is let go in a
        /// replay: it is stopped here, a little over one round's time after the last one, as on the copies of a network match.
        /// </summary>
        private void StopKicks()
        {
            for (int i = 0; i < _actorList.Count; i++)
            {
                var m = _actorList[i];
                if (m.kickStop <= 0f || Time.time < m.kickStop) continue;
                m.kickStop = 0f;
                if (m.soldier != null && m.soldier.RecoilAnimation != null) m.soldier.RecoilAnimation.Stop();
            }
        }

        private void LateUpdate()
        {
            if (!_active) return;
            float targetT = MatchTime;
            for (int i = 0; i < _actorList.Count; i++)
                UpdateActor(_actorList[i], targetT, applyTransform: true);
        }

        private void UpdateActor(ActorMeta m, float targetT, bool applyTransform)
        {
            if (m.soldier == null || m.frames.Count == 0) return;

            while (m.cursor + 1 < m.frames.Count && m.frames[m.cursor + 1].t <= targetT)
                m.cursor++;

            TickFrame a = m.frames[m.cursor];
            TickFrame b = (m.cursor + 1 < m.frames.Count) ? m.frames[m.cursor + 1] : a;
            float span = Mathf.Max(0.0001f, b.t - a.t);
            float u = Mathf.Clamp01((targetT - a.t) / span);

            bool shouldBeAlive = a.alive && m.killedAt < a.t;   // a kill that was played counts before the next row says so
            if (!shouldBeAlive && m.soldier.Health != null && m.soldier.Health.IsAlive)
            {
                // The first row that says dead has the time of the KILL row, and rows are applied before events: ask the log who
                // it was. (Until 12-22 nobody was credited: the feed named no killer and every score stayed 0, unlike a live trial.)
                if (_jumped) m.soldier.Health.Kill(DamageType.Bullet);
                else m.soldier.Health.Die(DeathOf(m, targetT));
            }
            else if (shouldBeAlive && m.soldier.Health != null && !m.soldier.Health.IsAlive)
            {
                m.soldier.Respawn(a.pos, a.yaw);
                m.soldier.ReplayPoseBypass = true;
                m.soldier.InputSource = m.input;
                m.soldier.ControlsEnabled = true;
            }

            if (!shouldBeAlive) return;

            bool jumpCut = (b.pos - a.pos).sqrMagnitude > 16f || !b.alive;
            Vector3 pos = jumpCut ? a.pos : Vector3.Lerp(a.pos, b.pos, u);
            float yaw = jumpCut ? a.yaw : Mathf.LerpAngle(a.yaw, b.yaw, u);
            float pitch = jumpCut ? a.pitch : Mathf.Lerp(a.pitch, b.pitch, u);

            if (applyTransform && !LR2Execution.IsParticipant(m.soldier))
                m.soldier.SyncPositionImmediate(pos, yaw, pitch);

            m.input.move = new Vector2(a.moveX, a.moveY);
            m.input.sprint = a.sprint;
            m.input.aim = a.aim;
            m.input.lean = a.lean;
            float now = Time.time;
            // a crouch toggle while sprinting starts a slide, and one while airborne / sliding / mantling is dropped (review r1):
            // stance changes go only to a soldier standing or walking
            var mv = m.soldier.Movement;
            bool canToggle = mv != null && (mv.State == SoldierMoveState.Idle || mv.State == SoldierMoveState.Walking);
            if (now >= m.nextStanceToggleAt && !a.sliding && canToggle)
            {
                if (a.prone != m.soldier.IsProning) { m.input.prone = true; m.nextStanceToggleAt = now + 0.35f; }
                else if (!a.prone && a.crouch != m.soldier.IsCrouching) { m.input.crouch = true; m.nextStanceToggleAt = now + 0.25f; }
            }
            if (a.sliding && !m.prevSliding) m.input.slide = true;
            m.prevSliding = a.sliding;
            // the quick knife (F) is in the hands for half a second: as a change of guns it came late and kept the rifle away for a second, with its shots
            var items = m.soldier.Items;
            if (a.slot >= 0 && a.slot != m.soldier.ActiveSlot && a.slot < items.Count && (items[a.slot] is LR2Melee || m.soldier.ActiveItem is LR2Melee))
            {
                m.soldier.ReplayEquip(a.slot);
                m.nextSlotSwitchAt = now;
            }
            if (m.stabAt >= 0f && m.soldier.ActiveItem is LR2Melee knife) { knife.ReplayStab(); m.stabAt = -1f; }
            else if (now > m.stabAt + 0.3f) m.stabAt = -1f;
            if (now >= m.nextSlotSwitchAt && a.slot != m.soldier.ActiveSlot && a.slot < m.soldier.Items.Count)
            {
                m.input.weaponSlot = a.slot;
                m.nextSlotSwitchAt = now + 0.9f;
            }
            if (a.slot == m.soldier.ActiveSlot) FitParts(m, a);
            if (a.reloading && !m.prevReloading) m.input.reload = true;
            m.prevReloading = a.reloading;

            if (m.soldier.Health != null) m.soldier.Health.SetHealthAndArmorForReplay(a.hp, a.armor);
            if (m.soldier.ActiveFirearm != null) m.soldier.ActiveFirearm.SetReplayAmmo(a.ammoMag);
        }

        /// <summary>The muzzle and the sight of the gun in his hands, as logged. Also with a pose log: that moves and shows the parts it
        /// finds, but a suppressor is built when it is fitted, and the iron-sight body and the sight picture are the gun's own.</summary>
        private void FitParts(ActorMeta m, in TickFrame a)
        {
            var gun = m.soldier.ActiveFirearm;
            if (gun == null) return;
            bool changed = false;
            if (_logsMuzzle && (gun != m.muzzleGun || a.suppressed != m.muzzle))
            {
                m.muzzleGun = gun;
                m.muzzle = a.suppressed;   // tried once: a gun that cannot do it is not asked again every frame
                if (gun.IsSuppressed != a.suppressed) changed = gun.SetSuppressor(a.suppressed);
            }
            if (a.slot == 0 && a.scopeIdx != m.lastAppliedScope && gun.HasUnifiedScopes)
            {
                gun.ApplyScopeChoice(a.scopeIdx);
                m.lastAppliedScope = a.scopeIdx;
                changed = true;
            }
            if (changed && _poses != null) _poses.PartsChanged(m.id);
        }

        /// <summary>What ended this life: the soldier's last KILL row up to now.</summary>
        private DamageInfo DeathOf(ActorMeta m, float targetT)
        {
            int row = -1;
            for (int i = _eventCursor; i < _events.Count && _events[i].t <= targetT + 0.02f; i++)
                if (_events[i].targetId == m.id && _events[i].type == "KILL") row = i;
            for (int i = Mathf.Min(_eventCursor, _events.Count) - 1; i >= 0 && row < 0; i--)
                if (_events[i].targetId == m.id && _events[i].type == "KILL") row = i;
            if (row >= 0) return KillInfo(_events[row], m);
            return new DamageInfo { amount = 100f, type = DamageType.Bullet, point = m.soldier.transform.position, weaponName = nameof(DamageType.Bullet) };
        }

        private DamageInfo KillInfo(in ReplayEvent ev, ActorMeta victim)
        {
            var killer = _actors.TryGetValue(ev.actorId, out var by) ? by.combatant : null;
            // logs before schema 7 do not say what kind of damage it was
            if (!Enum.TryParse(ExtraField(ev.extra, "type"), out DamageType type))
                type = ev.weapon.IndexOf("frag", StringComparison.OrdinalIgnoreCase) >= 0 || ev.weapon.IndexOf("explo", StringComparison.OrdinalIgnoreCase) >= 0
                    ? DamageType.Explosion : DamageType.Bullet;
            Vector3 chest = victim.combatant != null ? victim.combatant.ChestPosition : ev.pos + Vector3.up * 1.25f;
            return new DamageInfo
            {
                attacker = killer,
                amount = 100f,
                type = type,
                zone = ev.zone,
                weaponName = ev.weapon,
                point = chest,
                direction = killer != null && killer != victim.combatant && type == DamageType.Bullet ? chest - killer.ChestPosition : Vector3.zero,
                distance = ev.distM,
                penetrated = ExtraField(ev.extra, "wb") == "1"
            };
        }

        /// <summary>The value of key= in an extra column (fields are parted by ;), or null.</summary>
        internal static string ExtraField(string extra, string key)
        {
            if (string.IsNullOrEmpty(extra)) return null;
            int i = 0;
            while (i < extra.Length)
            {
                int end = extra.IndexOf(';', i);
                if (end < 0) end = extra.Length;
                if (end - i > key.Length && extra[i + key.Length] == '=' && string.CompareOrdinal(extra, i, key, 0, key.Length) == 0)
                    return extra.Substring(i + key.Length + 1, end - i - key.Length - 1);
                i = end + 1;
            }
            return null;
        }

        private void ProcessEvents(float targetT)
        {
            while (_eventCursor < _events.Count && _events[_eventCursor].t <= targetT)
            {
                var ev = _events[_eventCursor++];
                _actors.TryGetValue(ev.actorId, out var actor);
                switch (ev.type)
                {
                    case "SHOT":
                        if (actor != null && actor.soldier != null && actor.soldier.ActiveFirearm != null && !actor.soldier.IsDead)
                        {
                            var gun = actor.soldier.ActiveFirearm;
                            bool fp = ViewedThroughEyes(actor.combatant);
                            Vector3 endPt = actor.soldier.AimOrigin + actor.soldier.AimDirection * (ev.distM > 0.5f ? ev.distM : 45f);
                            bool suppressed = gun.IsSuppressed, endLogged = false;
                            if (!string.IsNullOrEmpty(ev.extra))
                            {
                                if (ev.extra.IndexOf("supp", StringComparison.OrdinalIgnoreCase) >= 0) suppressed = true;
                                else if (ev.extra.IndexOf("loud", StringComparison.OrdinalIgnoreCase) >= 0) suppressed = false;
                                if (TryPoint(ev.extra, "end=", out Vector3 end)) { endPt = end; endLogged = true; }
                            }
                            gun.PlayReplayShotEffects(endPt, true, suppressed, actor.soldier.IsAiming, fp);
                            actor.kickStop = Time.time + 1.25f * (gun.Definition != null ? gun.Definition.SecondsBetweenShots : 0.1f);
                            LR2.Audio.LR2ScorePlayer.NoteReplayShot(actor.combatant, suppressed);
                            LR2GroundHaze.ReplayShot(actor.soldier.AimOrigin, endPt, suppressed);
                            LR2DustSim.Shot(actor.soldier.AimOrigin, endPt, suppressed);
                            if (Marks) MarkShot(_eventCursor - 1, endPt, endLogged, actor.soldier);
                        }
                        break;

                    case "MELEE_SWING":
                        if (actor != null && actor.soldier != null && !actor.soldier.IsDead) actor.stabAt = Time.time;
                        break;

                    case "HIT":
                        if (Marks) MarkHit(ev, actor);
                        StainOf(ev, actor);
                        if (_spec != null && _spec.sideBySide && actor != null) SideBySideView.NotifyHit(actor.combatant, ev.zone == HitZone.Head, false);
                        if (actor != null && actor.combatant != null && actor.combatant == HudSubject)
                        {
                            bool hs = ev.zone == HitZone.Head;
                            bool armorHit = ev.extra != null && ev.extra.IndexOf("armor=1", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool armorBroke = ev.extra != null && (ev.extra.IndexOf("break=1", StringComparison.OrdinalIgnoreCase) >= 0
                                || ev.extra.IndexOf("armor_break", StringComparison.OrdinalIgnoreCase) >= 0);
                            HitFeedbackHUD.ShowReplayHit(hs, false, ev.pos, armorHit, armorBroke, ev.damage);     // the point of the hit, as in a live match
                        }
                        break;

                    case "KILL":
                        bool other = ev.actorId != ev.targetId;   // his own grenade is no hit to mark
                        if (other && _spec != null && _spec.sideBySide && actor != null) SideBySideView.NotifyHit(actor.combatant, ev.zone == HitZone.Head, true);
                        if (other && actor != null && actor.combatant != null && actor.combatant == HudSubject)
                            HitFeedbackHUD.ShowReplayHit(ev.zone == HitZone.Head, true, ev.pos + Vector3.up * 1.3f, false, false, ev.damage);
                        if (_actors.TryGetValue(ev.targetId, out var victim) && victim.soldier != null && victim.soldier.Health != null)
                        {
                            victim.killedAt = ev.t;
                            if (victim.soldier.Health.IsAlive) victim.soldier.Health.Die(KillInfo(ev, victim));
                        }
                        break;

                    case "JUMP":
                        if (actor != null && actor.input != null) actor.input.jump = true;
                        break;

                    case "GRENADE_THROW":
                        if (_world != null && _world.Grenades)
                        {
                            // his arm has moved already (StartThrows); this is the moment the grenade leaves the hand
                            if (_world.Ready && actor != null && actor.soldier != null && TryPoint(ev.extra, "vel=", out Vector3 vel))
                                _world.Throw(ev.actorId, actor.soldier, ev.pos, vel, ev.t);
                        }
                        else if (actor != null && actor.input != null)
                        {
                            if (actor.soldier != null && actor.soldier.GrenadesLeft <= 0)
                                actor.soldier.SetGrenadesLeft(1);
                            actor.input.grenade = true;
                        }
                        break;
                }
            }
        }

        /// <summary>A recorded hit soaks into the hit man's clothes, as it did in the match.</summary>
        private void StainOf(in ReplayEvent ev, ActorMeta shooter, float age = 0f, Vector3? at = null)
        {
            if (!_actors.TryGetValue(ev.targetId, out var hurt) || hurt.soldier == null) return;
            // a hit the armour took alone leaves no blood
            if (TryFloat(ExtraField(ev.extra, "arm") ?? "0", out float armour) && armour >= ev.damage - 0.05f) return;
            if (!Enum.TryParse(ExtraField(ev.extra, "type"), out DamageType type)) type = DamageType.Bullet;
            var from = shooter != null && shooter.combatant != null && shooter.combatant != hurt.combatant ? shooter.combatant.ChestPosition : ev.pos - hurt.soldier.transform.forward;
            Vector3 point = at ?? ev.pos;
            LR2.FX.LR2Dismember.ReplayHit(hurt.soldier, point, point - from, ev.zone, ev.damage, type, age);
        }

        /// <summary>After a jump: the clothes carry every recorded hit of the man's present life. The hit is put where it was on him
        /// (from his row of that moment), not where it was in the world.</summary>
        internal void Restain(float t)
        {
            foreach (var m in _actorList)
            {
                if (m.soldier == null || m.frames.Count == 0) continue;
                int from = 0;
                for (int i = 0; i < _eventCursor; i++)
                    if (_events[i].type == "RESPAWN" && _events[i].actorId == m.id) from = i + 1;
                int row = 0;
                for (int i = from; i < _eventCursor; i++)
                {
                    var ev = _events[i];
                    if (ev.type != "HIT" || ev.targetId != m.id) continue;
                    while (row + 1 < m.frames.Count && m.frames[row + 1].t <= ev.t) row++;
                    var then = m.frames[row];
                    Vector3 local = Quaternion.Euler(0f, -then.yaw, 0f) * (ev.pos - then.pos);
                    _actors.TryGetValue(ev.actorId, out var shooter);
                    StainOf(ev, shooter, Mathf.Max(0f, t - ev.t), m.soldier.transform.position + Quaternion.Euler(0f, m.soldier.Yaw, 0f) * local);
                }
            }
        }

        internal SoldierController SoldierById(int id) => _actors.TryGetValue(id, out var m) ? m.soldier : null;

        internal void ForEachSoldier(Action<int, SoldierController> fn)
        {
            if (fn == null) return;
            for (int i = 0; i < _actorList.Count; i++)
                if (_actorList[i].soldier != null) fn(_actorList[i].id, _actorList[i].soldier);
        }

        private static bool TryFloat(string s, out float v) =>
            float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        private static float GetF(string[] cols, int idx, float def = 0f)
        {
            if (idx < 0 || idx >= cols.Length) return def;
            return TryFloat(cols[idx], out float v) ? v : def;
        }
    }
}
