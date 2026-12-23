using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace TK.Localization
{
    /// <summary>
    /// All-in-one localized TMP text: resolves a LocalizedString, writes it to the TMP_Text with the direction
    /// its content needs (RTL content shaped and laid out right-to-left, see <see cref="TmpRtl"/>), and (if a
    /// font map is assigned) puts on the language's font in the same call. Uses LocalizedString.StringChanged,
    /// which fires immediately and on every locale change — no LocalizeStringEvent wiring required.
    /// </summary>
    [AddComponentMenu("TK Localization/Localized TMP Text")]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class LocalizedTmpText : MonoBehaviour, ILanguageText
    {
        [SerializeField] private LocalizedString _string;
        [SerializeField] private LocaleFontMap _map;   // optional

        private TMP_Text _text;
        private TextFont _font;

        private void OnEnable()
        {
            FindText();
            _string.StringChanged += OnStringChanged;
        }

        private void OnDisable()
        {
            _string.StringChanged -= OnStringChanged;
        }

        private void OnDestroy() => LocaleFonts.Leave(this);

        public void Refresh() => _string.RefreshString();

        // As the language is in force, also while disabled: a text that is off must not keep the old font.
        void ILanguageText.WearLanguage() => Wear(LocaleFonts.LocaleInForce);

        private void OnStringChanged(string value)
        {
            if (!_text) return;
            TmpRtl.SetText(_text, value);
            // The words are the selected locale's, which a change brings in before it is told: its fonts are in by then. At
            // the start they load beside the tables, so words that come first wear the fallback font until it ends.
            if (_map) Wear(LocalizationSettings.SelectedLocale);
        }

        private void Wear(Locale locale)
        {
            if (!_map) return;
            FindText();
            _font ??= new TextFont(_text);
            LocaleFonts.Join(this);
            _font.Wear(_map, locale);
        }

        private void FindText()
        {
            if (!_text) _text = GetComponent<TMP_Text>();
        }
    }
}
