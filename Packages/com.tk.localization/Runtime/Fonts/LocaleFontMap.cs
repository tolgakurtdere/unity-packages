using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;

namespace TK.Localization
{
    /// <summary>
    /// The fonts of one text style (a title's bold, a body's medium) by language. The fallback font is a direct
    /// reference and always in memory: make the texts with it. A language that needs another font has an entry, an
    /// Addressables reference that <see cref="LocaleFonts"/> loads with the language.
    /// </summary>
    [CreateAssetMenu(fileName = "LocaleFontMap", menuName = "TK/Localization/Locale Font Map")]
    public sealed class LocaleFontMap : ScriptableObject
    {
        [Tooltip("The font of every language without an entry. Mandatory.")]
        [SerializeField] private TMP_FontAsset _fallbackFont;
        [Tooltip("Optional. Name it where the style has a material of its own, such as an outline.")]
        [SerializeField] private Material _fallbackMaterial;
        [SerializeField] private List<LocaleFontInfo> _entries = new();

        public TMP_FontAsset FallbackFont => _fallbackFont;
        public Material FallbackMaterial => _fallbackMaterial;
        public IReadOnlyList<LocaleFontInfo> Entries => _entries;

        /// <summary>Makes a map from code, for an editor script or a test. It is not saved as an asset.</summary>
        public static LocaleFontMap Create(TMP_FontAsset fallbackFont, Material fallbackMaterial, params LocaleFontInfo[] entries)
        {
            var map = CreateInstance<LocaleFontMap>();
            map._fallbackFont = fallbackFont;
            map._fallbackMaterial = fallbackMaterial;
            if (entries != null) map._entries = new List<LocaleFontInfo>(entries);
            return map;
        }

        /// <summary>The entry of this code, or null: the fallback font.</summary>
        public LocaleFontInfo Find(string localeCode)
        {
            if (string.IsNullOrEmpty(localeCode)) return null;
            foreach (var entry in _entries)
                if (entry != null && entry.HasFont && entry.LocaleCode == localeCode) return entry;
            return null;
        }

        /// <summary>The locale's entry, else that of the first of its own fallbacks that has one, else null: the fallback font.</summary>
        public LocaleFontInfo Resolve(Locale locale)
        {
            if (!locale || _entries.Count == 0) return null;
            var entry = Find(locale.Identifier.Code);
            if (entry != null) return entry;

            foreach (var fallback in locale.GetFallbacks())
            {
                entry = fallback ? Find(fallback.Identifier.Code) : null;
                if (entry != null) return entry;
            }

            return null;
        }
    }
}
