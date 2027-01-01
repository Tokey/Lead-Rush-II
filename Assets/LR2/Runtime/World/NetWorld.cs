using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B329, network walls: what breaks in a network match breaks on every PC, and the server alone says what does. Before this walls
    /// did not break in a network match at all, and props, drums, dumpster parts and lamps broke on each PC by its own count of the
    /// hits, so a crate could stand on one PC and be gone on another.
    /// <list type="bullet">
    /// <item>The server spends the hits and the blasts, lets walls fall and writes down what left: the cells of a wall as runs, a
    /// broken thing by its number. All of one frame goes out as one message with a number (NetGame.World).</item>
    /// <item>A client takes away what the server names and nothing else, with the dust, the sound and the pieces of a single player match and
    /// in the same way over several frames, so a wall that falls costs no more there. Rows of the match log come from the same places.</item>
    /// <item>Whoever joins or comes back gets the map as it stands, in silence, before his soldier.</item>
    /// </list>
    /// Everything that can break has a number that follows from its place in the scene and is the same on every PC. What the scene did
    /// not hold at the start of the match has none and does not break.
    /// </summary>
    public static class NetWorld
    {
        public enum Part : byte { Off, Decides, Shows }

        /// <summary>What this PC does in the match that runs: nothing, the server's half, or a client's.</summary>
        public static Part Now { get; private set; }
        public static bool On => Now != Part.Off;
        public static bool Decides => Now == Part.Decides;
        public static bool Shows => Now == Part.Shows;

        /// <summary>
        /// What this PC asks for as a server; it goes to every player with the start of the match and counts for all of them. On in live
        /// play, which is a person's game or a server program that waits for its players. Scripted runs keep the map they had:
        /// <c>-lr2NetWalls</c> turns it on there, <c>-lr2NoNetWalls</c> off everywhere.
        /// </summary>
        public static bool Wanted
        {
            get
            {
                if (LR2RunFlags.HasFlag("-lr2NoNetWalls") || LR2RunFlags.HasFlag("-lr2NoBreach") || LR2RunFlags.HasFlag("-lr2NoShotHoles")) return false;
                if (LR2RunFlags.HasFlag("-lr2NetWalls")) return true;
                if (LR2RunFlags.HasFlag("-lr2NetTest") || LR2RunFlags.HasFlag("-lr2NetAuto")) return false;
                return !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Server");
            }
        }

        // ------------------------------------------------------------------------------------------------ what can break

        private enum Kind : byte { Wall = 1, Prop, DumpsterPart, Lamp, Roof }

        private sealed class Thing
        {
            public uint id;
            public Kind kind;
            public Component on;         // the wall's box, the prop, the part, the lamp
            public CellWall wall;        // once it has holes
            public Thing whole;          // a wall: the prop or dumpster part it is a side of
            public byte gone;            // Broke | Fell
            public ulong panels;         // a large roof: the panels gone
            public ushort parts;         // B439: modular prop part mask
        }

        private const byte Broke = 1, Fell = 2;

        private static readonly List<Thing> s_all = new List<Thing>();
        private static readonly Dictionary<uint, Thing> s_byId = new Dictionary<uint, Thing>();
        private static readonly Dictionary<Component, Thing> s_of = new Dictionary<Component, Thing>();
        private static uint s_sum;
        private static int s_goneCount;
        private static uint s_goneSum;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Set(Part.Off); s_logChecks = null; }

        /// <summary>The map of this match has its large thing (<see cref="LR2Levolution"/>). The server says so with the start of the match.</summary>
        public static bool BigThings { get; private set; }

        /// <summary>Before the map of a match loads, and Off when the match is over.</summary>
        internal static void Set(Part part, bool bigThings = false) { Now = part; BigThings = bigThings && part != Part.Off; Clear(); }

        private static void Clear()
        {
            s_all.Clear(); s_byId.Clear(); s_of.Clear();
            s_sum = 0; s_goneCount = 0; s_goneSum = 0;
            s_out.Reset(); s_broken.Reset(); s_in.Reset(); s_kept.Reset();
            s_changed.Clear(); s_rows.Clear(); s_roofs.Clear();
            s_check = 0; s_message = 0; s_sinceCheck = false; s_rowsWait = false; s_missing = 0;
            FellAt = -100f; StateAt = -1f;
            Applied = 0; ChecksGood = ChecksBad = ChecksLeftOut = 0; StateMs = 0f; WorstMs = 0f;
            s_fall = default; s_comes = false; s_boltAt = -1.0; s_city.Clear();
            s_tankBurned = s_tankBlasted = false; s_tankBurnSeed = s_tankBlastSeed = 0; s_tankWarn = 7f;
            s_tankBurnBy = s_tankBlastBy = 0; s_tankBurnAt = s_tankBlastAt = -1.0;
        }

        /// <summary>The match scene stands: everything in it that can break gets its number. The scene before it went on for a moment while this
        /// one loaded, and what broke there must not come over: its walls have the same numbers when the map is the same.</summary>
        internal static void Number(Scene scene)
        {
            Clear();
            if (!On) return;
            LR2ExtraBarrels.Ensure(scene);
            LR2GreatTank.Ensure(scene);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var names = new Dictionary<Transform, uint>();
            var same = new Dictionary<uint, int>();
            var roots = scene.GetRootGameObjects();
            foreach (var root in roots) Name(root.transform, 2166136261u, names, same);
            foreach (var root in roots)
            {
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (!CellWall.IsWallShape(box.transform, box, out _) || box.GetComponent<MeshRenderer>() == null) continue;
                    var t = Add(box, Kind.Wall, names, same);
                    // the outer walls got their breaches while the map loaded
                    if (box.TryGetComponent(out CellWall made)) { t.wall = made; made.NetName(t.id); }
                }
                foreach (var p in root.GetComponentsInChildren<DestructibleProp>(true)) Add(p, Kind.Prop, names, same);
                foreach (var p in root.GetComponentsInChildren<LR2DumpsterPart>(true)) Add(p, Kind.DumpsterPart, names, same);
                foreach (var l in root.GetComponentsInChildren<LR2Lamp>(true)) Add(l, Kind.Lamp, names, same);
            }
            LR2RoofPanels.Ensure(scene);
            foreach (var box in LR2RoofPanels.Boxes) Add(box, Kind.Roof, names, same);
            // a concrete block is a prop and a wall in one
            foreach (var t in s_all)
            {
                if (t.kind != Kind.Wall) continue;
                Component of = t.on.GetComponentInParent<DestructibleProp>(true);
                if (of == null) of = t.on.GetComponentInParent<LR2DumpsterPart>(true);
                if (of != null) s_of.TryGetValue(of, out t.whole);
            }
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 net walls: {(Decides ? "the server decides" : "the server's word counts")}, {s_all.Count} things of this map can break, list {s_sum:x8}, {clock.Elapsed.TotalMilliseconds:0.0} ms"));
        }

        /// <summary>A number for the place of a transform: the names from the root down, each with its count among siblings of that name, so
        /// something else added beside it changes nothing.</summary>
        private static uint Name(Transform t, uint above, Dictionary<Transform, uint> names, Dictionary<uint, int> same)
        {
            uint h = above;
            unchecked { foreach (char c in t.name) h = (h ^ c) * 16777619u; }
            h = Mix(h, 1u);
            same.TryGetValue(h, out int before);
            same[h] = before + 1;
            return names[t] = Mix(h, (uint)before + 2u);
        }

        private static uint PlaceOf(Transform t, Dictionary<Transform, uint> names, Dictionary<uint, int> same)
        {
            if (names.TryGetValue(t, out uint known)) return known;
            var parent = t.parent;
            if (parent == null) return Name(t, 2166136261u, names, same);
            uint above = PlaceOf(parent, names, same);
            for (int i = 0; i < parent.childCount; i++) Name(parent.GetChild(i), above, names, same);
            return names[t];
        }

        private static Thing Add(Component on, Kind kind, Dictionary<Transform, uint> names, Dictionary<uint, int> same)
        {
            uint id = Mix(PlaceOf(on.transform, names, same), (uint)kind);
            while (id == 0 || s_byId.ContainsKey(id)) id++;
            var t = new Thing { id = id, kind = kind, on = on };
            s_all.Add(t);
            s_byId[id] = t;
            s_of[on] = t;
            unchecked { s_sum += Mix(id, 77u); }
            return t;
        }

        internal static uint Mix(uint a, uint b)
        {
            unchecked
            {
                uint h = a ^ (b * 0x9E3779B9u);
                h ^= h >> 16; h *= 0x85EBCA6Bu;
                h ^= h >> 13; h *= 0xC2B2AE35u;
                return h ^ (h >> 16);
            }
        }

        /// <summary>A wall that went with its prop. A grenade opens a block and breaks it in the same frame, so its holes are said behind its
        /// end: they count on no PC any more, and nothing waits for them.</summary>
        private static bool WentWithProp(Thing t) => t.whole != null && t.whole.gone != 0;

        /// <summary>A wall that no other PC can name stays whole.</summary>
        internal static bool Names(BoxCollider box) => s_of.ContainsKey(box);

        /// <summary>A wall got its grid of cells.</summary>
        internal static void Made(CellWall wall, BoxCollider box)
        {
            if (!s_of.TryGetValue(box, out var t)) return;
            t.wall = wall;
            wall.NetName(t.id);
        }

        /// <summary>This thing does not break by the hits that are counted here: on a client the server says when, and what has no number
        /// breaks on no PC, because the others could not be told.</summary>
        internal static bool Holds(Component thing) => Shows || Decides && !s_of.ContainsKey(thing);

        private static Combatant Soldier(byte id)
        {
            var g = NetGame.Instance;
            return id != 0 && g != null ? g.Find(id)?.c : null;
        }

        private static byte NumberOf(Combatant c) => c != null ? (byte)c.NetId : (byte)0;

        // ------------------------------------------------------------------------------------------------ the server writes down

        internal const byte Cells = 1, FallSoon = 2, Fall = 3, PropGone = 4, PartGone = 5, LampGone = 6, WallAs = 7, Map = 8, Check = 9;
        private const byte LevoComes = 11, LevoStops = 12, LevoBolt = 13, BigFall = 14, RoofGone = 15, PropPart = 19, CityGoes = 20;
        /// <summary>B424: a hole in a tin or plank wall.</summary>
        internal const byte Sheet = 16;
        private const byte GreatTankBurn = 17, GreatTankBlast = 18, DomeStep = 21;
        /// <summary>Only in the list of a client: here the entries of the next message begin; its number stands in for the id.</summary>
        private const byte Message = 10;

        private static readonly NetWriter s_one = new NetWriter(1024), s_out = new NetWriter(4096), s_broken = new NetWriter(512), s_state = new NetWriter(4096);
        private static readonly List<CellWall> s_changed = new List<CellWall>();
        private static uint s_check;
        private static bool s_sinceCheck;
        /// <summary>When a wall last came down here (unscaled time).</summary>
        internal static float FellAt { get; private set; } = -100f;

        /// <summary>An entry begins: one thing that left. <see cref="End"/> puts it behind the others of this frame, its length first.</summary>
        internal static NetWriter Begin(byte kind, uint id)
        {
            s_one.Reset();
            s_one.Byte(kind);
            s_one.U32(id);
            return s_one;
        }

        internal static void End() => PutTo(s_out);
        /// <summary>Said now, and kept for whoever joins later.</summary>
        internal static void EndKept() { PutTo(s_out); PutTo(s_broken); }

        private static void PutTo(NetWriter w)
        {
            w.Var((uint)s_one.Length);
            w.Bytes(s_one.Data, 0, s_one.Length);
        }

        internal static void Changed(CellWall wall) { s_changed.Add(wall); s_sinceCheck = true; }
        internal static void CameDown() => FellAt = Time.unscaledTime;
        internal static byte Actor(Combatant c) => NumberOf(c);

        /// <summary>True once for each thing that a thing can lose.</summary>
        private static bool Lose(Thing t, byte what)
        {
            if ((t.gone & what) != 0) return false;
            t.gone |= what;
            s_goneCount++;
            unchecked { s_goneSum += Mix(t.id, what); }
            s_sinceCheck = true;
            return true;
        }

        private static NetWriter BeginThing(Component on, byte kind, byte what)
        {
            if (!Decides || !s_of.TryGetValue(on, out var t) || !Lose(t, what)) return null;
            return Begin(kind, t.id);
        }

        /// <summary>For whoever joins later the entry is kept as well.</summary>
        private static void EndThing() { PutTo(s_out); PutTo(s_broken); }

        private static void Way(NetWriter w, Vector3 dir)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.down;
            w.Unit8(dir.x); w.Unit8(dir.y); w.Unit8(dir.z);
        }

        internal static void Broken(DestructibleProp prop, in DamageInfo info)
        {
            var w = BeginThing(prop, PropGone, Broke);
            if (w == null) return;
            w.Byte(info.type == DamageType.Explosion ? (byte)1 : (byte)0);
            w.Byte(NumberOf(info.attacker));
            Way(w, info.direction);
            EndThing();
        }

        /// <summary>B439: server records newly broken/changed modular prop parts with their deterministic seed.</summary>
        internal static void PropPartBroken(DestructibleProp prop, ushort fresh, in DamageInfo info, uint seed)
        {
            if (!Decides || fresh == 0 || !s_of.TryGetValue(prop, out var t)) return;
            ushort newBits = (ushort)(fresh & ~t.parts);
            if (newBits == 0) return;
            CountParts(t, newBits);
            var w = Begin(PropPart, t.id);
            w.U16(newBits);
            w.Byte(info.type == DamageType.Explosion ? (byte)1 : (byte)0);
            w.Byte(NumberOf(info.attacker));
            Way(w, info.direction);
            w.U32(seed);
            EndThing();
        }

        private static void CountParts(Thing t, ushort fresh)
        {
            t.parts |= fresh;
            s_goneCount++;
            unchecked { s_goneSum += Mix(t.id, (uint)fresh | 0x43900000u); }
            s_sinceCheck = true;
        }

        internal static void Broken(LR2DumpsterPart part, in DamageInfo info, bool collapse)
        {
            var w = BeginThing(part, PartGone, Broke);
            if (w == null) return;
            w.Byte((byte)((info.type == DamageType.Explosion ? 1 : 0) | (collapse ? 2 : 0)));
            w.Byte(NumberOf(info.attacker));
            Way(w, info.direction);
            EndThing();
        }

        /// <summary>Server: panels of a large roof let go; only the new ones are said.</summary>
        internal static void RoofFell(BoxCollider roof, ulong fresh, Combatant by)
        {
            if (!Decides || !s_of.TryGetValue(roof, out var t) || (fresh &= ~t.panels) == 0) return;
            CountPanels(t, fresh);
            var w = Begin(RoofGone, t.id);
            w.Byte(0);
            w.Byte(NumberOf(by));
            w.U32((uint)fresh);
            w.U32((uint)(fresh >> 32));
            EndThing();
        }

        /// <summary>Counted like a broken thing, once for each panel, so a PC that gets the map again does not count it twice.</summary>
        private static void CountPanels(Thing t, ulong fresh)
        {
            t.panels |= fresh;
            s_goneCount++;
            unchecked { s_goneSum += Mix(t.id, Mix((uint)fresh, (uint)(fresh >> 32))); }
            s_sinceCheck = true;
        }

        private static readonly string[] LampBy = { "by=bullet", "by=blast", "by=wall" };

        /// <summary>The glass of a lamp broke, or its fixture fell with this speed.</summary>
        internal static void Broken(LR2Lamp lamp, bool fell, Vector3 dir, float speed, string by, Combatant actor)
        {
            var w = BeginThing(lamp, LampGone, fell ? Fell : Broke);
            if (w == null) return;
            w.Byte((byte)(Mathf.Max(0, System.Array.IndexOf(LampBy, by)) | (fell ? 4 : 0)));
            w.Byte(NumberOf(actor));
            Way(w, dir);
            w.Byte((byte)Mathf.Clamp(Mathf.RoundToInt(speed * 20f), 0, 255));
            EndThing();
        }

        // ------------------------------------------------------------------------------------------------ the large thing of the map

        // The server decides when the storm comes, when the lightning hits and when and how the thing falls (LR2LevoStrike, LR2BigThing).
        // Each entry has the moment on the server's clock and how long ago that was when it was written; a client takes the longer of the
        // two, so it is at the same place of the fall as the server, also after a wait in its queue, and also before its clock runs.

        private struct FallSaid { public bool done; public byte way, flags, by; public int seed; public double at; }
        private static FallSaid s_fall;
        private static bool s_comes;
        private static int s_comeSeed;
        private static double s_cameAt, s_strikesAt, s_boltAt = -1.0;
        private static float s_boltCame;
        // B440: per-map great tank / tanker ship state
        private static bool s_tankBurned, s_tankBlasted;
        /// <summary>The seed of the great tank's blast is that of its fire with these bits turned (<see cref="LR2GreatTank"/>).</summary>
        internal const int TankBlastBits = 0x440B1A57;
        private static int s_tankBurnSeed, s_tankBlastSeed;
        private static float s_tankWarn = 7f;
        private static byte s_tankBurnBy, s_tankBlastBy;
        private static double s_tankBurnAt = -1.0, s_tankBlastAt = -1.0;

        private static void WriteTankBurn(NetWriter to)
        {
            var w = Begin(GreatTankBurn, 0);
            w.I32(s_tankBurnSeed);
            w.F32(s_tankWarn);
            w.Byte(s_tankBurnBy);
            When(w, s_tankBurnAt);
            PutTo(to);
        }

        private static void WriteTankBlast(NetWriter to)
        {
            var w = Begin(GreatTankBlast, 0);
            w.I32(s_tankBlastSeed);
            w.Byte(s_tankBlastBy);
            When(w, s_tankBlastAt);
            PutTo(to);
        }

        /// <summary>B440 server: the map's great tank caught fire and started its siren countdown.</summary>
        internal static void GreatTankBurned(int seed, float warnSec, Combatant by)
        {
            if (!Decides || s_tankBurned) return;
            s_tankBurned = true;
            s_tankBurnSeed = seed;
            s_tankWarn = warnSec;
            s_tankBurnBy = NumberOf(by);
            s_tankBurnAt = NetTime.Now;
            s_goneCount++;
            unchecked { s_goneSum += Mix(0xB440B111u, (uint)seed); }
            s_sinceCheck = true;
            WriteTankBurn(s_out);
        }

        /// <summary>B440 server: the map's great tank detonated.</summary>
        internal static void GreatTankBlasted(int seed, Combatant by)
        {
            if (!Decides || s_tankBlasted) return;
            s_tankBlasted = true;
            s_tankBlastSeed = seed;
            s_tankBlastBy = NumberOf(by);
            s_tankBlastAt = NetTime.Now;
            s_goneCount++;
            unchecked { s_goneSum += Mix(0xB440B222u, (uint)seed); }
            s_sinceCheck = true;
            WriteTankBlast(s_out);
        }

        private static void When(NetWriter w, double at)
        {
            w.Time(at);
            w.F32((float)System.Math.Max(0.0, NetTime.Now - at));
        }

        private static float Since(ref NetReader r)
        {
            double at = r.Time();
            float said = r.F32();
            var g = NetGame.Instance;
            double clock = g != null ? g.ServerClock : 0.0;
            return clock > 0.0 ? Mathf.Clamp((float)(clock - at), said, said + 5f) : said;
        }

        private static void WriteComes(NetWriter to)
        {
            var w = Begin(LevoComes, 0);
            w.Var((uint)s_comeSeed);
            When(w, s_cameAt);
            w.F32((float)(s_strikesAt - s_cameAt));      // the whole notice, counted from when the storm came
            PutTo(to);
        }

        private static void WriteBolt(NetWriter to)
        {
            var w = Begin(LevoBolt, 0);
            w.F32(s_boltCame);
            When(w, s_boltAt);
            PutTo(to);
        }

        private static void WriteFall(NetWriter to)
        {
            var w = Begin(BigFall, 0);
            w.Byte(s_fall.way);
            w.Byte(s_fall.flags);
            w.Byte(s_fall.by);
            w.U32((uint)s_fall.seed);
            When(w, s_fall.at);
            PutTo(to);
        }

        /// <summary>Server: the storm is on its way, lightning in <paramref name="left"/> seconds. Said again when that changes.</summary>
        internal static void StormComes(int seed, float left)
        {
            if (!Decides) return;
            if (!s_comes) s_cameAt = NetTime.Now;
            s_comes = true;
            s_comeSeed = seed;
            s_strikesAt = NetTime.Now + left;
            WriteComes(s_out);
        }

        /// <summary>Server: the storm moves off and nothing was hit.</summary>
        internal static void StormStops()
        {
            if (!Decides || !s_comes) return;
            s_comes = false;
            Begin(LevoStops, 0);
            End();
        }

        internal static void Bolt(float came)
        {
            if (!Decides) return;
            s_comes = false;
            s_boltAt = NetTime.Now;
            s_boltCame = came;
            WriteBolt(s_out);
        }

        /// <summary>The large thing of the map begins to fall.</summary>
        internal static void BigFell(int way, int seed, bool lightning, Combatant by)
        {
            if (!Decides || s_fall.done) return;
            Fallen(way, seed, lightning);
            s_fall.by = NumberOf(by);
            s_fall.at = NetTime.Now;
            WriteFall(s_out);
        }

        private static readonly List<(int id, int seed, double at)> s_city = new List<(int, int, double)>();
        /// <summary>One of the smaller events of the city begins (<see cref="City.LR2CityEvents"/>).</summary>
        internal static void CityEvent(int id, int seed)
        {
            if (!Decides) return;
            s_city.Add((id, seed, NetTime.Now));
            WriteCity(s_out, s_city[s_city.Count - 1]);
        }

        private static void WriteCity(NetWriter to, (int id, int seed, double at) e)
        {
            var w = Begin(CityGoes, (uint)e.id);
            w.U32((uint)e.seed);
            When(w, e.at);
            PutTo(to);
        }

        private static void ShowCity(uint id, ref NetReader r)
        {
            int seed = (int)r.U32();
            float since = Since(ref r);
            if (r.Ok) City.LR2CityEvents.NetRead(since, (int)id, seed);
        }

        /// <summary>Counted like a broken thing, so the check sees a PC that missed it.</summary>
        private static void Fallen(int way, int seed, bool lightning)
        {
            s_fall = new FallSaid { done = true, way = (byte)way, seed = seed, flags = lightning ? (byte)1 : (byte)0 };
            s_goneCount++;
            unchecked { s_goneSum += Mix(0xB16FA11u, (uint)(way << 24 ^ seed)); }
            s_sinceCheck = true;
        }

        /// <summary>B434 server: a pane of a moon dome went a step (the id is the dome). Kept, so who comes later is told too.</summary>
        internal static void DomePane(int dome, int quad, int pane, int step, Vector3 at)
        {
            if (!Decides || dome < 0) return;
            var w = Begin(DomeStep, (uint)dome);
            w.Byte((byte)quad); w.Byte((byte)pane); w.Byte((byte)step);
            w.F32(at.x); w.F32(at.y); w.F32(at.z);
            CountDome(dome, quad, pane, step);
            PutTo(s_out); PutTo(s_broken);
        }

        private static void CountDome(int dome, int quad, int pane, int step)
        {
            s_goneCount++;
            unchecked { s_goneSum += Mix(0xB434D0u, (uint)(dome << 24 ^ quad << 16 ^ pane << 8 ^ step)); }
            s_sinceCheck = true;
        }

        private static void ShowDome(uint dome, ref NetReader r, bool quiet)
        {
            int quad = r.Byte(), pane = r.Byte(), step = r.Byte();
            var at = new Vector3(r.F32(), r.F32(), r.F32());
            if (!r.Ok || dome >= LR2.World.Moon.MoonStructures.Domes.Count) return;
            LR2.World.Moon.MoonStructures.Domes[(int)dome].Apply(quad, pane, step, at, quiet);
            CountDome((int)dome, quad, pane, step);
        }

        private static void CountTankFire(int seed)
        {
            s_tankBurned = true;
            s_tankBurnSeed = seed;
            s_goneCount++;
            unchecked { s_goneSum += Mix(0xB440B111u, (uint)seed); }
            s_sinceCheck = true;
        }

        private static LR2BigThing TheBigThing()
        {
            foreach (var s in LR2Levolution.Stacks) if (s != null) return s;
            return null;
        }

        /// <summary>A client: one of the four entries of the large thing.</summary>
        private static void ShowBig(byte kind, ref NetReader r)
        {
            switch (kind)
            {
                case GreatTankBurn:
                {
                    int seed = r.I32();
                    float warn = r.F32();
                    byte by = r.Byte();
                    float since = Since(ref r);
                    if (!r.Ok || s_tankBurned) return;
                    s_tankWarn = warn;
                    CountTankFire(seed);
                    LR2GreatTank.NetBurn(seed, warn, since, Soldier(by));
                    return;
                }
                case GreatTankBlast:
                {
                    int seed = r.I32();
                    byte by = r.Byte();
                    float since = Since(ref r);
                    if (!r.Ok || s_tankBlasted) return;
                    // a server of an older build tells who comes after the blast nothing of the fire, but counts it
                    if (!s_tankBurned) CountTankFire(seed ^ TankBlastBits);
                    s_tankBlasted = true;
                    s_tankBlastSeed = seed;
                    s_goneCount++;
                    unchecked { s_goneSum += Mix(0xB440B222u, (uint)seed); }
                    s_sinceCheck = true;
                    LR2GreatTank.NetDetonate(seed, since, Soldier(by));
                    return;
                }
                case LevoComes:
                {
                    int seed = (int)r.Var();
                    float since = Since(ref r), notice = r.F32();
                    if (r.Ok) LR2LevoStrike.NetComes(seed, since, notice - since);
                    return;
                }
                case LevoStops:
                    LR2LevoStrike.NetStops();
                    return;
                case LevoBolt:
                {
                    float came = r.F32(), since = Since(ref r);
                    if (r.Ok) LR2LevoStrike.NetBolt(came, since);
                    return;
                }
                default:
                {
                    byte way = r.Byte(), flags = r.Byte(), by = r.Byte();
                    int seed = (int)r.U32();
                    float since = Since(ref r);
                    if (!r.Ok || s_fall.done) return;
                    var thing = TheBigThing();
                    if (thing == null)
                    {
                        if (s_missing++ == 0) Debug.LogError("[LR2] B329 net walls: the large thing fell on the server, and this map has none.");
                        return;
                    }
                    if (!thing.NetBegin(way, seed, Soldier(by), (flags & 1) != 0, since)) return;
                    Fallen(way, seed, (flags & 1) != 0);
                    Debug.Log(System.FormattableString.Invariant($"[LR2] B329 net walls: the large thing falls, way {way}, seed {seed}, {since:0.00} s ago on the server"));
                    return;
                }
            }
        }

        /// <summary>A row of the match log. Before the log of this PC runs it waits and is one of its first ones.</summary>
        /// <param name="ago">How many seconds before now it was, for a row that says so (<c>ago=</c>, only when it is above 0); below 0: it does not.</param>
        internal static void Row(WorldLogEvent row, float ago = -1f)
        {
            if (s_rowsWait) { s_rows.Add(new LateRow { row = row, by = NumberOf(row.actor), ago = ago, at = Time.time }); return; }
            if (ago > 0f) row.extra += Ago(ago);
            GameEvents.RaiseWorldLog(row);
        }

        private static string Ago(float seconds) => System.FormattableString.Invariant($";ago={seconds:0.0}");

        /// <summary>Everything that broke since the last call, as entries; empty when nothing did. The caller resets it.</summary>
        internal static NetWriter Collect()
        {
            if (s_changed.Count > 0)
            {
                for (int i = 0; i < s_changed.Count; i++)
                {
                    if (s_changed[i] == null || s_byId.TryGetValue(s_changed[i].NetNumber, out var t) && WentWithProp(t)) continue;
                    try { s_changed[i].NetFlush(); }
                    catch (System.Exception e) { Debug.LogException(e); }       // the check finds what is missing on the clients
                }
                s_changed.Clear();
            }
            return s_out;
        }

        /// <summary>The map as it stands, for one player: the walls that changed in this match (<paramref name="all"/>: every wall with a
        /// hole, for a client whose map went wrong), then the broken things in their order.</summary>
        internal static NetWriter State(bool all)
        {
            s_state.Reset();
            var w = Begin(Map, 0);
            w.Var((uint)s_all.Count);
            w.U32(s_sum);
            PutTo(s_state);
            for (int i = 0; i < s_all.Count; i++)
            {
                var wall = s_all[i].wall;
                if (wall == null || WentWithProp(s_all[i]) || !(all ? wall.NetEmptied > 0 : wall.NetTouched)) continue;
                wall.NetWriteAs(Begin(WallAs, s_all[i].id));
                PutTo(s_state);
            }
            s_state.Bytes(s_broken.Data, 0, s_broken.Length);
            // B424: the holes of the tin and plank walls as they are now (at most MaxHoles, however long the match ran)
            foreach (var p in LR2SheetWalls.Panels)
                foreach (var h in p.holes)
                {
                    LR2SheetWalls.Write(Begin(Sheet, 0), h);
                    PutTo(s_state);
                }
            // the large thing: hit and the storm has not gone yet (the fall follows the bolt by the time of its leader), fallen, or the storm on its way
            foreach (var c in s_city) WriteCity(s_state, c);
            if (s_boltAt >= 0.0 && NetTime.Now - s_boltAt < 25.0) WriteBolt(s_state);
            if (s_fall.done) WriteFall(s_state);
            else if (s_comes) WriteComes(s_state);
            // the fire and the blast of the great tank are counted one each (the check), so who comes after the blast is told both
            if (s_tankBurned) WriteTankBurn(s_state);
            if (s_tankBlasted) WriteTankBlast(s_state);
            s_sinceCheck = true;        // who got it compares his map once, also when nothing breaks after it
            return s_state;
        }

        // ------------------------------------------------------------------------------------------------ the check

        /// <summary>Each check writes a line on every PC, with every wall that changed since the last one: for Tools/compare_net_walls.py.</summary>
        internal static bool LogChecks => s_logChecks ??= LR2RunFlags.HasFlag("-lr2NetTest") || LR2RunFlags.HasFlag("-lr2NetWallCheck");
        private static bool? s_logChecks;

        internal static int ChecksGood { get; private set; }
        internal static int ChecksBad { get; private set; }
        internal static int ChecksLeftOut { get; private set; }

        /// <summary>Nothing broke since the last check, and nobody got the map.</summary>
        internal static bool Unchanged => !s_sinceCheck;

        private struct Tally { public uint walls, cells, hash; }

        private static Tally Count()
        {
            Tally c = default;
            for (int i = 0; i < s_all.Count; i++)
            {
                var wall = s_all[i].wall;
                if (wall == null || wall.NetEmptied == 0 || WentWithProp(s_all[i])) continue;
                c.walls++;
                c.cells += (uint)wall.NetEmptied;
                unchecked { c.hash += Mix(s_all[i].id, wall.NetHash()); }
            }
            return c;
        }

        /// <summary>The server's numbers behind everything of this frame: a client that has come this far must have the same.
        /// <paramref name="message"/> is the number of the message it goes in.</summary>
        internal static void WriteCheck(int match, uint message)
        {
            var c = Count();
            var w = Begin(Check, 0);
            w.Var(++s_check);
            w.Var(message);
            w.Var(c.walls); w.Var(c.cells); w.U32(c.hash);
            w.Var((uint)s_goneCount); w.U32(s_goneSum);
            w.Bool(LogChecks);
            End();
            if (LogChecks) LogCheck(match, s_check, message, c, "server");
            s_sinceCheck = false;
        }

        private static void ReadCheck(ref NetReader r, int match)
        {
            uint number = r.Var(), message = r.Var(), walls = r.Var(), cells = r.Var(), hash = r.U32(), things = r.Var(), sum = r.U32();
            bool log = r.Bool();
            if (!r.Ok) return;
            var c = Count();
            if (log || LogChecks) LogCheck(match, number, s_message, c, "client");
            if (message == s_message && c.walls == walls && c.cells == cells && c.hash == hash && s_goneCount == (int)things && s_goneSum == sum) { ChecksGood++; return; }
            ChecksBad++;
            Debug.LogError(System.FormattableString.Invariant($"[LR2] B329 net walls: this map is not the server's at check {number} after message {s_message} ({message}): walls {c.walls} (server {walls}), cells {c.cells} ({cells}), hash {c.hash:x8} ({hash:x8}), things {s_goneCount} {s_goneSum:x8} ({things} {sum:x8}). Asking for the whole map."));
            NetGame.Instance?.AskWorld();
        }

        private static void LogCheck(int match, uint number, uint message, Tally c, string who)
        {
            for (int i = 0; i < s_all.Count; i++)
            {
                var wall = s_all[i].wall;
                if (wall == null || !wall.NetNew) continue;
                wall.NetNew = false;
                if (wall.NetEmptied == 0 || WentWithProp(s_all[i])) continue;
                Debug.Log(System.FormattableString.Invariant($"[LR2] B329 net wall: match {match} check {number} id {s_all[i].id:x8} cells {wall.NetEmptied} hash {wall.NetHash():x8} {WallBreach.PathOf(wall.transform, true)}"));
            }
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 net walls check: match {match} check {number} messages {message} walls {c.walls} cells {c.cells} hash {c.hash:x8} things {s_goneCount} {s_goneSum:x8} ({who})"));
        }

        /// <summary>For the report of a scripted run.</summary>
        internal static string Note()
        {
            if (!On) return "off";
            var c = Count();
            string end = Decides ? $"{s_check} checks sent"
                : System.FormattableString.Invariant($"{Applied} entries shown, checks good {ChecksGood}, bad {ChecksBad}, left out {ChecksLeftOut}, map at the start in {StateMs:0} ms, worst frame {WorstMs:0.0} ms");
            return System.FormattableString.Invariant($"{Now}, {c.walls} walls with {c.cells} cells gone, hash {c.hash:x8}, {s_goneCount} things broken {s_goneSum:x8}, {end}");
        }

        // ------------------------------------------------------------------------------------------------ a client shows it

        /// <summary>What has come and is not shown yet, in order.</summary>
        private static NetWriter s_in = new NetWriter(4096), s_kept = new NetWriter(1024);
        private static readonly List<uint> s_waiting = new List<uint>();
        private static readonly List<int> s_cells = new List<int>(1024), s_edge = new List<int>(256);
        private static int s_missing;
        /// <summary>The message whose entries are being shown.</summary>
        private static uint s_message;
        /// <summary>Entries shown in this match.</summary>
        internal static int Applied { get; private set; }
        internal static float StateMs { get; private set; }
        /// <summary>A client: when the whole map came last (Time.time); what is gone since then may have been gone for long.</summary>
        internal static float StateAt { get; private set; } = -1f;
        internal static float WorstMs { get; private set; }
        /// <summary>A frame's share. What a wall loses is small; a wall that gets its first hole takes a few ms by itself.</summary>
        private const double ShowBudgetMs = 4.0;

        /// <summary>A client: one message of the server, whole.</summary>
        internal static void Take(NetWriter entries, uint number)
        {
            Begin(Message, number);
            PutTo(s_in);
            s_in.Bytes(entries.Data, 0, entries.Length);
        }

        /// <summary>
        /// A client, once a frame and before the walls move: what the server said happens now. A wall that is about to come down takes
        /// nothing more until it has; only what belongs to it waits.
        /// </summary>
        internal static void Step(int match)
        {
            if (s_rowsWait && ExperimentTelemetryRecorder.HoldsNetMatch) LogStart();
            if (s_in.Length == 0) return;
            long from = LR2HitchLog.Begin;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            s_waiting.Clear();
            s_kept.Reset();
            bool late = false;
            int shown = 0;
            var r = new NetReader(s_in.Data, 0, s_in.Length);
            while (r.Remaining > 0)
            {
                int length = (int)r.Var();
                if (!r.Ok || length < 5 || length > r.Remaining) { Debug.LogError("[LR2] B329 net walls: a message cannot be read."); break; }
                var e = new NetReader(s_in.Data, r.Pos, length);
                r.Pos += length;
                byte kind = e.Byte();
                uint id = e.U32();
                if (kind == Message && !late) { s_message = id; continue; }
                if (kind == Check)
                {
                    // it speaks of everything before it. With a wall still on its way down it waits, and when more has come since, the next one will do
                    if (s_kept.Length == 0 && !AnyBusy()) ReadCheck(ref e, match);
                    else if (r.Remaining == 0) Keep(e, length);
                    else ChecksLeftOut++;
                    continue;
                }
                if (kind == DomeStep) { ShowDome(id, ref e, false); shown++; continue; }
                if (kind == CityGoes && !late) { ShowCity(id, ref e); shown++; continue; }
                if (kind == Sheet)
                {
                    LR2SheetWalls.NetRead(ref e);
                    shown++;
                    continue;
                }
                if ((kind >= LevoComes && kind <= BigFall || kind == GreatTankBurn || kind == GreatTankBlast) && !late)
                {
                    try { ShowBig(kind, ref e); }
                    catch (System.Exception x) { Debug.LogException(x); }
                    shown++;
                    late = Ms(start) > ShowBudgetMs;
                    continue;
                }
                s_byId.TryGetValue(id, out var t);
                if (t != null && WentWithProp(t)) { shown++; continue; }
                if (late || s_waiting.Contains(id) || (t != null && t.wall != null && t.wall.NetBusy))
                {
                    if (!s_waiting.Contains(id)) s_waiting.Add(id);
                    Keep(e, length);
                    continue;
                }
                try { Show(kind, t, ref e); }
                catch (System.Exception x) { Debug.LogException(x); }       // the rest goes on; the next check finds what is missing
                if (!e.Ok) Debug.LogError(System.FormattableString.Invariant($"[LR2] B329 net walls: entry {kind} for {id:x8} cannot be read."));
                shown++;
                late = Ms(start) > ShowBudgetMs;
            }
            (s_in, s_kept) = (s_kept, s_in);
            Applied += shown;
            WorstMs = Mathf.Max(WorstMs, (float)Ms(start));
            LR2HitchLog.Took("net walls", from);
        }

        /// <summary>This entry, of which its kind and number were read, is for a later frame.</summary>
        private static void Keep(in NetReader e, int length)
        {
            s_kept.Var((uint)length);
            s_kept.Bytes(e.Data, e.Pos - 5, length);
        }

        internal static double Ms(long since) => (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        private static bool AnyBusy()
        {
            for (int i = 0; i < s_all.Count; i++) if (s_all[i].wall != null && s_all[i].wall.NetBusy && !WentWithProp(s_all[i])) return true;
            return false;
        }

        private static void Show(byte kind, Thing t, ref NetReader r)
        {
            if (t == null || t.on == null)
            {
                if (s_missing++ == 0) Debug.LogError("[LR2] B329 net walls: the server broke something that this map does not have.");
                return;
            }
            switch (kind)
            {
                case Cells:
                case FallSoon:
                case Fall:
                {
                    if (t.kind != Kind.Wall) { r.Ok = false; return; }
                    var wall = WallOf(t, out bool made);
                    if (wall == null) return;
                    byte flags = r.Byte();
                    var by = Soldier(r.Byte());
                    if (kind == Cells) wall.NetTake(ref r, flags, by, s_cells);
                    else if (kind == FallSoon) wall.NetFallSoon(ref r, flags, s_cells);
                    else wall.NetFall(ref r, flags, by, s_cells, s_edge);
                    if (made) wall.NetFirst();
                    return;
                }
                case PropGone:
                {
                    byte flags = r.Byte(), by = r.Byte();
                    var dir = new Vector3(r.Unit8(), r.Unit8(), r.Unit8());
                    if (r.Ok && t.on is DestructibleProp prop && Lose(t, Broke)) prop.NetBreak((flags & 1) != 0, dir, Soldier(by));
                    return;
                }
                case PropPart:
                {
                    ushort fresh = r.U16();
                    byte flags = r.Byte(), by = r.Byte();
                    var dir = new Vector3(r.Unit8(), r.Unit8(), r.Unit8());
                    uint seed = r.U32();
                    if (r.Ok && t.on is DestructibleProp prop && (fresh &= (ushort)~t.parts) != 0)
                    {
                        CountParts(t, fresh);
                        prop.NetPartBreak(fresh, (flags & 1) != 0, dir, seed, Soldier(by));
                    }
                    return;
                }
                case PartGone:
                {
                    byte flags = r.Byte(), by = r.Byte();
                    var dir = new Vector3(r.Unit8(), r.Unit8(), r.Unit8());
                    if (r.Ok && t.on is LR2DumpsterPart part && Lose(t, Broke)) part.NetDetach((flags & 1) != 0, (flags & 2) != 0, dir, Soldier(by));
                    return;
                }
                case LampGone:
                {
                    byte flags = r.Byte(), by = r.Byte();
                    var dir = new Vector3(r.Unit8(), r.Unit8(), r.Unit8());
                    float speed = r.Byte() / 20f;
                    bool fell = (flags & 4) != 0;
                    if (r.Ok && t.on is LR2Lamp lamp && Lose(t, fell ? Fell : Broke)) lamp.NetBreak(fell, dir, speed, LampBy[Mathf.Min(flags & 3, 2)], Soldier(by));
                    return;
                }
                case RoofGone:
                {
                    r.Byte();
                    byte by = r.Byte();
                    ulong fresh = r.U32();
                    fresh |= (ulong)r.U32() << 32;
                    if (!r.Ok || !(t.on is BoxCollider roof) || (fresh &= ~t.panels) == 0) return;
                    CountPanels(t, fresh);
                    var actor = Soldier(by);
                    LR2RoofPanels.Set(roof, t.panels, false, actor);
                    if (GameEvents.WorldLogWanted) Row(LR2RoofPanels.LogRow(roof, fresh, actor));
                    return;
                }
                default:
                    r.Ok = false;
                    return;
            }
        }

        private static CellWall WallOf(Thing t, out bool made)
        {
            made = false;
            if (t.wall != null) return t.wall;
            var box = (BoxCollider)t.on;
            long from = LR2HitchLog.Begin;
            t.wall = CellWall.Make(box, box.gameObject.scene);
            LR2HitchLog.Took("wall made breakable", from);
            if (t.wall != null) made = true;
            else if (s_missing++ == 0) Debug.LogError("[LR2] B329 net walls: no holes can be cut here into " + WallBreach.PathOf(box.transform, true));
            return t.wall;
        }

        // ------------------------------------------------------------------------------------------------ the map as it stands

        private struct LateRow { public WorldLogEvent row; public byte by; public float ago, at; }

        /// <summary>Rows for what broke before the match log of this PC began: they are its first ones.</summary>
        private static readonly List<LateRow> s_rows = new List<LateRow>();
        private static bool s_rowsWait;
        /// <summary>The cells that were gone when this PC came in wait for its log.</summary>
        internal static bool RowsWait => s_rowsWait;

        /// <summary>
        /// A client: the whole map from the server, at once and without a sound. It comes before this PC's soldier, so nobody sees it
        /// happen. With <paramref name="all"/> a wall that is not in it is whole.
        /// </summary>
        internal static void ShowState(NetWriter entries, bool all)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            s_in.Reset();                // older than the state, so it is in it
            StateAt = Time.time;
            if (GameEvents.WorldLogWanted && !ExperimentTelemetryRecorder.HoldsNetMatch) s_rowsWait = true;
            int walls = 0, things = 0, unknown = 0;
            var named = all ? new HashSet<uint>() : null;
            var r = new NetReader(entries.Data, 0, entries.Length);
            LR2SheetWalls.Clear();         // B424: the message holds every hole there is; without this they would double
            while (r.Remaining > 0)
            {
                int length = (int)r.Var();
                if (!r.Ok || length < 5 || length > r.Remaining) { Debug.LogError("[LR2] B329 net walls: the server's map cannot be read."); break; }
                var e = new NetReader(entries.Data, r.Pos, length);
                r.Pos += length;
                byte kind = e.Byte();
                uint id = e.U32();
                if (kind == Map)
                {
                    int count = (int)e.Var();
                    uint sum = e.U32();
                    if (count != s_all.Count || sum != s_sum)
                        Debug.LogError(System.FormattableString.Invariant($"[LR2] B329 net walls: this map is another one than the server's: {s_all.Count} things {s_sum:x8}, the server has {count} {sum:x8}. Some of them may not break here."));
                    continue;
                }
                if (kind == DomeStep) { ShowDome(id, ref e, true); continue; }
                if (kind == CityGoes) { ShowCity(id, ref e); continue; }
                if (kind == Sheet) { LR2SheetWalls.NetRead(ref e); continue; }
                if (kind >= LevoComes && kind <= BigFall || kind == GreatTankBurn || kind == GreatTankBlast)
                {
                    SetRoofs();         // the roofs stand as on the server before the large thing comes down on the map
                    try { ShowBig(kind, ref e); }
                    catch (System.Exception x) { Debug.LogException(x); }
                    continue;
                }
                if (!s_byId.TryGetValue(id, out var t) || t.on == null) { unknown++; continue; }
                try
                {
                    if (kind == WallAs)
                    {
                        named?.Add(id);
                        var wall = t.kind == Kind.Wall ? WallOf(t, out _) : null;
                        if (wall != null && wall.NetReadAs(ref e, s_cells)) walls++;
                    }
                    else if (ShowGone(kind, t, ref e)) things++;
                }
                catch (System.Exception x) { Debug.LogException(x); }
            }
            SetRoofs();
            if (all)
                for (int i = 0; i < s_all.Count; i++)
                    if (s_all[i].wall != null && !named.Contains(s_all[i].id) && !WentWithProp(s_all[i])) s_all[i].wall.NetWhole();
            StateMs = (float)clock.Elapsed.TotalMilliseconds;
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 net walls: the map as it stands, {walls} walls and {things} things in {entries.Length} bytes, {StateMs:0.0} ms{(unknown > 0 ? ", " + unknown + " are not in this map" : "")}"));
        }

        /// <summary>Large roofs that lost panels in the map being shown. The server names them fall by fall; each is cut once, with all
        /// its panels.</summary>
        private static readonly List<Thing> s_roofs = new List<Thing>();

        private static void SetRoofs()
        {
            foreach (var t in s_roofs)
            {
                try { LR2RoofPanels.Set((BoxCollider)t.on, t.panels, true, null); }
                catch (System.Exception x) { Debug.LogException(x); }
            }
            s_roofs.Clear();
        }

        /// <summary>A thing that broke before: gone, without a sound.</summary>
        private static bool ShowGone(byte kind, Thing t, ref NetReader r)
        {
            if (kind == PropPart)
            {
                ushort fresh = r.U16();
                byte pFlags = r.Byte(), pBy = r.Byte();
                r.Unit8(); r.Unit8(); r.Unit8();
                r.U32();
                if (!r.Ok || !(t.on is DestructibleProp partProp) || (fresh &= (ushort)~t.parts) == 0) return false;
                CountParts(t, fresh);
                WorldLogEvent pRow = partProp.NetPartsGone(fresh);
                if (!GameEvents.WorldLogWanted) return true;
                if (s_rowsWait) s_rows.Add(new LateRow { row = pRow, by = pBy, ago = -1f });
                else { pRow.actor = Soldier(pBy); GameEvents.RaiseWorldLog(pRow); }
                return true;
            }
            byte flags = r.Byte(), by = r.Byte();
            if (!r.Ok) return false;
            WorldLogEvent row;
            switch (kind)
            {
                case PropGone when t.on is DestructibleProp prop:
                    if (!Lose(t, Broke)) return false;
                    row = prop.NetGone((flags & 1) != 0);
                    break;
                case PartGone when t.on is LR2DumpsterPart part:
                    if (!Lose(t, Broke)) return false;
                    row = part.NetGone((flags & 1) != 0, (flags & 2) != 0);
                    break;
                case LampGone when t.on is LR2Lamp lamp:
                    bool fell = (flags & 4) != 0;
                    if (!Lose(t, fell ? Fell : Broke)) return false;
                    row = lamp.NetGone(fell, LampBy[Mathf.Min(flags & 3, 2)]);
                    break;
                case RoofGone when t.on is BoxCollider roof:
                    ulong fresh = r.U32();
                    fresh |= (ulong)r.U32() << 32;
                    if (!r.Ok || (fresh &= ~t.panels) == 0) return false;
                    CountPanels(t, fresh);
                    if (!s_roofs.Contains(t)) s_roofs.Add(t);
                    row = LR2RoofPanels.LogRow(roof, fresh, null);
                    break;
                default:
                    return false;
            }
            if (!GameEvents.WorldLogWanted) return true;
            if (s_rowsWait) s_rows.Add(new LateRow { row = row, by = by, ago = -1f });
            else { row.actor = Soldier(by); GameEvents.RaiseWorldLog(row); }
            return true;
        }

        /// <summary>The match log of this PC runs now. The cells follow by themselves (CellWall.LateUpdate).</summary>
        private static void LogStart()
        {
            s_rowsWait = false;
            for (int i = 0; i < s_rows.Count; i++)
            {
                var row = s_rows[i].row;
                row.actor = Soldier(s_rows[i].by);
                if (s_rows[i].ago >= 0f) row.extra += Ago(s_rows[i].ago + Time.time - s_rows[i].at);      // it waited too
                GameEvents.RaiseWorldLog(row);
            }
            s_rows.Clear();
        }

        // ------------------------------------------------------------------------------------------------ for the scripted test

        internal static void ForTest(List<BoxCollider> walls, List<IDamageable> props, List<IDamageable> parts, List<IDamageable> lamps)
        {
            foreach (var t in s_all)
            {
                if (t.on == null || !t.on.gameObject.activeInHierarchy) continue;
                switch (t.kind)
                {
                    case Kind.Wall when !CellWall.IsOuterWall(t.on.transform): walls.Add((BoxCollider)t.on); break;
                    case Kind.Prop when ((DestructibleProp)t.on).enabled: props.Add((IDamageable)t.on); break;
                    case Kind.DumpsterPart: parts.Add((IDamageable)t.on); break;
                    case Kind.Lamp: lamps.Add((IDamageable)t.on); break;
                }
            }
        }
    }
}
