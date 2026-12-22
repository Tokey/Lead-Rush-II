using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B331 stage 2: detection the player can read (specs/B331.md). An enemy shot leaves a mark where it was fired; the
    /// mark stays there and does not follow the shooter, so it is old news to play around. A suppressed shot leaves one
    /// only within 15 m. In team modes a team-mate bot's sighting shows for 2 s. After a respawn the killer's position
    /// shows for 5 s. Every mark also shows on the compass as a red tick. Bots read none of this; their senses are as
    /// they were (the bench must not change).
    /// </summary>
    public partial class HUDController
    {
        public const float ShotMarkSeconds = 3.5f;
        public const float SuppressedMarkRange = 15f;
        public const float SpottedMarkSeconds = 2f;
        public const float RevengeMarkSeconds = 5f;
        private const int MaxDetectionMarks = 48;

        public enum DetectionMarkKind { Shot, Spotted, Revenge }

        private struct DetectionMark
        {
            public Combatant source;
            public Vector3 position;
            public float time;
            public float life;
            public DetectionMarkKind kind;
            // match log: where and when the last row of this mark was written, and the life that row gave it
            public bool logged;
            public Vector3 loggedAt;
            public float loggedUntil;
        }

        private readonly List<DetectionMark> _marks = new List<DetectionMark>(16);
        private readonly List<Image> _compassMarkTicks = new List<Image>(8);
        private Combatant _revengeKiller;
        private bool _revengePending;

        /// <summary>QA: number of detection marks alive now.</summary>
        public int ActiveDetectionMarkCount => _marks.Count;

        /// <summary>QA: the mark <paramref name="source"/> left, if it has one.</summary>
        public bool TryGetDetectionMark(Combatant source, out DetectionMarkKind kind, out Vector3 position)
        {
            for (int i = _marks.Count - 1; i >= 0; i--)
                if (_marks[i].source == source) { kind = _marks[i].kind; position = _marks[i].position; return true; }
            kind = default;
            position = default;
            return false;
        }

        /// <summary>QA: feed one shot to the marks only, without the global event (music, telemetry, killcam and the
        /// network server also listen to it). <paramref name="firedFrom"/> stands in for the shooter's position.</summary>
        public void QaInjectShot(Combatant shooter, bool suppressed, Vector3? firedFrom = null)
        {
            if (shooter == null) return;
            AddShotMark(shooter, firedFrom ?? shooter.Position, suppressed);
        }

        /// <summary>QA and pictures: put one mark of <paramref name="kind"/> from <paramref name="source"/> at a place.</summary>
        public void QaAddMark(Combatant source, DetectionMarkKind kind, Vector3 position)
        {
            if (source == null) return;
            float life = kind == DetectionMarkKind.Shot ? ShotMarkSeconds : kind == DetectionMarkKind.Spotted ? SpottedMarkSeconds : RevengeMarkSeconds;
            AddDetectionMark(source, position, life, kind);
        }

        /// <summary>QA: forget every mark.</summary>
        public void QaClearDetectionMarks() => ClearDetectionMarks();

        private void SubscribeDetectionMarks()
        {
            GameEvents.ShotFired += OnShotForMarks;
            GameEvents.Killed += OnKilledForMarks;
            GameEvents.CombatantSpawned += OnSpawnedForMarks;
            BotPerception.TeamSpotted += OnTeamSpotted;
        }

        private void UnsubscribeDetectionMarks()
        {
            GameEvents.ShotFired -= OnShotForMarks;
            GameEvents.Killed -= OnKilledForMarks;
            GameEvents.CombatantSpawned -= OnSpawnedForMarks;
            BotPerception.TeamSpotted -= OnTeamSpotted;
        }

        /// <summary>Spectating: the HUD now follows another soldier, so the old soldier's marks are wrong for it.</summary>
        private void OnHudViewpointChanged() => ClearDetectionMarks();

        private void ClearDetectionMarks()
        {
            _marks.Clear();
            _revengePending = false;
            _revengeKiller = null;
        }

        // On a network client the shooter's position is the one shown there (a little behind the server's).
        private void OnShotForMarks(ShotEvent e)
        {
            if (e.shooter != null) AddShotMark(e.shooter, e.shooter.Position, e.suppressed);
        }

        private void AddShotMark(Combatant shooter, Vector3 at, bool suppressed)
        {
            if (shooter == null || _player == null || shooter == _player) return;
            if (shooter.Team == TeamId.Hostile) return;           // drones keep their own 15 m rule on the minimap
            if (!TeamUtil.AreHostile(_player, shooter)) return;  // team mates are always on the map
            if (suppressed)
            {
                Vector3 me = _soldier != null ? _soldier.transform.position : _player.Position;
                float dx = at.x - me.x, dz = at.z - me.z;
                if (dx * dx + dz * dz > SuppressedMarkRange * SuppressedMarkRange) return;
            }
            AddDetectionMark(shooter, at, ShotMarkSeconds, DetectionMarkKind.Shot);
        }

        // Raised only where bots run: single player and the network host (a client has no bot perception).
        private void OnTeamSpotted(TeamId team, Combatant spotter, Combatant enemy, Vector3 position)
        {
            if (enemy == null || _player == null || enemy == _player || spotter == _player) return;
            var mm = MatchManager.Instance;
            if (mm == null || !mm.IsTeamMode) return;
            if (_player.Team == TeamId.None || team != _player.Team) return;
            if (enemy.Team == TeamId.Hostile || !TeamUtil.AreHostile(_player, enemy)) return;
            AddDetectionMark(enemy, position, SpottedMarkSeconds, DetectionMarkKind.Spotted);
        }

        private void OnKilledForMarks(KillEvent e)
        {
            if (e.victim == null || !e.victim.IsLocalPlayer) return;
            var killer = e.killer;
            _revengePending = killer != null && killer != e.victim && TeamUtil.AreHostile(e.victim, killer);
            _revengeKiller = _revengePending ? killer : null;
        }

        private void OnSpawnedForMarks(Combatant c)
        {
            if (c == null || !c.IsLocalPlayer || !_revengePending) return;
            _revengePending = false;
            var killer = _revengeKiller;
            _revengeKiller = null;
            if (killer == null || !killer.IsAlive) return; // left the match or died since: nothing to show
            AddDetectionMark(killer, killer.Position, RevengeMarkSeconds, DetectionMarkKind.Revenge);
        }

        /// <summary>A source keeps one mark of each kind; a new one moves it and restarts its time.</summary>
        private void AddDetectionMark(Combatant source, Vector3 position, float life, DetectionMarkKind kind)
        {
            if (MatchManager.IsAimLabActive) return;    // never shown there
            float now = Time.time;
            for (int i = 0; i < _marks.Count; i++)
            {
                var m = _marks[i];
                if (m.source != source || m.kind != kind) continue;
                m.position = position;
                m.time = now;
                m.life = life;
                LogMark(ref m);
                _marks[i] = m;
                return;
            }
            if (_marks.Count >= MaxDetectionMarks) _marks.RemoveAt(0);
            var mark = new DetectionMark { source = source, position = position, time = now, life = life, kind = kind };
            LogMark(ref mark);
            _marks.Add(mark);
        }

        /// <summary>
        /// What the player is told about an enemy changes what they do, so a HUD_MARK row goes out when a mark appears or moves
        /// more than 1 m from its last row. A mark that stays put but is kept alive gets one more whenever its end has moved by half a
        /// second, or the log would have it gone while it is still on the screen.
        /// </summary>
        private void LogMark(ref DetectionMark m)
        {
            if (!GameEvents.WorldLogWanted) return;
            if (m.logged && m.time + m.life < m.loggedUntil + 0.5f && (m.position - m.loggedAt).sqrMagnitude <= 1f) return;
            m.logged = true;
            m.loggedAt = m.position;
            m.loggedUntil = m.time + m.life;
            GameEvents.RaiseWorldLog(new WorldLogEvent
            {
                type = "HUD_MARK", actor = _player, target = m.source, position = m.position, size = m.life, item = MarkText(m.kind)
            });
        }

        private static string MarkText(DetectionMarkKind kind) =>
            kind == DetectionMarkKind.Revenge ? "Revenge" : kind == DetectionMarkKind.Spotted ? "Spotted" : "Shot";

        /// <summary>Once a frame: drop marks that ran out, and the marks of a source that died or left.</summary>
        private void TickDetectionMarks()
        {
            if (MatchManager.IsAimLabActive) { if (_marks.Count > 0) _marks.Clear(); return; }
            float now = Time.time;
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                var m = _marks[i];
                if (now - m.time >= m.life || m.source == null || !m.source.IsAlive) _marks.RemoveAt(i);
            }
        }

        /// <summary>Full strength, then a fade over the last 1.5 s (0.6 s for a team-mate sighting).</summary>
        private static float MarkAlpha(in DetectionMark m, float now)
        {
            float left = m.life - (now - m.time);
            return Mathf.Clamp01(left / (m.kind == DetectionMarkKind.Spotted ? 0.6f : 1.5f));
        }

        private Color MarkColor(DetectionMarkKind kind) =>
            kind == DetectionMarkKind.Revenge ? Color.Lerp(Enemy, Color.white, 0.2f) : Enemy;

        /// <summary>
        /// The marks on the minimap, from the same pool as the soldiers and crates (B331 stage 3 shapes). Fire: a hollow
        /// diamond. A team-mate sighting: a small solid diamond. The killer: a pulsing cross. Out of range they sit on
        /// the rim. Marks are places, not facings, so they never turn with the map.
        /// </summary>
        private int DrawMinimapDetectionMarks(int used, float scale, Quaternion inv)
        {
            if (_marks.Count == 0 || _soldier == null) return used;
            float now = Time.time;
            Vector3 me = _soldier.transform.position;
            for (int i = 0; i < _marks.Count; i++)
            {
                var m = _marks[i];
                Vector3 local = inv * (m.position - me);
                var glyph = m.kind == DetectionMarkKind.Shot ? MinimapGlyphs.Glyph.FireDiamond
                    : m.kind == DetectionMarkKind.Spotted ? MinimapGlyphs.Glyph.SolidDiamond : MinimapGlyphs.Glyph.Cross;
                float px = m.kind == DetectionMarkKind.Shot ? 15f : m.kind == DetectionMarkKind.Spotted ? 12f : 16f;
                bool revenge = m.kind == DetectionMarkKind.Revenge;
                Vector2 p = PinToRim(new Vector2(local.x, local.z) * scale, revenge ? px * 1.15f : px, out _);
                var icon = GetIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = p;
                Color col = MarkColor(m.kind);
                col.a *= MarkAlpha(m, now);
                SetGlyph(icon, glyph, px, 0f, col);
                if (revenge) icon.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 8f));
            }
            return used;
        }

        /// <summary>The same marks as short red ticks just above the compass bearings, so they read without looking down.</summary>
        private void UpdateCompassMarkTicks(float yaw, float half, float lag)
        {
            int used = 0;
            if (compassRoot != null && _soldier != null && _marks.Count > 0)
            {
                float now = Time.time;
                Vector3 me = _soldier.transform.position;
                for (int i = 0; i < _marks.Count; i++)
                {
                    var m = _marks[i];
                    Vector3 dir = m.position - me;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 0.25f) continue;
                    float rel = Mathf.DeltaAngle(yaw, LR2Math.DirectionToYawPitch(dir).x);
                    if (Mathf.Abs(rel) >= half) continue;
                    var tick = GetCompassTick(used++);
                    var rt = tick.rectTransform;
                    Vector2 size = m.kind == DetectionMarkKind.Revenge ? new Vector2(6f, 14f)
                        : m.kind == DetectionMarkKind.Spotted ? new Vector2(4f, 11f) : new Vector2(3f, 9f);
                    rt.sizeDelta = size;
                    rt.anchoredPosition = new Vector2(rel / half * compassWidth * 0.5f + lag, 13f + size.y * 0.5f);
                    Color col = MarkColor(m.kind);
                    col.a *= MarkAlpha(m, now) * (1f - 0.5f * Mathf.Pow(Mathf.Abs(rel) / half, 3f));
                    tick.color = col;
                    if (!tick.gameObject.activeSelf) tick.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < _compassMarkTicks.Count; i++)
                if (_compassMarkTicks[i].gameObject.activeSelf) _compassMarkTicks[i].gameObject.SetActive(false);
        }

        private Image GetCompassTick(int index)
        {
            while (_compassMarkTicks.Count <= index)
            {
                var go = new GameObject("DetectionTick", typeof(RectTransform));
                go.transform.SetParent(compassRoot, false);
                var img = go.AddComponent<Image>();
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                _compassMarkTicks.Add(img);
            }
            return _compassMarkTicks[index];
        }
    }
}
