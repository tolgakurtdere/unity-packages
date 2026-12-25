using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace TK.Localization
{
    /// <summary>
    /// Puts a font on a TMP_Text with its material and, for a language that needs it, its mark positions. It leaves the
    /// text direction alone: direction follows each string's content (see <see cref="TmpRtl"/>), since a score or a
    /// Latin word in an RTL locale must still read left-to-right.
    /// </summary>
    public static class TmpFontApplier
    {
        // The font features that place marks: on their letter, and on each other.
        private static readonly OTL_FeatureTag[] s_marks = { OTL_FeatureTag.mark, OTL_FeatureTag.mkmk };

        // Those that were turned on here, by text. They alone are turned off again: a text can have marks of its own.
        private static readonly ConditionalWeakTable<TMP_Text, OTL_FeatureTag[]> s_turnedOn = new();

        /// <param name="material">None: the font's own.</param>
        /// <param name="positionsMarks">
        /// See <see cref="LocaleFontInfo.PositionsMarks"/>. A font put on without it ends what one with it turned on.
        /// </param>
        public static void Apply(TMP_Text text, TMP_FontAsset font, Material material = null, bool positionsMarks = false)
        {
            if (!text || !font) return;
            text.font = font;
            text.fontSharedMaterial = material ? material : font.material;
            if (positionsMarks) TurnMarksOn(text);
            else TurnMarksOff(text);
            ThaiSaraAm.Set(text, positionsMarks);
        }

        /// <summary>
        /// Gives a text the font, the material and the mark positions of another one: for a text that shows a localized
        /// text's words with no component of its own. It does not change with the language: call it again after a change.
        /// </summary>
        public static void Copy(TMP_Text source, TMP_Text target)
        {
            if (!source || !target) return;
            Apply(target, source.font, source.fontSharedMaterial, MarksOf(source).Length == s_marks.Length);
        }

        /// <summary>The marks a text has on are its font's: it is a copy of one that they were turned on for.</summary>
        internal static void TakeMarksAsTurnedOn(TMP_Text text)
        {
            if (!s_turnedOn.TryGetValue(text, out _)) s_turnedOn.Add(text, MarksOf(text));
        }

        private static OTL_FeatureTag[] MarksOf(TMP_Text text) => Array.FindAll(s_marks, text.fontFeatures.Contains);

        private static void TurnMarksOn(TMP_Text text)
        {
            var missing = Array.FindAll(s_marks, each => !text.fontFeatures.Contains(each));
            if (missing.Length == 0) return;
            // A new list: other texts may share the one it has.
            var features = new List<OTL_FeatureTag>(text.fontFeatures);
            // A text saved before there were font features has a 0 alone, which TextMesh Pro turns into its kerning as it
            // wakes. Beside another feature the 0 would stay, and the kerning be lost.
            if (features.Remove(0)) features.Add(OTL_FeatureTag.kern);
            features.AddRange(missing);
            text.fontFeatures = features;
            s_turnedOn.Remove(text);
            s_turnedOn.Add(text, missing);
        }

        private static void TurnMarksOff(TMP_Text text)
        {
            if (!s_turnedOn.TryGetValue(text, out var marks)) return;
            s_turnedOn.Remove(text);
            text.fontFeatures = text.fontFeatures.FindAll(each => Array.IndexOf(marks, each) < 0);
        }
    }
}
