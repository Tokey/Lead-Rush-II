using System.Collections;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    /// <summary>Lane D, <c>-lr2CityEventCheck</c>: when all four events are over: are the new ways whole (nav mesh and feet), do all spawns still reach all
    /// flags, does anybody stand in something, how many crossed the new ways. Writes <c>&lt;-lr2OutDir&gt;/city_events.txt</c>.</summary>
    internal sealed class CityEventCheck : MonoBehaviour
    {
        private static readonly (string name, Vector3 a, Vector3 b)[] s_ways =
        {
            ("storey to the west deck", LR2CityTower.RampFoot, LR2CityTower.RampHead), ("frame over the gap of the deck", LR2CityTower.Span[0], LR2CityTower.Span[3]),
            ("road slab into the station", new Vector3(2.85f, 0f, -5.95f), new Vector3(2.85f, -5f, -13.2f)), ("jib from the deck to the diner's roof", new Vector3(16.2f, 5.2f, -2.9f), new Vector3(16.2f, 8.8f, -13f))
        };
        private readonly int[] _on = new int[4];
        private readonly StringBuilder _out = new StringBuilder();
        private void Say(string s) { _out.AppendLine(s); Debug.Log("[LR2] CITY EVENTS CHECK " + s); }

        private IEnumerator Start()
        {
            if (!LR2RunFlags.HasFlag("-lr2CityEventCheck")) yield break;
            var h = CityEventHost.Instance;
            yield return new WaitForSeconds(1f);       // the pieces of the tower are drawn once while the map starts
            var start = State(h);
            while (h.Tower.Stands || h.Tower.Seconds < 32f || h.Of(0).Began < 0f || h.Of(1).Seconds < 20f || h.Of(2).Seconds < 16f) yield return null;
            var path = new NavMeshPath();
            foreach (var w in s_ways)
            {
                // feet: straight on, ground within a step under them, room for a body
                float worst = 0f; int holes = 0, blocked = 0;
                const int N = 40;
                for (int i = 1; i < N; i++)
                {
                    Vector3 p = Vector3.Lerp(w.a, w.b, i / (float)N);
                    if (w.name.StartsWith("frame")) { int k = 0; while (k < 2 && LR2CityTower.Span[k + 1].x < p.x) k++; p = Vector3.Lerp(LR2CityTower.Span[k], LR2CityTower.Span[k + 1], Mathf.InverseLerp(LR2CityTower.Span[k].x, LR2CityTower.Span[k + 1].x, p.x)); }
                    if (!Physics.Raycast(p + Vector3.up * 0.9f, Vector3.down, out var hit, 2.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { holes++; continue; }
                    worst = Mathf.Max(worst, Mathf.Abs(hit.point.y - p.y));
                    foreach (var c in Physics.OverlapCapsule(hit.point + Vector3.up * 0.75f, hit.point + Vector3.up * 1.45f, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { blocked++; Say($"  {w.name}: {c.name} is in the way at {hit.point}"); break; }
                }
                bool a = NavMesh.SamplePosition(w.a, out var na, 1.6f, NavMesh.AllAreas), b = NavMesh.SamplePosition(w.b, out var nb, 1.6f, NavMesh.AllAreas);
                float length = 0f;
                bool whole = a && b && NavMesh.CalculatePath(na.position, nb.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                for (int i = 1; whole && i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                Say(System.FormattableString.Invariant($"{(whole && length < 1.6f * Vector3.Distance(w.a, w.b) + 4f && holes == 0 && blocked == 0 ? "ok  " : "BAD ")} {w.name}: nav {(whole ? $"{length:0.0} m of {Vector3.Distance(w.a, w.b):0.0} from {na.position:0.0} to {nb.position:0.0}" : $"not whole ({a}, {b})")}, holes {holes}, blocked {blocked}, height off by {worst:0.00} m"));
            }
            var check = FindAnyObjectByType<CityCheck>();
            if (check != null) check.Paths("after the events");
            bool flag = false;
            foreach (var a in LR2.Game.FlagAnchor.All)
                if (a != null && a.transform.position.x > 9f && Mathf.Abs(a.transform.position.z) < 0.5f && a.transform.position.x < 10f)
                {
                    var walk = new UnityEngine.AI.NavMeshPath();
                    flag = UnityEngine.AI.NavMesh.SamplePosition(a.transform.position, out var on, 1f, -1) && UnityEngine.AI.NavMesh.SamplePosition(CityPlan.TeamA[0], out var home, 2f, -1)
                        && UnityEngine.AI.NavMesh.CalculatePath(home.position, on.position, -1, walk) && walk.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                }
            Say($"{(flag ? "ok  " : "BAD ")} the flag of the crossing stands beside the heap and team A has a way to it");
            int alive = 0, stuck = 0;
            foreach (var c in Combatant.All)
            {
                if (c == null || !c.IsAlive) continue;
                alive++;
                foreach (var o in Physics.OverlapSphere(c.Position + Vector3.up * 0.9f, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) if (o.name == "Wreck" || o.name == "Fallen") { stuck++; Say($"BAD  {c.DisplayName} stands in {o.name} at {c.Position}"); break; }
            }
            Say($"{(stuck == 0 ? "ok  " : "BAD ")} {alive} alive, {stuck} in something that fell");
            if (LR2RunFlags.HasFlag("-lr2CityJump"))
            {
                // a replay goes back to the start, then to now in one jump; and a player who comes in now gets it from the network entries
                while (h.Tower.Seconds < 80f || h.Of(1).Seconds < 62f || h.Of(2).Seconds < 24f) yield return null;
                var end = State(h);
                float tower = h.Tower.Seconds;
                var begun = new System.Collections.Generic.List<(int, int, float)>();
                for (int i = 0; i < 3; i++) begun.Add((i, h.Of(i).Seed, h.Of(i).Seconds));
                h.Tower.ReplaySet(null, 0f); h.ReplaySet(null);
                Compare("back to the start", start, State(h));
                yield return null;
                h.Tower.ReplaySet("way=0;seed=5245", tower); h.ReplaySet(begun);
                yield return null;
                Compare("one jump to the end", end, State(h));
                h.Tower.ReplaySet(null, 0f); h.ReplaySet(null);
                h.Tower.NetBegin(0, 5245, null, true, tower);
                foreach (var b in begun) h.Begin(b.Item1, b.Item2, b.Item3, false);
                yield return null;
                Compare("a late guest of a network match", end, State(h));
                h.Tower.ReplaySet(null, 0f); h.ReplaySet(null);
                h.Tower.ReplaySet("way=0;seed=5245", 20.5f);
                LR2CityTower.Track.At(2, 20.5f, out Vector3 at, out _, out _);
                var part = h.transform.Find("Things/BigFall/Tower top 2");
                Say($"{((part.position - at).magnitude < 0.6f ? "ok  " : "BAD ")} a jump into the fall: the top is {(part.position - at).magnitude:0.00} m from its place");
                yield return new WaitForSeconds(14f);
            }
            Write();
            float next = 0f, write = Time.time + 15f;
            while (true)
            {
                yield return null;
                if (Time.time < next) continue;
                next = Time.time + 0.25f;
                foreach (var c in Combatant.All)
                {
                    if (c == null || !c.IsAlive) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 d = s_ways[i].b - s_ways[i].a, o = c.Position - s_ways[i].a;
                        float k = Vector3.Dot(o, d) / d.sqrMagnitude;
                        if (k > 0.2f && k < 0.8f && (o - d * k).magnitude < 1.4f) _on[i]++;
                    }
                }
                if (Time.time < write) continue;
                write = Time.time + 15f;
                Say($"looks (0.25 s) at somebody on: ramp {_on[0]}, frame {_on[1]}, road slab {_on[2]}, jib {_on[3]}");
                Write();
            }
        }

        private static System.Collections.Generic.Dictionary<string, (bool on, Vector3 at, Quaternion turn)> State(CityEventHost h)
        {
            var s = new System.Collections.Generic.Dictionary<string, (bool, Vector3, Quaternion)>();
            int n = 0;
            foreach (var t in h.transform.Find("Things").GetComponentsInChildren<Transform>(true))
            {
                string home = t.parent.name;
                if (t.GetComponent<Renderer>() == null && t.GetComponent<Collider>() == null && t.name != "New way" && t.name != "No way") continue;
                if (t.GetComponent<ParticleSystem>() != null || home.Contains("Fallout") || home.Contains("fallout") || t.root != h.transform.root) continue;
                s[$"{n++} {home}/{t.name}"] = (t.gameObject.activeInHierarchy, t.position, t.rotation);
            }
            if (h.lid != null) s["lid"] = (h.lid.enabled, Vector3.zero, Quaternion.identity);
            return s;
        }

        private void Compare(string what, System.Collections.Generic.Dictionary<string, (bool on, Vector3 at, Quaternion turn)> a, System.Collections.Generic.Dictionary<string, (bool on, Vector3 at, Quaternion turn)> b)
        {
            int off = 0, moved = 0; string first = "";
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var o) || o.on != kv.Value.on) { off++; if (first.Length < 200) first += $" {kv.Key} {(kv.Value.on ? "was on" : "was off")};"; }
                else if (o.on && ((o.at - kv.Value.at).magnitude > 0.05f || Quaternion.Angle(o.turn, kv.Value.turn) > 1f) && !kv.Key.Contains("Jib") && !kv.Key.Contains("Hook") && !kv.Key.Contains("Crane head")) { moved++; if (first.Length < 200) first += $" {kv.Key} {(o.at - kv.Value.at).magnitude:0.00} m;"; }
            }
            Say($"{(off + moved == 0 ? "ok  " : "BAD ")} {what}: {a.Count} things, {off} on or off by mistake, {moved} in another place{first}");
        }

        private void Write() { try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs"), "city_events.txt"), _out.ToString()); } catch (IOException) { } }
    }
}
