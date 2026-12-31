using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-25: the replay needs a copy of up to nine soldiers and their guns. Made in one frame they stopped the picture for 60 to 180 ms
    /// at the start of every killcam. Now they are made one by one in the second between the death and the replay, and wait switched off;
    /// <see cref="MakePuppet"/> takes a waiting copy, or makes one when there is none (the soldier has changed the gun since).
    /// Start switch for the old way: <c>-lr2NoKillcamReady</c>.
    /// 12-28: in the last moment before the cut the waiting copies are also switched on, one a frame, far below the map, so that the
    /// cut frame does not have to bring ten soldiers and guns into the picture at once. Off: <c>-lr2NoKillcamWarm</c>.
    /// </summary>
    public sealed partial class KillcamDirector
    {
        [Flags] private enum Copy { None = 0, Body = 1, ShadowsOnly = 2, Flash = 4, Scope = 8 }

        private struct ReadyCopy { public GameObject source, puppet, holder; public Copy kind; public Vector3 at; }   // at: its place before the warming
        private struct ReadyStep { public GameObject source; public Copy kind; public SoldierController hideHead; public SoldierController intactOf; }

        private const float ReadyBudgetMs = 2.5f;       // a frame may begin another copy as long as it is under this
        private const float WarmSeconds = 0.3f;         // before the cut; ten copies at one a frame need 0.17 s at 60 frames a second
        private static readonly Vector3 WarmPlace = new Vector3(0f, -3000f, 0f);
        private static bool? s_warmOn;
        private static bool WarmOn => s_warmOn ??= !LR2RunFlags.HasFlag("-lr2NoKillcamWarm");

        private static readonly List<ReadyCopy> s_ready = new List<ReadyCopy>(20);
        private readonly List<ReadyStep> _readySteps = new List<ReadyStep>(20);
        private int _readyNext;
        private bool _readyPlanned;
        private static bool? s_readyOn;
        private static bool ReadyOn => s_readyOn ??= !LR2RunFlags.HasFlag("-lr2NoKillcamReady");
        private static int s_readyUsed, s_madeLate;
        private static float s_readyWorstMs, s_copyMs, s_stripMs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetReadyStatics() { s_readyOn = null; s_warmOn = null; s_ready.Clear(); }

        /// <summary>Every frame between the death and the replay: the next copies, as far as the frame has room for them.</summary>
        private void GetReady()
        {
            if (!ReadyOn || _killer == null || _victim == null) return;
            if (!_readyPlanned) PlanReady();
            float began = Time.realtimeSinceStartup, ms = 0f;
            while (_readyNext < _readySteps.Count && ms < ReadyBudgetMs)
            {
                var step = _readySteps[_readyNext++];
                if (step.source == null) continue;
                if (step.hideHead != null) step.hideHead.SetHeadHidden(true);
                if (step.intactOf != null) LR2.FX.LR2Dismember.BeginIntactCopy(step.intactOf);
                var p = Prepare(step.source, step.kind, out var holder);
                if (step.intactOf != null) LR2.FX.LR2Dismember.EndIntactCopy(step.intactOf);
                if (step.hideHead != null) step.hideHead.SetHeadHidden(false);
                s_ready.Add(new ReadyCopy { source = step.source, puppet = p, holder = holder, kind = step.kind });
                ms = (Time.realtimeSinceStartup - began) * 1000f;
            }
            s_readyWorstMs = Mathf.Max(s_readyWorstMs, ms);
            if (ms <= 0f && WarmOn && _startAt - Time.time < WarmSeconds) WarmOne();
        }

        /// <summary>The next waiting copy wakes, out of anybody's sight (a gun with the scope picture waits for the cut: its cameras).</summary>
        private void WarmOne()
        {
            for (int i = 0; i < s_ready.Count; i++)
            {
                var r = s_ready[i];
                if (r.holder == null || r.puppet == null || (r.kind & Copy.Scope) != 0) continue;
                var t = r.puppet.transform;
                t.SetParent(null, true);
                Destroy(r.holder);
                r.holder = null;
                r.at = t.position;
                t.position = r.at + WarmPlace;
                r.puppet.SetActive(true);
                s_ready[i] = r;
                return;
            }
        }

        /// <summary>Killer and victim first, then the others, nearest to the killer first: the order and the limits of BuildExtras.</summary>
        private void PlanReady()
        {
            _readyPlanned = true;
            _readyNext = 0;
            _readySteps.Clear();
            var kRoot = VisualRoot(_killer);
            var vRoot = VisualRoot(_victim);
            if (kRoot == null || vRoot == null) return;
            Add(kRoot.gameObject, Copy.Body | Copy.ShadowsOnly, _killer, _killer);
            Add(Gun(_killer, false), Copy.Flash | Copy.Scope, null, null);
            Add(vRoot.gameObject, Copy.Body, null, _victim);
            Add(Gun(_victim, false), Copy.Flash, null, null);
            if (!replayOtherSoldiers || maxReplayExtraSoldiers <= 0) return;
            Vector3 at = _killer.transform.position;
            _extraCandidates.Clear();
            foreach (var kv in _poses)
            {
                var sc = kv.Key;
                if (sc == null || sc == _killer || sc == _victim || !sc.isActiveAndEnabled) continue;
                float d2 = (sc.transform.position - at).sqrMagnitude;
                if (d2 <= extraSoldierRange * extraSoldierRange) _extraCandidates.Add(new ReplayActor { sc = sc, score = d2 });
            }
            _extraCandidates.Sort(ByScore);
            for (int i = 0; i < _extraCandidates.Count && i < maxReplayExtraSoldiers; i++)
            {
                var sc = _extraCandidates[i].sc;
                var root = VisualRoot(sc);
                if (root == null) continue;
                Add(root.gameObject, Copy.Body, null, sc);
                Add(Gun(sc, true), Copy.Flash, null, null);
            }
            _extraCandidates.Clear();

            void Add(GameObject source, Copy kind, SoldierController hideHead, SoldierController intactOf)
            {
                if (source != null) _readySteps.Add(new ReadyStep { source = source, kind = kind, hideHead = hideHead, intactOf = intactOf });
            }
            GameObject Gun(SoldierController sc, bool dropped)
            {
                var gun = sc.ActiveFirearm;
                return gun != null ? gun.gameObject : dropped ? sc.DroppedWeapon : null;
            }
        }

        private static bool TakeReady(GameObject source, Copy kind, out GameObject puppet, out GameObject holder)
        {
            for (int i = 0; i < s_ready.Count; i++)
            {
                var r = s_ready[i];
                if (r.source != source || r.kind != kind || r.puppet == null) continue;
                s_ready.RemoveAt(i);
                if (r.holder == null) r.puppet.transform.position = r.at;
                puppet = r.puppet;
                holder = r.holder;
                s_readyUsed++;
                return true;
            }
            puppet = holder = null;
            s_madeLate++;
            return false;
        }

        /// <summary>Copies nobody took (a soldier who left the range, a gun that was changed, a death without a replay).</summary>
        private void DropReady()
        {
            for (int i = 0; i < s_ready.Count; i++)
            {
                var r = s_ready[i];
                if (r.holder != null) Destroy(r.holder);
                else if (r.puppet != null) Destroy(r.puppet);
            }
            s_ready.Clear();
            _readySteps.Clear();
            _readyNext = 0;
            _readyPlanned = false;
        }

        /// <summary>The copy without the guns a soldier's body carries: they are copied on their own, and taking hundreds of parts off them first was wasted.</summary>
        private static void DropCarried(GameObject body)
        {
            if (body.GetComponent<LR2BoneMap>() == null) return;     // only this body finds its bones by name; the others count them
            foreach (var item in body.GetComponentsInChildren<LR2Item>(true))
                if (item != null && item.gameObject != body) DestroyImmediate(item.gameObject);
        }

        // ---- the killer's knife (F): it stands in for the gun while it was in the hands
        private GameObject _killerKnife;

        private void MakeKnife()
        {
            bool any = false;
            for (int i = 0; i < _killerPoseReplay.Count && !any; i++) any = _killerPoseReplay[i].hasKnife;
            if (!any) return;
            foreach (var item in _killer.Items)
                if (item is LR2Melee) { _killerKnife = MakePuppet(item.gameObject, "KillcamPuppet_KillerKnife", false); break; }
            if (_killerKnife != null) _killerKnife.SetActive(false);
        }

        private void ReplayKnife(float time)
        {
            if (_killerKnife == null || _killerPoseReplay.Count == 0) return;
            var list = _killerPoseReplay;
            int i = list.Count - 1;
            while (i > 0 && list[i].time > time) i--;
            var a = list[i];
            if (_killerKnife.activeSelf != a.hasKnife) _killerKnife.SetActive(a.hasKnife);
            if (!a.hasKnife) return;
            var b = i + 1 < list.Count && list[i + 1].hasKnife ? list[i + 1] : a;
            float t = b != a ? Mathf.InverseLerp(a.time, b.time, time) : 0f;
            _killerKnife.transform.SetPositionAndRotation(Vector3.Lerp(a.knifePos, b.knifePos, t), Quaternion.Slerp(a.knifeRot, b.knifeRot, t));
        }

        // ---- which component types another component's type asks for (asked for every script of every copy)
        private static readonly Dictionary<Type, Type[]> s_required = new Dictionary<Type, Type[]>(64);

        private static Type[] RequiredBy(Type type)
        {
            if (s_required.TryGetValue(type, out var list)) return list;
            var found = new List<Type>(4);
            foreach (RequireComponent rc in type.GetCustomAttributes(typeof(RequireComponent), true))
            {
                if (rc.m_Type0 != null) found.Add(rc.m_Type0);
                if (rc.m_Type1 != null) found.Add(rc.m_Type1);
                if (rc.m_Type2 != null) found.Add(rc.m_Type2);
            }
            return s_required[type] = found.ToArray();
        }

        private static readonly List<Component> s_onObject = new List<Component>(16);

        private static bool IsRequiredByOther(Component c)
        {
            c.GetComponents(s_onObject);
            for (int i = 0; i < s_onObject.Count; i++)
            {
                var other = s_onObject[i];
                if (other == null || other == c) continue;
                foreach (var t in RequiredBy(other.GetType()))
                    if (t.IsInstanceOfType(c)) return true;
            }
            return false;
        }

        private static string ReadyReport()
        {
            string s = FormattableString.Invariant(
                $", copies made ahead {s_readyUsed}, at the start {s_madeLate}, most in a frame ahead {s_readyWorstMs:0.0} ms, copying {s_copyMs:0.0} ms, stripping {s_stripMs:0.0} ms");
            s_readyUsed = s_madeLate = 0;
            s_readyWorstMs = s_copyMs = s_stripMs = 0f;
            return s;
        }
    }
}
