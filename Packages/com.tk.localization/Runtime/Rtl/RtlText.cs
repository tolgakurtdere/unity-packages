namespace TK.Localization
{
    /// <summary>
    /// Public RTL text utilities. IsRtl detects RTL content; Fix shapes Arabic/Farsi (glyphs, tashkeel,
    /// ligatures) and preserves rich-text tags, in the order TMP's right-to-left mode expects. To write a string
    /// to a TMP_Text, use <see cref="TmpRtl.SetText"/>, which pairs the shaped text with that mode.
    /// Main-thread-affine (reuses a static buffer, matching the reference). Pure — no Unity Localization dependency.
    /// </summary>
    public static class RtlText
    {
        // Reuse a static buffer like the reference (main-thread only).
        // RtlStringBuilder has no char[] ctor; the int-capacity ctor pre-sizes the backing array
        // (it grows automatically when needed).
        private static readonly RtlStringBuilder s_buffer = new RtlStringBuilder(512);

        /// <summary>
        /// Returns true when <paramref name="text"/> should be shaped and laid out right-to-left: its first letter
        /// (outside rich-text tags) is Arabic or Hebrew. A string that starts with a Latin letter is left-to-right,
        /// as a paragraph is under the Unicode bidi rule, and is not shaped.
        /// </summary>
        public static bool IsRtl(string text)
        {
            return !string.IsNullOrEmpty(text) && RtlTextUtils.IsRTLInput(text);
        }

        /// <summary>
        /// Shapes Arabic/Farsi text for display: fixes glyph forms, restores tashkeel, resolves ligatures and
        /// preserves rich-text tags, keeping the first letter first, for a TMP_Text with
        /// <c>isRightToLeftText</c> set (which places it rightmost). In a left-to-right box it reads backwards.
        /// Non-RTL input (including null/empty) is returned unchanged — mirroring the reference's
        /// <c>FontLocalizer</c>, which only shapes when <see cref="IsRtl"/> is true and passes LTR text through.
        /// </summary>
        public static string Fix(string text)
        {
            if (!IsRtl(text)) return text;
            s_buffer.Clear();
            RtlSupport.FixRTL(text, s_buffer, farsi: true, fixTextTags: true, preserveNumbers: true);
            s_buffer.Reverse();
            return s_buffer.ToString();
        }
    }
}
