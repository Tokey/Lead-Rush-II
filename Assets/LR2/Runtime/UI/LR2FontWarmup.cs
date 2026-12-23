using System.Text;
using LR2.Core;
using TMPro;
using UnityEngine;

namespace LR2.UI
{
    /// <summary>
    /// B290: the fonts of the interface draw a letter into their picture when it is first needed. In a match that was a long frame at the
    /// first kill, the first hit number and the first medal. The usual letters are drawn once while the game starts instead, the
    /// most used ones first so that they share one picture. Not in the editor: there the letters would be saved into the font files.
    /// </summary>
    internal static class LR2FontWarmup
    {
        private const string Usual = "0123456789 ABCDEFGHIJKLMNOPQRSTUVWXYZ.,:-+/%()[]!?'\"#&abcdefghijklmnopqrstuvwxyz=<>*_@\u00b7\u2013\u2014\u2026\u00d7\u00b0\u2019";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Warm()
        {
            if (Application.isEditor || LR2RunFlags.HasFlag("-lr2NoFontWarmup")) return;
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            if (theme == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var said = new StringBuilder("[LR2] B290 letters drawn ahead:");
            TMP_FontAsset one = theme.headingFont, two = theme.bodyFont, three = theme.numberFont;
            Fill(one, said);
            if (two != one) Fill(two, said);
            if (three != one && three != two) Fill(three, said);
            Debug.Log(said.Append(System.FormattableString.Invariant($" {clock.Elapsed.TotalMilliseconds:0} ms")).ToString());
        }

        private static void Fill(TMP_FontAsset font, StringBuilder said)
        {
            if (font == null || font.atlasPopulationMode != AtlasPopulationMode.Dynamic) return;
            font.TryAddCharacters(Usual, out string missing);
            said.Append(' ').Append(font.name).Append(" (").Append(font.characterTable.Count).Append(" in ").Append(font.atlasTextureCount).Append(")");
            if (!string.IsNullOrEmpty(missing)) said.Append(" without ").Append(missing);
            said.Append(',');
        }
    }
}
