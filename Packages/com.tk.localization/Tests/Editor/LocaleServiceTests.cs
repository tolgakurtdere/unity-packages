using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Localization;

namespace TK.Localization.Tests
{
    public sealed class LocaleServiceTests
    {
        // Stands in for Unity Localization: Selected starts as Unity's startup choice (its Locale Selectors).
        private sealed class FakeLocaleSettings : ILocaleSettings
        {
            public readonly List<Locale> Locales = new();
            public Locale Selected { get; set; }
            public IReadOnlyList<Locale> Available => Locales;
            public int InitializeCalls;
            // Unity restarts its initialization when the selected locale changes; set this to hold that restart.
            public TaskCompletionSource<bool> Reload;

            public Task InitializeAsync()
            {
                InitializeCalls++;
                return InitializeCalls > 1 && Reload != null ? Reload.Task : Task.CompletedTask;
            }
        }

        private readonly List<Locale> _created = new();
        private FakeLocaleSettings _settings;
        private Locale _en;
        private Locale _zhTw;

        [SetUp]
        public void SetUp()
        {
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
            _settings.Selected = _zhTw; // e.g. Unity's System Locale Selector on a Taiwanese device
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_zhTw, _settings.Selected, "a region variant the device asked for");
            Assert.AreEqual(0, persistence.SaveCount, "only the player's own choice is saved");
        }

        [Test]
        public async Task Initialize_WithASavedChoice_SelectsIt_AndSavesNothing()
        {
            _settings.Selected = _zhTw;
            var persistence = new FakeLocalePersistence("en");
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount, "it is saved already");
        }

        [Test]
        public async Task Initialize_WithASavedChoiceNoLongerAvailable_KeepsTheStartupChoice()
        {
            _settings.Selected = _zhTw;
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
            _settings.Selected = Make("ja"); // e.g. set by the game before init, not in Available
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
        public async Task Initialize_SwitchingToTheSavedChoice_WaitsForUnitysReload_BeforeRaisingTheEvent()
        {
            _settings.Selected = _zhTw;
            _settings.Reload = new TaskCompletionSource<bool>();
            var service = new LocaleService(new FakeLocalePersistence("en"), _settings);
            var raised = 0;
            service.OnLocaleChanged += _ => raised++;

            var init = service.InitializeAsync();
            Assert.IsFalse(init.IsCompleted, "the saved locale's tables are still loading");
            Assert.AreEqual(0, raised);

            _settings.Reload.SetResult(true);
            await init;

            Assert.AreEqual(1, raised);
            Assert.AreEqual(2, _settings.InitializeCalls);
        }

        [Test]
        public async Task Initialize_KeepingTheStartupChoice_WaitsOnce()
        {
            _settings.Selected = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);

            await service.InitializeAsync();

            Assert.AreEqual(1, _settings.InitializeCalls);
        }

        [Test]
        public async Task Initialize_WithNoStartupChoice_SelectsTheFirstAvailable()
        {
            _settings.Selected = null; // no Locale Selector matched
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            await service.InitializeAsync();

            Assert.AreSame(_en, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
        }

        [Test]
        public async Task Initialize_RaisesOnLocaleChangedOnce_WithTheChosenLocale()
        {
            _settings.Selected = _zhTw;
            var service = new LocaleService(new FakeLocalePersistence(), _settings);
            var raised = new List<Locale>();
            service.OnLocaleChanged += raised.Add;

            await service.InitializeAsync();

            CollectionAssert.AreEqual(new[] { _zhTw }, raised);
        }

        [Test]
        public void SetLocale_SelectsAndSavesThePlayersChoice()
        {
            _settings.Selected = _zhTw;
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
            _settings.Selected = _zhTw;
            var persistence = new FakeLocalePersistence();
            var service = new LocaleService(persistence, _settings);

            Assert.IsFalse(service.SetLocale("ja"));

            Assert.AreSame(_zhTw, _settings.Selected);
            Assert.AreEqual(0, persistence.SaveCount);
        }
    }
}
