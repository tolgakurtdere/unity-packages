using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TK.Localization
{
    /// <summary>The default <see cref="ILocaleSettings"/>: Unity Localization's own settings.</summary>
    internal sealed class UnityLocaleSettings : ILocaleSettings
    {
        private SavedLocaleSelector _first;
        private bool _incomplete; // a table of the selected locale did not load

        // What Unity's own list waits for when it is read: its load, in Play mode alone. Asking starts the load where
        // nothing has yet. A provider of the game's own may have nothing to load.
        public bool LocalesKnown =>
            !Application.isPlaying
            || LocalizationSettings.AvailableLocales is not IPreloadRequired locales
            || locales.PreloadOperation.IsDone;

        public IReadOnlyList<Locale> Available => LocalizationSettings.AvailableLocales.Locales;

        public Locale Selected
        {
            get => LocalizationSettings.SelectedLocale;
            set
            {
                if (value != LocalizationSettings.SelectedLocale) _incomplete = false; // Unity drops every table then
                LocalizationSettings.SelectedLocale = value;
            }
        }

        public Locale Default => LocalizationSettings.ProjectLocale;

        public async Task<Locale> ChosenAsync()
        {
            // The locale is chosen as soon as the locales are in; then the initialization goes on to the tables. The
            // locales are asked for too, for one that was set on Unity itself before they were in.
            await Frames.UntilAsync(() =>
                (LocalizationSettings.InitializationOperation.IsDone || LocalizationSettings.SelectedLocaleAsync.IsDone) && LocalesKnown);
            return LocalizationSettings.SelectedLocaleAsync.Result;
        }

        public async Task<bool> InitializeAsync()
        {
            // Asked again each frame, not awaited: a change of locale made elsewhere drops the operation that
            // runs and starts another. It also ends outside the operation's own callback, where Unity
            // refuses a synchronous load. The locales are asked for too: where one was set on Unity itself before
            // they were in, its initialization ends without them.
            await Frames.UntilAsync(() => LocalizationSettings.InitializationOperation.IsDone && LocalesKnown);
            return LocalizationSettings.InitializationOperation.Status == AsyncOperationStatus.Succeeded;
        }

        public async Task<bool> LoadAsync(IReadOnlyList<TableReference> stringTables)
        {
            if (!await InitializeAsync()) return false;

            var locale = Selected;
            var database = LocalizationSettings.StringDatabase;

            // Tried again without a change of locale. Unity keeps a load that failed and answers with it again until
            // the tables are released, as a change of locale does; then it preloads anew.
            var again = _incomplete;
            _incomplete = false;
            if (again)
            {
                database.ReleaseAllTables();
                var preload = database.PreloadOperation;
                await Frames.UntilAsync(() => !preload.IsValid() || preload.IsDone);
            }

            // Unity's initialization succeeds even where a table failed to load, so each one is asked for.
            var loads = new List<AsyncOperationHandle<StringTable>>(stringTables.Count);
            foreach (var table in stringTables)
                loads.Add(database.GetTableAsync(table, locale));

            var loaded = true;
            foreach (var load in loads)
            {
                await Frames.UntilAsync(() => !load.IsValid() || load.IsDone); // not valid: dropped by a change made elsewhere
                if (!load.IsValid() || !load.Result) loaded = false;
            }

            _incomplete = !loaded;
            if (again && loaded) LocalizationSettings.Instance.ForceRefresh(); // Unity saw no change: what is on screen follows now
            return loaded;
        }

        public void AskFirst(Func<string> savedCode)
        {
            // The list is the settings asset's own, which outlives a Play in the editor: take out what was put in.
            if (_first != null)
            {
                LocalizationSettings.StartupLocaleSelectors.Remove(_first);
                Application.quitting -= StopAsking;
                _first = null;
            }

            if (savedCode == null) return;
            _first = new SavedLocaleSelector(savedCode);
            LocalizationSettings.StartupLocaleSelectors.Insert(0, _first);
            Application.quitting += StopAsking;
        }

        public Locale AskStartupSelectors()
        {
            foreach (var selector in LocalizationSettings.StartupLocaleSelectors)
            {
                var locale = selector?.GetStartupLocale(LocalizationSettings.AvailableLocales);
                if (locale) return locale;
            }

            return null;
        }

        private void StopAsking() => AskFirst(null);

        private sealed class SavedLocaleSelector : IStartupLocaleSelector
        {
            private readonly Func<string> _code;

            public SavedLocaleSelector(Func<string> code) => _code = code;

            public Locale GetStartupLocale(ILocalesProvider availableLocales)
            {
                var code = _code?.Invoke();
                return string.IsNullOrEmpty(code) ? null : LocaleService.Find(availableLocales.Locales, code);
            }
        }
    }
}
