using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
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
    public class TelemetryMatchReplayer : MonoBehaviour
    {
        public static TelemetryMatchReplayer Instance { get; private set; }
        public static bool IsPlaying => Instance != null && Instance._active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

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
        private float _logEndT;
        private bool _active;
        private int _spawnFrame;
        private bool _viewerTargetSet;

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
            FindClipWindow(spec);
            if (spec.fixedClipStartT >= 0f) _clipStartT = spec.fixedClipStartT;   // a loop replays the same window
            if (spec.fullMatchViewer) _clipDuration = Mathf.Max(spec.durationSeconds, _logEndT - _clipStartT + 0.5f);
            LoadTicksWindow(spec);
            LoadEventsWindow(spec);
            SpawnReplayActors();

            _eventCursor = 0;
            while (_eventCursor < _events.Count && _events[_eventCursor].t < _clipStartT)
                _eventCursor++;

            _clipElapsed = 0f;
            _active = _actorList.Count > 0;
            IsLoadedCleanly = _active;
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

        private void FindClipWindow(TuringTrialSpec spec)
        {
            float minT = 0f, maxT = spec.durationSeconds;
            var focalActionTimes = new List<float>();
            var subjEvents = new List<SubjEvent>();   // 12-11 moments: combat events by or on the watched subjects

            if (!string.IsNullOrEmpty(spec.eventsCsvPath) && File.Exists(spec.eventsCsvPath))
            {
                using (var sr = new StreamReader(spec.eventsCsvPath))
                {
                    string hdrLine = sr.ReadLine();
                    if (!string.IsNullOrEmpty(hdrLine))
                    {
                        var hdr = hdrLine.Split(',');
                        int iTime = Array.IndexOf(hdr, "match_time");
                        int iType = Array.IndexOf(hdr, "event_type");
                        int iActor = Array.IndexOf(hdr, "actor_id");
                        int iTarget = Array.IndexOf(hdr, "target_id");
                        float firstT = -1f, lastT = 0f;
                        while (!sr.EndOfStream)
                        {
                            string line = sr.ReadLine();
                            if (string.IsNullOrEmpty(line)) continue;
                            var cols = line.Split(',');
                            if (cols.Length <= Mathf.Max(iTime, iActor)) continue;
                            if (!TryFloat(cols[iTime], out float t)) continue;
                            if (firstT < 0f) firstT = t;
                            if (t > lastT) lastT = t;
                            if (iActor >= 0 && int.TryParse(cols[iActor], out int aid) && iType >= 0
                                && (aid == FocalActorId || aid == spec.pairLeftActorId || aid == spec.pairRightActorId))
                            {
                                string et = cols[iType].Trim();
                                if (et == "SHOT" || et == "HIT" || et == "KILL" || et == "GRENADE_THROW")
                                    focalActionTimes.Add(t);
                            }
                            if (iType >= 0 && iActor >= 0 && cols.Length > iType)
                            {
                                string et = cols[iType].Trim();
                                int k = et == "SHOT" ? 0 : et == "HIT" ? 1 : et == "KILL" ? 2 : et == "GRENADE_THROW" ? 3 : -1;
                                if (k >= 0)
                                {
                                    int.TryParse(cols[iActor], out int ea);
                                    int etg = -1;
                                    if (iTarget >= 0 && iTarget < cols.Length) int.TryParse(cols[iTarget], out etg);
                                    if (IsSubject(spec, ea) || ((k == 1 || k == 2) && IsSubject(spec, etg)))
                                        subjEvents.Add(new SubjEvent { t = t, kind = k, actor = ea, target = etg });
                                }
                            }
                        }
                        if (firstT >= 0f) minT = firstT;
                        if (lastT > minT + 5f) maxT = Mathf.Max(maxT, lastT);
                        _logEndT = lastT;
                    }
                }
            }

            float availMaxStart = Mathf.Max(minT, maxT - _clipDuration);
            if (availMaxStart <= minT + 0.5f || spec.clipStartMode == TuringClipStartMode.Beginning)
            {
                _clipStartT = minT;
                return;
            }

            if (spec.clipStartMode == TuringClipStartMode.Random)
            {
                _clipStartT = UnityEngine.Random.Range(minT, availMaxStart);
                return;
            }

            // 12-11 moments: a chosen kind of window (gunfight / intense / calm), scored for the watched subject(s)
            if (spec.moment != TuringMoment.Busiest && PickMomentWindow(spec, subjEvents, minT, availMaxStart)) return;
            ChosenMoment = TuringMoment.Busiest;

            // AutoAction: find window starting inside [minT, availMaxStart] maximizing combat events over the clip duration.
            if (focalActionTimes.Count == 0)
            {
                _clipStartT = minT;
                return;
            }
            float bestStart = minT;
            int bestCount = -1;
            int right = 0;
            var starts = new List<(float s, int n)>();
            for (int left = 0; left < focalActionTimes.Count; left++)
            {
                float s = Mathf.Clamp(focalActionTimes[left] - 1.5f, minT, availMaxStart);
                while (right < focalActionTimes.Count && focalActionTimes[right] <= s + _clipDuration)
                    right++;
                int cnt = right - left;
                starts.Add((s, cnt));
                if (cnt > bestCount)
                {
                    bestCount = cnt;
                    bestStart = s;
                }
            }
            _clipStartT = bestStart;
            if (spec.sideBySide && starts.Count > 1)
            {
                // a side-by-side pair takes a random busy window (at least 60 % of the busiest), so repeated pairs from one
                // match do not all show the same fight
                var good = starts.FindAll(w => w.n >= Mathf.CeilToInt(bestCount * 0.6f));
                if (good.Count > 0) _clipStartT = good[UnityEngine.Random.Range(0, good.Count)].s;
            }
        }

        private struct SubjEvent { public float t; public int kind, actor, target; }   // kind: 0 shot, 1 hit, 2 kill, 3 grenade

        /// <summary>The kind of moment the clip shows, and whether a window of that kind was found (false: the closest one).</summary>
        public TuringMoment ChosenMoment { get; private set; } = TuringMoment.Busiest;
        public bool MomentFits { get; private set; } = true;

        private bool IsSubject(TuringTrialSpec spec, int id) =>
            id > 0 && (spec.sideBySide ? id == spec.pairLeftActorId || id == spec.pairRightActorId : id == FocalActorId);

        /// <summary>
        /// 12-11 (user: "pick meaningful moments, and moments that are similar for both bot and the player: gunfight, intense
        /// moments, slow moments"). Every 0.5 s start is scored per subject from the logged events: GUNFIGHT = a fight that
        /// starts a few seconds in (own shots plus hits given or taken); INTENSE = the most combat (hits, kills, damage taken,
        /// deaths, grenades); CALM = no shots, no damage, no death, alive throughout. Side by side, a window must fit both
        /// soldiers (the lower of the two scores) when bothSameMoment, else either. A random window among the good ones keeps
        /// repeated clips from one match apart. Returns false (old choice) if no window scores at all.
        /// </summary>
        private bool PickMomentWindow(TuringTrialSpec spec, List<SubjEvent> ev, float minT, float maxStart)
        {
            ChosenMoment = spec.moment;
            MomentFits = true;
            var subs = new List<int>();
            if (spec.sideBySide) { if (spec.pairLeftActorId > 0) subs.Add(spec.pairLeftActorId); if (spec.pairRightActorId > 0) subs.Add(spec.pairRightActorId); }
            else if (FocalActorId > 0) subs.Add(FocalActorId);
            if (subs.Count == 0) return false;
            ev.Sort((a, b) => a.t.CompareTo(b.t));
            float L = _clipDuration;
            var starts = new List<float>();
            for (float st = minT; st <= maxStart + 0.001f; st += 0.5f) starts.Add(st);
            if (starts.Count == 0) starts.Add(minT);
            var both = new float[starts.Count];
            var either = new float[starts.Count];
            for (int w = 0; w < starts.Count; w++)
            {
                float lo = starts[w], hi = lo + L;
                float mn = float.MaxValue, sum = 0f;
                foreach (int id in subs)
                {
                    int shots = 0, hits = 0, kills = 0, taken = 0, died = 0, nades = 0;
                    float firstFight = -1f, lastDeathBefore = -999f;
                    foreach (var e in ev)
                    {
                        if (e.kind == 2 && e.target == id && e.t <= lo && e.t > lastDeathBefore) lastDeathBefore = e.t;
                        if (e.t < lo - (spec.moment == TuringMoment.Calm ? 2f : 0f) || e.t > hi) continue;
                        bool inWin = e.t >= lo;
                        if (e.actor == id)
                        {
                            if (e.kind == 0) shots++;   // calm also looks 2 s back: no shots just before the clip
                            else if (e.kind == 1 && inWin) hits++;
                            else if (e.kind == 2 && inWin) kills++;
                            else if (e.kind == 3 && inWin) nades++;
                            if (inWin && e.kind <= 1 && firstFight < 0f) firstFight = e.t - lo;
                        }
                        if (e.target == id && (e.kind == 1 || e.kind == 2))
                        {
                            if (e.kind == 1) taken++; else died++;
                            if (inWin && firstFight < 0f) firstFight = e.t - lo;
                        }
                    }
                    float sc;
                    switch (spec.moment)
                    {
                        case TuringMoment.Gunfight:
                            bool fight = shots >= 2 && (hits + taken) >= 1;
                            // the fight should start 1-6 s in, so the clip shows the lead-up and the whole exchange
                            float lead = firstFight < 0f ? 0f : firstFight < 1f ? 0.4f : firstFight <= 6f ? 1f : firstFight <= 0.45f * L ? 0.6f : 0.2f;
                            sc = fight ? (1f + 0.15f * Mathf.Min(hits + taken + 2 * kills, 10)) * lead : 0f;
                            break;
                        case TuringMoment.Intense:
                            sc = 0.15f * shots + hits + 3f * kills + 0.8f * taken + 2f * died + nades;
                            break;
                        default:   // calm: no shots, no damage either way, alive throughout and not just respawned
                            bool calm = shots == 0 && hits == 0 && kills == 0 && taken == 0 && died == 0 && lo - lastDeathBefore > 4f;
                            sc = calm ? 1f : 0f;
                            break;
                    }
                    mn = Mathf.Min(mn, sc);
                    sum += sc;
                }
                both[w] = mn;
                either[w] = sum / subs.Count;
            }
            float[] use = spec.bothSameMoment ? both : either;
            float best = 0f;
            foreach (float v in use) best = Mathf.Max(best, v);
            if (best <= 0f && spec.bothSameMoment) { use = either; foreach (float v in use) best = Mathf.Max(best, v); MomentFits = false; }
            if (best <= 0f)
            {
                MomentFits = false;
                if (spec.moment != TuringMoment.Calm) return false;
                // no calm window at all: the one with the least combat
                float least = float.MaxValue; int li = 0;
                for (int w = 0; w < starts.Count; w++)
                {
                    int n = 0;
                    foreach (var e in ev) if (e.t >= starts[w] && e.t <= starts[w] + L) n++;
                    if (n < least) { least = n; li = w; }
                }
                _clipStartT = starts[li];
                return true;
            }
            float keep = spec.moment == TuringMoment.Intense ? 0.85f : spec.moment == TuringMoment.Gunfight ? 0.6f : 1f;
            var good = new List<int>();
            for (int w = 0; w < use.Length; w++) if (use[w] >= keep * best) good.Add(w);
            _clipStartT = starts[good[UnityEngine.Random.Range(0, good.Count)]];
            return true;
        }

        private void LoadTicksWindow(TuringTrialSpec spec)
        {
            float winLo = _clipStartT - 0.5f;
            float winHi = _clipStartT + _clipDuration + 1.0f;

            using (var sr = new StreamReader(spec.ticksCsvPath))
            {
                string hdrLine = sr.ReadLine();
                if (string.IsNullOrEmpty(hdrLine)) return;
                var h = hdrLine.Split(',');
                int cT = Array.IndexOf(h, "match_time");
                int cPid = Array.IndexOf(h, "participant_id");
                int cAlive = Array.IndexOf(h, "alive");
                int cPx = Array.IndexOf(h, "pos_x");
                int cPy = Array.IndexOf(h, "pos_y");
                int cPz = Array.IndexOf(h, "pos_z");
                int cVx = Array.IndexOf(h, "vel_x");
                int cVy = Array.IndexOf(h, "vel_y");
                int cVz = Array.IndexOf(h, "vel_z");
                int cYaw = Array.IndexOf(h, "yaw");
                int cPit = Array.IndexOf(h, "pitch");
                int cMx = Array.IndexOf(h, "move_x");
                int cMy = Array.IndexOf(h, "move_y");
                int cSpr = Array.IndexOf(h, "is_sprinting");
                int cCr = Array.IndexOf(h, "is_crouching");
                int cPr = Array.IndexOf(h, "is_proning");
                int cAim = Array.IndexOf(h, "is_aiming");
                int cRel = Array.IndexOf(h, "is_reloading");
                int cWep = Array.IndexOf(h, "weapon");
                int cAmmo = Array.IndexOf(h, "ammo_mag");
                int cHp = Array.IndexOf(h, "hp");
                int cArm = Array.IndexOf(h, "armor");
                int cOpt = Array.IndexOf(h, "optic");
                int cSlide = Array.IndexOf(h, "is_sliding");
                int cLean = Array.IndexOf(h, "lean");

                while (!sr.EndOfStream)
                {
                    string line = sr.ReadLine();
                    if (string.IsNullOrEmpty(line)) continue;
                    var cols = line.Split(',');
                    if (cols.Length <= Mathf.Max(cT, cPid)) continue;
                    if (!TryFloat(cols[cT], out float t)) continue;
                    if (t < winLo) continue;
                    if (t > winHi) break;
                    if (!int.TryParse(cols[cPid].Trim(), out int pid)) continue;
                    if (!_actors.TryGetValue(pid, out var meta)) continue;

                    var f = new TickFrame
                    {
                        t = t,
                        alive = cAlive >= 0 && cols[cAlive].Trim() == "1",
                        pos = new Vector3(GetF(cols, cPx), GetF(cols, cPy), GetF(cols, cPz)),
                        vel = new Vector3(GetF(cols, cVx), GetF(cols, cVy), GetF(cols, cVz)),
                        yaw = GetF(cols, cYaw),
                        pitch = GetF(cols, cPit),
                        moveX = GetF(cols, cMx),
                        moveY = GetF(cols, cMy),
                        sprint = cSpr >= 0 && cols[cSpr].Trim() == "1",
                        crouch = cCr >= 0 && cols[cCr].Trim() == "1",
                        prone = cPr >= 0 && cols[cPr].Trim() == "1",
                        aim = cAim >= 0 && cols[cAim].Trim() == "1",
                        reloading = cRel >= 0 && cols[cRel].Trim() == "1",
                        ammoMag = cAmmo >= 0 && int.TryParse(cols[cAmmo], out int am) ? am : 30,
                        hp = GetF(cols, cHp, 100f),
                        armor = GetF(cols, cArm, 50f),
                        weaponIdx = cWep >= 0 && cWep < cols.Length ? TuringTestRunner.MapWeaponIndex(cols[cWep]) : meta.weaponIdx,
                        scopeIdx = cOpt >= 0 && cOpt < cols.Length ? TuringTestRunner.MapScopeIndex(cols[cOpt]) : meta.scopeIdx,
                        sliding = cSlide >= 0 && cSlide < cols.Length && cols[cSlide].Trim() == "1",
                        lean = GetF(cols, cLean),
                        slot = cWep >= 0 && cWep < cols.Length ? WeaponSlotOf(cols[cWep]) : 0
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

        private void LoadEventsWindow(TuringTrialSpec spec)
        {
            _events.Clear();
            if (string.IsNullOrEmpty(spec.eventsCsvPath) || !File.Exists(spec.eventsCsvPath)) return;
            float winLo = _clipStartT - 0.5f;
            float winHi = _clipStartT + _clipDuration + 1.0f;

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
                    if (t < winLo) continue;
                    if (t > winHi) break;

                    int aid = cAct >= 0 && int.TryParse(cols[cAct], out int a) ? a : 0;
                    int tid = cTgt >= 0 && int.TryParse(cols[cTgt], out int tg) ? tg : 0;
                    HitZone hz = HitZone.UpperTorso;
                    if (cZone >= 0 && cZone < cols.Length) Enum.TryParse<HitZone>(cols[cZone].Trim(), true, out hz);

                    _events.Add(new ReplayEvent
                    {
                        t = t,
                        type = cols[cType].Trim(),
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
                }
            }
        }

        private void SpawnReplayActors()
        {
            var mm = MatchManager.Instance;
            if (mm == null) return;
            FocalCombatant = null;

            // Blind: the watched soldier comes first and is Subject_1, whoever he is, as in the live trials. By their numbers in the
            // log the person was always 1, and the kill feed, the score line and the chat said so.
            var order = new List<ActorMeta>(_actorList);
            bool blind = !_spec.isPractice && !_spec.fullMatchViewer && !_spec.sideBySide;
            if (blind)
            {
                int first = order.FindIndex(a => a.id == FocalActorId);
                if (first > 0) { var watched = order[first]; order.RemoveAt(first); order.Insert(0, watched); }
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
            var poseDriver = PoseReplayDriver.Attach(this, posePath, _spec.ticksCsvPath);
            if (poseDriver != null)
                foreach (var actor in _actorList)
                    if (actor.soldier != null) poseDriver.Bind(actor.id, actor.soldier);
            UsingPoseLog = poseDriver != null && poseDriver.BoundActors > 0;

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
            float t = Mathf.Clamp(matchTime, _clipStartT, _clipStartT + _clipDuration);
            _clipElapsed = t - _clipStartT;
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
            }
            int elo = 0, ehi = _events.Count;
            while (elo < ehi)
            {
                int mid = (elo + ehi) >> 1;
                if (_events[mid].t <= t) elo = mid + 1; else ehi = mid;
            }
            _eventCursor = elo;
            for (int i = 0; i < _actorList.Count; i++) UpdateActor(_actorList[i], t, applyTransform: true);
        }

        public float MatchTime => _clipStartT + _clipElapsed;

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
            _clipElapsed = Mathf.Min(_clipElapsed + Time.deltaTime, _clipDuration);
            float targetT = _clipStartT + _clipElapsed;

            for (int i = 0; i < _actorList.Count; i++)
                UpdateActor(_actorList[i], targetT, applyTransform: true);

            ProcessEvents(targetT);
        }

        private void LateUpdate()
        {
            if (!_active) return;
            float targetT = _clipStartT + _clipElapsed;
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

            bool shouldBeAlive = a.alive;
            if (!shouldBeAlive && m.soldier.Health != null && m.soldier.Health.IsAlive)
            {
                m.soldier.Health.Kill(DamageType.Bullet);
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

            if (applyTransform)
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
            if (now >= m.nextSlotSwitchAt && a.slot != m.soldier.ActiveSlot && a.slot < m.soldier.Items.Count)
            {
                m.input.weaponSlot = a.slot;
                m.nextSlotSwitchAt = now + 0.9f;
            }
            if (!UsingPoseLog && a.slot == 0 && a.scopeIdx != m.lastAppliedScope
                && m.soldier.ActiveFirearm != null && m.soldier.ActiveFirearm.HasUnifiedScopes)
            {
                m.soldier.ActiveFirearm.ApplyScopeChoice(a.scopeIdx);
                m.lastAppliedScope = a.scopeIdx;
            }
            if (a.reloading && !m.prevReloading) m.input.reload = true;
            m.prevReloading = a.reloading;

            if (m.soldier.Health != null) m.soldier.Health.SetHealthAndArmorForReplay(a.hp, a.armor);
            if (m.soldier.ActiveFirearm != null) m.soldier.ActiveFirearm.SetReplayAmmo(a.ammoMag);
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
                            bool suppressed = gun.IsSuppressed;
                            if (!string.IsNullOrEmpty(ev.extra))
                            {
                                if (ev.extra.IndexOf("supp", StringComparison.OrdinalIgnoreCase) >= 0) suppressed = true;
                                else if (ev.extra.IndexOf("loud", StringComparison.OrdinalIgnoreCase) >= 0) suppressed = false;
                                int endIdx = ev.extra.IndexOf("end=", StringComparison.OrdinalIgnoreCase);
                                if (endIdx >= 0)
                                {
                                    var parts = ev.extra.Substring(endIdx + 4).Split(';');
                                    if (parts.Length >= 3 && TryFloat(parts[0], out float ex) && TryFloat(parts[1], out float ey) && TryFloat(parts[2], out float ez))
                                        endPt = new Vector3(ex, ey, ez);
                                }
                            }
                            gun.PlayReplayShotEffects(endPt, true, suppressed, actor.soldier.IsAiming, fp);
                        }
                        break;

                    case "HIT":
                        if (_spec != null && _spec.sideBySide && actor != null) SideBySideView.NotifyHit(actor.combatant, ev.zone == HitZone.Head, false);
                        if (actor != null && actor.combatant != null && actor.combatant == HudSubject)
                        {
                            bool hs = ev.zone == HitZone.Head;
                            bool armorHit = ev.extra != null && ev.extra.IndexOf("armor=1", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool armorBroke = ev.extra != null && (ev.extra.IndexOf("break=1", StringComparison.OrdinalIgnoreCase) >= 0
                                || ev.extra.IndexOf("armor_break", StringComparison.OrdinalIgnoreCase) >= 0);
                            HitFeedbackHUD.ShowReplayHit(hs, false, ev.pos + Vector3.up * 1.25f, armorHit, armorBroke, ev.damage);
                        }
                        break;

                    case "KILL":
                        if (_spec != null && _spec.sideBySide && actor != null) SideBySideView.NotifyHit(actor.combatant, ev.zone == HitZone.Head, true);
                        if (actor != null && actor.combatant != null && actor.combatant == HudSubject)
                            HitFeedbackHUD.ShowReplayHit(ev.zone == HitZone.Head, true, ev.pos + Vector3.up * 1.3f, false, false, ev.damage);
                        if (_actors.TryGetValue(ev.targetId, out var victim) && victim.soldier != null && victim.soldier.Health != null && victim.soldier.Health.IsAlive)
                        {
                            victim.soldier.Health.Die(new DamageInfo
                            {
                                attacker = actor != null ? actor.combatant : null,
                                amount = 100f,
                                point = ev.pos,
                                zone = ev.zone,
                                weaponName = ev.weapon,
                                type = DamageType.Bullet
                            });
                        }
                        break;

                    case "JUMP":
                        if (actor != null && actor.input != null) actor.input.jump = true;
                        break;

                    case "GRENADE_THROW":
                        if (actor != null && actor.input != null)
                        {
                            if (actor.soldier != null && actor.soldier.GrenadesLeft <= 0)
                                actor.soldier.SetGrenadesLeft(1);
                            actor.input.grenade = true;
                        }
                        break;
                }
            }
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
