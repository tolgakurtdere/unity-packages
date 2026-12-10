using TMPro;

namespace TK.Localization
{
    /// <summary>
    /// Applies a resolved <see cref="LocaleFontInfo"/> to a TMP_Text: font, and material when the info has one.
    /// It leaves the text direction alone: direction follows each string's content (see <see cref="TmpRtl"/>),
    /// since a score or a Latin word in an RTL locale must still read left-to-right.
    /// </summary>
    public static class TmpFontApplier
    {
        public static void Apply(TMP_Text text, LocaleFontInfo info)
        {
            if (!text || !info) return;
            if (info.Font) text.font = info.Font;
            if (info.Material) text.fontSharedMaterial = info.Material;
        }
    }
}
