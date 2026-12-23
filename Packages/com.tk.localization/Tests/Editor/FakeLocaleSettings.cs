using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace TK.Localization.Tests
{
    // Stands in for Unity Localization: Startup is what its Locale Selectors choose, and a locale's tables load
    // when it is selected. Loads lists every locale whose tables were asked for.
    internal sealed class FakeLocaleSettings : ILocaleSettings
    {
        public readonly List<Locale> Locales = new();
        public readonly List<string> Loads = new();
        public readonly HashSet<string> Missing = new();
        public Locale Startup;
        public bool HoldLoads;
        public bool FailInitialization;
        public bool HoldInitialization;
        public Exception ThrowOnLoad;
        public IReadOnlyList<TableReference> AskedTables;

        private readonly List<(string code, TaskCompletionSource<bool> done)> _held = new();
        private Func<string> _first;
        private Locale _selected;
        private bool _initialized;

        // Unity loads the locales in a blocking call where they are read before that.
        public bool LocalesKnown => !HoldInitialization;
        public IReadOnlyList<Locale> Available =>
            LocalesKnown ? Locales : throw new InvalidOperationException("read before the locales are in: Unity blocks the frame");

        public bool AsksASavedCode => _first != null;

        public Locale Selected
        {
            get => _selected;
            set
            {
                if (_held.Count > 0) throw new InvalidOperationException("a change overtook a load: Unity fails the one before");
                if (ReferenceEquals(_selected, value)) return;
                _selected = value;
                if (value) Loads.Add(value.Identifier.Code);
            }
        }

        private readonly TaskCompletionSource<bool> _initialization = new();

        /// <summary>Ends an initialization that was held.</summary>
        public void EndInitialization()
        {
            HoldInitialization = false;
            Initialize();
            _initialization.SetResult(!FailInitialization);
        }

        // At a start: Unity has chosen its locale, whose tables it still loads.
        public bool HoldPreload;
        private readonly TaskCompletionSource<bool> _preload = new();

        public void EndPreload()
        {
            HoldPreload = false;
            _preload.SetResult(!FailInitialization);
        }

        public async Task<bool> InitializeAsync()
        {
            if (HoldInitialization) await _initialization.Task;
            Initialize();
            if (HoldPreload) await _preload.Task;
            return !FailInitialization;
        }

        public async Task<Locale> ChosenAsync()
        {
            if (HoldInitialization) await _initialization.Task;
            Initialize();
            return Selected;
        }

        public Locale Default { get; set; }

        private void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            var saved = _first?.Invoke();
            var first = Locales.Find(each => each.Identifier.Code == saved);
            Selected = first ? first : Startup;
        }

        public Task<bool> LoadAsync(IReadOnlyList<TableReference> stringTables)
        {
            AskedTables = stringTables;
            if (ThrowOnLoad != null)
            {
                var exception = ThrowOnLoad;
                ThrowOnLoad = null; // once
                throw exception;
            }

            var code = _selected ? _selected.Identifier.Code : null;
            if (!HoldLoads) return Task.FromResult(!FailInitialization && !Missing.Contains(code));
            var done = new TaskCompletionSource<bool>();
            _held.Add((code, done));
            return done.Task;
        }

        /// <summary>Ends the load that runs.</summary>
        public void EndLoad()
        {
            Assert.AreEqual(1, _held.Count, "one load at a time");
            var (code, done) = _held[0];
            _held.Clear();
            done.SetResult(!Missing.Contains(code));
        }

        /// <summary>Play ends while the load runs.</summary>
        public void CancelLoad() => FailLoad(new OperationCanceledException());

        public void FailLoad(Exception exception)
        {
            var (_, done) = _held[0];
            _held.Clear();
            done.SetException(exception);
        }

        /// <summary>The game sets the locale on Unity Localization itself.</summary>
        public void SelectElsewhere(Locale locale) => _selected = locale;

        public void AskFirst(Func<string> savedCode) => _first = savedCode;
        public Action OnAskSelectors;
        public Locale AskStartupSelectors()
        {
            OnAskSelectors?.Invoke();
            return Startup;
        }
    }
}
