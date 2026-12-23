using TMPro;
using UnityEngine;

namespace TK.Localization
{
    /// <summary>
    /// Puts a font on a TMP_Text with its material. It leaves the text direction alone: direction follows each
    /// string's content (see <see cref="TmpRtl"/>), since a score or a Latin word in an RTL locale must still read
    /// left-to-right.
    /// </summary>
    public static class TmpFontApplier
    {
        /// <param name="material">None: the font's own.</param>
        public static void Apply(TMP_Text text, TMP_FontAsset font, Material material = null)
        {
            if (!text || !font) return;
            text.font = font;
            text.fontSharedMaterial = material ? material : font.material;
        }
    }
}
