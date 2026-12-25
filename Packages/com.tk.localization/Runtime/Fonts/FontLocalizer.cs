using TMPro;
using UnityEngine;

namespace TK.Localization
{
    /// <summary>
    /// Puts the font of the language in force on this TMP_Text, and changes it with the language, active or not. The
    /// language is <see cref="LocaleService"/>'s, and its fonts are the ones the service was given
    /// (<see cref="LocaleFonts"/>); before its start has ended the text wears the map's fallback font. It handles the
    /// FONT only: the string is managed elsewhere (e.g. code), and so is its direction. Write strings with
    /// <see cref="SetText"/> or <see cref="TmpRtl.SetText"/>, which shape RTL content and set the direction to match.
    /// Destroy it with its text, not alone: a text left without it keeps a font that leaves memory.
    /// </summary>
    [AddComponentMenu("TK Localization/Font Localizer")]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class FontLocalizer : MonoBehaviour, ILanguageText
    {
        [SerializeField] private LocaleFontMap _map;

        private TMP_Text _text;
        private TextFont _font;
        private TMP_FontAsset _heldFont;
        private Material _heldMaterial;
        private bool _heldPositionsMarks;
#if UNITY_EDITOR
        private string _previewed;
#endif

        /// <summary>
        /// The text's style. Set from code, its font is worn at once; with none, the font the text was made with, or the
        /// last map's fallback font where that was a language's, as on a copy.
        /// </summary>
        public LocaleFontMap Map
        {
            get => _map;
            set
            {
                var had = _map;
                _map = value;
                Apply();
                if (_map || !had) return;
                LocaleFonts.Leave(this);
                if (!_heldFont) _font.WearAsMade(had); // not in a font that leaves with its language
            }
        }

        private void OnEnable() => Apply();

        private void OnDestroy() => LocaleFonts.Leave(this);

        void ILanguageText.WearLanguage() => Apply();

        /// <summary>
        /// Puts on what the text wears now: a held font, else its language's. It does so by itself as it is enabled and
        /// as the language changes; call it to have the font before the object is active.
        /// </summary>
        public void Apply()
        {
            FindText();
            if (_heldFont)
            {
                TmpFontApplier.Apply(_text, _heldFont, _heldMaterial, _heldPositionsMarks);
                return;
            }

            if (!_map) return;
            LocaleFonts.Join(this);
#if UNITY_EDITOR
            if (_previewed != null)
            {
                var entry = _map.Find(_previewed);
                if (entry == null) _font.WearFallback(_map);
                else TmpFontApplier.Apply(_text, entry.Font.editorAsset, entry.HasMaterial ? entry.Material.editorAsset : null, entry.PositionsMarks);
                return;
            }
#endif
            _font.Wear(_map, LocaleFonts.LocaleInForce);
        }

        /// <summary>
        /// The text wears this font whatever the language, until <see cref="FollowLanguage"/>: a language's own name in
        /// a list of languages, for example. Loading and keeping it is the caller's.
        /// </summary>
        /// <param name="material">None: the font's own.</param>
        /// <param name="positionsMarks">For words that need it, such as Thai ones: see <see cref="LocaleFontInfo.PositionsMarks"/>.</param>
        public void HoldFont(TMP_FontAsset font, Material material = null, bool positionsMarks = false)
        {
            _heldFont = font;
            _heldMaterial = material;
            _heldPositionsMarks = positionsMarks;
            Apply();
        }

        /// <summary>Ends <see cref="HoldFont"/>.</summary>
        public void FollowLanguage() => HoldFont(null);

        /// <summary>
        /// Writes <paramref name="value"/> to this text with the direction its content needs (see
        /// <see cref="TmpRtl.SetText"/>). Wire a LocalizeStringEvent's Update String here, or call it from code.
        /// </summary>
        public void SetText(string value)
        {
            FindText();
            TmpRtl.SetText(_text, value);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor only, for tests and previews: the text wears this language's font until <see cref="EndPreview"/>. The
        /// font is the project's asset: nothing is loaded and no locale is selected. The entry is looked up by the code
        /// alone, without the locale's fallbacks. End it before a scene or a prefab is saved: the text would keep a
        /// direct reference to that font, and with it the font in memory.
        /// </summary>
        public void Preview(string localeCode)
        {
            _previewed = localeCode ?? "";
            Apply();
        }

        /// <summary>Editor only: ends <see cref="Preview"/>.</summary>
        public void EndPreview()
        {
            _previewed = null;
            Apply();
        }
#endif

        private void FindText()
        {
            if (_text) return;
            _text = GetComponent<TMP_Text>();
            _font = new TextFont(_text);
        }
    }
}
