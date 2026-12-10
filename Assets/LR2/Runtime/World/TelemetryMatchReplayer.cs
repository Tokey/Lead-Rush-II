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
            public readonly List<TickFrame> frames = new List<TickFrame>(256);
            public int cursor;
            public SoldierController soldier;
            public Combatant combatant;
            public ReplayInputSource input;
            public bool spawnedAlive;
            public bool prevFiring;
            public bool prevReloading;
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

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input.ClearAll();
                input.move = move;
                input.sprint = sprint;
                input.jump = jump;
                input.crouch = crouch;
                input.prone = prone;
                input.aim = aim;
                input.reload = reload;
                input.grenade = grenade;
                jump = false;
                reload = false;
                grenade = false;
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
        private bool _active;

        public float ClipElapsed => _clipElapsed;
        public float ClipDuration => _clipDuration;
        public int FocalActorId { get; private set; } = -1;
        public Combatant FocalCombatant { get; private set; }
        public bool IsLoadedCleanly { get; private set; }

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
                            if (iActor >= 0 && int.TryParse(cols[iActor], out int aid) && aid == FocalActorId && iType >= 0)
                            {
                                string et = cols[iType].Trim();
                                if (et == "SHOT" || et == "HIT" || et == "KILL" || et == "GRENADE_THROW")
                                    focalActionTimes.Add(t);
                            }
                        }
                        if (firstT >= 0f) minT = firstT;
                        if (lastT > minT + 5f) maxT = Mathf.Max(maxT, lastT);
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

            // AutoAction: find window starting inside [minT, availMaxStart] maximizing combat events over the clip duration.
            if (focalActionTimes.Count == 0)
            {
                _clipStartT = minT;
                return;
            }
            float bestStart = minT;
            int bestCount = -1;
            int right = 0;
            for (int left = 0; left < focalActionTimes.Count; left++)
            {
                float s = Mathf.Clamp(focalActionTimes[left] - 1.5f, minT, availMaxStart);
                while (right < focalActionTimes.Count && focalActionTimes[right] <= s + _clipDuration)
                    right++;
                int cnt = right - left;
                if (cnt > bestCount)
                {
                    bestCount = cnt;
                    bestStart = s;
                }
            }
            _clipStartT = bestStart;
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
                        scopeIdx = cOpt >= 0 && cOpt < cols.Length ? TuringTestRunner.MapScopeIndex(cols[cOpt]) : meta.scopeIdx
                    };
                    if (meta.frames.Count == 0)
                    {
                        meta.weaponIdx = f.weaponIdx;
                        meta.scopeIdx = f.scopeIdx;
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

            foreach (var actor in _actorList)
            {
                if (actor.frames.Count == 0) continue;
                var f0 = actor.frames[0];
                string disp = _spec.isPractice
                    ? (actor.isHuman ? actor.name + " [HUMAN]" : actor.name)
                    : $"Subject_{actor.id}";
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
                if (actor.id == FocalActorId || (FocalCombatant == null && actor.isHuman))
                {
                    FocalCombatant = c;
                    FocalActorId = actor.id;
                }
            }

            if (FocalCombatant == null && _actorList.Count > 0)
                FocalCombatant = _actorList[0].combatant;

            TuringTestRunner.FocalSubject = FocalCombatant;
            SpectatorCamera.Ensure();
            if (SpectatorCamera.Instance != null && FocalCombatant != null)
                SpectatorCamera.Instance.SetTarget(FocalCombatant);
        }

        private void Update()
        {
            if (!_active) return;
            _clipElapsed += Time.deltaTime;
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
            m.input.crouch = a.crouch;
            m.input.prone = a.prone;
            m.input.aim = a.aim;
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
                            bool fp = SpectatorCamera.Instance != null
                                && SpectatorCamera.Instance.CurrentView == SpectatorCamera.ViewMode.Eye
                                && actor.combatant == SpectatorCamera.Target;
                            Vector3 endPt = actor.soldier.AimOrigin + actor.soldier.AimDirection * (ev.distM > 0.5f ? ev.distM : 45f);
                            gun.PlayReplayShotEffects(endPt, true, gun.IsSuppressed, actor.soldier.IsAiming, fp);
                        }
                        break;

                    case "HIT":
                        if (actor != null && actor.combatant == FocalCombatant)
                        {
                            bool hs = ev.zone == HitZone.Head;
                            bool armorHit = ev.extra != null && ev.extra.IndexOf("armor=1", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool armorBroke = ev.extra != null && ev.extra.IndexOf("break=1", StringComparison.OrdinalIgnoreCase) >= 0;
                            HitFeedbackHUD.ShowReplayHit(hs, false, ev.pos + Vector3.up * 1.25f, armorHit, armorBroke, ev.damage);
                        }
                        break;

                    case "KILL":
                        if (actor != null && actor.combatant == FocalCombatant)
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
                        if (actor != null && actor.input != null) actor.input.grenade = true;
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
