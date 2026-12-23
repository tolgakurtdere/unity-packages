using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace TK.Localization
{
    /// <summary>
    /// Locale selection + persistence over Unity Localization. The start picks the saved choice if still available,
    /// else Unity's startup choice (its Locale Selectors), else the first available, and saves nothing: only a change
    /// the player asks for is saved. <see cref="OnLocaleChanged"/> comes once the language's tables are in.
    /// <para>One change runs at a time, since Unity drops a load that another change overtakes. A change asked for
    /// meanwhile waits, the last one alone, and the ones it replaces end as
    /// <see cref="LocaleChangeResult.Superseded"/>. A load of tables that never ends holds the changes after it.</para>
    /// <para>With <see cref="LocaleFonts"/>, a language comes in with its fonts: they load before Unity is switched,
    /// every text wears them before <see cref="OnLocaleChanged"/>, and those of the language before are let go after
    /// it.</para>
    /// Main-thread-affine. Never throws on an unknown code.
    /// </summary>
    public sealed class LocaleService
    {
        private readonly ILocalePersistence _persistence;
        private readonly ILocaleSettings _settings;
        private readonly LocaleFonts _fonts;
        private readonly TableReference[] _stringTables;

        private Change _running;
        private Change _next;
        private Locale _before; // the language in force when the first of the changes that run in a row began
        private LocaleChangeResult? _told; // how the language last told is, since InitializeAsync was called
        private LocaleFonts.Set _taken; // the fonts of the change that runs, until it is told
        private bool _takenMayBeWorn; // Unity has had their language: a LocalizedTmpText wears them with its words
        private readonly List<LocaleFonts.Set> _leaving = new(); // fonts that a text may wear yet, though their change failed
        private TaskCompletionSource<bool> _asked; // while the fonts load: ends as another change is asked for

        public LocaleService(ILocalePersistence persistence) : this(persistence, Array.Empty<TableReference>()) { }

        /// <param name="persistence">Where the player's choice is kept.</param>
        /// <param name="stringTables">
        /// The string tables a language must have. A change waits for them, whatever Unity preloads, and ends as
        /// <see cref="LocaleChangeResult.NotLoaded"/> where one is missing. Without them the service can only ask
        /// whether Unity's initialization succeeded, and it does even where a table failed to load.
        /// </param>
        public LocaleService(ILocalePersistence persistence, params TableReference[] stringTables)
            : this(persistence, new UnityLocaleSettings(), stringTables) { }

        /// <param name="persistence">Where the player's choice is kept.</param>
        /// <param name="fonts">
        /// The fonts of the languages that need their own. A change waits for them before it switches, and ends as
        /// <see cref="LocaleChangeResult.FontsNotLoaded"/> where one does not load.
        /// </param>
        /// <param name="stringTables">The string tables a language must have.</param>
        public LocaleService(ILocalePersistence persistence, LocaleFonts fonts, params TableReference[] stringTables)
            : this(persistence, new UnityLocaleSettings(), fonts, stringTables) { }

        internal LocaleService(ILocalePersistence persistence, ILocaleSettings settings, params TableReference[] stringTables)
            : this(persistence, settings, new LocaleFonts(), stringTables) { }

        internal LocaleService(ILocalePersistence persistence, ILocaleSettings settings, LocaleFonts fonts, params TableReference[] stringTables)
        {
            _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
            _stringTables = stringTables ?? Array.Empty<TableReference>();
        }

        /// <summary>
        /// Raised once for each change that ended as <see cref="LocaleChangeResult.Changed"/>, when the language's
        /// tables are in, and once by the start. A change asked for in a handler runs after this one.
        /// </summary>
        public event Action<Locale> OnLocaleChanged;

        /// <summary>
        /// The locales of the project. Read it once <see cref="InitializeAsync"/> has ended: before that Unity loads
        /// them in a blocking call, and on WebGL, which has none, it logs an error and the list is not complete.
        /// </summary>
        public IReadOnlyList<Locale> Available => _settings.Available;

        /// <summary>
        /// The locale selected in Unity Localization: while a change runs, the new one, its tables not in yet. Read
        /// it, <see cref="CurrentCulture"/> and <see cref="IsRtl"/> once <see cref="InitializeAsync"/> has ended:
        /// before that Unity waits for its locales in a blocking call, which throws on WebGL.
        /// </summary>
        public Locale Current => _settings.Selected;

        public CultureInfo CurrentCulture =>
            Current ? Current.Identifier.CultureInfo : CultureInfo.InvariantCulture;
        public bool IsRtl => CurrentCulture.TextInfo.IsRightToLeft;

        /// <summary>True while no choice of the player's is saved, so each start follows the device's language.</summary>
        public bool FollowsDevice => string.IsNullOrEmpty(_persistence.Load());

        /// <summary>
        /// The start: initializes Unity Localization in the saved choice's language, else the startup choice's, and
        /// ends once its tables are in. Call it before anything uses Unity Localization, so that one language alone
        /// is loaded. A change asked for meanwhile decides instead, and this ends after it; if that change fails, the
        /// start's language is told. Where the tables did not load it says so, and still raises
        /// <see cref="OnLocaleChanged"/>: there is no language before to keep. The language's fonts load beside its
        /// tables; where they do not, the project's own language comes in, else the first available, and the saved
        /// choice stays for the next start. A language whose fonts or tables are not in wears the fallback fonts.
        /// </summary>
        public async Task<LocaleChangeResult> InitializeAsync()
        {
            _told = null;
            LocaleChangeResult result;
            bool isStart;
            do
            {
                isStart = _running == null;
                var change = isStart ? Ask(new Change(Kind.Start)) : _next ?? _running;
                result = await change.Ended.Task;
            } while (_running != null || (!isStart && _told == null)); // the changes told nothing: it is the start's turn

            return _told ?? result;
        }

        /// <summary>
        /// Changes to the player's choice and ends once its tables are in, saved and told. See
        /// <see cref="LocaleChangeResult"/> for the other ends; none of them saves or raises the event.
        /// </summary>
        public Task<LocaleChangeResult> SetLocaleAsync(string localeCode) =>
            Ask(new Change(Kind.Choice) { Code = localeCode }).Ended.Task;

        /// <inheritdoc cref="SetLocaleAsync(string)"/>
        public Task<LocaleChangeResult> SetLocaleAsync(Locale locale)
        {
            if (!locale) throw new ArgumentNullException(nameof(locale));
            return Ask(new Change(Kind.Choice) { Locale = locale }).Ended.Task;
        }

        /// <summary>
        /// Goes back to the device's language: clears the saved choice and changes to what Unity's startup selectors
        /// choose now, else the first available. It ends as <see cref="SetLocaleAsync(string)"/> does; where it fails,
        /// the saved choice stays.
        /// </summary>
        public Task<LocaleChangeResult> FollowDeviceAsync() => Ask(new Change(Kind.Device)).Ended.Task;

        /// <summary>
        /// <see cref="SetLocaleAsync(string)"/> without the wait: false if the code is not available, else the change
        /// has begun (or waits for the one that runs). A failure is logged. While Unity still loads its locales, at
        /// the start, any code that is not empty answers true, and one that turns out not to be available is logged.
        /// </summary>
        public bool SetLocale(string localeCode)
        {
            if (string.IsNullOrEmpty(localeCode)) return false;
            if (_settings.LocalesKnown && !Find(Available, localeCode)) return false;
            LogIfNotAvailable(SetLocaleAsync(localeCode), localeCode);
            return true;
        }

        /// <summary><see cref="SetLocaleAsync(Locale)"/> without the wait. A failure is logged.</summary>
        public void SetLocale(Locale locale) => SetLocaleAsync(locale);

        private static async void LogIfNotAvailable(Task<LocaleChangeResult> change, string localeCode)
        {
            if (await change == LocaleChangeResult.NotAvailable)
                Debug.LogWarning($"[LocaleService] '{localeCode}' is not available: nothing changed.");
        }

        private enum Kind { Start, Choice, Device }

        private sealed class Change
        {
            public readonly Kind Kind;
            public readonly TaskCompletionSource<LocaleChangeResult> Ended = new();
            public string Code;
            public Locale Locale;

            public Change(Kind kind) => Kind = kind;
        }

        private Change Ask(Change change)
        {
            if (_running == null)
            {
                RunAsync(change);
            }
            else if (_settings.LocalesKnown && !Exists(change))
            {
                change.Ended.TrySetResult(LocaleChangeResult.NotAvailable); // no change at all: it replaces none
            }
            else
            {
                var replaced = _next;
                _next = change;
                replaced?.Ended.TrySetResult(LocaleChangeResult.Superseded);
                _asked?.TrySetResult(true); // last: the change that runs may end in here
            }

            return change;
        }

        // Runs a change and the ones asked for meanwhile, one after another. Nothing awaits it: it never throws.
        private async void RunAsync(Change change)
        {
            while (change != null)
            {
                _running = change;
                LocaleChangeResult result;
                try
                {
                    result = await AttemptAsync(change);
                    await SettleAsync(result);
                    if (_next == null) LetLeavingGo();
                }
                catch (OperationCanceledException)
                {
                    // Play has ended in the editor. What waits for these changes is gone with its scene: they stay
                    // open, so that no code after an await runs, and a service that lives on can begin anew.
                    _running = _next = null;
                    _before = null;
                    _taken = null;
                    _leaving.Clear();
                    return;
                }

                // The next one first: a continuation may ask for another change.
                var next = _next;
                _next = null;
                _running = next;
                if (next == null) _before = null;
                change.Ended.TrySetResult(result);
                change = next;
            }
        }

        private async Task<LocaleChangeResult> AttemptAsync(Change change)
        {
            LocaleChangeResult result;
            try
            {
                result = change.Kind == Kind.Start ? await StartAsync() : await ChangeAsync(change);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Debug.LogException(exception);
                result = LocaleChangeResult.NotLoaded;
            }

            LetTakenGo();
            return result;
        }

        private void Take(Locale locale)
        {
            LetTakenGo();
            _taken = _fonts.Take(locale);
            _takenMayBeWorn = Same(locale, _settings.Selected);
        }

        private void Select(Locale locale)
        {
            _takenMayBeWorn = true;
            _settings.Selected = locale;
        }

        // The fonts of a change that was not told. Those that a text may wear stay until the texts wear what is in force.
        private void LetTakenGo()
        {
            if (_taken == null) return;
            if (_takenMayBeWorn) _leaving.Add(_taken);
            else _fonts.LetGo(_taken);
            _taken = null;
        }

        private void LetLeavingGo()
        {
            if (_leaving.Count == 0) return;
            LocaleFonts.WearAll();
            foreach (var set in _leaving) _fonts.LetGo(set);
            _leaving.Clear();
        }

        // Whether the fonts taken are in. Another change ends the wait: they do not matter any more.
        private async Task<bool> FontsAreInAsync()
        {
            var loaded = _taken.Loaded;
            if (!loaded.IsCompleted && !Overtaken())
            {
                _asked = new TaskCompletionSource<bool>();
                await Task.WhenAny(loaded, _asked.Task);
                _asked = null;
            }

            return loaded.IsCompleted && await loaded;
        }

        // A change that failed, or the ones it replaced, may have left another language selected than the one last
        // told: goes back to that one, unless another change waits.
        private async Task SettleAsync(LocaleChangeResult result)
        {
            var before = _before;
            if (result == LocaleChangeResult.Changed) _before = null;
            else if (before && !Overtaken() && !Same(before, _settings.Selected))
            {
                try
                {
                    _settings.Selected = before;
                    await _settings.LoadAsync(_stringTables);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    Debug.LogException(exception);
                }
            }
        }

        // Whether another change waits. An unknown code asked for before the locales were known ends here.
        private bool Overtaken()
        {
            if (_next != null && !Exists(_next))
            {
                var unknown = _next;
                _next = null;
                unknown.Ended.TrySetResult(LocaleChangeResult.NotAvailable);
            }

            return _next != null;
        }

        private bool Exists(Change change) =>
            change.Kind != Kind.Choice || change.Locale || Find(Available, change.Code);

        private async Task<LocaleChangeResult> StartAsync()
        {
            _settings.AskFirst(LoadOrNone);
            try
            {
                Take(await _settings.ChosenAsync()); // the fonts load beside the tables
                await _settings.InitializeAsync();
            }
            finally
            {
                _settings.AskFirst(null);
            }

            // Unity has chosen already, unless something started it before this or the choice is not available.
            var startup = _settings.Selected;
            var chosen = Find(Available, LocaleSelection.Choose(LoadOrNone(), CodeOf(startup), ToCodes(Available)));
            if (!chosen) return LocaleChangeResult.NotAvailable;
            if (CodeOf(chosen) == CodeOf(startup)) chosen = startup; // Unity's own pick, where two share the code
            if (!Same(chosen, _taken.Locale)) Take(chosen);
            if (!Same(chosen, startup)) Select(chosen);

            var loaded = await _settings.LoadAsync(_stringTables);
            var fontsAreIn = await FontsAreInAsync();
            if (Overtaken() || !Same(_settings.Selected, chosen)) return LocaleChangeResult.Superseded;

            var result = LocaleChangeResult.Changed;
            if (!fontsAreIn)
            {
                result = LocaleChangeResult.FontsNotLoaded;
                var failed = CodeOf(chosen);
                var own = Find(Available, LocaleSelection.Choose(null, CodeOf(_settings.Default), ToCodes(Available)));
                if (!Same(own, chosen))
                {
                    chosen = own;
                    Take(chosen);
                    Select(chosen);
                    loaded = await _settings.LoadAsync(_stringTables);
                    fontsAreIn = await FontsAreInAsync();
                    if (Overtaken() || !Same(_settings.Selected, chosen)) return LocaleChangeResult.Superseded;
                }

                Debug.LogWarning($"[LocaleService] The fonts of '{failed}' did not load: the start is in '{CodeOf(chosen)}'" +
                                 (fontsAreIn ? "." : ", in the fallback fonts."));
            }

            if (!loaded)
            {
                if (result == LocaleChangeResult.Changed) result = LocaleChangeResult.NotLoaded;
                Debug.LogWarning($"[LocaleService] The tables of '{CodeOf(chosen)}' did not load.");
            }

            // Not saved: a later launch on another device language follows it.
            Tell(chosen, result, loaded && fontsAreIn);
            return result;
        }

        // A saved choice that cannot be read must not cost the game its start, nor throw inside Unity's own.
        private string LoadOrNone()
        {
            try
            {
                return _persistence.Load();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
        }

        private async Task<LocaleChangeResult> ChangeAsync(Change change)
        {
            await _settings.InitializeAsync();
            var selected = _settings.Selected;
            if (!_before) _before = selected;

            var saved = _persistence.Load();
            var locale = Resolve(change, saved);
            if (!locale) return LocaleChangeResult.NotAvailable;

            Take(locale);
            var fontsAreIn = await FontsAreInAsync();
            if (!Same(_settings.Selected, selected)) return SupersededElsewhere();
            if (Overtaken()) return LocaleChangeResult.Superseded;
            if (!fontsAreIn)
            {
                Debug.LogWarning($"[LocaleService] The fonts of '{CodeOf(locale)}' did not load: '{CodeOf(_before)}' stays.");
                return LocaleChangeResult.FontsNotLoaded;
            }

            Select(locale);
            var loaded = await _settings.LoadAsync(_stringTables);
            if (!Same(_settings.Selected, locale)) return SupersededElsewhere();

            if (Overtaken()) return LocaleChangeResult.Superseded;
            if (!loaded)
            {
                Debug.LogWarning($"[LocaleService] The tables of '{CodeOf(locale)}' did not load: '{CodeOf(_before)}' stays.");
                return LocaleChangeResult.NotLoaded;
            }

            _persistence.Save(change.Kind == Kind.Device ? null : CodeOf(locale));
            Tell(locale, LocaleChangeResult.Changed, true);
            return LocaleChangeResult.Changed;
        }

        // Set on Unity itself meanwhile: that one is in force now.
        private LocaleChangeResult SupersededElsewhere()
        {
            _before = null;
            return LocaleChangeResult.Superseded;
        }

        private Locale Resolve(Change change, string saved)
        {
            if (change.Kind == Kind.Choice) return change.Locale ? change.Locale : Find(Available, change.Code);

            // Cleared while they are asked: a game may have a startup selector of its own that reads the saved choice.
            // It is cleared for good once the language is in.
            var hadChoice = !string.IsNullOrEmpty(saved);
            if (hadChoice) _persistence.Save(null);
            try
            {
                var startup = CodeOf(_settings.AskStartupSelectors());
                return Find(Available, LocaleSelection.Choose(null, startup, ToCodes(Available)));
            }
            finally
            {
                if (hadChoice) _persistence.Save(saved);
            }
        }

        // The texts wear the fonts first, since a screen may measure its words as it writes them; the old fonts go last,
        // since a screen may have made something of them. A language that is not whole is in the fallback fonts.
        private void Tell(Locale locale, LocaleChangeResult result, bool whole)
        {
            var before = _fonts.Wear(locale, whole ? _taken : null);
            if (whole) _taken = null;
            _told = result;
            Raise(locale);
            _fonts.LetGo(before);
        }

        // One screen that fails must not keep the others' words, or the next change, waiting.
        private void Raise(Locale locale)
        {
            if (OnLocaleChanged == null) return;
            foreach (var handler in OnLocaleChanged.GetInvocationList())
            {
                try { ((Action<Locale>)handler)(locale); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
        }

        // As Unity compares them: a pseudo-locale has the code of the language it stands for, under another name.
        internal static bool Same(Locale a, Locale b) =>
            a && b ? a == b || (a.name == b.name && CodeOf(a) == CodeOf(b)) : !a && !b;

        private static string CodeOf(Locale locale) => locale ? locale.Identifier.Code : null;

        internal static Locale Find(IReadOnlyList<Locale> locales, string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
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
