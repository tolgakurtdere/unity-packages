using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace TK.Localization
{
    /// <summary>
    /// All-in-one localized TMP text: resolves a LocalizedString, writes it to the TMP_Text with the direction
    /// its content needs (RTL content shaped and laid out right-to-left, see <see cref="TmpRtl"/>), and (if a
    /// font map is assigned) applies the locale font. Uses LocalizedString.StringChanged, which fires
    /// immediately and on every locale change — no LocalizeStringEvent wiring required.
    /// </summary>
    [AddComponentMenu("TK Localization/Localized TMP Text")]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class LocalizedTmpText : MonoBehaviour
    {
        [SerializeField] private LocalizedString _string;
        [SerializeField] private LocaleFontMap _map;   // optional

        private TMP_Text _text;

        private void OnEnable()
        {
            if (!_text) _text = GetComponent<TMP_Text>();
            _string.StringChanged += OnStringChanged;
        }

        private void OnDisable()
        {
            _string.StringChanged -= OnStringChanged;
        }

        public void Refresh() => _string.RefreshString();

        private void OnStringChanged(string value)
        {
            if (!_text) return;
            TmpRtl.SetText(_text, value);
            if (_map)
                TmpFontApplier.Apply(_text, _map.Resolve(LocalizationSettings.SelectedLocale));
        }
    }
}
