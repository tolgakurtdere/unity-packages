using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TK.Localization.PlayModeTests
{
    /// <summary>
    /// <see cref="LocaleService"/> over Unity Localization itself, with settings, locales and tables made in memory.
    /// A table takes frames to load, or is missing. Play mode alone: in Edit mode Unity keeps the selected locale in
    /// the machine's own preferences.
    /// </summary>
    public sealed partial class UnityLocalizationTests
    {
        private const string Texts = "Texts";
        private const string LateTexts = "Texts that take longer";
        private const int LoadFrames = 5;

        private sealed class Locales : ILocalesProvider
        {
            public List<Locale> List { get; } = new();
            List<Locale> ILocalesProvider.Locales => List;
            public Locale GetLocale(LocaleIdentifier id) => List.Find(each => each.Identifier.Code == id.Code);
            public void AddLocale(Locale locale) => List.Add(locale);
            public bool RemoveLocale(Locale locale) => List.Remove(locale);
        }

        // Assets as a build has them: Addressables loads each of them, which takes frames, and a load ends inside of
        // Addressables' own update, as a bundle's does.
        private class SlowAssets : ResourceProviderBase, IUpdateReceiver, IDisposable
        {
            private readonly List<(int frame, Action end)> _loads = new();
            private readonly Dictionary<string, Object> _assets = new();
            private readonly ResourceLocationMap _map = new("Slow assets");
            private readonly int _frames;
            private bool _disposed;

            /// <summary>Something did not wait for them: Unity loaded them in a blocking call.</summary>
            public bool Blocked { get; private set; }
            public List<string> Asked { get; } = new();
            public List<string> Unloaded { get; } = new();
            public Action OnAsked;

            public SlowAssets(int frames)
            {
                _frames = frames;
                m_ProviderId = "Slow assets " + Guid.NewGuid(); // Addressables remembers a provider by its id
                Addressables.ResourceManager.ResourceProviders.Add(this);
                Addressables.ResourceManager.AddUpdateReceiver(this);
                Addressables.AddResourceLocator(_map);
            }

            public void Add(string key, string id, Object asset)
            {
                _assets[id] = asset;
                _map.Add(key, new ResourceLocationBase(id, id, m_ProviderId, asset.GetType()));
            }

            public override void Provide(ProvideHandle handle)
            {
                Asked.Add(handle.Location.InternalId);
                OnAsked?.Invoke();
                var asset = _assets[handle.Location.InternalId];
                var ended = false;
                void End()
                {
                    if (ended || _disposed) return;
                    ended = true;
                    handle.Complete(asset, true, null);
                }

                handle.SetWaitForCompletionCallback(() =>
                {
                    Blocked = true;
                    End();
                    return true;
                });
                _loads.Add((Time.frameCount + _frames, End));
            }

            public void Update(float unscaledDeltaTime)
            {
                foreach (var load in _loads.FindAll(each => each.frame <= Time.frameCount))
                {
                    _loads.Remove(load);
                    load.end();
                }
            }

            public override void Release(IResourceLocation location, object asset) => Unloaded.Add(location.InternalId);

            public virtual void Dispose()
            {
                _disposed = true;
                Addressables.RemoveResourceLocator(_map);
                Addressables.ResourceManager.ResourceProviders.Remove(this);
                Addressables.ResourceManager.RemoveUpdateReciever(this);
            }
        }

        // For Unity's own LocalesProvider. They take longer than all that Unity's start waits for.
        private sealed class LocaleAssets : SlowAssets
        {
            public LocalesProvider Provider { get; } = new();

            public LocaleAssets(List<Locale> locales) : base(3 * LoadFrames)
            {
                foreach (var locale in locales) Add("Locale", locale.Identifier.Code, locale);
            }

            public override void Dispose()
            {
                ((IDisposable)Provider).Dispose();
                base.Dispose();
            }
        }

        private sealed class Device : IStartupLocaleSelector
        {
            public string Code;
            public Locale GetStartupLocale(ILocalesProvider availableLocales) => availableLocales.GetLocale(new LocaleIdentifier(Code));
        }

        private sealed class Slow<T> : AsyncOperationBase<T>
        {
            public T Value;
            protected override void Execute() { }

            public async void EndAfterFrames(int frames = LoadFrames)
            {
                for (var i = 0; i < frames; i++) await Task.Yield();
                Complete(Value, true, null);
            }
        }

        // Unity asks it for each table; it has none for a code in Missing, and Unity then finds none either.
        private sealed class Tables : ITableProvider
        {
            public readonly List<string> Asked = new();
            public readonly HashSet<string> Missing = new();
            public readonly List<Object> Made = new();

            public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string tableCollectionName, Locale locale) where TTable : LocalizationTable
            {
                if (typeof(TTable) != typeof(StringTable)) return default;
                var code = locale.Identifier.Code;
                Asked.Add(code);
                if (Missing.Contains(code)) return default;

                var shared = ScriptableObject.CreateInstance<SharedTableData>();
                // The id has no public setter; it is written the way an asset's is read.
                var id = tableCollectionName == Texts ? "7d0b0e0c3c434f0e9d2f0d1f6f0a6c11" : "7d0b0e0c3c434f0e9d2f0d1f6f0a6c22";
                JsonUtility.FromJsonOverwrite("{\"m_TableCollectionNameGuidString\":\"" + id + "\"}", shared);
                shared.TableCollectionName = tableCollectionName;
                var table = ScriptableObject.CreateInstance<StringTable>();
                table.SharedData = shared;
                table.LocaleIdentifier = locale.Identifier;
                table.AddEntry("play", "play in " + code);
                Made.Add(shared);
                Made.Add(table);

                var load = new Slow<TTable> { Value = (TTable)(object)table };
                var handle = Addressables.ResourceManager.StartOperation(load, default);
                load.EndAfterFrames(tableCollectionName == LateTexts ? 3 * LoadFrames : LoadFrames);
                return handle;
            }
        }

        // What the settings preload: Unity's initialization takes these frames for each locale that is selected.
        private sealed class Preload : LocalizedAssetDatabase, IPreloadRequired
        {
            public readonly List<string> Asked = new();
            private AsyncOperationHandle<object> _load;

            AsyncOperationHandle IPreloadRequired.PreloadOperation
            {
                get
                {
                    if (_load.IsValid()) return _load;
                    Asked.Add(LocalizationSettings.SelectedLocaleAsync.Result.Identifier.Code);
                    var load = new Slow<object>();
                    _load = Addressables.ResourceManager.StartOperation(load, default);
                    load.EndAfterFrames();
                    return _load;
                }
            }

            public override void OnLocaleChanged(Locale locale)
            {
                base.OnLocaleChanged(locale);
                _load = default;
            }
        }

        private sealed class Saved : ILocalePersistence
        {
            public string Code;
            public string Load() => Code;
            public void Save(string localeCode) => Code = localeCode;
        }

        private LocalizationSettings _before;
        private LocalizationSettings _settings;
        private Locales _locales;
        private LocaleAssets _assets;
        private Device _device;
        private Tables _tables;
        private Preload _preload;
        private Saved _saved;
        private List<string> _written;

        // A project that has built no Addressables content has no catalog, and Addressables then fails at each use.
        // The tables here come from no catalog, so an empty one is enough.
        [UnitySetUp]
        public IEnumerator StartAddressables()
        {
            if (!Addressables.ResourceLocators.Any())
            {
                LogAssert.ignoreFailingMessages = true;
                Addressables.InitializeAsync();
                for (var frame = 0; frame < 10; frame++) yield return null;
                LogAssert.ignoreFailingMessages = false;
                if (!Addressables.ResourceLocators.Any()) Addressables.AddResourceLocator(new ResourceLocationMap("No content"));
            }

            MakeSettings();
        }

        private void MakeSettings()
        {
            _before = LocalizationSettings.GetInstanceDontCreateDefault();
            _settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            _locales = new Locales();
            foreach (var code in new[] { "en", "tr", "de" }) _locales.AddLocale(Locale.CreateLocale(code));
            _device = new Device { Code = "en" };
            _tables = new Tables();
            _preload = new Preload();
            _saved = new Saved();
            _written = new List<string>();
            _settings.SetAvailableLocales(_locales);
            _settings.SetStringDatabase(new LocalizedStringDatabase { TableProvider = _tables });
            _settings.SetAssetDatabase(_preload);
            _settings.GetStartupLocaleSelectors().Clear();
            _settings.GetStartupLocaleSelectors().Add(_device);
            LocalizationSettings.Instance = _settings;
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationSettings.Instance = _before;
            _assets?.Dispose();
            _assets = null;
            TearDownFonts();
            foreach (var locale in _locales.List) Object.Destroy(locale);
            foreach (var made in _tables.Made) Object.Destroy(made);
            Object.Destroy(_settings);
        }

        // Writes the words on the event, as a screen does: a read that does not wait, of the language's own table.
        private LocaleService NewService()
        {
            var service = new LocaleService(_saved, Texts);
            service.OnLocaleChanged += locale =>
                _written.Add(LocalizationSettings.StringDatabase.IsTableLoaded(Texts, locale)
                    ? LocalizationSettings.StringDatabase.GetLocalizedString(Texts, "play")
                    : "the table of " + locale.Identifier.Code + " is not in");
            return service;
        }

        private static IEnumerator Until(Task task)
        {
            for (var frame = 0; frame < 300 && !task.IsCompleted; frame++) yield return null;
            Assert.IsTrue(task.IsCompleted, "ended within 300 frames");
        }

        [UnityTest]
        public IEnumerator TheStart_WithASavedChoice_AsksForThatLanguageAlone()
        {
            _saved.Code = "tr";
            var service = NewService();

            var start = service.InitializeAsync();
            yield return Until(start);

            Assert.AreEqual(LocaleChangeResult.Changed, start.Result);
            Assert.AreEqual("tr", service.Current.Identifier.Code);
            CollectionAssert.AreEqual(new[] { "tr" }, _preload.Asked);
            CollectionAssert.AreEqual(new[] { "tr" }, _tables.Asked);
            CollectionAssert.AreEqual(new[] { "play in tr" }, _written);
            CollectionAssert.AreEqual(new IStartupLocaleSelector[] { _device }, _settings.GetStartupLocaleSelectors(), "the settings asset is as it was");
        }

        [UnityTest]
        public IEnumerator AChange_IsToldOnceItsTableIsIn()
        {
            var service = NewService();
            yield return Until(service.InitializeAsync());
            _written.Clear();

            var change = service.SetLocaleAsync("tr");
            yield return null;
            Assert.IsFalse(change.IsCompleted);
            CollectionAssert.IsEmpty(_written);
            yield return Until(change);

            Assert.AreEqual(LocaleChangeResult.Changed, change.Result);
            CollectionAssert.AreEqual(new[] { "play in tr" }, _written);
            Assert.AreEqual("tr", _saved.Code);
        }

        [UnityTest]
        public IEnumerator AChangeAskedForWhileTheLocalesLoad_DoesNotBlockTheFrame()
        {
            _assets = new LocaleAssets(_locales.List);
            _settings.SetAvailableLocales(_assets.Provider);
            var service = NewService();

            var start = service.InitializeAsync();
            Assert.IsTrue(service.SetLocale("tr"));
            Assert.IsFalse(_assets.Blocked);
            yield return Until(start);

            Assert.IsFalse(_assets.Blocked);
            Assert.AreEqual("tr", _saved.Code);
            CollectionAssert.AreEqual(new[] { "play in tr" }, _written);
            Assert.IsFalse(service.SetLocale("xx"), "the locales are in: it can tell");
        }

        [UnityTest]
        public IEnumerator ALocaleSetOnUnityBeforeItsLocalesAreIn_DoesNotMakeTheStartBlockTheFrame()
        {
            // Unity's initialization then ends without them.
            _assets = new LocaleAssets(_locales.List);
            _settings.SetAvailableLocales(_assets.Provider);
            LocalizationSettings.SelectedLocale = _locales.List[0];
            var service = NewService();

            var start = service.InitializeAsync();
            Assert.IsTrue(service.SetLocale("tr"));
            yield return Until(start);

            Assert.IsFalse(_assets.Blocked);
            Assert.AreEqual("tr", _saved.Code);
            CollectionAssert.AreEqual(new[] { "play in tr" }, _written);
        }

        [Test]
        public void AProviderWithNothingToLoad_IsReadAtOnce()
        {
            var service = NewService();

            Assert.IsFalse(service.SetLocale("xx"), "the game's own list is there from the beginning");
        }

        [UnityTest]
        public IEnumerator AMissingTable_IsNotLoaded_AndTheLanguageBeforeIsBack()
        {
            var service = NewService();
            yield return Until(service.InitializeAsync());
            _written.Clear();
            _tables.Missing.Add("de");
            LogAssert.ignoreFailingMessages = true; // Unity logs the table it did not find in its own words

            var change = service.SetLocaleAsync("de");
            yield return Until(change);

            Assert.AreEqual(LocaleChangeResult.NotLoaded, change.Result);
            Assert.AreEqual("en", service.Current.Identifier.Code);
            Assert.AreEqual("play in en", LocalizationSettings.StringDatabase.GetLocalizedString(Texts, "play"));
            Assert.IsNull(_saved.Code);
            CollectionAssert.IsEmpty(_written);

            // Why the service looks at the table itself: Unity calls a load that found none a success.
            var missing = LocalizationSettings.StringDatabase.GetTableAsync(Texts, _locales.GetLocale(new LocaleIdentifier("de")));
            for (var frame = 0; frame < 30 && !missing.IsDone; frame++) yield return null;
            Assert.AreEqual(AsyncOperationStatus.Succeeded, missing.Status);
            Assert.IsNull(missing.Result);
        }

        [UnityTest]
        public IEnumerator AStartWithoutItsTable_IsTriedAgain_ByChoosingTheSameLanguage()
        {
            // Unity ignores the choice of the locale it has, and keeps a failed load to answer with it again.
            _tables.Missing.Add("en");
            LogAssert.ignoreFailingMessages = true;
            var service = NewService();
            var start = service.InitializeAsync();
            yield return Until(start);
            Assert.AreEqual(LocaleChangeResult.NotLoaded, start.Result);
            string onScreen = null;
            void Show(string text) => onScreen = text;
            var label = new LocalizedString(Texts, "play");
            label.StringChanged += Show; // as a LocalizedTmpText does
            yield return null;
            Assert.AreNotEqual("play in en", onScreen);
            _written.Clear();
            _tables.Missing.Clear();

            var again = service.SetLocaleAsync("en");
            yield return Until(again);

            Assert.AreEqual(LocaleChangeResult.Changed, again.Result);
            CollectionAssert.AreEqual(new[] { "play in en" }, _written);
            for (var frame = 0; frame < 10 && onScreen != "play in en"; frame++) yield return null;
            label.StringChanged -= Show;
            Assert.AreEqual("play in en", onScreen, "a label on screen follows");
        }

        [UnityTest]
        public IEnumerator TwoChangesInARow_EndInTheLast_ToldOnce()
        {
            var service = NewService();
            yield return Until(service.InitializeAsync());
            _written.Clear();

            var first = service.SetLocaleAsync("tr");
            var last = service.SetLocaleAsync("de");
            yield return Until(last);

            Assert.AreEqual(LocaleChangeResult.Superseded, first.Result);
            Assert.AreEqual(LocaleChangeResult.Changed, last.Result);
            CollectionAssert.AreEqual(new[] { "play in de" }, _written);
        }

        [UnityTest]
        public IEnumerator AChangeMadeOnUnityItself_DuringOurs_EndsOurs()
        {
            var service = NewService();
            yield return Until(service.InitializeAsync());
            _written.Clear();

            var change = service.SetLocaleAsync("tr");
            yield return null;
            // Unity fails the initialization that is overtaken: what the service's own changes in a row must not do.
            LogAssert.Expect(LogType.Error, new Regex("could not preload asset tables"));
            LocalizationSettings.SelectedLocale = _locales.GetLocale(new LocaleIdentifier("de"));
            yield return Until(change);

            Assert.AreEqual(LocaleChangeResult.Superseded, change.Result);
            Assert.AreEqual("de", service.Current.Identifier.Code);
            CollectionAssert.IsEmpty(_written);

            var next = service.SetLocaleAsync("tr");
            yield return Until(next);
            Assert.AreEqual(LocaleChangeResult.Changed, next.Result, "the next change is not held");
        }

        [UnityTest]
        public IEnumerator FollowingTheDevice_AsksTheSelectorsAgain()
        {
            _saved.Code = "tr";
            var service = NewService();
            yield return Until(service.InitializeAsync());
            _device.Code = "de"; // changed on the phone since the start

            var change = service.FollowDeviceAsync();
            yield return Until(change);

            Assert.AreEqual(LocaleChangeResult.Changed, change.Result);
            Assert.AreEqual("de", service.Current.Identifier.Code);
            Assert.IsTrue(service.FollowsDevice);
        }
    }
}
