using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// Research edition only: <c>-lr2GunNumbers file.json</c> lays numbers over the guns' own, so that a balance can be tried in a
    /// build whose data files are older. The file holds one object for each gun, by the name of its data file or "Roster_Smg" and so
    /// on, with the field names of <see cref="WeaponDefinition"/>; what is not named stays. <c>Tools/gun_balance.py --json</c> writes
    /// one from the data files. The MK18 is the measure of all guns and is never changed.
    /// </summary>
    public static class LR2GunNumbers
    {
        private static string s_text;
        private static readonly HashSet<WeaponDefinition> s_done = new HashSet<WeaponDefinition>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_text = null; s_done.Clear(); }

        public static void Read(WeaponDefinition def, string gun)
        {
            if (!LR2Edition.Research || Application.isEditor || def == null || string.IsNullOrEmpty(gun)) return;     // in the editor it would write into the data file
            if (s_text == null)
            {
                s_text = "";
                string path = LR2RunFlags.Text("-lr2GunNumbers", null);
                if (path != null)
                    try { s_text = File.ReadAllText(path); }
                    catch (Exception e) { Debug.LogWarning("[LR2] GUN NUMBERS not read: " + e.Message); }
            }
            if (s_text.Length == 0 || gun == "WD_Mk18" || !s_done.Add(def)) return;
            int at = s_text.IndexOf("\"" + gun + "\"", StringComparison.Ordinal);
            int from = at < 0 ? -1 : s_text.IndexOf('{', at);
            if (from < 0) return;
            int to = from, deep = 0;
            for (; to < s_text.Length; to++)
            {
                if (s_text[to] == '{') deep++;
                else if (s_text[to] == '}' && --deep == 0) break;
            }
            if (to >= s_text.Length) { Debug.LogWarning("[LR2] GUN NUMBERS " + gun + ": a bracket is missing"); return; }
            JsonUtility.FromJsonOverwrite(s_text.Substring(from, to - from + 1), def);
            Debug.Log($"[LR2] GUN NUMBERS {gun}: {def.rpm:0} a minute, {def.damageSteps[0].damage:0.##} to {def.damageSteps[0].maxDistance:0.##} m, climb {def.recoilKick.climb:0.##}");
        }
    }
}
