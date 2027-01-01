using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Net;
using LR2.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.World
{
    /// <summary>
    /// Writing a match: the main thread collects everything that belongs to Unity (<see cref="SaveJob"/>), a worker writes the files.
    /// Every file stands for itself, so one that fails does not take the others with it, and Meta, written last, says how many rows
    /// each one has and what went wrong.
    /// </summary>
    public partial class ExperimentTelemetryRecorder
    {
        private const string TicksHeader =
            "session_id,run_id,match_index,condition_tag,match_time,participant_id,display_name,is_human,archetype,difficulty,team,alive,pos_x,pos_y,pos_z," +
            "vel_x,vel_y,vel_z,speed,yaw,pitch,raw_look_dx,raw_look_dy,recoil_dx,recoil_dy,ang_vel_yaw,ang_vel_pitch,move_x,move_y,is_sprinting,is_crouching," +
            "is_proning,is_aiming,aim_blend,lean,is_firing,is_reloading,weapon,ammo_mag,hp,armor,has_visible_enemy,nearest_enemy_dist,err_yaw_deg,err_pitch_deg," +
            "err_total_deg,enemy_vel_lat,near_cover_dist,bot_goal,bot_order,is_flicking,has_los_360,visible_enemy_count,target_id,target_in_fov,is_grounded," +
            "is_sliding,raw_wasd_x,raw_wasd_y,incoming_hit_rel_yaw,incoming_hit_age_s,optic,virtual_keymask,bot_planned_action,llm_mode,llm_last_rtt_s,kills," +
            "deaths,crosshair_ray_dist,wall_clear_left,wall_clear_right," +
            "recoil_pat_dx,recoil_pat_dy,view_kick_dx,view_kick_dy,flinch_dx,flinch_dy,body_view_pitch,body_view_yaw,sight_off_yaw_deg,sight_off_pitch_deg," +
            "ads_eased,is_point_aiming,spread_deg,fov_deg,mag_cap,is_suppressed,fire_mode,reload_kind,grenades_left,ui_overlay_mask," +
            "frame,real_time_s,frame_dt_ms,eye_x,eye_y,eye_z,input_mask,gun_mask,move_state,ammo_reserve,reload_progress,mouse_dx_counts,mouse_dy_counts," +
            "look_deg_per_count,chest_los_mask,head_los_mask,on_screen_mask,aim_target_id,aim_err_yaw_deg,aim_err_pitch_deg,aim_head_err_deg,aim_target_dist," +
            "crosshair_target_id,crosshair_zone,scope_fov_deg,bot_threat_id,bot_detection,bot_known_enemies,bot_tier_cont";
        private const string EventsHeader =
            "session_id,run_id,match_index,condition_tag,match_time,event_type,actor_id,target_id,pos_x,pos_y,pos_z,yaw,pitch,dist_m,err_deg,damage,zone,weapon," +
            "extra,frame,real_time_s";
        private const string FlicksHeader =
            "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,start_t,end_t,duration_s,start_ang_deg,peak_ang_vel," +
            "time_to_peak_frac,path_len_deg,straightness_ratio,overshoot_deg,final_err_deg,reaction_latency_s,is_combat,detector";
        private const string RecoilHeader =
            "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,burst_id,shot_idx,weapon,is_ads,dt_since_burst_start," +
            "recoil_kick_pitch,raw_pulldown_pitch,net_pitch_drift,yaw_weave,err_yaw_deg,err_pitch_deg,hit_target," +
            "match_time,dist_m,dt_since_prev_shot,is_suppressed,fire_mode,optic,recoil_pat_pitch,view_kick_pitch,flinch_pitch,sight_off_pitch_deg," +
            "post_window_s,post_closed_by,post_kick_pitch,post_kick_yaw,post_pulldown_pitch,post_look_yaw,post_yaw_weave,target_id,target_visible,hit_target_id," +
            "hit_zone,hit_damage,hit_kill,hit_through_cover,spread_deg,sight_off_yaw_deg,aim_err_yaw_deg,aim_err_pitch_deg,aim_yaw,aim_pitch,round_yaw," +
            "round_pitch,pellets,spray_idx,pattern_pitch_deg,pattern_yaw_deg,punch,feel_strength,feel_lean,feel_settle,is_point_aiming,ammo_after";
        private const string TargetsHeader =
            "session_id,run_id,match_index,condition_tag,match_time,target_id,target_type,alive,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,hp,max_hp,radius_m,age_s";
        private const string InputHeader =
            "session_id,run_id,match_index,condition_tag,match_time,real_time_s,frame,frame_dt_ms,time_scale,alive,mouse_dx_counts,mouse_dy_counts,scroll," +
            "stick_yaw_deg,stick_pitch_deg,look_yaw_deg,look_pitch_deg,look_deg_per_count,input_mask,gun_mask,ui_overlay_mask,yaw,pitch,cam_yaw,cam_pitch," +
            "cam_roll,fov_deg,shown_fps,render_latency_ms";
        private const string KeysHeader = "session_id,run_id,match_index,condition_tag,real_time_s,match_time,frame,action,control,down";
        private const string MouseHeader = "real_time_s,frame,dx_counts,dy_counts,buttons";
        private const string SummaryHeader =
            "session_id,run_id,match_index,condition_tag,participant_id,display_name,is_human,archetype,difficulty,team,kills,deaths,assists,score,kd,shots,hits," +
            "acc_pct,headshots,hs_pct,avg_flick_s,avg_react_s,strafe_flips,crouch_duty,ads_duty,sprint_duty,damage_dealt,damage_taken,reloads," +
            "llm_orders_received,log_category";

        /// <summary>Everything the worker needs; nothing in here belongs to Unity.</summary>
        private sealed class SaveJob
        {
            public bool completed;
            public Rows rows;
            public string[] texts;
            public List<ActorTracker> actors;
            public PoseRecorder.Snapshot pose;
            public string outDir, spareDir, idTag, tag, runId, condTag, sessionLogPath, category, mapName, modeName, label, llmMode;
            public int sessionId, matchIndex;
            public bool aimLab, blind, hasHand;
            public float durationS;
            public float avgCpuMs, avgGpuMs, p99GpuMs;
            public string metaHead, metaTail;       // the members of Meta before and after what the worker counts
            public NetLog.Job net;                  // a network match: the bullets, the connection and the net part of Meta
            public bool client;                     // of it: the server's word on a hit comes later than the row of the shot
            public readonly List<(string kind, long rows)> files = new List<(string, long)>();
            public readonly List<string> errors = new List<string>();
            public Action<float, string> progress = (_, __) => { };
            public Action<string, string> placed = (_, __) => { };     // the folder and the name the files really got
        }

        private static readonly List<Task> s_pendingWrites = new List<Task>();
        private volatile bool _asyncDoneFlag;
        private volatile float _saveProgress;
        private volatile string _saveStage = "";
        private volatile bool _saveHadErrors;
        private float _overlayShownAt, _overlayDoneAt;
        private GameObject _overlayGo;
        private Image _overlayBarFill;
        private TextMeshProUGUI _overlayStatusText;
        private TextMeshProUGUI _overlaySubText;

        /// <summary>Files that are written beside those of the recorder: quitting waits for them too.</summary>
        internal static void TrackWrite(Task task)
        {
            lock (s_pendingWrites)
            {
                s_pendingWrites.RemoveAll(t => t.IsCompleted);
                s_pendingWrites.Add(task);
            }
        }

        internal static void WaitForPendingWrite()
        {
            Task[] open;
            lock (s_pendingWrites) open = s_pendingWrites.FindAll(t => !t.IsCompleted).ToArray();
            if (open.Length == 0) return;
            try
            {
                if (!Task.WaitAll(open, TimeSpan.FromSeconds(30)))
                    Debug.LogWarning("[LR2] Telemetry save still running 30 s after quit was requested; its files may be incomplete.");
            }
            catch (AggregateException ex)
            {
                Debug.LogError($"[LR2] Telemetry save failed while quitting: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        private static bool SaveBeforeQuit()
        {
            SaveUnfinished("quit");
            return true;    // the process waits for the files in WaitForPendingWrite
        }

        /// <summary>Writes what a match that is left before its end has collected so far (restart, quit to the menu, quit the game). Safe to
        /// call at any time; does nothing when the match is already saved, has hardly begun or belongs to a scripted run without a log
        /// folder of its own.</summary>
        public static void SaveUnfinished(string reason)
        {
            if (Instance != null) Instance.SaveUnfinishedNow(reason);
        }

        /// <summary>True when leaving the match now would still leave files behind.</summary>
        public static bool WouldSaveUnfinished => Instance != null && Instance.CanSaveUnfinished;

        private bool CanSaveUnfinished => Recording && MatchNow >= ShortestSavedMatch &&
                                          (!LR2RunFlags.IsAutomatedRun || !string.IsNullOrEmpty(CliOutputRoot) || (_net != null && _net.ServerAlone));

        private void SaveUnfinishedNow(string reason)
        {
            if (!CanSaveUnfinished) return;
            FlushWalls();
            _saveStarted = _savedUnfinished = true;
            // the end was reached in this very frame, only the last sample is missing: that is a finished match
            bool completed = _endRequested;
            try { Launch(Collect(completed, completed ? EndReason() : reason)); }
            catch (Exception ex) { Debug.LogError($"[LR2] The unfinished match could not be saved: {ex}"); }
        }

        /// <summary>The cells that still wait for their row. Never the reason why a match is not saved.</summary>
        private static void FlushWalls()
        {
            try { CellWall.FlushAllCells(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private void StartSaving()
        {
            FlushWalls();
            _saveStarted = true;
            _isSaving = _net == null;   // a network match does not wait for this PC, so there is no saving screen in it
            _asyncDoneFlag = false;
            _saveHadErrors = false;
            _saveProgress = 0.05f;
            _saveStage = $"FLUSHING {_rows.ticks.Count:N0} QUEUED TICKS · PREPARING FILES...";
            _overlayShownAt = Time.unscaledTime;
            _overlayDoneAt = -1f;
            // a fault in a picture or in the last pose must not cost the files of the match
            try { if (_isSaving) EnsureSavingOverlay(); }
            catch (Exception ex) { Debug.LogException(ex); }
            try { if (PoseRecorder.Instance != null) PoseRecorder.Instance.SampleLast(); }   // the pose of the last tick
            catch (Exception ex) { Debug.LogException(ex); }
            try
            {
                var job = Collect(true, EndReason());
                job.progress = (part, text) => { _saveProgress = part; _saveStage = text; };
                Launch(job);
            }
            catch (Exception ex)
            {
                // The end-of-match screen waits for the save; never leave it waiting on a save that never started.
                Debug.LogError($"[LR2] Telemetry save could not start: {ex}");
                _saveStage = "SAVE FAILED  ·  THIS MATCH IS NOT ON DISK (SEE PLAYER.LOG)";
                _saveHadErrors = true;
                _asyncDoneFlag = true;
            }
        }

        private void Launch(SaveJob job)
        {
            // replies of a language model that come in after the end belong into the same folder, under the same name
            var net = _net;
            job.placed = (dir, tag) => { _matchOutDir = dir; _matchIdTag = tag; _matchDirResolved = true; net?.Placed(dir); };
            var task = Task.Run(() =>
            {
                try { Write(job); }
                catch (Exception ex)
                {
                    job.errors.Add("save: " + ex.GetType().Name);
                    Debug.LogError($"[LR2] ExperimentTelemetryRecorder async save failed: {ex}");
                }
                finally
                {
                    _saveHadErrors = job.errors.Count > 0;
                    job.progress(1f, job.errors.Count == 0 ? "COMPLETE" : "NOT EVERYTHING WAS SAVED  ·  " + string.Join("  ·  ", job.errors).ToUpperInvariant());
                    _asyncDoneFlag = true; // this runs on a worker thread; Update() hides the overlay on the main thread
                }
            });
            TrackWrite(task);
        }

        private void Update()
        {
            if (!_isSaving || !_asyncDoneFlag) return;
            if (_overlayDoneAt < 0f) _overlayDoneAt = Time.unscaledTime;
            // a save with errors stays on the screen long enough to be read, however long it took
            if (Time.unscaledTime - _overlayShownAt >= 0.55f && (!_saveHadErrors || Time.unscaledTime - _overlayDoneAt >= 6f))
            {
                _isSaving = false;
                if (_overlayGo != null) _overlayGo.SetActive(false);
            }
        }

        internal static string EndReason()
        {
            var mm = MatchManager.Instance;
            if (mm == null) return "ended";
            // a client's clock is set again only when it is off by half a second, so there it need not have run out to the end
            if (mm.TimeRemaining <= (MatchManager.NetRole == MatchManager.NetMatchRole.Client ? 0.6f : 0f)) return "time_limit";
            if (mm.IsSuddenDeath) return "sudden_death";
            int best = 0;
            foreach (var p in mm.Participants)
                if (p != null) best = Mathf.Max(best, mm.IsTeamMode ? mm.GetTeamScore(p.Team) : p.stats.kills);
            return best >= mm.ScoreLimit ? "score_limit" : "ended_early";   // a bench or another script called EndMatch
        }

        // ------------------------------------------------------------------ main thread
        private SaveJob Collect(bool completed, string endReason)
        {
            foreach (var tr in _trackerList)
            {
                CloseShot(tr, PostEnd.End);
                if (tr.inFlick) EndFlick(tr, tr.flickLastFastT, tr.flickLastFastYaw, tr.flickLastFastPitch, tr.flickLastFastErr);
                tr.snapHasCombatant = tr.combatant != null || _net != null;     // of a player who left a network match the last count stays
                if (tr.snapHasCombatant)
                {
                    var st = tr.stats;
                    tr.snapKills = st.kills;
                    tr.snapDeaths = st.deaths;
                    tr.snapAssists = st.assists;
                    tr.snapScore = st.score;
                }
                tr.snapLlmOrders = LlmOrdersReceived(tr.bot);
            }
            if (_paused) NotePause(false);
            if (!completed)
                AddEvent("MATCH_STATE", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, "Left", "reason=" + endReason);

            bool session = ExperimentSessionRunner.IsSessionActive;
            var spec = ExperimentSessionRunner.CurrentMatchSpec;
            var mm = MatchManager.Instance;
            var j = new SaveJob
            {
                completed = completed,
                texts = _texts.ToArray(),
                actors = new List<ActorTracker>(_trackerList),
                hasHand = _hand != null || _mouseHooked,
                sessionId = session ? ExperimentSessionRunner.SessionNumId : 0,
                matchIndex = session ? ExperimentSessionRunner.CurrentQueueIndex + 1 : 1,
                mapName = SceneManager.GetActiveScene().name,
                modeName = mm != null && mm.Settings != null ? mm.Settings.mode.ToString() : "Unknown",
                aimLab = mm != null && mm.Settings != null && mm.Settings.mode == GameModeType.AimLab,
                blind = SkirmishSetup.BlindMode,
                durationS = (float)Math.Max(0, MatchNow),
                llmMode = LLMCommanderConfig.Mode().ToString()
            };
            j.condTag = spec != null
                ? ExperimentSessionRunner.ConditionTagOf(spec)
                : j.aimLab ? "aimlab" : SkirmishSetup.Active ? (SkirmishSetup.PlayerSpectates ? "aivsai" : "skirmish") : "quickplay";
            j.label = spec != null
                ? spec.label
                : j.aimLab ? "AIM LAB" : SkirmishSetup.Active ? (SkirmishSetup.PlayerSpectates ? "AI VS AI" : "SKIRMISH") : "QUICKPLAY";

            if (_net != null) PlaceNetMatch(j);
            else PlaceMatch(j);

            var perf = FindAnyObjectByType<PerformanceFrameTelemetry>();
            if (perf != null && perf.TryGetSummary(out _, out _, out _, out _, out float cpu, out float gpu, out float gpu99, out _))
            {
                j.avgCpuMs = cpu;
                j.avgGpuMs = gpu;
                j.p99GpuMs = gpu99;
            }
            j.pose = PoseRecorder.Instance != null ? PoseRecorder.Instance.FinishForSave() : null;   // B212
            BuildMeta(j, endReason);
            j.rows = _rows;     // nothing is added after _saveStarted
            return j;
        }

        private void PlaceMatch(SaveJob j)
        {
            string operatorTag = ExperimentPaths.SanitizeFileToken(LR2Settings.PlayerName, "Operator");
            ExperimentLogCategory category;
            string spareRun = ExperimentPaths.NewRunId();
            j.spareDir = Path.Combine(Application.persistentDataPath, "Data", "Logs", CurrentLogCategory.ToString(), $"adhoc_{operatorTag}_{spareRun}", "match_01_adhoc");
            try
            {
                j.outDir = EnsureMatchOutputDir(out j.sessionLogPath, out j.idTag, out j.runId, out category);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Read-only install folder or a full disk: keep the data in the user's profile instead.
                j.runId = spareRun;
                category = CurrentLogCategory;
                j.idTag = $"{j.sessionId}_{operatorTag}_{spareRun}_m{j.matchIndex:00}";
                j.outDir = j.spareDir;
                j.sessionLogPath = "";
                j.errors.Add("the folder of the game cannot be written, saved in the user profile");
                Debug.LogWarning($"[LR2] Telemetry folder not writable ({ex.Message}); saving to {j.outDir}");
            }
            j.category = category.ToString();
            if (j.completed) return;
            // a folder of its own, so no tool takes half a match for a whole one
            j.outDir = string.IsNullOrEmpty(CliOutputRoot) ? j.outDir.TrimEnd('\\', '/') + "_unfinished" : Path.Combine(j.outDir, "match_unfinished");
            j.spareDir += "_unfinished";
        }

        /// <summary>Meta_*.json but for the counts. The keys of schema 6 keep their names and places.</summary>
        private void BuildMeta(SaveJob j, string endReason)
        {
            string graphics = "{" +
                Member("preset", QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "") + ", " +
                Member("upscaler", UpscalerBackend.ActiveUpscalerLabel()) + ", " +
                "\"upscalerScalePct\": " + Num(UpscalerBackend.CurrentScalePercent, "0.#") + ", " +
                Member("rayTracing", LR2RayTracingController.DxrActive) + ", " +
                "\"frameGen\": " + (LR2FramePresenter.IsShowing ? LR2Settings.FrameGeneration : 1) + ", " +
                Member("frameWarp", LR2Settings.FrameWarp && LR2FramePresenter.IsShowing) + ", " +
                "\"reflexMode\": " + LR2Latency.ActiveMode + ", " +
                Member("hdrActive", LR2HdrOutput.Active) + ", " +
                Member("neuralLook", LR2NeuralLook.Instance != null && LR2NeuralLook.Enabled) + ", " +
                Member("dlss5Mod", LR2NeuralRendering.Enabled && LR2NeuralRendering.Available) + "}";
            var h = new StringBuilder(8192);
            h.Append("  \"schemaVersion\": ").Append(SchemaVersion).Append(",\n");
            h.Append("  ").Append(Member("completed", j.completed)).Append(",\n");
            h.Append("  ").Append(Member("endReason", endReason)).Append(",\n");
            h.Append("  ").Append(Member("startedUtc", _startedUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))).Append(",\n");
            h.Append("  ").Append(Member("endedUtc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))).Append(",\n");
            h.Append("  ").Append(Member("buildVersion", Application.version)).Append(",\n");
            h.Append("  ").Append(Member("unityVersion", Application.unityVersion)).Append(",\n");
            h.Append("  \"sessionId\": ").Append(j.sessionId).Append(",\n");
            h.Append("  ").Append(Member("runId", j.runId)).Append(",\n");
            h.Append("  ").Append(Member("operatorName", LR2Settings.PlayerName)).Append(",\n");
            h.Append("  ").Append(Member("logCategory", j.category)).Append(",\n");
            h.Append("  \"debugHudSettings\": {\"botDebugHudMode\": ").Append(LR2Settings.BotDebugHudMode).Append(", \"spectatorViewMode\": ")
             .Append(LR2Settings.SpectatorViewMode).Append(", ").Append(Member("recordTelemetry", LR2Settings.RecordTelemetry)).Append("},\n");
            h.Append("  \"matchIndex\": ").Append(j.matchIndex).Append(",\n");
            h.Append("  ").Append(Member("conditionTag", j.condTag)).Append(",\n");
            h.Append("  ").Append(Member("scene", j.mapName)).Append(",\n");
            h.Append("  ").Append(Member("mode", j.modeName)).Append(",\n");
            h.Append("  ").Append(Member("label", j.label)).Append(",\n");
            h.Append("  ").Append(Member("llmMode", j.llmMode)).Append(",\n");
            h.Append("  ").Append(Member("blind", j.blind)).Append(",\n");
            h.Append("  \"durationSeconds\": ").Append(Num(j.durationS, "0.00")).Append(",\n");
            h.Append("  \"realSeconds\": ").Append(RealNow.ToString("0.00", CultureInfo.InvariantCulture)).Append(",\n");
            h.Append("  \"pausedSeconds\": ").Append(_pausedSeconds.ToString("0.00", CultureInfo.InvariantCulture)).Append(",\n");
            h.Append("  \"pauseCount\": ").Append(_pauseCount).Append(",\n");
            h.Append("  \"sampleHz\": ").Append(_sampleHz).Append(",\n");
            h.Append("  ").Append(Member("sampleMode", _sampleHz <= 0 ? "uncapped_1to1" : "fixed_hz")).Append(",\n");
            h.Append("  \"queueBacked\": true,\n");
            float hz = j.durationS > 0.25f && j.actors.Count > 0 ? _rows.ticks.Count / (float)j.actors.Count / j.durationS : _sampleHz;
            h.Append("  \"measuredSampleHz\": ").Append(Num(hz, "0.00")).Append(",\n");
            // the values the match began with; what was changed on the way is in settingsChanged and in the events
            h.Append("  \"inputSettings\": {\"mouseSensitivity\": ").Append(AtStart("MouseSensitivity", LR2Settings.MouseSensitivity)).Append(", \"adsSensitivityMult\": ")
             .Append(AtStart("AdsSensitivityMultiplier", LR2Settings.AdsSensitivityMultiplier)).Append(", \"fov\": ").Append(AtStart("FieldOfView", LR2Settings.FieldOfView))
             .Append(", ").Append(Member("invertY", AtStart("InvertY", LR2Settings.InvertY))).Append("},\n");
            h.Append("  \"graphics\": ").Append(graphics).Append(",\n");
            h.Append("  \"gunplayFlags\": ").Append(TelemetryMeta.GunplayJson()).Append(",\n");
            h.Append("  \"bounds\": {\"minX\": ").Append(Num(_mapMinX, "0.0")).Append(", \"maxX\": ").Append(Num(_mapMaxX, "0.0")).Append(", \"minZ\": ")
             .Append(Num(_mapMinZ, "0.0")).Append(", \"maxZ\": ").Append(Num(_mapMaxZ, "0.0")).Append("},\n");
            if (j.aimLab)
            {
                Bounds plane = MatchManager.AimLabTargetBounds;
                h.Append("  \"aimLab\": {\"planeCenter\": ").Append(Vec(plane.center)).Append(", \"planeSize\": ").Append(Vec(plane.size)).Append(", \"playerPos\": ")
                 .Append(Vec(MatchManager.AimLabPlayerPos)).Append(", \"botPos\": ").Append(Vec(MatchManager.AimLabBotPos)).Append("},\n");
            }
            // The Research edition switches the throttle of far bots off while it records (BotController): every logged body is a full one.
            h.Append("  \"botThrottle\": ").Append(LR2Edition.Research ? "false" : "true").Append(",\n");
            double perMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            h.Append("  \"recorderCost\": {\"avgMs\": ").Append(Num((float)(_costTicks * perMs / Math.Max(1, _costFrames)), "0.000")).Append(", \"maxMs\": ")
             .Append(Num((float)(_costMax * perMs), "0.000")).Append("},\n");
            h.Append("  \"build\": ").Append(TelemetryMeta.BuildJson()).Append(",\n");
            h.Append("  \"run\": ").Append(TelemetryMeta.RunJson(s_matchOrdinal)).Append(",\n");
            h.Append("  \"commandLine\": ").Append(TelemetryMeta.CommandLineJson()).Append(",\n");
            j.metaHead = h.ToString();

            var t = new StringBuilder(32768);
            t.Append("  \"rules\": ").Append(TelemetryMeta.RulesJson()).Append(",\n");
            t.Append("  \"result\": ").Append(TelemetryMeta.ResultJson(endReason)).Append(",\n");
            t.Append("  \"input\": ").Append(TelemetryMeta.InputJson()).Append(",\n");
            t.Append("  \"audio\": ").Append(TelemetryMeta.AudioJson()).Append(",\n");
            t.Append("  \"display\": ").Append(TelemetryMeta.DisplayJson()).Append(",\n");
            t.Append("  \"presenter\": ").Append(TelemetryMeta.PresenterJson(_present)).Append(",\n");
            t.Append("  \"weather\": ").Append(TelemetryMeta.WeatherJson()).Append(",\n");
            t.Append("  \"botProfile\": ").Append(TelemetryMeta.BotProfileJson()).Append(",\n");
            t.Append("  \"botNumbers\": ").Append(TelemetryMeta.BotNumbersJson(ActorList(false))).Append(",\n");
            // 0 when only the standard guns were to be had (a recording with a special gun is no Turing test material)
            t.Append("  \"specialWeapons\": ").Append((int)LR2.Game.LR2Session.SpecialWeapons).Append(",\n");
            t.Append("  \"actorsAtStart\": ").Append(_actorsAtStart).Append(",\n");
            t.Append("  \"actors\": ").Append(ActorsJson()).Append(",\n");
            t.Append("  \"weapons\": ").Append(TelemetryMeta.WeaponsJson(ActorList())).Append(",\n");
            t.Append("  \"settingsStart\": ").Append(TelemetryMeta.SettingsJson(_settingsStart)).Append(",\n");
            t.Append("  \"settingsChanged\": [").Append(string.Join(", ", _settingChanges)).Append("]");
            if (MindMatch.AnyPeople) t.Append(",\n  \"llm\": ").Append(TelemetryMeta.LlmJson());
            if (j.net != null) t.Append(",\n  \"net\": ").Append(j.net.json);
            j.metaTail = t.Append("\n").ToString();
        }

        private string AtStart(string setting, float now)
        {
            if (_settingsStart != null && _settingsStart.TryGetValue(setting, out string s) &&
                float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) now = v;
            return Num(now, "0.####");
        }

        private bool AtStart(string setting, bool now) =>
            _settingsStart != null && _settingsStart.TryGetValue(setting, out string s) ? s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) : now;

        private static string Member(string name, string value) => "\"" + name + "\": \"" + TelemetryMeta.Escape(value) + "\"";
        private static string Member(string name, bool value) => "\"" + name + "\": " + (value ? "true" : "false");
        private static string Vec(Vector3 v) => "[" + Num(v.x, "0.00") + ", " + Num(v.y, "0.00") + ", " + Num(v.z, "0.00") + "]";

        private static int LlmOrdersReceived(BotController bot)
        {
            if (bot == null) return 0;
            int count = 0;
            for (int i = 0; i < LLMCommander.All.Count; i++)
            {
                var commander = LLMCommander.All[i];
                if (commander != null && commander.Controls(bot)) count += commander.OrdersReceivedBy(bot);
            }
            return count;
        }

        // ------------------------------------------------------------------ worker
        private static void Write(SaveJob j)
        {
            if ((j.outDir != j.spareDir && !HasRoom(j)) || !Prepare(j, j.outDir) || !WriteTicks(j))
            {
                // the folder went away or the disk is full: once more, into the user's profile
                if (j.outDir == j.spareDir) throw new IOException("no folder could be written");
                j.errors.Add("moved to the user profile");
                j.sessionLogPath = "";
                if (!Prepare(j, j.spareDir)) throw new IOException("no folder could be written");
                WriteTicks(j);   // when this fails again, the small files still tell how the match went
            }
            j.progress(0.42f, $"WRITING Events_{j.tag}.csv ({j.rows.events.Count:N0} EVENTS)...");
            WriteEvents(j);
            j.progress(0.55f, $"WRITING Flicks AND Recoil ({j.rows.recoils.Count:N0} SHOTS)...");
            WriteFlicks(j);
            WriteRecoil(j);
            if (j.rows.targets.Count > 0) WriteTargets(j);
            if (j.net != null) WriteNet(j);
            if (j.hasHand)
            {
                j.progress(0.66f, $"WRITING Input, Keys AND Mouse ({j.rows.mouse.Count:N0} MOUSE REPORTS)...");
                WriteInput(j);
                WriteKeys(j);
                WriteMouse(j);
            }
            string poseName = "";
            if (j.pose != null && j.pose.ActorCount > 0)
            {
                // B212: every soldier's full transform tree, lossless (LR2PoseFormat); matched to the shared tag.
                poseName = $"Pose_{j.tag}.lr2p";
                j.progress(0.78f, $"WRITING {poseName} (FULL-BODY POSES)...");
                bool written = false;
                try
                {
                    string path = Path.Combine(j.outDir, poseName);
                    int lost = j.pose.WriteTo(path + ".part", $"Ticks_{j.tag}.csv");
                    written = true;
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(path + ".part", path);
                    j.files.Add(("Pose", j.pose.Samples));
                    if (lost > 0) j.errors.Add($"Pose: {lost} pieces lost");
                }
                catch (Exception ex)
                {
                    try { if (!written) File.Delete(Path.Combine(j.outDir, poseName + ".part")); }   // half a file only takes the room of the next ones
                    catch (Exception) { }
                    poseName = "";
                    Failed(j, "Pose", ex);
                }
            }
            WriteLlmCalls(j);
            j.progress(0.94f, $"WRITING Summary AND {MetaName(j)}...");
            WriteSummary(j, out int alphaKills, out int bravoKills, out var human);
            FrameStats(j.rows.frameMs, out int frames, out float avgMs, out float p95Ms, out float p99Ms, out int slow33);
            try { WriteMeta(j, poseName, frames, avgMs, p95Ms, p99Ms, slow33); }
            catch (Exception ex) { Failed(j, "Meta", ex); }

            if (!j.completed || string.IsNullOrEmpty(j.sessionLogPath)) return;
            try
            {
                int hits = human?.hits ?? 0;
                ExperimentPaths.AppendSessionLogRow(j.sessionLogPath, j.sessionId, j.runId, j.matchIndex, j.condTag, j.label, j.mapName, j.modeName, j.blind, j.durationS,
                    alphaKills, bravoKills, human?.snapKills ?? 0, human?.snapDeaths ?? 0, human != null && human.shots > 0 ? 100f * hits / human.shots : 0f,
                    hits > 0 ? 100f * human.headshots / hits : 0f, frames, avgMs, p95Ms, p99Ms, slow33);
            }
            catch (Exception ex) { Failed(j, "SessionLog", ex); }
        }

        /// <summary>A disk that runs full half way leaves a match without Summary and Meta, which no tool can find; better look first.
        /// The need is guessed high, so a drive that looks too small is left only for one with more room.</summary>
        private static bool HasRoom(SaveJob j)
        {
            try
            {
                long need = 50_000_000 + j.rows.ticks.Count * 700L + j.rows.events.Count * 200L + j.rows.recoils.Count * 500L + j.rows.mouse.Count * 40L +
                            j.rows.input.Count * 250L + (j.pose != null ? j.pose.Samples * 1500L : 0L);
                string root = Path.GetPathRoot(Path.GetFullPath(j.outDir));
                if (string.IsNullOrEmpty(root) || root.StartsWith("\\\\")) return true;
                long free = new DriveInfo(root).AvailableFreeSpace;
                if (free >= need || new DriveInfo(Path.GetPathRoot(Path.GetFullPath(j.spareDir))).AvailableFreeSpace <= free) return true;
                j.errors.Add("the drive of the game is full");
                return false;
            }
            catch (Exception) { return true; }     // not known: try
        }

        private static void Failed(SaveJob j, string what, Exception ex)
        {
            // the message can hold the path of the user's folder, which belongs in the player's own log only
            j.errors.Add(what + ": " + ex.GetType().Name);
            Debug.LogError($"[LR2] Match log, {what} could not be written: {ex}");
        }

        private static bool Prepare(SaveJob j, string dir)
        {
            j.outDir = dir;
            try
            {
                Directory.CreateDirectory(dir);
                j.tag = Path.GetFileNameWithoutExtension(ExperimentPaths.UniqueFile(dir, "Ticks", j.idTag, ".csv")).Substring("Ticks_".Length);
                j.placed(dir, j.tag);
                return true;
            }
            catch (Exception ex) { Failed(j, "folder", ex); return false; }
        }

        private static bool WriteCsv(SaveJob j, string kind, string header, Action<CsvFile> rows, bool session = true)
        {
            try
            {
                long count;
                using (var f = new CsvFile(Path.Combine(j.outDir, $"{kind}_{j.tag}.csv"), header))
                {
                    if (session) f.SetPrefix(j.sessionId.ToString(CultureInfo.InvariantCulture), j.runId, j.matchIndex.ToString(CultureInfo.InvariantCulture), j.condTag);
                    rows(f);
                    f.Complete();
                    count = f.Rows;
                }
                j.files.Add((kind, count));
                return true;
            }
            catch (Exception ex) { Failed(j, kind, ex); return false; }
        }

        private static bool WriteTicks(SaveJob j)
        {
            j.progress(0.12f, $"WRITING Ticks_{j.tag}.csv ({j.rows.ticks.Count:N0} ROWS)...");
            string[] zones = Enum.GetNames(typeof(HitZone)), goals = Enum.GetNames(typeof(BotGoal)), orders = Enum.GetNames(typeof(BotOrder));
            var archetype = new string[j.actors.Count];
            var team = new string[j.actors.Count];
            for (int i = 0; i < archetype.Length; i++) { archetype[i] = j.actors[i].archetype.ToString(); team[i] = j.actors[i].team.ToString(); }
            return WriteCsv(j, "Ticks", TicksHeader, f =>
            {
                var all = j.rows.ticks;
                for (int b = 0; b < all.BlockCount; b++)
                {
                    var rows = all.Block(b, out int n);
                    for (int i = 0; i < n; i++)
                    {
                        ref var r = ref rows[i];
                        var a = j.actors[r.actor];
                        if (a.remote) { WriteBody(f, r, a, archetype[r.actor], team[r.actor], j.texts[r.weapon], j.client); continue; }
                        f.Number(r.matchTime, 5).Whole(a.id).Text(a.displayName).Flag(a.isHuman).Text(archetype[r.actor]).Whole(a.difficulty).Text(team[r.actor]).Flag(r.alive);
                        f.Number(r.pos.x, 3).Number(r.pos.y, 3).Number(r.pos.z, 3).Number(r.vel.x, 3).Number(r.vel.y, 3).Number(r.vel.z, 3).Number(r.speed, 3);
                        f.Number(r.yaw, 4).Number(r.pitch, 4).Number(r.rawLookDx, 4).Number(r.rawLookDy, 4).Number(r.recoilDx, 4).Number(r.recoilDy, 4);
                        f.Number(r.angVelYaw, 2).Number(r.angVelPitch, 2).Number(r.move.x, 3).Number(r.move.y, 3);
                        f.Flag(r.sprinting).Flag(r.crouching).Flag(r.proning).Flag(r.aiming).Number(r.aimBlend, 3).Number(r.lean, 2).Flag(r.firing).Flag(r.reloading);
                        f.Text(j.texts[r.weapon]).Whole(r.ammoMag).Number(r.hp, 1).Number(r.armor, 1);
                        f.Flag(r.visibleEnemy).Number(r.nearestDist, 2).Number(r.errYaw, 3).Number(r.errPitch, 3).Number(r.errTotal, 3).Number(r.enemyVelLat, 2).Number(r.nearCover, 2);
                        f.Text(goals[r.botGoal]).Text(orders[r.botOrder]).Flag(r.isFlicking).Flag(r.los360).Whole(r.visibleCount).Whole(r.targetId).Flag(r.visibleEnemy);
                        f.Flag(r.grounded).Flag(r.sliding).Number(r.move.x, 2).Number(r.move.y, 2).Number(r.hitRelYaw, 1).Number(r.hitAge, 3);
                        f.Text(j.texts[r.optic]).Whole(r.virtualKeys).Text(j.texts[r.plan]).Text(j.llmMode).Number(r.llmRtt, 3).Whole(r.kills).Whole(r.deaths);
                        f.Number(r.rayDist, 2).Number(r.wallLeft, 2).Number(r.wallRight, 2);
                        // schema 6
                        f.Number(r.patDx, 4).Number(r.patDy, 4).Number(r.kickDx, 4).Number(r.kickDy, 4).Number(r.flinchDx, 4).Number(r.flinchDy, 4);
                        f.Number(r.bodyPitch, 3).Number(r.bodyYaw, 3).Number(r.sightOffYaw, 3).Number(r.sightOffPitch, 3).Number(r.adsEased, 3).Flag(r.pointAiming);
                        f.Number(r.spread, 3).Number(r.fov, 2).Whole(r.magCap).Flag(r.suppressed).Whole(r.fireMode).Whole(r.reloadKind).Whole(r.grenades).Whole(r.uiMask);
                        // schema 7
                        f.Whole(r.frame).Number(r.realTime, 5).Number(r.frameDtMs, 3).Number(r.eye.x, 4).Number(r.eye.y, 4).Number(r.eye.z, 4);
                        f.Whole(r.inputMask).Whole(r.gunMask).Whole(r.moveState).Whole(r.ammoReserve).Number(r.reloadProgress, 3);
                        f.Number(r.mouseDx, 2).Number(r.mouseDy, 2).Number(r.degPerCount, 6).Whole(r.chestMask).Whole(r.headMask).Whole(r.screenMask);
                        f.Whole(r.aimTargetId).Number(r.aimErrYaw, 3).Number(r.aimErrPitch, 3).Number(r.aimHeadErr, 3).Number(r.aimTargetDist, 2);
                        f.Whole(r.crossTargetId).Text(r.crossTargetId != 0 ? zones[r.crossZone] : "").Number(r.scopeFov, 2);
                        if (a.bot is null) f.Empty().Empty().Empty().Empty();
                        else f.Whole(r.botThreatId).Number(r.botDetection, 3).Whole(r.botKnown).Number(r.botTier, 2);
                        f.EndRow();
                    }
                }
            });
        }

        private static void WriteEvents(SaveJob j) => WriteCsv(j, "Events", EventsHeader, f =>
        {
            string[] zones = Enum.GetNames(typeof(HitZone));
            for (int b = 0; b < j.rows.events.BlockCount; b++)
            {
                var rows = j.rows.events.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    f.Number(r.matchTime, 5).Text(r.type).Whole(r.actorId).Whole(r.targetId).Number(r.pos.x, 3).Number(r.pos.y, 3).Number(r.pos.z, 3);
                    f.Number(r.yaw, 3).Number(r.pitch, 3).Number(r.distM, 2).Number(r.errDeg, 3).Number(r.damage, 2).Text(zones[(int)r.zone]).Text(r.weapon).Text(r.extra);
                    f.Whole(r.frame).Number(r.realTime, 5).EndRow();
                }
            }
        });

        private static void WriteFlicks(SaveJob j) => WriteCsv(j, "Flicks", FlicksHeader, f =>
        {
            for (int b = 0; b < j.rows.flicks.BlockCount; b++)
            {
                var rows = j.rows.flicks.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    var a = j.actors[r.actor];
                    f.Whole(a.id).Flag(a.isHuman).Text(a.archetype.ToString()).Whole(a.difficulty).Number(r.startT, 5).Number(r.endT, 5).Number(Math.Max(0.001, r.endT - r.startT), 4);
                    f.Number(r.startAngDeg, 3).Number(r.peakAngVel, 2).Number(r.timeToPeakFrac, 3).Number(r.pathLenDeg, 3).Number(r.straightnessRatio, 4).Number(r.overshootDeg, 3);
                    f.Number(r.finalErrDeg, 3).Number(r.reactionLatencyS, 4).Flag(r.isCombat).Text("view").EndRow();
                }
            }
        });

        private static string EndName(PostEnd e) => e switch
        {
            PostEnd.NextShot => "next_shot", PostEnd.Time => "time", PostEnd.Death => "death", PostEnd.Reload => "reload", PostEnd.Switch => "switch", _ => "end"
        };

        private static void WriteRecoil(SaveJob j) => WriteCsv(j, "Recoil", RecoilHeader, f =>
        {
            for (int b = 0; b < j.rows.recoils.BlockCount; b++)
            {
                var rows = j.rows.recoils.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    var a = j.actors[r.actor];
                    f.Whole(a.id).Flag(a.isHuman).Text(a.archetype.ToString()).Whole(a.difficulty).Whole(r.burstId).Whole(r.shotIdx).Text(r.weapon).Flag(r.isAds);
                    f.Number(r.dtSinceBurstStart, 4).Number(r.preKickPitch, 4).Number(r.preRawPitch, 4).Number(r.preKickPitch + r.preRawPitch, 4).Number(r.preYawWeave, 4);
                    f.Number(r.errYaw, 3).Number(r.errPitch, 3);
                    if (j.client) f.Empty(); else f.Flag(r.hit);
                    // schema 6
                    f.Number(r.matchTime, 5).Number(r.distM, 2).Number(r.dtSincePrevShot, 4).Flag(r.suppressed).Whole(r.fireMode).Text(r.optic);
                    f.Number(r.postPatPitch, 4).Number(r.postKickPitch, 4).Number(r.postFlinchPitch, 4).Number(r.sightOffPitch, 3);
                    // schema 7
                    f.Number(r.postSeconds, 4).Text(EndName(r.postEnd)).Number(r.postPatPitch + r.postKickPitch, 4).Number(r.postKickYaw, 4).Number(r.postRawPitch, 4);
                    f.Number(r.postRawYaw, 4).Number(r.postYawWeave, 4).Whole(r.targetId).Flag(r.targetVisible);
                    if (j.client) f.Empty().Empty().Empty().Empty().Empty();
                    else f.Whole(r.hitTargetId).Text(r.hit ? r.hitZone.ToString() : "").Number(r.hitDamage, 2).Flag(r.hitKill).Flag(r.hitThroughCover);
                    f.Number(r.spread, 4).Number(r.sightOffYaw, 3).Number(r.aimErrYaw, 3).Number(r.aimErrPitch, 3);
                    f.Number(r.aimYaw, 4).Number(r.aimPitch, 4).Number(r.roundYaw, 4).Number(r.roundPitch, 4).Whole(r.pellets).Whole(r.sprayIdx);
                    f.Number(r.patternPitch, 4).Number(r.patternYaw, 4).Number(r.punch, 4).Number(r.feelStrength, 4).Number(r.feelLean, 3).Number(r.feelSettle, 4);
                    f.Flag(r.pointAiming).Whole(r.ammoAfter).EndRow();
                }
            }
        });

        private static void WriteTargets(SaveJob j) => WriteCsv(j, "Targets", TargetsHeader, f =>
        {
            for (int b = 0; b < j.rows.targets.BlockCount; b++)
            {
                var rows = j.rows.targets.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    f.Number(r.matchTime, 5).Whole(r.targetId).Text(r.rangeTarget ? "aimlab_drone" : "seeker_drone").Flag(true);
                    f.Number(r.pos.x, 3).Number(r.pos.y, 3).Number(r.pos.z, 3).Number(r.vel.x, 3).Number(r.vel.y, 3).Number(r.vel.z, 3).Number(r.vel.magnitude, 3);
                    f.Number(r.hp, 1).Number(r.maxHp, 1).Number(r.radiusM, 3).Number(r.ageS, 3).EndRow();
                }
            }
        });

        private static void WriteInput(SaveJob j) => WriteCsv(j, "Input", InputHeader, f =>
        {
            for (int b = 0; b < j.rows.input.BlockCount; b++)
            {
                var rows = j.rows.input.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    f.Number(r.matchTime, 5).Number(r.realTime, 5).Whole(r.frame).Number(r.frameDtMs, 3).Number(r.timeScale, 2).Flag(r.alive);
                    f.Number(r.mouseDx, 2).Number(r.mouseDy, 2).Number(r.scroll, 1).Number(r.stickYaw, 4).Number(r.stickPitch, 4).Number(r.lookYaw, 4).Number(r.lookPitch, 4);
                    f.Number(r.degPerCount, 6).Whole(r.inputMask).Whole(r.gunMask).Whole(r.uiMask).Number(r.yaw, 4).Number(r.pitch, 4);
                    f.Number(r.camYaw, 4).Number(r.camPitch, 4).Number(r.camRoll, 3).Number(r.fov, 3).Number(r.shownFps, 1).Number(r.latencyMs, 2).EndRow();
                }
            }
        });

        private static void WriteKeys(SaveJob j) => WriteCsv(j, "Keys", KeysHeader, f =>
        {
            for (int b = 0; b < j.rows.keys.BlockCount; b++)
            {
                var rows = j.rows.keys.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    f.Number(r.realTime, 6).Number(r.matchTime, 5).Whole(r.frame).Text(r.action).Text(r.control).Flag(r.down).EndRow();
                }
            }
        });

        private static void WriteMouse(SaveJob j) => WriteCsv(j, "Mouse", MouseHeader, f =>
        {
            for (int b = 0; b < j.rows.mouse.BlockCount; b++)
            {
                var rows = j.rows.mouse.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    ref var r = ref rows[i];
                    f.Number(r.realTime, 6).Whole(r.frame).Number(r.dx, 2).Number(r.dy, 2).Whole(r.buttons).EndRow();
                }
            }
        }, false);

        private static void WriteLlmCalls(SaveJob j)
        {
            if (j.rows.llmCalls.Count == 0) return;
            try
            {
                // AppendLlmCallLog writes late lines to this same file from the main thread under LlmLogSync;
                // without the lock here its append hit a sharing violation and the line was dropped.
                lock (LlmLogSync)
                {
                    using var w = new StreamWriter(Path.Combine(j.outDir, $"LlmCalls_{j.tag}.jsonl"), true, new UTF8Encoding(false), 16384);
                    foreach (string line in j.rows.llmCalls) w.WriteLine(line);
                }
                j.files.Add(("LlmCalls", j.rows.llmCalls.Count));
            }
            catch (Exception ex) { Failed(j, "LlmCalls", ex); }
        }

        private static void WriteSummary(SaveJob j, out int alphaKills, out int bravoKills, out ActorTracker human)
        {
            int alpha = 0, bravo = 0;
            ActorTracker person = null;
            foreach (var a in j.actors)
            {
                if (!a.snapHasCombatant) continue;
                if (a.isHuman && !a.remote && person == null) person = a;
                if (j.aimLab ? a.isHuman : a.team == TeamId.Alpha) alpha += a.snapKills;
                else if (j.aimLab || a.team == TeamId.Bravo) bravo += a.snapKills;
            }
            alphaKills = alpha;
            bravoKills = bravo;
            human = person;
            WriteCsv(j, "Summary", SummaryHeader, f =>
            {
                foreach (var a in j.actors)
                {
                    if (!a.snapHasCombatant) continue;
                    if (a.remote) { WriteSummaryOfBody(f, a, j); continue; }
                    float n = Mathf.Max(1, a.sampleCount);
                    f.Whole(a.id).Text(a.displayName).Flag(a.isHuman).Text(a.archetype.ToString()).Whole(a.difficulty).Text(a.team.ToString());
                    f.Whole(a.snapKills).Whole(a.snapDeaths).Whole(a.snapAssists).Whole(a.snapScore).Number((float)a.snapKills / Mathf.Max(1, a.snapDeaths), 2);
                    f.Whole(a.shots).Whole(a.hits).Number(a.shots > 0 ? 100f * a.hits / a.shots : 0f, 2).Whole(a.headshots).Number(a.hits > 0 ? 100f * a.headshots / a.hits : 0f, 2);
                    f.Number(a.flickCount > 0 ? a.flickDurSum / a.flickCount : 0f, 3).Number(a.reactCount > 0 ? a.reactSum / a.reactCount : 0f, 3).Whole(a.strafeFlips);
                    f.Number(a.crouchSamples / n, 3).Number(a.adsSamples / n, 3).Number(a.sprintSamples / n, 3).Number(a.damageDealt, 1).Number(a.damageTaken, 1);
                    f.Whole(a.reloads).Whole(a.snapLlmOrders).Text(j.category).EndRow();
                }
            });
        }

        private static void FrameStats(RowStore<float> frameMs, out int count, out float avgMs, out float p95Ms, out float p99Ms, out int slow33)
        {
            count = frameMs.Count;
            avgMs = p95Ms = p99Ms = 0f;
            slow33 = 0;
            if (count == 0) return;
            var sorted = new float[count];
            int at = 0;
            double sum = 0;
            for (int b = 0; b < frameMs.BlockCount; b++)
            {
                var rows = frameMs.Block(b, out int n);
                for (int i = 0; i < n; i++)
                {
                    sorted[at++] = rows[i];
                    sum += rows[i];
                    if (rows[i] > 33.333f) slow33++;
                }
            }
            avgMs = (float)(sum / count);
            Array.Sort(sorted);
            p95Ms = sorted[Mathf.Clamp((int)(count * 0.95f), 0, count - 1)];
            p99Ms = sorted[Mathf.Clamp((int)(count * 0.99f), 0, count - 1)];
        }

        private static void WriteMeta(SaveJob j, string poseName, int frames, float avgMs, float p95Ms, float p99Ms, int slow33)
        {
            var m = new StringBuilder(65536);
            m.Append("{\n").Append(j.metaHead);
            m.Append("  ").Append(Member("ticksFile", $"Ticks_{j.tag}.csv")).Append(",\n");
            m.Append("  ").Append(Member("poseFile", poseName)).Append(",\n");
            m.Append("  \"frameDelivery\": {\"frameCount\": ").Append(frames).Append(", \"avgFrameMs\": ").Append(Num(avgMs, "0.000")).Append(", \"p95FrameMs\": ")
             .Append(Num(p95Ms, "0.000")).Append(", \"p99FrameMs\": ").Append(Num(p99Ms, "0.000")).Append(", \"slowFrames33ms\": ").Append(slow33)
             .Append(", \"avgCpuMs\": ").Append(Num(j.avgCpuMs, "0.000")).Append(", \"avgGpuMs\": ").Append(Num(j.avgGpuMs, "0.000")).Append(", \"p99GpuMs\": ")
             .Append(Num(j.p99GpuMs, "0.000")).Append("},\n");
            m.Append("  \"counts\": {\"ticks\": ").Append(j.rows.ticks.Count).Append(", \"events\": ").Append(j.rows.events.Count).Append(", \"flicks\": ")
             .Append(j.rows.flicks.Count).Append(", \"recoilShots\": ").Append(j.rows.recoils.Count).Append(", \"targetTicks\": ").Append(j.rows.targets.Count).Append("},\n");
            m.Append("  \"files\": {");
            for (int i = 0; i < j.files.Count; i++) m.Append(i > 0 ? ", " : "").Append('"').Append(j.files[i].kind).Append("\": ").Append(j.files[i].rows);
            m.Append("},\n  \"saveErrors\": [");
            for (int i = 0; i < j.errors.Count; i++) m.Append(i > 0 ? ", " : "").Append('"').Append(TelemetryMeta.Escape(j.errors[i])).Append('"');
            m.Append("],\n").Append(j.metaTail).Append("}\n");
            string path = Path.Combine(j.outDir, MetaName(j));
            File.WriteAllText(path + ".part", m.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".part", path);
        }

        // ------------------------------------------------------------------ folders and the saving screen
        private string EnsureMatchOutputDir(out string sessionLogPath, out string idTag,
                                            out string runId, out ExperimentLogCategory category)
        {
            if (!_matchDirResolved)
            {
                _matchOutDir = ResolveCurrentMatchOutputDir(out _matchSessionLogPath, out _matchIdTag, out _matchRunId, out _matchCategory);
                _matchDirResolved = true;
            }
            sessionLogPath = _matchSessionLogPath;
            idTag = _matchIdTag;
            runId = _matchRunId;
            category = _matchCategory;
            return _matchOutDir;
        }

        private static string ResolveCurrentMatchOutputDir(out string sessionLogPath, out string idTag,
                                                            out string runId, out ExperimentLogCategory category)
        {
            sessionLogPath = "";
            string op = ExperimentPaths.OperatorFileTag;
            if (!string.IsNullOrEmpty(CliOutputRoot))
            {
                category = CurrentLogCategory;
                runId = "cli";
                int cliMatchIndex = ExperimentSessionRunner.IsSessionActive ? ExperimentSessionRunner.CurrentQueueIndex + 1 : 1;
                idTag = $"cli_{op}_m{cliMatchIndex:00}";
                string parent = Path.GetDirectoryName(CliOutputRoot.TrimEnd('\\', '/'));
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                    if (Directory.GetFiles(parent, "SessionInfo_*.csv").Length == 0)
                        ExperimentPaths.WriteSessionInfoCsv(parent, 0, runId, "", category);
                    sessionLogPath = ExperimentPaths.EnsureSessionLogFile(parent, $"cli_{op}");
                }
                Directory.CreateDirectory(CliOutputRoot);
                return CliOutputRoot;
            }
            if (ExperimentSessionRunner.IsSessionActive && !string.IsNullOrEmpty(ExperimentSessionRunner.SessionDirPath))
            {
                int num = ExperimentSessionRunner.CurrentQueueIndex + 1;
                string tag = ExperimentSessionRunner.ConditionTagOf(ExperimentSessionRunner.CurrentMatchSpec);
                sessionLogPath = ExperimentSessionRunner.SessionLogPath;
                runId = ExperimentSessionRunner.RunId;
                idTag = $"{ExperimentSessionRunner.SessionId}_m{num:00}";
                category = ExperimentLogCategory.Experiments;
                return Path.Combine(ExperimentSessionRunner.SessionDirPath, $"match_{num:00}_{tag}");
            }

            category = CurrentLogCategory;
            runId = ExperimentPaths.NewRunId();
            string adHocDir = ExperimentPaths.AdHocLogDir(runId, category, op);
            ExperimentPaths.WriteSessionInfoCsv(adHocDir, 0, runId, "", category);
            sessionLogPath = ExperimentPaths.EnsureSessionLogFile(adHocDir, $"0_{op}_{runId}");
            idTag = $"0_{op}_{runId}_m01";
            return Path.Combine(adHocDir, "match_01_adhoc");
        }

        private void EnsureSavingOverlay()
        {
            if (_overlayGo != null) { _overlayGo.SetActive(true); return; }
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            _overlayGo = new GameObject("LR2 Saving Telemetry Overlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = _overlayGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;
            var scaler = _overlayGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var bgGo = new GameObject("BG", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_overlayGo.transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one; bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.025f, 0.03f, 0.04f, 0.96f);

            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(_overlayGo.transform, false);
            var title = titleGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.headingFont != null) title.font = theme.headingFont;
            title.text = "SAVING EXPERIMENT TELEMETRY";
            title.fontSize = 48f;
            title.color = Color.white;
            title.characterSpacing = 4f;
            title.alignment = TextAlignmentOptions.Center;
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0.15f, 0.54f); trt.anchorMax = new Vector2(0.85f, 0.64f); trt.offsetMin = trt.offsetMax = Vector2.zero;

            var barBg = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(_overlayGo.transform, false);
            var bbrt = (RectTransform)barBg.transform;
            bbrt.anchorMin = new Vector2(0.32f, 0.485f); bbrt.anchorMax = new Vector2(0.68f, 0.505f); bbrt.offsetMin = bbrt.offsetMax = Vector2.zero;
            barBg.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);

            var barFill = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            barFill.transform.SetParent(barBg.transform, false);
            _overlayBarFill = barFill.GetComponent<Image>();
            _overlayBarFill.color = theme != null ? theme.accent : new Color(1f, 0.71f, 0.28f);
            _overlayBarFill.type = Image.Type.Filled;
            _overlayBarFill.fillMethod = Image.FillMethod.Horizontal;
            _overlayBarFill.fillAmount = 0.05f;
            var bfrt = _overlayBarFill.rectTransform;
            bfrt.anchorMin = Vector2.zero; bfrt.anchorMax = Vector2.one; bfrt.offsetMin = bfrt.offsetMax = Vector2.zero;

            var stGo = new GameObject("Stage", typeof(RectTransform));
            stGo.transform.SetParent(_overlayGo.transform, false);
            _overlayStatusText = stGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.bodyFont != null) _overlayStatusText.font = theme.bodyFont;
            _overlayStatusText.fontSize = 20f;
            _overlayStatusText.color = new Color(1f, 1f, 1f, 0.95f);
            _overlayStatusText.alignment = TextAlignmentOptions.Center;
            var srt = _overlayStatusText.rectTransform;
            srt.anchorMin = new Vector2(0.15f, 0.40f); srt.anchorMax = new Vector2(0.85f, 0.47f); srt.offsetMin = srt.offsetMax = Vector2.zero;

            var subGo = new GameObject("Sub", typeof(RectTransform));
            subGo.transform.SetParent(_overlayGo.transform, false);
            _overlaySubText = subGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.bodyFont != null) _overlaySubText.font = theme.bodyFont;
            _overlaySubText.text = "THE LOG OF THIS MATCH IS WRITTEN NOW, SO THE MATCH ITSELF RAN SMOOTHLY";
            _overlaySubText.fontSize = 18f;
            _overlaySubText.color = new Color(1f, 1f, 1f, 0.8f);
            _overlaySubText.alignment = TextAlignmentOptions.Center;
            var surt = _overlaySubText.rectTransform;
            surt.anchorMin = new Vector2(0.15f, 0.34f); surt.anchorMax = new Vector2(0.85f, 0.39f); surt.offsetMin = surt.offsetMax = Vector2.zero;
        }

        private void UpdateOverlayVisuals()
        {
            if (_overlayBarFill != null) _overlayBarFill.fillAmount = Mathf.Clamp01(_saveProgress);
            if (_overlayStatusText != null) _overlayStatusText.text = _saveStage;
        }
    }
}
