using TMPro;
using UnityEngine;
using UnityEngine.Localization;

namespace TK.Localization
{
    /// <summary>What one text wears: its map's font for a language, else the map's fallback font.</summary>
    internal sealed class TextFont
    {
        private readonly TMP_Text _text;
        private readonly TMP_FontAsset _madeWith;
        private readonly Material _madeWithMaterial;
        private readonly bool _isCopy; // made from a text that wore a language's font

        public TextFont(TMP_Text text)
        {
            _text = text;
            _madeWith = text.font;
            _madeWithMaterial = text.fontSharedMaterial;
            _isCopy = LocaleFonts.IsALanguages(text.font);
            if (LocaleFonts.PositionsMarks(text.font)) TmpFontApplier.TakeMarksAsTurnedOn(text);
        }

        public void Wear(LocaleFontMap map, Locale locale)
        {
            if (LocaleFonts.TryFind(map, locale, out var font, out var material, out var positionsMarks)) TmpFontApplier.Apply(_text, font, material, positionsMarks);
            else WearFallback(map);
        }

        /// <summary>The text has no map any more: it wears what it was made with, or a copy the fallback font of its last map.</summary>
        public void WearAsMade(LocaleFontMap last)
        {
            if (_isCopy || !_madeWith) WearFallback(last);
            else TmpFontApplier.Apply(_text, _madeWith, _madeWithMaterial);
        }

        public void WearFallback(LocaleFontMap map)
        {
            var font = map.FallbackFont;
            if (!font) Debug.LogError($"[TK.Localization] LocaleFontMap '{map.name}' has no fallback font.", map);
            // Made with this font in a material of its own: it is back in that one.
            var material = map.FallbackMaterial;
            if (!material && font == _madeWith) material = _madeWithMaterial;
            TmpFontApplier.Apply(_text, font, material);
        }
    }
}
