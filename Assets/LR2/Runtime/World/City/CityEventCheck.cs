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
                Say(System.FormattableString.Invariant($"{(whole && length < 1.6f * Vector3.Distance(w.a, w.b) + 4f && holes == 0 && blocked == 0 ? "ok  " : "BAD ")} {w.name}: nav {(whole ? $"{length:0.0} m of {Vector3.Distance(w.a, w.b):0.0}" : $"not whole ({a}, {b})")}, holes {holes}, blocked {blocked}, height off by {worst:0.00} m"));
            }
            var check = FindAnyObjectByType<CityCheck>();
            if (check != null) check.Paths("after the events");
            int alive = 0, stuck = 0;
            foreach (var c in Combatant.All)
            {
                if (c == null || !c.IsAlive) continue;
                alive++;
                foreach (var o in Physics.OverlapSphere(c.Position + Vector3.up * 0.9f, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) if (o.name == "Wreck" || o.name == "Fallen") { stuck++; Say($"BAD  {c.DisplayName} stands in {o.name} at {c.Position}"); break; }
            }
            Say($"{(stuck == 0 ? "ok  " : "BAD ")} {alive} alive, {stuck} in something that fell");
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

        private void Write() { try { File.WriteAllText(Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs"), "city_events.txt"), _out.ToString()); } catch (IOException) { } }
    }
}
