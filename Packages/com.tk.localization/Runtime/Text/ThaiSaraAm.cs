using System.Text;
using TMPro;

namespace TK.Localization
{
    /// <summary>
    /// Draws a Thai tone mark above the circle of a following ำ (sara am), as in น้ำ. That vowel is one character, a
    /// circle and an า, which TextMesh Pro does not take apart: it draws the tone mark over the circle. In its parts, the
    /// circle first, the font's mark positions stack them. The text's own string stays as it is.
    /// </summary>
    internal sealed class ThaiSaraAm : ITextPreprocessor
    {
        private const char SaraAm = '\u0E33', Circle = '\u0E4D', SaraAa = '\u0E32';

        private readonly TMP_Text _text;
        private string _value; // the last one taken apart: a text whose colour fades asks each frame
        private string _drawn;

        private ThaiSaraAm(TMP_Text text) => _text = text;

        /// <summary>A preprocessor of the game's own stays, and the text is drawn without this one.</summary>
        public static void Set(TMP_Text text, bool on)
        {
            var isOn = text.textPreprocessor is ThaiSaraAm;
            if (isOn == on) return;
            if (on && (text.textPreprocessor != null || IsTypedInto(text))) return;
            text.textPreprocessor = on ? new ThaiSaraAm(text) : null;
            text.SetAllDirty(); // TextMesh Pro does not look at the words again for this alone
        }

        // The field finds the caret's place in the string by the characters that are drawn.
        private static bool IsTypedInto(TMP_Text text)
        {
            var field = text.GetComponentInParent<TMP_InputField>(true);
            return field && field.textComponent == text;
        }

        public string PreprocessText(string value)
        {
            var at = Find(value, 0);
            if (at < 0 || !HasParts(_text.font)) return value;
            if (value == _value) return _drawn;

            var drawn = new StringBuilder(value.Length + 8);
            var from = 0;
            for (; at >= 0; at = Find(value, from))
            {
                drawn.Append(value, from, at - from).Append(Circle).Append(value[at]).Append(SaraAa);
                from = at + 2;
            }

            _value = value;
            return _drawn = drawn.Append(value, from, value.Length - from).ToString();
        }

        // The next tone mark with a sara am after it.
        private static int Find(string value, int from)
        {
            if (value == null) return -1;
            for (var at = from; at < value.Length - 1; at++)
                if (value[at] is >= '\u0E48' and <= '\u0E4B' && value[at + 1] == SaraAm) return at;
            return -1;
        }

        // An atlas made from a game's own words may have no circle: better the marks over each other than an empty box.
        private static bool HasParts(TMP_FontAsset font) => font &&
            font.HasCharacter(Circle, tryAddCharacter: true) && font.HasCharacter(SaraAa, tryAddCharacter: true);
    }
}
