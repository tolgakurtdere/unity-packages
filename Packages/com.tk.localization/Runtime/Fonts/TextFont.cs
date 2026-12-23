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

        public TextFont(TMP_Text text)
        {
            _text = text;
            _madeWith = text.font;
            _madeWithMaterial = text.fontSharedMaterial;
        }

        public void Wear(LocaleFontMap map, Locale locale)
        {
            if (LocaleFonts.TryFind(map, locale, out var font, out var material)) TmpFontApplier.Apply(_text, font, material);
            else WearFallback(map);
        }

        public void WearAsMade() => TmpFontApplier.Apply(_text, _madeWith, _madeWithMaterial);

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
