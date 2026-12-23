using UnityEngine;

namespace TK.Localization.Samples.IntegrationExamples
{
    /// <summary>
    /// The one-time locale bootstrap you run at startup. It constructs a <see cref="LocaleService"/> over a
    /// <see cref="PlayerPrefsLocalePersistence"/> and awaits <see cref="LocaleService.InitializeAsync"/>,
    /// which selects the player's saved choice (if still available) → Unity's startup choice → first available,
    /// and ends once that language's tables are in; it saves nothing (only the player's own choice is saved).
    ///
    /// Do this once, before anything else uses Unity Localization, so that one language alone is loaded. Keep the <see cref="LocaleService"/> instance around (a field on a bootstrapper,
    /// a service locator, your DI container) and hand it to whatever changes the language — e.g. the
    /// <see cref="LanguageSelectorExample"/>. In-scene <c>FontLocalizer</c> / <c>LocalizedTmpText</c>
    /// components need no reference to it: they change with the language by themselves.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // before the localized components of the first screen are enabled
    public sealed class LocaleBootstrapExample : MonoBehaviour
    {
        // The PlayerPrefs key is the GAME's choice — namespace it to your app so it can't collide with
        // another package's key. The package intentionally has no hardcoded key.
        private const string LocaleKey = "your.game.localeCode";

        // Your String Table Collections: each change of language waits for them and fails where one is missing.
        private const string UiTable = "UI";

        // One for each text style; empty where one font serves all your languages.
        [SerializeField] private LocaleFontMap[] _fontMaps;

        private LocaleFonts _fonts;

        public LocaleService Service { get; private set; }

        private void OnDestroy() => _fonts?.Dispose(); // lets the language's fonts go

        private async void Awake()
        {
            _fonts = new LocaleFonts(_fontMaps);
            Service = new LocaleService(new PlayerPrefsLocalePersistence(LocaleKey), _fonts, UiTable);
            var result = await Service.InitializeAsync();

            Debug.Log($"[LocaleBootstrap] {result}. Current='{Service.Current?.LocaleName}', " +
                      $"IsRtl={Service.IsRtl}, available={Service.Available.Count}.");

            // Now that Available is populated, you can hand Service to your language picker, e.g.:
            //   FindObjectOfType<LanguageSelectorExample>()?.SetService(Service);
        }
    }
}
