using System.Collections;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-23, <c>-lr2PairParts lintel</c> (with <c>-lr2Breach -lr2Collapse -lr2Bricks -lr2Look</c>): the wall over a door or a window
        /// whose carrying end is blasted away. Two of them, the nearest that can be seen from 5.5 m: <c>lintel_N_before</c>, one picture
        /// when the end is gone and four of the fall. The log gives the blasts it took and the slowest frame.
        /// </summary>
        private IEnumerator LintelFilm(Vector3 outside, float outsideYaw)
        {
            Alone(null);
            At(outside, outsideYaw);
            var places = CellWall.LintelPlaces();
            Debug.Log($"[LR2] PAIR SHOTS lintel: {places.Count} on this map with a breakable first end");
            places.Sort((p, q) => (p.lintel.position - outside).sqrMagnitude.CompareTo((q.lintel.position - outside).sqrMagnitude));
            int done = 0;
            foreach (var (lintel, along, end) in places)
            {
                if (done == 2) break;
                Vector3 n = Vector3.Cross(Vector3.up, along).normalized, mid = lintel.position;
                if (Vector3.Dot(outside - mid, n) < 0f) n = -n;
                Vector3 look = (mid + end[end.Count / 2]) * 0.5f, eye = look + n * 5.5f + Vector3.down * 0.9f;
                if (Physics.Linecast(look + n * 0.4f, eye, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(mid + n * 0.4f, eye, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                string id = "lintel_" + done++;
                _drawer.pose = Toward(eye, look + Vector3.down * 0.5f);
                yield return Frames(50);
                yield return Shot(id + "_before", 0f);
                int blasts = 0, falls = CellWall.Collapses;
                float slowest = 0f;
                IEnumerator Wait(float seconds)
                {
                    for (float to = Time.time + seconds; Time.time < to;)
                    {
                        float from = Time.realtimeSinceStartup;
                        yield return null;
                        slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - from);
                    }
                }
                for (int round = 0; round < 3 && !CellWall.LintelLoose(lintel); round++)
                    for (int k = end.Count - 1; k >= 0 && !CellWall.LintelLoose(lintel); k -= 2)
                    {
                        Vector3 at = end[k] + n * 0.5f;
                        WallBreach.OnBlast(at, 1f);
                        LR2Blast.Frag(at);
                        blasts++;
                        yield return Wait(0.4f);
                    }
                bool loose = CellWall.LintelLoose(lintel);
                yield return Shot(id + "_end_gone", 0f);
                float start = Time.time;
                foreach (float when in new[] { 0.3f, 0.7f, 1.4f, 4f })
                {
                    yield return Wait(when - (Time.time - start));
                    yield return Shot(id + "_fall_" + Mathf.RoundToInt(when * 10f).ToString("00"), 0f);
                }
                Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS {id}: {lintel.parent?.parent?.name}/{lintel.parent?.name}/{lintel.name} {lintel.lossyScale} at {mid}, {blasts} blasts, end lost {loose}, falls {CellWall.Collapses - falls}, last {CellWall.LastCollapse}, slowest frame {slowest * 1000f:0} ms"));
            }
            _drawer.pose = null;
        }

        /// <summary><c>-lr2PairParts roof</c> (same flags): a shelter whose walls are blasted away until its plank roof comes down:
        /// <c>roof_before</c>, <c>roof_walls</c> (the last blast) and four of the fall.</summary>
        private IEnumerator RoofFilm(Vector3 outside, float outsideYaw)
        {
            Alone(null);
            At(outside, outsideYaw);
            var places = LR2ShelterRoofs.Places();
            Debug.Log($"[LR2] PAIR SHOTS roof: {places.Count} on this map");
            places.Sort((p, q) => (p.roof.transform.position - outside).sqrMagnitude.CompareTo((q.roof.transform.position - outside).sqrMagnitude));
            foreach (var (roof, walls) in places)
            {
                Vector3 mid = roof.transform.position, eye = default;
                bool seen = false;
                for (int k = 0; k < 8 && !seen; k++)
                {
                    eye = mid + Quaternion.Euler(0f, 45f * k + 20f, 0f) * Vector3.forward * 6f + Vector3.down * 0.7f;
                    seen = !Physics.Linecast(mid + (eye - mid).normalized * 2.6f, eye, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && !Physics.CheckSphere(eye, 0.3f, LR2Layers.EnvironmentMask);
                }
                if (!seen || walls.Count == 0) continue;
                _drawer.pose = Toward(eye, mid + Vector3.down * 0.9f);
                yield return Frames(50);
                yield return Shot("roof_before", 0f);
                int blasts = 0;
                for (int round = 0; round < 3 && roof.CanBeDamaged; round++)
                    for (int k = round; k < walls.Count && roof.CanBeDamaged; k += 4)
                    {
                        Vector3 inward = mid - walls[k];
                        inward.y = 0f;
                        WallBreach.OnBlast(walls[k] + Vector3.down * (0.5f + 0.6f * round) + inward.normalized * 0.4f, 1f);
                        blasts++;
                        for (float to = Time.time + 0.35f; Time.time < to;) yield return null;
                    }
                yield return Shot("roof_walls", 0f);
                float start = Time.time;
                foreach (float when in new[] { 0.25f, 0.6f, 1.2f, 3f })
                {
                    while (Time.time - start < when) yield return null;
                    yield return Shot("roof_fall_" + Mathf.RoundToInt(when * 20f).ToString("00"), 0f);
                }
                Debug.Log($"[LR2] PAIR SHOTS roof: {roof.name} after {blasts} blasts, down {!roof.CanBeDamaged}");
                break;
            }
            _drawer.pose = null;
        }
    }
}
