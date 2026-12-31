using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public partial class TelemetryMatchReplayer
    {
        /// <summary>The map sets itself up in the first frames (worn cover, lamps that nothing holds); then its walls and props are the ones
        /// the match began with, and carry the names of the log.</summary>
        private const int WorldSetUpFrames = 4;
        /// <summary>From the start of a throw to the moment the grenade leaves the hand, which is when it is logged.</summary>
        private const float ThrowLead = 0.34f;

        private ReplayWorld _world;
        private int _throwCursor;

        /// <summary>What of the match's world this replay shows, in one line (for checks).</summary>
        public string WorldNote => _world != null ? _world.Note : "off";
        /// <summary>For the check: what of the world is not as the log has it at this moment ("" = all is).</summary>
        internal string WorldWrong() => _world == null ? "no world" : _world.Ready ? _world.Wrong(MatchTime) : "not set up";
        /// <summary>False in the first frames of a replay, while its map still sets itself up.</summary>
        internal bool WorldSet => _world == null || _world.Ready;
        internal List<(float t, Vector3 pos, string what)> WorldMoments(int falls) => _world != null && _world.Ready ? _world.Moments(falls) : new List<(float, Vector3, string)>();

        /// <summary>The walls, props, lamps, grenades and weather of this moment. Any fault in it ends the world replay, not the clip.</summary>
        private void WorldStep(float t, bool jump)
        {
            LR2BentMetal.ReplayStep(t, jump);
            if (_world == null) return;
            try
            {
                if (jump) _world.SetTo(t);
                else _world.Advance(t);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2 Replay] The world of the match is no longer replayed: " + e);
                _world.End();
                _world = null;
            }
        }

        /// <summary>The curtain opens: the large thing of the map is put where it is at this moment (it was left alone behind it).</summary>
        private void WorldFall(float t)
        {
            try { _world.FallAt(t); }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2 Replay] The world of the match is no longer replayed: " + e);
                _world.End();
                _world = null;
            }
        }

        private void FindThrows(float t)
        {
            _throwCursor = 0;
            while (_throwCursor < _events.Count && _events[_throwCursor].t <= t + ThrowLead) _throwCursor++;
        }

        /// <summary>The arm starts before the logged time, so that the grenade leaves the hand at it.</summary>
        private void StartThrows(float t)
        {
            while (_throwCursor < _events.Count && _events[_throwCursor].t <= t + ThrowLead)
            {
                var ev = _events[_throwCursor++];
                if (ev.type != "GRENADE_THROW" || !_actors.TryGetValue(ev.actorId, out var by) || by.soldier == null || by.input == null) continue;
                if (by.soldier.GrenadesLeft <= 0) by.soldier.SetGrenadesLeft(1);
                by.input.grenade = true;
            }
        }

        /// <summary>The way of the round that landed nearest to a place just before this time (zero: none did).</summary>
        internal Vector3 ShotWay(float t, Vector3 at)
        {
            int lo = 0, hi = _events.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_events[mid].t <= t + 0.02f) lo = mid + 1; else hi = mid;
            }
            float best = 1.5f * 1.5f;
            Vector3 way = Vector3.zero;
            for (int i = lo - 1; i >= 0 && _events[i].t > t - 0.6f; i--)
            {
                if (_events[i].type != "SHOT" || !TryPoint(_events[i].extra, "end=", out Vector3 end)) continue;
                float d = (end - at).sqrMagnitude;
                if (d < best) { best = d; way = end - _events[i].pos; }
            }
            return way;
        }

        /// <summary>Three numbers after <paramref name="key"/> in an extra column: x;y;z.</summary>
        internal static bool TryPoint(string extra, string key, out Vector3 p)
        {
            p = Vector3.zero;
            int at = string.IsNullOrEmpty(extra) ? -1 : extra.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            var parts = extra.Substring(at + key.Length).Split(';');
            return parts.Length >= 3 && TryFloat(parts[0], out p.x) && TryFloat(parts[1], out p.y) && TryFloat(parts[2], out p.z);
        }

        /// <summary>
        /// True when the match had the weather of live play and its log says so. A blind session shows the weather of its matches only
        /// when all of them have it: a storm in the clips of one recording and never in those of another would tell them apart.
        /// </summary>
        public static bool LogsWeather(string metaJsonPath)
        {
            if (string.IsNullOrEmpty(metaJsonPath)) return false;
            if (s_logsWeather.TryGetValue(metaJsonPath, out bool known)) return known;
            bool yes = false;
            try
            {
                string json = File.ReadAllText(metaJsonPath);
                var schema = Regex.Match(json, "\"schemaVersion\"\\s*:\\s*(\\d+)");
                yes = schema.Success && int.Parse(schema.Groups[1].Value) >= 7 && Regex.IsMatch(json, "\"newLook\"\\s*:\\s*true");
            }
            catch (Exception) { }
            return s_logsWeather[metaJsonPath] = yes;
        }

        private static readonly Dictionary<string, bool> s_logsWeather = new Dictionary<string, bool>();
    }

    /// <summary>
    /// The world of a logged match in its replay (match logs from schema 7 on): the cells its walls lost, what fell, broken props and
    /// lamps, the grenades with their blasts, and the weather. What happened before the clip is there in its first picture and makes no
    /// sound; the rest happens in its time. A clip that starts again, or leaves a dead time out, gets the world of that moment. The log
    /// decides all of it: rounds and blasts of a replay break nothing.
    /// </summary>
    internal sealed class ReplayWorld
    {
        private enum Kind { None, Cells, Hole, Collapse, Prop, PropPart, LampBreak, LampFall, Weather, Air, Blast, Explosion, Strike, BigStands, BigFall, RoofFall, GreatTankStands, GreatTankBurn, GreatTankBlast, CityEvent, Sheet, Dismember, Execution }

        private sealed class Row
        {
            public float t, size;
            public Kind kind;
            public int actor;
            public int target;
            public Vector3 pos;
            public string item, extra;
            public object thing;       // the wall, prop, dumpster part or lamp of this map
            public int[] cells;
        }

        private sealed class Wall
        {
            public CellWall wall;
            public readonly List<float> at = new List<float>();
            public readonly List<int[]> cells = new List<int[]>();
            public float fallAt = float.MinValue, holeAt = float.MinValue;
            public Vector4 fall;       // u0, v0, u1, v1
            public int stubs;          // row index + 1 of a fall whose bars are still to be placed
            public Vector3 hole;       // u, v, radius
        }

        private sealed class Prop
        {
            public DestructibleProp prop;
            public float goneAt = float.MaxValue, blastDamage;
            public Collider[] colliders;
            public Vector3 place;
            public Quaternion turn;
            public bool shattered;     // broke in this replay: its colliders are off and its hit points are used up
            public readonly List<(float t, ushort mask, uint seed, bool blast)> parts = new List<(float, ushort, uint, bool)>();
        }

        /// <summary>A modular dumpster. Its parts leave it for good when they come off, so a whole one is kept to take its place.</summary>
        private sealed class Dumpster
        {
            public GameObject live, spare;
            public readonly Dictionary<string, float> goneAt = new Dictionary<string, float>();
            public readonly List<GameObject> loose = new List<GameObject>();
            public float fellAt = float.MinValue;
        }

        private sealed class DumpsterPart { public Dumpster of; public string path; }

        private sealed class Lamp { public LR2Lamp lamp; public float breakAt = float.MaxValue, fallAt = float.MaxValue; }

        /// <summary>A large roof and when which of its panels went.</summary>
        private sealed class Roof
        {
            public BoxCollider box;
            public readonly List<(float t, ulong mask)> falls = new List<(float, ulong)>();
            public ulong At(float t)
            {
                ulong mask = 0UL;
                foreach (var f in falls) if (f.t <= t) mask |= f.mask;
                return mask;
            }
        }

        private struct Flying { public int actor; public LR2Grenade grenade; public float t; }

        private readonly TelemetryMatchReplayer _rep;
        private readonly bool _weather, _clock;
        private float _limit;                     // how long the match could last, for the light of the day
        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, object> _things = new Dictionary<string, object>();
        private readonly List<Wall> _walls = new List<Wall>();
        private readonly List<Prop> _props = new List<Prop>();
        private readonly List<Dumpster> _dumpsters = new List<Dumpster>();
        private readonly List<Lamp> _lamps = new List<Lamp>();
        private readonly List<Roof> _roofs = new List<Roof>();
        private readonly List<Flying> _flying = new List<Flying>();
        private readonly List<Vector2> _rain = new List<Vector2>();      // time and rain of the WORLD rows
        private int _cursor, _skipped, _sets, _rainRow;
        private float _from, _until = float.MaxValue, _pinned = -1f;
        private int _schema;
        private bool _blastsLogged, _throwsLogged, _lightLogged, _darkLogged;
        private readonly bool _blind;

        public bool Ready { get; private set; }
        /// <summary>The log says where every grenade left the hand, where it went off and what it broke, so the replay shows those. With an
        /// older log the puppets throw their own, which break what they meet.</summary>
        public bool Grenades => _schema >= 7 && _blastsLogged && _throwsLogged;

        public ReplayWorld(TelemetryMatchReplayer rep, TuringTrialSpec spec)
        {
            _rep = rep;
            _weather = spec.fullMatchViewer || spec.sideBySide || spec.matchWeather;
            _clock = spec.fullMatchViewer;
            _blind = !spec.fullMatchViewer;
            ReadMeta(spec);
        }

        private Row _bigFall;
        private float _came;                    // how long its storm cell was on its way, 0: no lightning
        private int _bigSeed;

        /// <summary>
        /// In a match the storm throws its bolts mostly where the player looks: in the new recordings 43 % of them came down in the
        /// picture of the person and 29 % in that of a bot. Where nobody may know who he is they change places with each other: the bolts
        /// of the match at their times, but not in his view.
        /// </summary>
        private void MixStrikes()
        {
            // the bolt that brings something down stays where it is: the fall begins with it (12-22)
            var strikes = _rows.FindAll(r => r.kind == Kind.Strike && !LR2Levolution.IsTop(r.pos));
            if (!_blind || strikes.Count < 2) return;
            var places = strikes.ConvertAll(r => r.pos);
            for (int i = 0; i < strikes.Count; i++) strikes[i].pos = places[(i + strikes.Count / 2) % strikes.Count];
        }

        private void ReadMeta(TuringTrialSpec spec)
        {
            try
            {
                string meta = spec.metaJsonPath;
                if (string.IsNullOrEmpty(meta) || !File.Exists(meta))
                {
                    var found = Directory.GetFiles(Path.GetDirectoryName(spec.ticksCsvPath) ?? ".", "Meta_*.json");
                    meta = found.Length > 0 ? found[0] : null;
                }
                if (meta == null) return;
                string json = File.ReadAllText(meta);
                var m = Regex.Match(json, "\"schemaVersion\"\\s*:\\s*(\\d+)");
                if (m.Success) _schema = int.Parse(m.Groups[1].Value);
                m = Regex.Match(json, "\"timeLimitSeconds\"\\s*:\\s*([0-9.]+)");
                if (m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float limit) && limit > 1f) _limit = limit;
                if (_limit > 0f) return;
                // logs before schema 7 do not say: a match that lasted whole half minutes was ended by its clock
                m = Regex.Match(json, "\"durationSeconds\"\\s*:\\s*([0-9.]+)");
                if (!m.Success || !float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float lasted)) return;
                float whole = Mathf.Round(lasted / 30f) * 30f;
                if (whole >= 60f && Mathf.Abs(lasted - whole) < 0.1f) _limit = whole;
            }
            catch (Exception) { }
        }

        /// <summary>For checks in pictures: the biggest falls of the match, a drum that went off, a lamp, a part of a dumpster.</summary>
        public List<(float t, Vector3 pos, string what)> Moments(int falls)
        {
            var found = new List<Row>();
            var walls = _rows.FindAll(r => r.thing is Wall && (r.kind == Kind.Collapse || r.kind == Kind.Cells));
            walls.Sort((a, b) => a.kind != b.kind ? (a.kind == Kind.Collapse ? -1 : 1) : b.size.CompareTo(a.size));
            foreach (var r in walls)
                if (found.Count < falls && !found.Exists(f => (f.pos - r.pos).sqrMagnitude < 4f || Mathf.Abs(f.t - r.t) < 1f)) found.Add(r);
            void One(Predicate<Row> like) { var r = _rows.Find(like); if (r != null) found.Add(r); }
            One(r => r.thing is Prop p && p.prop != null && p.prop.explosive);
            One(r => r.thing is Lamp);
            One(r => r.thing is DumpsterPart);
            One(r => r.thing is Roof);
            found.Sort((a, b) => a.t.CompareTo(b.t));
            return found.ConvertAll(r => (r.t, r.pos, $"{r.kind} {r.item.Substring(r.item.LastIndexOf('/') + 1)} {r.size:0.##}"));
        }

        // ------------------------------------------------------------------------------------------------ the log

        private static Kind KindOf(string type)
        {
            switch (type)
            {
                case "WALL_CELLS": return Kind.Cells;
                case "WALL_HOLE": return Kind.Hole;
                case "SHEET_HOLE": return Kind.Sheet;
                case "WALL_COLLAPSE": return Kind.Collapse;
                case "PROP_BREAK": return Kind.Prop;
                case "PROP_PART": return Kind.PropPart;
                case "LAMP_BREAK": return Kind.LampBreak;
                case "LAMP_FALL": return Kind.LampFall;
                case "WEATHER": return Kind.Weather;
                case "WORLD": return Kind.Air;
                case "GRENADE_EXPLODE": return Kind.Blast;
                case "EXPLOSION": return Kind.Explosion;
                case "LIGHTNING": return Kind.Strike;
                case "BIG_STANDS": return Kind.BigStands;
                case "BIG_FALL": return Kind.BigFall;
                case "ROOF_FALL": return Kind.RoofFall;
                case "CITY_EVENT": return Kind.CityEvent;
                case "GREAT_TANK_STANDS": return Kind.GreatTankStands;
                case "GREAT_TANK_BURN": return Kind.GreatTankBurn;
                case "GREAT_TANK_BLAST": return Kind.GreatTankBlast;
                case "DISMEMBER": return Kind.Dismember;
                case "EXECUTION": return Kind.Execution;
                default: return Kind.None;
            }
        }

        public static bool Wants(string type) => KindOf(type) != Kind.None;

        public void Add(string type, float t, int actor, Vector3 pos, float size, string item, string extra, int target = 0)
        {
            var kind = KindOf(type);
            if (kind == Kind.Blast) _blastsLogged = true;
            if (kind == Kind.BigFall || kind == Kind.CityEvent) t -= Number(extra, "ago");      // the log of a player who came in after it: the row stands where he joined
            if (kind == Kind.Air)
            {
                _lightLogged = true;
                _darkLogged |= Number(extra, "dark") > 0f;
                if (TelemetryMatchReplayer.ExtraField(extra, "rain") != null) _rain.Add(new Vector2(t, Number(extra, "rain")));
            }
            _rows.Add(new Row { t = t, kind = kind, actor = actor, target = target, pos = pos, size = size, item = item, extra = extra });
            // rows of one moment stay in the order of the file: what a blast did comes before the blast
            for (int i = _rows.Count - 1; i > 0 && _rows[i].t < _rows[i - 1].t; i--)
                (_rows[i], _rows[i - 1]) = (_rows[i - 1], _rows[i]);
        }

        public void NoteThrow(string extra) => _throwsLogged |= extra != null && extra.IndexOf("vel=", StringComparison.Ordinal) >= 0;

        /// <summary>The part of the log the clip can show, and the end of the log.</summary>
        public void Window(float from, float until, float logEnd)
        {
            _from = from;
            _until = until;
            if (_limit <= 0f) _limit = Mathf.Max(480f, logEnd);     // not known: the usual eight minutes, or longer
        }

        /// <summary>The cells of a WALL_CELLS row: runs "start-count" parted by dots, a single cell without a count.</summary>
        internal static int[] ParseCells(string extra, out int nu, out int nv)
        {
            nu = Whole(extra, "nu");
            nv = Whole(extra, "nv");
            string runs = TelemetryMatchReplayer.ExtraField(extra, "cells");
            var cells = new List<int>(64);
            int all = nu * nv;
            if (runs == null || all <= 0) return Array.Empty<int>();
            foreach (string run in runs.Split('.'))
            {
                int dash = run.IndexOf('-'), n = 1;
                if (!int.TryParse(dash < 0 ? run : run.Substring(0, dash), out int first)) continue;
                if (dash >= 0 && !int.TryParse(run.Substring(dash + 1), out n)) continue;
                for (int k = first; k < first + n && k < all; k++) cells.Add(k);
            }
            return cells.ToArray();
        }

        /// <summary>For a wall of bricks: what each of its rows of cells came with (the hole of a blast or the fall logged since the row
        /// before it, and which way the blow went). Worked out once, so a jump and the running clip break it the same way.</summary>
        private List<CellWall.BrickRow> BrickRows(Wall w)
        {
            var rows = new List<CellWall.BrickRow>(w.cells.Count);
            Vector3 hole = Vector3.zero, through = w.wall.ThroughWorld;
            Vector4 fall = Vector4.zero;
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                if (r.thing != w) continue;
                if (r.kind == Kind.Hole && TelemetryMatchReplayer.ExtraField(r.extra, "src") == "blast") hole = CellWall.HoleOf(w.wall.ReplayPlane(r.pos), r.size);
                else if (r.kind == Kind.Collapse) fall = CellWall.FallOf(Number(r.extra, "u0"), Number(r.extra, "v0"), Number(r.extra, "u1"), Number(r.extra, "v1"));
                if (r.kind != Kind.Cells || r.cells == null) continue;
                int logged = Whole(r.extra, "side");      // since 12-23; before that it is guessed from the blast or the round
                Vector3 way = BlastNear(i, r.pos, 4.5f, out Vector3 from) ? r.pos - from : _rep.ShotWay(r.t, r.pos);
                float side = Vector3.Dot(way, through);
                rows.Add(new CellWall.BrickRow { t = r.t, hole = hole, fall = fall, side = logged != 0 ? logged : Mathf.Abs(side) < 1e-4f ? 0 : side > 0f ? 1 : -1 });
                hole = Vector3.zero;
                fall = Vector4.zero;
            }
            return rows;
        }

        /// <summary>The bent bars that the fall of this row left in the edge.</summary>
        private void Stubs(int index)
        {
            var r = _rows[index];
            if (!(r.thing is Wall w) || w.wall == null) return;
            int no = 0;
            for (int i = 0; i <= index; i++) if (_rows[i].kind == Kind.Collapse) no++;
            w.wall.ReplayStubs(new Vector4(Number(r.extra, "u0"), Number(r.extra, "v0"), Number(r.extra, "u1"), Number(r.extra, "v1")), no, _rep.ShotWay(r.t, r.pos));
        }

        private static int Whole(string extra, string key) => int.TryParse(TelemetryMatchReplayer.ExtraField(extra, key), out int v) ? v : 0;

        private static float Number(string extra, string key) =>
            float.TryParse(TelemetryMatchReplayer.ExtraField(extra, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

        // ------------------------------------------------------------------------------------------------ the things of the log on this map

        private void Prepare()
        {
            Ready = true;
            float started = Time.realtimeSinceStartup;
            WeatherSystem.StrikesFromLog = _weather && _lightLogged && _schema >= 7;
            LR2Levolution.ReplayPrepare(_rows.Exists(r => r.kind == Kind.BigStands));      // a match from before 12-22 had no such thing
            LR2ExtraBarrels.ReplayPrepare(_rows.Exists(r => r.kind == Kind.GreatTankStands || (r.item != null && r.item.Contains("B440"))));
            LR2GreatTank.ReplayPrepare(_rows.Exists(r => r.kind == Kind.GreatTankStands));
            _bigFall = _rows.Find(r => r.kind == Kind.BigFall);
            if (_bigFall != null && TelemetryMatchReplayer.ExtraField(_bigFall.extra, "by") == "lightning")
            {
                LR2BigThing.Read(_bigFall.extra, out _, out _bigSeed);
                // logs of the first day have it only as the plan of the BIG_STANDS row
                _came = Number(_bigFall.extra, "came");
                if (!(_came > 0f)) _came = Number(_rows.Find(r => r.kind == Kind.BigStands)?.extra, "notice");
                if (!(_came > 0f)) _came = 30f;
            }
            MixStrikes();
            var missing = new List<string>();
            foreach (var r in _rows)
            {
                if (r.t > _until) break;
                bool named = r.kind == Kind.Cells || r.kind == Kind.Collapse || r.kind == Kind.Hole || r.kind == Kind.Prop || r.kind == Kind.PropPart || r.kind == Kind.LampBreak || r.kind == Kind.LampFall || r.kind == Kind.RoofFall;
                if (!named) continue;
                if (!_things.TryGetValue(r.item, out r.thing))
                {
                    try { r.thing = Find(r); }
                    catch (Exception e) { Debug.LogWarning($"[LR2 Replay] World: {r.item}: {e.Message}"); }
                    _things[r.item] = r.thing;
                    if (r.thing == null) missing.Add(r.item.Substring(r.item.LastIndexOf('/') + 1));
                }
                switch (r.thing)
                {
                    case null: _skipped++; break;
                    case Wall w when r.kind == Kind.Cells:
                        r.cells = ParseCells(r.extra, out int nu, out int nv);
                        if (!w.wall.SameGrid(nu, nv)) { r.thing = null; r.cells = null; _skipped++; break; }
                        if (w.cells.Count == 0 && TelemetryMatchReplayer.ExtraField(r.extra, "exit") != null) w.wall.ReplayExitFace(Whole(r.extra, "exit"));
                        w.at.Add(r.t);
                        w.cells.Add(r.cells);
                        break;
                    case Prop p when r.kind == Kind.PropPart:
                        p.parts.Add((r.t, Hex16(r.extra, "mask"), Hex32(r.extra, "seed"), TelemetryMatchReplayer.ExtraField(r.extra, "by") == "blast"));
                        break;
                    case Prop p: p.goneAt = Mathf.Min(p.goneAt, r.t); break;
                    case DumpsterPart part: if (!part.of.goneAt.ContainsKey(part.path)) part.of.goneAt[part.path] = r.t; break;
                    case Lamp l:
                        if (r.kind == Kind.LampBreak) l.breakAt = Mathf.Min(l.breakAt, r.t);
                        else l.fallAt = Mathf.Min(l.fallAt, r.t);
                        break;
                    case Roof roof: roof.falls.Add((r.t, Mask(r.extra))); break;
                }
            }
            foreach (var w in _walls)
            {
                bool inClip = false;
                foreach (float t in w.at) inClip |= t > _from;
                w.wall.ReplayReady(inClip);
                if (w.wall.Bricked) w.wall.ReplayBricks(BrickRows(w));
            }
            foreach (var d in _dumpsters) d.spare = Copy(d.live);
            if (_walls.Count > 0)
            {
                LR2BreakSounds.WarmCrumble();
                _ = LR2WallDust.Enabled;      // makes its systems
            }
            if (Grenades) SoldierController.NetGrenadesFromServer = true;      // the throws of the puppets are only the movement
            if (_skipped > 0)
                Debug.Log($"[LR2 Replay] World: {_skipped} rows are left out, this map does not have: {string.Join(", ", missing.GetRange(0, Mathf.Min(6, missing.Count)))}{(missing.Count > 6 ? " ..." : "")}");
            Debug.Log($"[LR2 Replay] World of the match: {Note}, {(Time.realtimeSinceStartup - started) * 1000f:0} ms");
        }

        private static ulong Mask(string extra) =>
            ulong.TryParse(TelemetryMatchReplayer.ExtraField(extra, "mask"), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong mask) ? mask : 0UL;

        private static ushort Hex16(string extra, string key) =>
            ushort.TryParse(TelemetryMatchReplayer.ExtraField(extra, key), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort v) ? v : (ushort)0;

        private static uint Hex32(string extra, string key) =>
            uint.TryParse(TelemetryMatchReplayer.ExtraField(extra, key), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) ? v : 0u;

        public string Note =>
            $"{_walls.Count} walls, {_props.Count} props, {_dumpsters.Count} dumpsters, {_lamps.Count} lamps, {_roofs.Count} roofs, grenades {(Grenades ? "as logged" : "thrown again")}, " +
            $"weather {(_weather && _lightLogged ? $"of the match ({_limit:0} s)" : "of the replay's own clock")}, {_cursor} of {_rows.Count} rows, {_skipped} left out, {_sets} jumps";

        /// <summary>The walls, props, lamps and the weather against the rows up to this time.</summary>
        public string Wrong(float t)
        {
            var wrong = new List<string>();
            foreach (var w in _walls)
            {
                int rows = 0;
                while (rows < w.at.Count && w.at[rows] <= t) rows++;
                int cells = w.wall != null ? w.wall.ReplayWrong(w.cells, rows) : 1;
                if (cells > 0) wrong.Add($"{(w.wall != null ? w.wall.name : "a wall")}: {cells} cells");
            }
            foreach (var p in _props)
            {
                if (p.prop == null) continue;
                if ((p.goneAt > t) != (p.prop.gameObject.activeInHierarchy && !p.shattered)) wrong.Add("prop " + p.prop.name);
                else if (LR2PropParts.Enabled && p.goneAt > t)
                {
                    ushort wantMask = 0;
                    foreach (var pm in p.parts) if (pm.t <= t) wantMask |= pm.mask;
                    if (p.prop.PartsMask != wantMask) wrong.Add($"prop {p.prop.name} parts {p.prop.PartsMask:x}, logged {wantMask:x}");
                }
            }
            foreach (var l in _lamps)
                if (l.lamp != null && (l.breakAt <= t || l.fallAt <= t) != l.lamp.Broken) wrong.Add("lamp " + l.lamp.name);
            foreach (var roof in _roofs)
            {
                ulong has = LR2RoofPanels.GoneOf(roof.box), logged = roof.At(t);
                if (has != logged) wrong.Add($"roof {(roof.box != null ? roof.box.name : "gone")}: panels {has:x}, logged {logged:x}");
            }
            var ws = WeatherSystem.Instance;
            if (_weather && ws != null)
            {
                Row now = null;
                foreach (var r in _rows) if (r.t > t) break; else if (r.kind == Kind.Weather) now = r;
                if (now != null && ws.TargetName != now.item) wrong.Add($"weather {ws.TargetName}, logged {now.item}");
                AirWrong(t, ws, wrong);
            }
            if (_schema >= 7 && _skipped > 0.02f * _rows.Count) wrong.Add($"{_skipped} of {_rows.Count} rows have no place on this map");
            return string.Join("; ", wrong);
        }

        /// <summary>Light and rain against the two WORLD rows around this time.</summary>
        private void AirWrong(float t, WeatherSystem ws, List<string> wrong)
        {
            Row a = null, b = null;
            foreach (var r in _rows)
            {
                if (r.kind != Kind.Air) continue;
                b = r;
                if (r.t > t) break;
                a = r;
            }
            if (a == null) return;
            float between = Mathf.InverseLerp(a.t, b.t, t);
            void Same(string what, float now)
            {
                float want = Mathf.Lerp(Number(a.extra, what), Number(b.extra, what), between);
                if (Mathf.Abs(now - want) > 0.06f) wrong.Add(FormattableString.Invariant($"{what} {now:0.00}, logged {want:0.00}"));
            }
            if (_darkLogged) Same("dark", ws.Darkness);
            Same("gold", ws.Gold);
            Same("storm", ws.StormDeep);
            Same("rain", ws.EffectiveRain);
        }

        private object Find(Row r)
        {
            var t = Locate(r.item, r.pos);
            if (t == null) return null;
            if (r.kind == Kind.RoofFall)
            {
                LR2RoofPanels.Ensure(t.gameObject.scene);
                var box = t.GetComponent<BoxCollider>();
                bool known = false;
                foreach (var b in LR2RoofPanels.Boxes) known |= b == box;
                if (!known) return null;
                var roof = new Roof { box = box };
                _roofs.Add(roof);
                return roof;
            }
            if (r.kind == Kind.Prop || r.kind == Kind.PropPart)
            {
                var part = t.GetComponent<LR2DumpsterPart>();
                if (part != null && part.owner != null)
                {
                    var root = part.owner.transform;
                    var d = _dumpsters.Find(x => x.live == root.gameObject);
                    if (d == null) _dumpsters.Add(d = new Dumpster { live = root.gameObject });
                    string path = t.name;
                    for (var up = t.parent; up != null && up != root; up = up.parent) path = up.name + "/" + path;
                    return new DumpsterPart { of = d, path = path };
                }
                var prop = t.GetComponent<DestructibleProp>();
                if (prop == null || !prop.enabled) return null;
                var on = new List<Collider>();
                foreach (var c in t.GetComponentsInChildren<Collider>(true)) if (c.enabled) on.Add(c);
                var p = new Prop { prop = prop, blastDamage = prop.blastDamage, colliders = on.ToArray(), place = t.localPosition, turn = t.localRotation };
                _props.Add(p);
                return p;
            }
            if (r.kind == Kind.LampBreak || r.kind == Kind.LampFall)
            {
                var lamp = t.GetComponent<LR2Lamp>();
                if (lamp == null || !lamp.gameObject.activeInHierarchy) return null;
                var l = new Lamp { lamp = lamp };
                _lamps.Add(l);
                return l;
            }
            var wall = t.GetComponent<CellWall>();
            if (wall == null)
            {
                wall = CellWall.Make(t.GetComponent<BoxCollider>(), t.gameObject.scene);
                if (wall == null) return null;
                wall.RebuildAll();
            }
            var w = new Wall { wall = wall };
            _walls.Add(w);
            return w;
        }

        /// <summary>The object a row names: names and numbers in the hierarchy. On a map that was changed since, the numbers can be others:
        /// then it is the one with the same names nearest to the place in the row.</summary>
        private static Transform Locate(string path, Vector3 pos)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var steps = path.Split('/');
            var numbers = new int[steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                int hash = steps[i].LastIndexOf('#');
                if (hash < 0 || !int.TryParse(steps[i].Substring(hash + 1), out numbers[i])) { numbers[i] = -1; continue; }
                steps[i] = steps[i].Substring(0, hash);
            }
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            Transform t = null;
            foreach (var root in roots) if (root.name == steps[0] && root.transform.GetSiblingIndex() == numbers[0]) t = root.transform;
            for (int i = 1; i < steps.Length && t != null; i++)
                t = numbers[i] >= 0 && numbers[i] < t.childCount && t.GetChild(numbers[i]).name == steps[i] ? t.GetChild(numbers[i]) : null;
            if (t != null && Away(t, pos) < 0.8f) return t;

            Transform best = null;
            float nearest = 0.8f;
            void Look(Transform at, int i)
            {
                if (at.name != steps[i]) return;
                if (i == steps.Length - 1)
                {
                    float d = Away(at, pos);
                    if (d < nearest) { nearest = d; best = at; }
                    return;
                }
                for (int c = 0; c < at.childCount; c++) Look(at.GetChild(c), i + 1);
            }
            foreach (var root in roots) Look(root.transform, 0);
            return best;
        }

        private static float Away(Transform t, Vector3 pos)
        {
            float d = Vector3.Distance(t.position, pos);
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer)) d = Mathf.Min(d, Vector3.Distance(r.bounds.ClosestPoint(pos), pos));
            return d;
        }

        // ------------------------------------------------------------------------------------------------ all of it as at one moment

        /// <summary>The world of this time of the log, at once and in silence.</summary>
        public void SetTo(float t)
        {
            if (!Ready) Prepare();
            else ClearLoose();
            _sets++;
            LR2SheetWalls.Clear();
            foreach (var r in _rows)
            {
                if (r.t > t) break;
                if (r.kind == Kind.Sheet) LR2SheetWalls.ReplayAdd(r.extra, r.size);
            }
            foreach (var w in _walls)
            {
                if (w.wall == null) continue;
                int rows = 0;
                while (rows < w.at.Count && w.at[rows] <= t) rows++;
                w.fallAt = w.holeAt = float.MinValue;
                w.stubs = 0;
                w.wall.ReplayClearStubs();
                w.wall.ReplayShow(w.cells, rows, t);
            }
            for (int i = 0; i < _rows.Count && _rows[i].t <= t; i++)
                if (_rows[i].kind == Kind.Collapse) Stubs(i);
            foreach (var p in _props)
            {
                bool there = p.goneAt > t;
                Show(p, there);
                if (there && p.prop != null)
                {
                    ushort mask = 0;
                    foreach (var pm in p.parts) if (pm.t <= t) mask |= pm.mask;
                    p.prop.ReplaySetParts(mask);
                }
            }
            foreach (var d in _dumpsters) Show(d, t);
            if (!TelemetryMatchReplayer.IsHolding) FallAt(t);       // behind a curtain the clock of the fall would run on: put right when it opens
            var tankBurn = _rows.Find(r => r.kind == Kind.GreatTankBurn);
            var tankBlast = _rows.Find(r => r.kind == Kind.GreatTankBlast);
            bool bBurned = tankBurn != null && tankBurn.t <= t;
            bool bBlasted = tankBlast != null && tankBlast.t <= t;
            LR2GreatTank.ReplaySet(
                bBurned, bBurned ? Whole(tankBurn.extra, "seed") : 0, bBurned ? tankBurn.size : 7f, bBurned ? t - tankBurn.t : 0f,
                bBlasted, bBlasted ? Whole(tankBlast.extra, "seed") : 0, bBlasted ? t - tankBlast.t : 0f);
            ShowLamps(t);
            foreach (var roof in _roofs) LR2RoofPanels.Set(roof.box, roof.At(t), true, null);
            if (_weather) WeatherAt(t);
            _cursor = 0;
            while (_cursor < _rows.Count && _rows[_cursor].t <= t) _cursor++;
            _rep.ForEachSoldier((_, s) => { LR2.FX.LR2Dismember.Restore(s); LR2.FX.LR2Dismember.ClearWounds(s); });
            _rep.Restain(t);
            LR2Execution.CancelAll();
            var lastDismember = new Dictionary<int, Row>();
            for (int i = 0; i < _cursor; i++)
                if (_rows[i].kind == Kind.Dismember && _rows[i].target > 0)
                    lastDismember[_rows[i].target] = _rows[i];
            foreach (var kv in lastDismember)
            {
                var r = kv.Value;
                if (t - r.t > LR2.FX.LR2Dismember.PieceMaxLifetime) continue;
                var victim = _rep.SoldierById(kv.Key);
                if (victim == null || !victim.IsDead) continue;
                ApplyDismemberRow(victim, r, silent: true);
            }
            DustBefore(t);
            Clock(t);
        }

        /// <summary>What broke in the last minute before this time still hangs in the air (LR2DustSim).</summary>
        private void DustBefore(float t)
        {
            for (int i = _cursor - 1; i >= 0 && _rows[i].t > t - 60f; i--)
            {
                var r = _rows[i];
                if (r.kind == Kind.Blast) LR2DustSim.PastBlast(r.pos, t - r.t);
                else if (r.kind == Kind.Collapse && r.thing is Wall w && w.wall != null)
                {
                    Transform at = w.wall.transform;
                    LR2DustSim.PastWall((int)w.wall.DustKind, r.pos, at.lossyScale.x < at.lossyScale.z ? at.right : at.forward, r.size, t - r.t);
                }
            }
        }

        /// <summary>The large thing of the map as it was at this time.</summary>
        internal void FallAt(float t)
        {
            var big = _rows.Find(r => r.kind == Kind.BigFall);
            if (big != null && big.t > t) big = null;
            LR2Levolution.ReplaySet(big?.extra, big != null ? t - big.t : 0f);
            List<(int, int, float)> city = null;
            foreach (var r in _rows)
                if (r.kind == Kind.CityEvent && r.t <= t && City.LR2CityEvents.Read(r.extra, out int id, out int seed)) (city ??= new List<(int, int, float)>()).Add((id, seed, t - r.t));
            City.LR2CityEvents.ReplaySet(city);
        }

        /// <summary>What the time before the jump left lying about or in the air.</summary>
        private void ClearLoose()
        {
            foreach (var f in _flying) if (f.grenade != null) UnityEngine.Object.Destroy(f.grenade.gameObject);
            _flying.Clear();
            LR2WallDust.Clear();
            LR2FloorBrass.Clear();
            LR2PropParts.ClearLoose();
            LR2GreatBlast.ClearAll();
            LR2BlastDanger.Clear();
            LR2.FX.LR2Dismember.ClearAllLoose();
            LR2Execution.CancelAll();
            foreach (var body in UnityEngine.Object.FindObjectsByType<Rigidbody>())
            {
                string n = body.name;
                if (n.StartsWith("B329 ", StringComparison.Ordinal) || n.StartsWith("Crushed ", StringComparison.Ordinal)) UnityEngine.Object.Destroy(body.gameObject);
                else if (n == "DebrisChunk") body.gameObject.SetActive(false);      // pooled, used again
            }
        }

        private static void Show(Prop p, bool there)
        {
            if (p.prop == null || p.prop.gameObject.activeSelf == there) return;
            var go = p.prop.gameObject;
            if (!there) { go.SetActive(false); return; }
            if (p.shattered)
            {
                p.shattered = false;
                foreach (var c in p.colliders) if (c != null) c.enabled = true;
                go.transform.localPosition = p.place;
                go.transform.localRotation = p.turn;
                // hit points come with a new part; it wakes with the object, after its values are set
                var old = p.prop;
                old.RestoreWholeForReplay();
                p.prop = go.AddComponent<DestructibleProp>();
                p.prop.maxHealth = old.maxHealth;
                p.prop.surface = old.surface;
                p.prop.explosive = old.explosive;
                p.prop.blastRadius = old.blastRadius;
                p.prop.blastDamage = p.blastDamage;
                p.prop.explosionPrefab = old.explosionPrefab;
                p.prop.CopyKind(old);
                UnityEngine.Object.Destroy(old);
            }
            go.SetActive(true);
        }

        private static Transform Part(Dumpster d, string path) => d.live != null ? d.live.transform.Find(path) : null;

        private static GameObject Copy(GameObject live)
        {
            if (live == null) return null;
            live.SetActive(false);        // the copy sleeps until it is needed
            var copy = UnityEngine.Object.Instantiate(live, live.transform.parent);
            copy.name = live.name;
            live.SetActive(true);
            return copy;
        }

        private static void Show(Dumpster d, float t)
        {
            bool back = false;
            foreach (var part in d.goneAt)
            {
                var p = Part(d, part.Key);
                back |= part.Value > t && (p == null || !p.gameObject.activeSelf);
            }
            if (back && d.spare != null)
            {
                foreach (var part in d.loose) if (part != null) UnityEngine.Object.Destroy(part);
                d.loose.Clear();
                if (d.live != null) UnityEngine.Object.Destroy(d.live);
                d.live = d.spare;
                d.spare = Copy(d.live);     // leaves the live one switched on
            }
            d.fellAt = float.MinValue;
            foreach (var part in d.goneAt)
            {
                if (part.Value > t) continue;
                var p = Part(d, part.Key);
                if (p != null) p.gameObject.SetActive(false);
            }
        }

        private void ShowLamps(float t)
        {
            foreach (var l in _lamps)
            {
                if (l.lamp == null) continue;
                bool down = l.fallAt <= t, broken = down || l.breakAt <= t;
                bool isDown = l.lamp.Fallen || !l.lamp.gameObject.activeSelf;
                if (l.lamp.Broken == broken && isDown == down) continue;
                l.lamp.gameObject.SetActive(true);
                l.lamp.Restore();
                if (!broken) continue;
                l.lamp.ShowBroken(down);
                l.lamp.enabled = true;
                if (!down) continue;
                l.lamp.gameObject.SetActive(false);     // where it lay is not in the log
            }
            // a drum that went off in the replay reaches lamps too
            foreach (var lamp in LR2Lamp.Lamps.ToArray())
                if (lamp != null && lamp.Broken && !_lamps.Exists(l => l.lamp == lamp)) lamp.Restore();
        }

        // ------------------------------------------------------------------------------------------------ in its time

        public void Advance(float t)
        {
            while (_cursor < _rows.Count && _rows[_cursor].t <= t)
            {
                Play(_cursor);
                _cursor++;
            }
            foreach (var w in _walls) if (w.wall != null && w.wall.ReplayFalling) w.wall.ReplayStep();
            foreach (var w in _walls)
                if (w.wall != null && w.stubs > 0 && !w.wall.ReplayFalling && t - w.fallAt > 0.2f) { Stubs(w.stubs - 1); w.stubs = 0; }
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                var f = _flying[i];
                if (f.grenade == null) { _flying.RemoveAt(i); continue; }
                // it goes off when and where the log says, not by its own fuse
                if (f.grenade.enabled && f.grenade.FuseRemaining < 0.2f) f.grenade.enabled = false;
                if (t - f.t < 5f) continue;
                UnityEngine.Object.Destroy(f.grenade.gameObject);
                _flying.RemoveAt(i);
            }
            if (_weather) PinLight(t);
            Clock(t);
        }

        private void Play(int index)
        {
            var r = _rows[index];
            switch (r.kind)
            {
                case Kind.Sheet:
                    LR2SheetWalls.ReplayAdd(r.extra, r.size);
                    break;

                case Kind.Hole:
                    if (r.thing is Wall holed && holed.wall != null)
                    {
                        Vector2 c = holed.wall.ReplayPlane(r.pos);
                        holed.hole = new Vector3(c.x, c.y, r.size);
                        holed.holeAt = r.t;
                    }
                    break;

                case Kind.Collapse:
                    if (r.thing is Wall falling && falling.wall != null)
                    {
                        falling.fall = new Vector4(Number(r.extra, "u0"), Number(r.extra, "v0"), Number(r.extra, "u1"), Number(r.extra, "v1"));
                        falling.fallAt = r.t;
                        falling.stubs = index + 1;
                        falling.wall.ReplayCrumble(r.pos, r.size);
                    }
                    break;

                case Kind.Cells:
                    if (r.thing is Wall w && w.wall != null)
                    {
                        bool blast = BlastNear(index, r.pos, 4.5f, out Vector3 from);
                        w.wall.ReplayBreak(r.cells, blast ? r.pos - from : _rep.ShotWay(r.t, r.pos), blast,
                            r.t - w.fallAt < 1f ? w.fall : Vector4.zero, r.t - w.holeAt < 0.12f ? w.hole : Vector3.zero);
                    }
                    break;

                case Kind.PropPart:
                {
                    if (!(r.thing is Prop pp) || pp.prop == null || !pp.prop.gameObject.activeSelf) break;
                    ushort mask = Hex16(r.extra, "mask");
                    uint seed = Hex32(r.extra, "seed");
                    bool blast = TelemetryMatchReplayer.ExtraField(r.extra, "by") == "blast";
                    Vector3 way = blast && BlastNear(index, r.pos, 9f, out Vector3 from) ? r.pos - from : _rep.ShotWay(r.t, r.pos);
                    pp.prop.ReplayPartBreak(mask, blast, way.normalized, seed);
                    break;
                }

                case Kind.Prop:
                {
                    string by = TelemetryMatchReplayer.ExtraField(r.extra, "by");
                    bool blast = by == "blast";
                    Vector3 way = blast && BlastNear(index, r.pos, 9f, out Vector3 from) ? r.pos - from : _rep.ShotWay(r.t, r.pos);
                    var info = new DamageInfo
                    {
                        amount = 1e6f, type = blast ? DamageType.Explosion : DamageType.Bullet, zone = HitZone.Generic, weaponName = "replay",
                        point = r.pos, direction = way.normalized, normal = -way.normalized
                    };
                    if (r.thing is Prop p && p.prop != null && p.prop.gameObject.activeSelf)
                    {
                        p.shattered = true;
                        p.prop.blastDamage = 0f;       // a drum: what its blast broke has rows of its own
                        p.prop.ApplyDamage(ref info);
                    }
                    else if (r.thing is DumpsterPart d)
                    {
                        var part = Part(d.of, d.path);
                        if (part == null || !part.TryGetComponent(out LR2DumpsterPart torn) || torn.Detached) break;
                        torn.Detach(info, by == "collapse");
                        d.of.loose.Add(part.gameObject);
                        if (by == "collapse" && r.t - d.of.fellAt > 1f)
                        {
                            d.of.fellAt = r.t;
                            LR2BreakSounds.Play(SurfaceType.Metal, r.pos, new Vector3(2.4f, 1.9f, 4f), true);
                        }
                    }
                    break;
                }

                case Kind.LampBreak:
                case Kind.LampFall:
                    if (r.thing is Lamp l && l.lamp != null && l.lamp.gameObject.activeInHierarchy) Hit(l.lamp, r, index);
                    break;

                case Kind.Weather:
                    if (_weather) Change(r);
                    break;

                case Kind.Strike:
                    if (WeatherSystem.StrikesFromLog && WeatherSystem.Instance != null) WeatherSystem.Instance.StrikeFromLog(r.pos);
                    break;

                case Kind.BigFall:
                    LR2Levolution.ReplayFall(r.extra);
                    break;

                case Kind.CityEvent:
                    if (City.LR2CityEvents.Read(r.extra, out int event_, out int seeded)) City.LR2CityEvents.ReplayBegin(event_, seeded);
                    break;

                case Kind.GreatTankBurn:
                    LR2GreatTank.ReplayBurn(Whole(r.extra, "seed"), r.size > 0f ? r.size : 7f);
                    break;

                case Kind.GreatTankBlast:
                    LR2GreatTank.ReplayDetonate(Whole(r.extra, "seed"));
                    break;

                case Kind.Dismember:
                {
                    var victim = _rep.SoldierById(r.target);
                    if (victim != null) ApplyDismemberRow(victim, r, silent: false);
                    break;
                }

                case Kind.Execution:
                {
                    var attacker = _rep.SoldierById(r.actor);
                    var victim = _rep.SoldierById(r.target);
                    if (attacker != null && victim != null)
                        LR2Execution.PlayReplay(attacker, victim, (byte)Whole(r.extra, "id"), Hex32(r.extra, "seed"), r.pos, r.size);
                    break;
                }

                case Kind.RoofFall:
                    if (r.thing is Roof fallen) LR2RoofPanels.Set(fallen.box, LR2RoofPanels.GoneOf(fallen.box) | Mask(r.extra), false, null);
                    break;

                case Kind.Blast:
                    if (!Grenades) break;
                    int own = _flying.FindIndex(f => f.actor == r.actor);
                    if (own >= 0)
                    {
                        if (_flying[own].grenade != null) UnityEngine.Object.Destroy(_flying[own].grenade.gameObject);
                        _flying.RemoveAt(own);
                    }
                    LR2Grenade.ReplayBlast(r.pos);
                    break;
            }
        }

        private static void ApplyDismemberRow(SoldierController victim, Row r, bool silent)
        {
            ushort mask = Hex16(r.extra, "mask");
            uint seed = Hex32(r.extra, "seed");
            var type = (DamageType)Whole(r.extra, "type");
            Vector3 dir = new Vector3(Number(r.extra, "dx"), Number(r.extra, "dy"), Number(r.extra, "dz"));
            LR2.FX.LR2Dismember.ApplyReplay(victim, mask, seed, r.pos, dir, r.size, type, r.item, silent);
        }

        private void Hit(LR2Lamp lamp, Row r, int index)
        {
            string by = TelemetryMatchReplayer.ExtraField(r.extra, "by");
            bool fall = r.kind == Kind.LampFall;
            if (fall ? lamp.Fallen : lamp.Broken) return;      // the noise of a drum was there first
            if (fall && by == "wall") { lamp.LoseHold(); return; }
            Vector3 way = by == "blast" && BlastNear(index, r.pos, 9f, out Vector3 from) ? r.pos - from : _rep.ShotWay(r.t, r.pos);
            var info = new DamageInfo { amount = 1f, type = DamageType.Bullet, zone = HitZone.Generic, weaponName = "replay", point = r.pos, direction = way.normalized };
            if (!lamp.Broken) lamp.ApplyDamage(ref info);       // the first hit takes the glass, the next one the fixture
            if (!fall || lamp.Fallen) return;
            if (by == "blast") { info.type = DamageType.Explosion; info.amount = 30f; }
            lamp.ApplyDamage(ref info);
        }

        /// <summary>The blast behind a row: of the same moment and near it. In the file it stands after the holes and props it made.</summary>
        private bool BlastNear(int index, Vector3 pos, float reach, out Vector3 at)
        {
            at = default;
            float t = _rows[index].t, best = reach * reach;
            bool Is(Row r)
            {
                if (r.kind != Kind.Blast && r.kind != Kind.Explosion) return false;
                float d = (r.pos - pos).sqrMagnitude;
                if (d >= best) return false;
                best = d;
                return true;
            }
            bool any = false;
            for (int i = index; i >= 0 && _rows[i].t > t - 0.12f; i--) if (Is(_rows[i])) { at = _rows[i].pos; any = true; }
            for (int i = index + 1; i < _rows.Count && _rows[i].t < t + 0.02f; i++) if (Is(_rows[i])) { at = _rows[i].pos; any = true; }
            return any;
        }

        /// <summary>The grenade leaves the hand as logged: same place, same speed.</summary>
        public void Throw(int actor, SoldierController by, Vector3 from, Vector3 velocity, float t)
        {
            var g = by.NetThrowGrenade(from, velocity);
            if (g == null) return;
            _flying.Add(new Flying { actor = actor, grenade = g, t = t });
            var sounds = LR2CommonSounds.Instance;
            if (sounds != null) LR2Audio.PlayAt(sounds.mantle, from, 0.72f, 0f, false, 1.3f);
        }

        // ------------------------------------------------------------------------------------------------ weather, light and clock

        /// <summary>The match clock drives the dark of the storm and the gold at the end.</summary>
        private void PinLight(float t)
        {
            // Older logs do not hold the light. Pinned, the sky would change its weather in a tenth of a second, so there it is left to
            // the clock of the replay, which the viewer sets to that of the match.
            if (!_lightLogged) return;
            float cell = WeatherSystem.StormCell;
            if (_bigFall != null) LR2LevoStrike.Replay(t - _bigFall.t, _came, _bigSeed);
            bool same = Mathf.Abs(cell - WeatherSystem.StormCell) < 0.0005f;
            if (_rain.Count > 0) WeatherSystem.s_rainAt = RainAt(t);
            float p = _darkLogged ? Mathf.Clamp01(t / _limit) : 0f;      // a scripted match had no arc: the light of its start
            if (Mathf.Abs(p - _pinned) < 0.0005f && same) return;
            _pinned = p;
            WeatherSystem.s_darkAt = p;
        }

        /// <summary>The rain of this moment as logged. The start of a match and every strike bring 38 s of heavy rain; until 12-22 a clip that
        /// began inside such a shower was dry where the match had the most rain (246 to 282 s into a match with a storm).</summary>
        private float RainAt(float t)
        {
            while (_rainRow + 1 < _rain.Count && _rain[_rainRow + 1].x <= t) _rainRow++;
            while (_rainRow > 0 && _rain[_rainRow].x > t) _rainRow--;
            Vector2 a = _rain[_rainRow], b = _rain[Mathf.Min(_rainRow + 1, _rain.Count - 1)];
            return Mathf.Lerp(a.y, b.y, Mathf.InverseLerp(a.x, b.x, t));
        }

        private static int Preset(WeatherSystem ws, string name) => string.IsNullOrEmpty(name) ? -1 : Array.FindIndex(ws.presets, p => p.name == name);

        private void WeatherAt(float t)
        {
            PinLight(t);
            var ws = WeatherSystem.Instance;
            if (ws == null) return;
            Row now = null;
            float wet = 0f, runs = 0f, rain = 0f, at = 0f;
            Vector3 fires = Vector3.zero;      // what the rain has done to the fires
            foreach (var r in _rows)
            {
                if (r.t > t) break;
                if (r.kind == Kind.Weather) now = r;
                if (r.kind != Kind.Air) continue;
                wet = Wet(wet, rain, r.t - at);
                runs = LR2RunOff.After(runs, rain, r.t - at);
                fires = LR2.FX.LR2FireKit.After(fires, rain, r.t - at);
                at = r.t;
                rain = Number(r.extra, "rain");
            }
            wet = Wet(wet, rain, t - at);
            runs = LR2RunOff.After(runs, rain, t - at);
            if (_rain.Count > 0) LR2.FX.LR2FireKit.SoakFrom(LR2.FX.LR2FireKit.After(fires, rain, t - at));
            int to = now != null ? Preset(ws, now.item) : -1;
            if (to < 0) return;           // a log without weather
            float took = Number(now.extra, "blend_s"), done = took > 0f ? Mathf.Clamp01((t - now.t) / took) : 1f;
            int from = Preset(ws, TelemetryMatchReplayer.ExtraField(now.extra, "from"));
            if (from < 0) done = 1f;
            ws.ForceWeatherNow(ws.presets[done < 1f ? from : to].kind);       // from here on only the log changes it
            if (done < 1f)
            {
                ws.SetWeather(to, took);
                ws._blend = done;
            }
            float storm = Mathf.SmoothStep(0f, 1f, done);
            storm = (ws.presets[to].kind == WeatherKind.Thunderstorm ? storm : 0f) + (from >= 0 && ws.presets[from].kind == WeatherKind.Thunderstorm ? 1f - storm : 0f);
            ws._stormDeep = storm;
            ws.EndThunderRain();     // the shower that this map began with: the rain is that of the log (RainAt)
            ws.Wetness = wet;        // on the ground and the walls from the next frame on
            LR2RunOff.Begin(runs);
        }

        /// <summary>How wet the ground is after some seconds of this rain (the rule of WeatherSystem).</summary>
        private static float Wet(float wet, float rain, float seconds) =>
            rain > 0.08f ? Mathf.MoveTowards(wet, Mathf.Clamp01(0.35f + 0.70f * rain), (0.042f + 0.040f * rain) * seconds)
                         : Mathf.MoveTowards(wet, 0f, 0.0045f * seconds);

        private static void Change(Row r)
        {
            var ws = WeatherSystem.Instance;
            int to = ws != null ? Preset(ws, r.item) : -1;
            if (to < 0) return;
            float took = Number(r.extra, "blend_s");
            if (took > 0f) ws.SetWeather(to, took);
            else ws.ForceWeatherNow(ws.presets[to].kind);
        }

        /// <summary>The viewer shows the clock of the match. A blind clip keeps its own: matches of different lengths would tell apart.</summary>
        private void Clock(float t)
        {
            var mm = _clock ? MatchManager.Instance : null;
            if (mm == null || mm.Settings == null || mm.State != MatchState.Playing) return;
            mm.Settings.timeLimitSeconds = _limit;
            mm.NetApplyState(MatchState.Playing, 0f, Mathf.Max(1.5f, _limit - t), t, false);       // never 0, that would end it
        }

        public void End()
        {
            // a network match that began meanwhile has set it for itself already
            if (Grenades && LR2.Net.NetGame.Instance == null) SoldierController.NetGrenadesFromServer = false;
            WeatherSystem.s_darkAt = WeatherSystem.s_rainAt = null;
            WeatherSystem.StormCell = WeatherSystem.Gust = 0f;
            LR2RunOff.Begin(0f);
            WeatherSystem.StrikesFromLog = false;
        }
    }
}
