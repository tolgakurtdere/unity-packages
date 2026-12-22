using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TK.Localization.Tests
{
    public sealed class LocaleServiceTests
    {
        // Stands in for Unity Localization: Startup is what its Locale Selectors choose, and a locale's tables load
        // when it is selected. Loads lists every locale whose tables were asked for.
        private sealed class FakeLocaleSettings : ILocaleSettings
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

            public Task<bool> InitializeAsync() => HoldInitialization ? _initialization.Task : Initialize();

            private Task<bool> Initialize()
            {
                if (!_initialized)
                {
                    _initialized = true;
                    var saved = _first?.Invoke();
                    var first = Locales.Find(each => each.Identifier.Code == saved);
                    Selected = first ? first : Startup;
                }

                return Task.FromResult(!FailInitialization);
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

        private readonly List<Locale> _created = new();
        private FakeLocaleSettings _settings;
        private Locale _en;
        private Locale _zhTw;

        [SetUp]
        public void SetUp()
        {
            _raised.Clear();
            _settings = new FakeLocaleSettings();
            _en = Make("en");
            _zhTw = Make("zh-TW");
            _settings.Locales.Add(_en);
            _settings.Locales.Add(_zhTw);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var locale in _created) Object.DestroyImmediate(locale);
            _created.Clear();
        }

        private Locale Make(string code)
        {
            var locale = Locale.CreateLocale(code);
            _created.Add(locale);
            return locale;
        }

        [Test]
        public async Task Initialize_WithNoSavedChoice_KeepsUnitysStartupChoice_AndSavesNothing()
        {
            _settings.Startup = _zhTw; // e.g. Unity's System Locale Selector on a Taiwanese device
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_zhTw, _settings.Selected, "a region variant the device asked for");
            Assert.AreEqual(0, persistence.SaveCount, "only the player's own choice is saved");
        }

        [Test]
        public async Task Initialize_WithASavedChoice_SelectsIt_AndSavesNothing()
        {
            _settings.Startup = _zhTw;
            var persistence = new FakeLocalePersistence("en");
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount, "it is saved already");
        }

        [Test]
        public async Task Initialize_WithASavedChoiceNoLongerAvailable_KeepsTheStartupChoice()
        {
            _settings.Startup = _zhTw;
            var persistence = new FakeLocalePersistence("ja");
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual("ja", persistence.Load(), "the player's choice is kept for when it comes back");
            Assert.AreEqual(0, persistence.SaveCount);
        }

        [Test]
        public async Task Initialize_WithAStartupChoiceNotAvailable_SelectsTheFirst()
        {
            _settings.Startup = Make("ja"); // e.g. set by the game before init, not in Available
            var service = new LocaleService(new FakeLocalePersistence(), _settings);

            await service.InitializeAsync();

            Assert.AreSame(_en, _settings.Selected);
        }

        [Test]
        public async Task Initialize_WithNoLocales_SelectsNothing_AndRaisesNothing()
        {
            _settings.Locales.Clear();
            var service = new LocaleService(new FakeLocalePersistence("en"), _settings);
            var raised = 0;
            service.OnLocaleChanged += _ => raised++;

            await service.InitializeAsync();

            Assert.IsNull(_settings.Selected);
            Assert.AreEqual(0, raised);
        }

        [Test]
        public async Task Initialize_WaitsForTheTables_BeforeRaisingTheEvent()
        {
            _settings.Startup = _zhTw;
            _settings.HoldLoads = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            var raised = 0;
            service.OnLocaleChanged += _ => raised++;

            var init = service.InitializeAsync();
            Assert.IsFalse(init.IsCompleted, "the tables are still loading");
            Assert.AreEqual(0, raised);

            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await init);
            Assert.AreEqual(1, raised);
        }

        [Test]
        public async Task Initialize_WithASavedChoice_LoadsThatLanguageAlone()
        {
            _settings.Startup = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence("en"), _settings);

            await service.InitializeAsync();

            CollectionAssert.AreEqual(new[] { "en" }, _settings.Loads);
            Assert.IsFalse(_settings.AsksASavedCode, "the saved choice leaves Unity's selectors once the start is over");
        }

        [Test]
        public async Task Initialize_AfterUnityStartedByItself_StillEndsInTheSavedChoice()
        {
            _settings.Startup = _zhTw;
            await _settings.InitializeAsync(); // e.g. a localized component in the first scene
            var service = new LocaleService(new FakeLocalePersistence("en"), _settings);

            Assert.AreEqual(LocaleChangeResult.Changed, await service.InitializeAsync());

            Assert.AreSame(_en, _settings.Selected);
            CollectionAssert.AreEqual(new[] { "zh-TW", "en" }, _settings.Loads);
        }

        [Test]
        public async Task Initialize_WhereTheTablesDidNotLoad_SaysSo_AndStillRaisesTheEvent()
        {
            _settings.Startup = _zhTw;
            _settings.Missing.Add("zh-TW");
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            var raised = 0;
            service.OnLocaleChanged += _ => raised++;

            LogAssert.Expect(LogType.Warning, new Regex("zh-TW.*did not load"));
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await service.InitializeAsync());

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(1, raised, "there is no language before to keep: the screens must still be written");
        }

        [Test]
        public async Task Initialize_WhereUnitysInitializationFailed_SaysNotLoaded()
        {
            _settings.Startup = _zhTw;
            _settings.FailInitialization = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);

            LogAssert.Expect(LogType.Warning, new Regex("zh-TW.*did not load"));
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await service.InitializeAsync());
        }

        [Test]
        public async Task TheGamesTables_AreTheOnesAskedFor()
        {
            _settings.Startup = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings, "Texts", "Shop");

            await service.InitializeAsync();

            CollectionAssert.AreEqual(new TableReference[] { "Texts", "Shop" }, _settings.AskedTables);
        }

        [Test]
        public async Task Initialize_WithNoStartupChoice_SelectsTheFirstAvailable()
        {
            _settings.Startup = null; // no Locale Selector matched
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
        }

        [Test]
        public async Task Initialize_RaisesOnLocaleChangedOnce_WithTheChosenLocale()
        {
            _settings.Startup = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            var raised = new List<Locale>();
            service.OnLocaleChanged += raised.Add;

            await service.InitializeAsync();

            CollectionAssert.AreEqual(new[] { _zhTw }, raised);
        }

        [Test]
        public void SetLocale_SelectsAndSavesThePlayersChoice()
        {
            _settings.Startup = _zhTw;
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            Assert.IsTrue(service.SetLocale("en"));

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual("en", persistence.Load());
            Assert.AreEqual(1, persistence.SaveCount);
        }

        [Test]
        public void SetLocale_UnknownCode_ReturnsFalse_AndChangesNothing()
        {
            _settings.Startup = _zhTw;
            _settings.InitializeAsync();
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            Assert.IsFalse(service.SetLocale("ja"));

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
        }

        [Test]
        public void SetLocale_BeforeTheLocalesAreKnown_IsAskedFor_WithoutReadingThem()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            service.InitializeAsync();
            Assert.IsTrue(service.SetLocale("en"));
            Assert.IsNull(_settings.Selected, "nothing yet");
            _settings.EndInitialization();

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual("en", persistence.Load());
            CollectionAssert.AreEqual(new[] { "en" }, _raised);
        }

        [Test]
        public void SetLocale_UnknownCode_BeforeTheLocalesAreKnown_IsLogged_AndChangesNothing()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            LogAssert.Expect(LogType.Warning, new Regex("'xx' is not available"));
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            service.InitializeAsync();
            Assert.IsTrue(service.SetLocale("xx"), "nobody can tell yet");
            _settings.EndInitialization();

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised, "the start's");
        }

        [TestCase(null)]
        [TestCase("")]
        public void SetLocale_NoCode_BeforeTheLocalesAreKnown_ReturnsFalse_AndReplacesNoChange(string none)
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);

            service.InitializeAsync();
            var waiting = service.SetLocaleAsync("en");
            Assert.IsFalse(service.SetLocale(none));
            _settings.EndInitialization();

            Assert.AreEqual(LocaleChangeResult.Changed, waiting.Result);
        }

        [Test]
        public void SetLocale_LogsNoUnknownCode_WhereAnotherChangeReplacedIt()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            var logged = new List<string>();
            void Log(string message, string stack, LogType type) => logged.Add(message);
            Application.logMessageReceived += Log;
            try
            {
                service.InitializeAsync();
                service.SetLocale("xx");
                service.SetLocale("en");
                _settings.EndInitialization();
            }
            finally
            {
                Application.logMessageReceived -= Log;
            }

            CollectionAssert.IsEmpty(logged);
        }

        [Test]
        public async Task AServiceThatOutlivesAPlay_ReadsNoLocales_WhileTheNextPlayLoadsThem()
        {
            _settings.Startup = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            await service.InitializeAsync();
            _settings.HoldInitialization = true; // Unity drops its locales as Play ends, and loads them again

            var start = service.InitializeAsync();
            Assert.IsTrue(service.SetLocale("en"));
            _settings.EndInitialization();

            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            Assert.AreSame(_en, _settings.Selected);
        }

        [Test]
        public void UnitysLocales_AreReadAsTheyAre_InEditMode()
        {
            // Unity waits for them in Play mode alone. Asking for its load here would empty the list and fill it again.
            var before = LocalizationSettings.GetInstanceDontCreateDefault();
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            var locales = new LocalesProvider();
            locales.AddLocale(_en);
            settings.SetAvailableLocales(locales);
            try
            {
                LocalizationSettings.Instance = settings;
                var unity = new UnityLocaleSettings();

                Assert.IsTrue(unity.LocalesKnown);
                CollectionAssert.AreEqual(new[] { _en }, unity.Available);
            }
            finally
            {
                LocalizationSettings.Instance = before;
                Object.DestroyImmediate(settings);
            }
        }

        // ── A change that can be awaited ──

        // A service in zh-TW, its loads held from here on, with the events after the start recorded.
        private async Task<LocaleService> Started(FakeLocalePersistence persistence)
        {
            _ja = Make("ja");
            _settings.Locales.Add(_ja);
            _settings.Startup = _zhTw;
            var service = new LocaleService(persistence, _settings);
            await service.InitializeAsync();
            _settings.HoldLoads = true;
            _settings.Loads.Clear();
            _raised.Clear();
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);
            return service;
        }

        private readonly List<string> _raised = new();
        private Locale _ja;

        [Test]
        public async Task SetLocaleAsync_SavesAndRaisesOnceTheTablesAreIn()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            var change = service.SetLocaleAsync("en");
            Assert.IsFalse(change.IsCompleted);
            CollectionAssert.IsEmpty(_raised, "a screen that writes its words now would write the old ones");
            Assert.IsNull(persistence.Load());

            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            CollectionAssert.AreEqual(new[] { "en" }, _raised);
            Assert.AreEqual("en", persistence.Load());
        }

        [Test]
        public async Task SetLocale_AlsoRaisesOnceTheTablesAreIn()
        {
            var service = await Started(new FakeLocalePersistence());

            Assert.IsTrue(service.SetLocale("en"));
            Assert.AreSame(_en, service.Current, "selected at once, as before");
            CollectionAssert.IsEmpty(_raised);

            _settings.EndLoad();

            CollectionAssert.AreEqual(new[] { "en" }, _raised);
        }

        [Test]
        public async Task SetLocaleAsync_UnknownCode_IsNotAvailable()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            Assert.AreEqual(LocaleChangeResult.NotAvailable, await service.SetLocaleAsync("xx"));

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
            CollectionAssert.IsEmpty(_raised);
        }

        [Test]
        public async Task SetLocaleAsync_NullLocale_Throws()
        {
            var service = await Started(new FakeLocalePersistence());

            Assert.Throws<ArgumentNullException>(() => service.SetLocaleAsync((Locale)null));
        }

        [Test]
        public async Task AChangeWhoseTablesDidNotLoad_LeavesTheLanguageBefore()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);
            _settings.Missing.Add("en");

            var change = service.SetLocaleAsync("en");
            LogAssert.Expect(LogType.Warning, new Regex("'en' did not load.*'zh-TW'"));
            _settings.EndLoad();
            Assert.IsFalse(change.IsCompleted, "the language before loads again first");
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await change);
            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
            CollectionAssert.IsEmpty(_raised);
        }

        [Test]
        public async Task AnExceptionInALoad_IsLogged_AndTheNextChangeWorks()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.ThrowOnLoad = new InvalidOperationException("load exploded");
            LogAssert.Expect(LogType.Exception, new Regex("load exploded"));

            var change = service.SetLocaleAsync("en");
            _settings.EndLoad(); // the language before, again
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await change);
            Assert.AreSame(_zhTw, _settings.Selected);

            var next = service.SetLocaleAsync("ja");
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Changed, await next);
        }

        [Test]
        public async Task WherePlayHasEnded_NothingGoesOn()
        {
            var service = await Started(new FakeLocalePersistence());
            var running = service.SetLocaleAsync("en");
            var waiting = service.SetLocaleAsync("ja");

            _settings.CancelLoad();

            Assert.IsFalse(running.IsCompleted, "code after an await must not run in a scene that is gone");
            Assert.IsFalse(waiting.IsCompleted);
            CollectionAssert.AreEqual(new[] { "en" }, _settings.Loads, "nothing is selected after it");

            var next = service.SetLocaleAsync("ja"); // a service that outlives the Play, without a domain reload
            _settings.EndLoad();
            Assert.IsTrue(next.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.Changed, await next);
        }

        [Test]
        public async Task AHandlerThatThrows_IsLogged_AndTheChangeStands()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);
            service.OnLocaleChanged += _ => throw new InvalidOperationException("screen exploded");
            LogAssert.Expect(LogType.Exception, new Regex("screen exploded"));

            var change = service.SetLocaleAsync("en");
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreEqual("en", persistence.Load());
        }

        // ── Changes in a row ──

        [Test]
        public async Task ChangesInARow_KeepTheLastAlone_OneLoadAtATime()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            var first = service.SetLocaleAsync("en");
            var second = service.SetLocaleAsync("zh-TW");
            var third = service.SetLocaleAsync("ja");
            Assert.AreEqual(LocaleChangeResult.Superseded, await second, "it never started");
            Assert.IsFalse(first.IsCompleted);
            Assert.AreSame(_en, _settings.Selected, "nothing overtakes the load that runs");

            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Superseded, await first);
            CollectionAssert.IsEmpty(_raised);

            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Changed, await third);
            CollectionAssert.AreEqual(new[] { "ja" }, _raised);
            CollectionAssert.AreEqual(new[] { "en", "ja" }, _settings.Loads);
            Assert.AreEqual("ja", persistence.Load());
            Assert.AreEqual(1, persistence.SaveCount);
        }

        [Test]
        public async Task ALastChangeThatFails_GoesBackToTheLanguageInForce_NotToTheSupersededOne()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.Missing.Add("ja");
            LogAssert.Expect(LogType.Warning, new Regex("'ja' did not load.*'zh-TW'"));

            service.SetLocale("en");
            var last = service.SetLocaleAsync("ja");
            _settings.EndLoad();
            _settings.EndLoad();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await last);
            Assert.AreSame(_zhTw, _settings.Selected);
        }

        [Test]
        public async Task AChangeAskedForInAHandler_RunsAfterTheOneThatRaisedIt()
        {
            var service = await Started(new FakeLocalePersistence());
            var asked = false;
            service.OnLocaleChanged += _ =>
            {
                if (asked) return;
                asked = true;
                service.SetLocale("ja");
            };

            var first = service.SetLocaleAsync("en");
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Changed, await first);
            _settings.EndLoad();

            CollectionAssert.AreEqual(new[] { "en", "ja" }, _raised);
        }

        [Test]
        public async Task AChangeAskedForAfterAnAwaitedOne_Works()
        {
            var service = await Started(new FakeLocalePersistence());
            async Task<LocaleChangeResult> Two()
            {
                await service.SetLocaleAsync("en");
                return await service.SetLocaleAsync("ja");
            }

            var both = Two();
            _settings.EndLoad();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await both);
            CollectionAssert.AreEqual(new[] { "en", "ja" }, _raised);
        }

        [Test]
        public async Task AnUnknownCode_ReplacesNoOtherChange()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            var first = service.SetLocaleAsync("en");
            var waiting = service.SetLocaleAsync("zh-TW");
            var unknown = service.SetLocaleAsync("xx");
            Assert.IsTrue(unknown.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.NotAvailable, await unknown);
            Assert.IsFalse(waiting.IsCompleted);

            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Superseded, await first);
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Changed, await waiting);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
            Assert.AreEqual("zh-TW", persistence.Load());
        }

        [Test]
        public async Task AnUnknownCode_DuringTheStart_LeavesTheStartsLanguage()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true; // the locales are not known yet
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            var start = service.InitializeAsync();
            var unknown = service.SetLocaleAsync("xx");
            Assert.IsFalse(unknown.IsCompleted);
            _settings.EndInitialization();

            Assert.IsTrue(start.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            Assert.AreEqual(LocaleChangeResult.NotAvailable, await unknown);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        [Test]
        public async Task AChangeThatFails_GoesBackToTheOneThatChangedBefore_InTheSameRow()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.Missing.Add("ja");
            Task<LocaleChangeResult> fromHandler = null;
            service.OnLocaleChanged += _ => fromHandler ??= service.SetLocaleAsync("ja");
            LogAssert.Expect(LogType.Warning, new Regex("'ja' did not load: 'en'"));

            var change = service.SetLocaleAsync("en");
            _settings.EndLoad(); // en is in, and its handler asks for ja
            _settings.EndLoad(); // ja is missing
            _settings.EndLoad(); // en again

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await fromHandler);
            Assert.AreSame(_en, _settings.Selected);
        }

        [Test]
        public async Task AChangeThatFails_GoesBackToTheLocaleSetOnUnityItself_SinceTheLastOne()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.HoldLoads = false;
            _settings.Missing.Add("en");
            LogAssert.Expect(LogType.Warning, new Regex("'en' did not load: 'zh-TW'"));
            LogAssert.Expect(LogType.Warning, new Regex("'en' did not load: 'ja'"));
            await service.SetLocaleAsync("en");
            _settings.SelectElsewhere(_ja);

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await service.SetLocaleAsync("en"));
            Assert.AreSame(_ja, _settings.Selected);
        }

        [Test]
        public async Task AChangeThatFails_GoesBackToTheLocaleSetOnUnityItself_DuringTheOneBefore()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.Missing.Add("zh-TW");
            LogAssert.Expect(LogType.Warning, new Regex("'zh-TW' did not load: 'ja'"));

            var first = service.SetLocaleAsync("en");
            var last = service.SetLocaleAsync("zh-TW");
            _settings.SelectElsewhere(_ja);
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Superseded, await first);
            _settings.EndLoad();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await last);
            Assert.AreSame(_ja, _settings.Selected);
        }

        [Test]
        public async Task AChangeThatFails_WithAnotherWaiting_GoesStraightToIt()
        {
            var service = await Started(new FakeLocalePersistence());
            LogAssert.Expect(LogType.Exception, new Regex("load exploded"));

            var first = service.SetLocaleAsync("en");
            var last = service.SetLocaleAsync("ja");
            _settings.FailLoad(new InvalidOperationException("load exploded"));
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await first);
            Assert.AreEqual(LocaleChangeResult.Changed, await last);
            CollectionAssert.AreEqual(new[] { "en", "ja" }, _settings.Loads, "the language before is not loaded in between");
        }

        [Test]
        public async Task TheChoiceIsSaved_BeforeTheEvent()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);
            string savedInHandler = null;
            service.OnLocaleChanged += _ => savedInHandler = persistence.Load();

            var change = service.SetLocaleAsync("en");
            _settings.EndLoad();
            await change;

            Assert.AreEqual("en", savedInHandler);
        }

        [Test]
        public async Task AChangeThatWaited_AndEndsInAnException_GoesBackToTheLanguageInForce()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);
            var before = _settings.Selected;

            var first = service.SetLocaleAsync(before == _en ? "zh-TW" : "en");
            var last = service.FollowDeviceAsync();
            _settings.OnAskSelectors = () => throw new InvalidOperationException("a selector failed");
            LogAssert.Expect(LogType.Exception, new Regex("a selector failed"));
            _settings.EndLoad(); // the first one's
            _settings.EndLoad(); // the way back

            Assert.AreEqual(LocaleChangeResult.Superseded, await first);
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await last);
            Assert.AreSame(before, _settings.Selected);
            CollectionAssert.IsEmpty(_raised);
        }

        [Test]
        public async Task ALocaleSetOnUnityItself_DuringTheStart_IsNotToldAsTheStarts()
        {
            _settings.Startup = _zhTw;
            _settings.HoldLoads = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            var start = service.InitializeAsync();
            _settings.SelectElsewhere(_en);
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Superseded, await start);
            CollectionAssert.IsEmpty(_raised);
        }

        [Test]
        public async Task ALocaleSetOnUnityItselfMeanwhile_Decides()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            var change = service.SetLocaleAsync("en");
            _settings.SelectElsewhere(_ja);
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Superseded, await change);
            Assert.AreSame(_ja, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
            CollectionAssert.IsEmpty(_raised);
        }

        [Test]
        public async Task AChangeDuringTheStart_Decides_AndTheStartEndsWithIt()
        {
            _settings.Startup = _zhTw;
            _settings.HoldLoads = true;
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);
            _raised.Clear();

            var start = service.InitializeAsync();
            var change = service.SetLocaleAsync("en");
            _settings.EndLoad();
            Assert.IsFalse(start.IsCompleted, "the words are not ready until the change's tables are in");
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            CollectionAssert.AreEqual(new[] { "en" }, _raised);
        }

        [Test]
        public async Task AChangeDuringTheStart_ThatFails_LeavesTheStartToBeTold()
        {
            _settings.Startup = _zhTw;
            _settings.HoldLoads = true;
            _settings.Missing.Add("en");
            LogAssert.Expect(LogType.Warning, new Regex("'en' did not load"));
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            var start = service.InitializeAsync();
            var change = service.SetLocaleAsync("en");
            _settings.EndLoad(); // the start's
            _settings.EndLoad(); // en's
            _settings.EndLoad(); // the start's language, again
            Assert.AreEqual(LocaleChangeResult.NotLoaded, await change);
            Assert.IsFalse(start.IsCompleted, "nothing was told yet");
            _settings.EndLoad();

            Assert.IsTrue(start.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        [Test]
        public async Task AChangeAskedForBeforeTheStart_ThatFails_LeavesTheStartToRun()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            var service = new LocaleService(new FakeLocalePersistence("en"), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            var unknown = service.SetLocaleAsync("xx");
            var start = service.InitializeAsync();
            _settings.EndInitialization();

            Assert.AreEqual(LocaleChangeResult.NotAvailable, await unknown);
            Assert.IsTrue(start.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            CollectionAssert.AreEqual(new[] { "en" }, _raised, "the saved choice");
        }

        [Test]
        public async Task AnUnknownCode_BeforeTheLocalesAreKnown_ReplacesNoChange()
        {
            _settings.Startup = _zhTw;
            _settings.HoldInitialization = true;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);

            var change = service.SetLocaleAsync("en");
            var unknown = service.SetLocaleAsync("xx");
            _settings.EndInitialization();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreEqual(LocaleChangeResult.NotAvailable, await unknown);
            Assert.AreSame(_en, _settings.Selected);
        }

        [Test]
        public async Task InitializeAsync_CalledAgain_DuringAChangeThatFails_TellsTheLanguage()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.Missing.Add("ja");
            LogAssert.Expect(LogType.Warning, new Regex("'ja' did not load: 'zh-TW'"));

            service.SetLocale("ja");
            var again = service.InitializeAsync();
            _settings.EndLoad(); // ja's
            _settings.EndLoad(); // zh-TW, again
            Assert.IsFalse(again.IsCompleted);
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await again);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        [Test]
        public async Task TheStart_SaysHowItsLanguageIs_WhereAHandlersChangeFails()
        {
            _settings.Startup = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);
            service.OnLocaleChanged += _ => service.SetLocaleAsync("en");
            _settings.HoldLoads = true;
            _settings.Missing.Add("en");
            LogAssert.Expect(LogType.Warning, new Regex("'en' did not load: 'zh-TW'"));

            var start = service.InitializeAsync();
            _settings.EndLoad(); // the start's, whose handler asks for en
            Assert.IsFalse(start.IsCompleted);
            _settings.EndLoad(); // en's
            _settings.EndLoad(); // the start's language, again

            Assert.IsTrue(start.IsCompleted);
            Assert.AreEqual(LocaleChangeResult.Changed, await start);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        [Test]
        public async Task ASavedChoiceThatCannotBeRead_IsLogged_AndTheStartFollowsTheDevice()
        {
            _settings.Startup = _zhTw;
            LogAssert.Expect(LogType.Exception, new Regex("the save is broken")); // Unity asks for it
            LogAssert.Expect(LogType.Exception, new Regex("the save is broken")); // and the service itself
            var service = new LocaleService(new BrokenPersistence(), _settings);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);

            Assert.AreEqual(LocaleChangeResult.Changed, await service.InitializeAsync());
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        private sealed class BrokenPersistence : ILocalePersistence
        {
            public string Load() => throw new InvalidOperationException("the save is broken");
            public void Save(string localeCode) { }
        }

        // Unity's pseudo-locale, for one, has the code of the language it stands for.
        [Test]
        public async Task AnotherLocaleOfTheSameCode_IsAnotherLocale()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.HoldLoads = false;
            var pseudo = Make("zh-TW");
            pseudo.name = "Pseudo";
            _settings.Locales.Add(pseudo);
            _settings.Missing.Add("zh-TW");
            LogAssert.Expect(LogType.Warning, new Regex("did not load"));

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await service.SetLocaleAsync(pseudo));
            Assert.AreSame(_zhTw, _settings.Selected);
        }

        [Test]
        public async Task TheStart_KeepsTheLocaleUnityChose_WhereAnotherHasItsCode()
        {
            var pseudo = Make("en");
            pseudo.name = "Pseudo";
            _settings.Locales.Add(pseudo);
            _settings.Startup = pseudo;
            Locale told = null;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            service.OnLocaleChanged += locale => told = locale;

            await service.InitializeAsync();

            Assert.AreSame(pseudo, _settings.Selected);
            Assert.AreSame(pseudo, told);
        }

        [Test]
        public async Task InitializeAsync_DuringAChange_DoesNotReplaceTheOneThatWaits()
        {
            var persistence = new FakeLocalePersistence();
            var service = await Started(persistence);

            service.SetLocale("en");
            var waiting = service.SetLocaleAsync("ja");
            var init = service.InitializeAsync();
            _settings.EndLoad();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await waiting);
            Assert.AreEqual(LocaleChangeResult.Changed, await init);
            Assert.AreEqual("ja", persistence.Load());
        }

        // ── The device's language again ──

        [Test]
        public async Task FollowDeviceAsync_SelectsUnitysStartupChoice_AndClearsTheSavedOne()
        {
            var persistence = new FakeLocalePersistence("en");
            var service = await Started(persistence);
            Assert.IsFalse(service.FollowsDevice);

            var change = service.FollowDeviceAsync();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.IsTrue(string.IsNullOrEmpty(persistence.Load()));
            Assert.IsTrue(service.FollowsDevice);
            CollectionAssert.AreEqual(new[] { "zh-TW" }, _raised);
        }

        [Test]
        public async Task FollowDeviceAsync_WhereTheDevicesLanguageIsNotAvailable_SelectsTheFirst()
        {
            var service = await Started(new FakeLocalePersistence());
            _settings.Startup = null;

            var change = service.FollowDeviceAsync();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, await change);
            Assert.AreSame(_en, _settings.Selected);
        }

        [Test]
        public async Task FollowDeviceAsync_ThatDidNotLoad_KeepsTheSavedChoice()
        {
            var persistence = new FakeLocalePersistence("en");
            var service = await Started(persistence);
            _settings.Missing.Add("zh-TW");
            LogAssert.Expect(LogType.Warning, new Regex("'zh-TW' did not load.*'en'"));

            var change = service.FollowDeviceAsync();
            _settings.EndLoad();
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, await change);
            Assert.AreEqual("en", persistence.Load());
            Assert.AreSame(_en, _settings.Selected);
            Assert.IsFalse(service.FollowsDevice);
        }

        [Test]
        public async Task FollowDeviceAsync_AsksTheSelectors_WithTheSavedChoiceCleared()
        {
            // A game may have a startup selector of its own that reads the saved choice.
            var persistence = new FakeLocalePersistence("en");
            var service = await Started(persistence);
            string seen = "not asked";
            _settings.OnAskSelectors = () => seen = persistence.Load();

            var change = service.FollowDeviceAsync();
            _settings.EndLoad();
            await change;

            Assert.IsTrue(string.IsNullOrEmpty(seen), "it must not answer with the choice being left");
        }
    }
}
