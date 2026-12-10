using TMPro;

namespace TK.Localization
{
    /// <summary>
    /// Writes a string to a TMP_Text with the direction its content needs. RTL content (see
    /// <see cref="RtlText.IsRtl"/>) is shaped by <see cref="RtlText.Fix"/> and laid out right-to-left; anything
    /// else (Latin, digits, a score, a timer) is written as is, left-to-right. The shaped text is in the order
    /// TMP's right-to-left mode expects, so the text and <c>isRightToLeftText</c> must always change together:
    /// use this for any string you write from code. Main-thread-affine.
    /// </summary>
    public static class TmpRtl
    {
        public static void SetText(TMP_Text text, string value)
        {
            if (!text) return;
            var rtl = RtlText.IsRtl(value);
            text.isRightToLeftText = rtl;
            text.text = rtl ? RtlText.Fix(value) : value;
        }
    }
}
