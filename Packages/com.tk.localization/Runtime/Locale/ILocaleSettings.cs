using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

[assembly: InternalsVisibleTo("TK.Localization.Tests")]

namespace TK.Localization
{
    /// <summary>The part of Unity Localization that <see cref="LocaleService"/> uses; a test seam.</summary>
    internal interface ILocaleSettings
    {
        Task InitializeAsync();
        IReadOnlyList<Locale> Available { get; }
        Locale Selected { get; set; }
    }

    /// <summary>The default <see cref="ILocaleSettings"/>: Unity Localization's own settings.</summary>
    internal sealed class UnityLocaleSettings : ILocaleSettings
    {
        public Task InitializeAsync() => LocalizationSettings.InitializationOperation.Task;
        public IReadOnlyList<Locale> Available => LocalizationSettings.AvailableLocales.Locales;

        public Locale Selected
        {
            get => LocalizationSettings.SelectedLocale;
            set => LocalizationSettings.SelectedLocale = value;
        }
    }
}
