using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine.Localization;

namespace TK.Localization
{
    /// <summary>
    /// Locale selection + persistence over Unity Localization. On init picks the saved choice if still available,
    /// else keeps Unity's startup choice (its Locale Selectors), else the first available, and saves nothing:
    /// only <see cref="SetLocale(string)"/> and <see cref="SetLocale(Locale)"/>, the player's own choice, save. Exposes culture/RTL/change-event.
    /// Main-thread-affine. Never throws on an unknown code.
    /// </summary>
    public sealed class LocaleService
    {
        private readonly ILocalePersistence _persistence;
        private readonly ILocaleSettings _settings;

        public LocaleService(ILocalePersistence persistence) : this(persistence, new UnityLocaleSettings()) { }

        internal LocaleService(ILocalePersistence persistence, ILocaleSettings settings)
        {
            _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public event Action<Locale> OnLocaleChanged;

        public IReadOnlyList<Locale> Available => _settings.Available;
        public Locale Current => _settings.Selected;
        public CultureInfo CurrentCulture =>
            Current ? Current.Identifier.CultureInfo : CultureInfo.InvariantCulture;
        public bool IsRtl => CurrentCulture.TextInfo.IsRightToLeft;

        public async Task InitializeAsync()
        {
            await _settings.InitializeAsync();
            var codes = ToCodes(Available);
            var startupLocale = Current; // Unity's choice, region and script included
            var startup = startupLocale ? startupLocale.Identifier.Code : null;
            var chosen = FindAvailable(LocaleSelection.Choose(_persistence.Load(), startup, codes));
            if (!chosen) return;
            if (!ReferenceEquals(chosen, startupLocale))
            {
                _settings.Selected = chosen;
                await _settings.InitializeAsync(); // Unity reloads for the new locale: wait for its tables
            }
            OnLocaleChanged?.Invoke(chosen); // not saved: a later launch on another device language follows it
        }

        public bool SetLocale(string localeCode)
        {
            var locale = FindAvailable(localeCode);
            if (!locale) return false;
            SetLocale(locale);
            return true;
        }

        public void SetLocale(Locale locale)
        {
            if (!locale) throw new ArgumentNullException(nameof(locale));
            _settings.Selected = locale;
            _persistence.Save(locale.Identifier.Code);
            OnLocaleChanged?.Invoke(locale);
        }

        private Locale FindAvailable(string code)
        {
            var locales = Available;
            for (var i = 0; i < locales.Count; i++)
                if (locales[i] && locales[i].Identifier.Code == code) return locales[i];
            return null;
        }

        private static IReadOnlyList<string> ToCodes(IReadOnlyList<Locale> locales)
        {
            var codes = new List<string>(locales.Count);
            for (var i = 0; i < locales.Count; i++)
                if (locales[i]) codes.Add(locales[i].Identifier.Code);
            return codes;
        }
    }
}
