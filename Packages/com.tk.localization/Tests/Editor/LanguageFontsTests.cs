using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TK.Localization.Tests
{
    /// <summary>
    /// A language's fonts through <see cref="LocaleService"/>, on real texts. English and German wear the maps' own
    /// font, Japanese has two of its own, Korean and Chinese share one.
    /// </summary>
    public sealed class LanguageFontsTests
    {
        private readonly List<Object> _made = new();
        private readonly List<string> _raised = new();
        private FakeFontLoader _loader;
        private FakeLocaleSettings _settings;
        private FakeLocalePersistence _saved;
        private LocaleFonts _fonts;
        private LocaleFontMap _titles;
        private LocaleFontMap _bodies;
        private FontLocalizer _title;
        private FontLocalizer _body;

        [SetUp]
        public void SetUp()
        {
            LocaleFonts.StartAnew();
            _loader = new FakeFontLoader();
            _settings = new FakeLocaleSettings();
            foreach (var code in new[] { "de", "en", "ja", "ko", "zh-TW" }) _settings.Locales.Add(Made(Locale.CreateLocale(code)));
            _settings.Startup = Of("en");
            _settings.Default = Of("en");
            _saved = new FakeLocalePersistence();
            _titles = Made(TitleMap());
            _bodies = Made(LocaleFontMap.Create(_loader.Font("Latin medium"), null,
                FakeFontLoader.Entry("ja", "Japanese medium"), FakeFontLoader.Entry("ko", "East"), FakeFontLoader.Entry("zh-TW", "East")));
            _fonts = new LocaleFonts(_loader, _titles, _bodies);
            _title = Text("Title", _titles);
            _body = Text("Body", _bodies);
            _raised.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            CollectionAssert.IsEmpty(_loader.LetGoWhileWorn, "no text wears a font that is let go");
            _fonts.Dispose();
            foreach (var made in _made) if (made) Object.DestroyImmediate(made);
            _made.Clear();
            _loader.Dispose();
            LocaleFonts.StartAnew();
        }

        private LocaleFontMap TitleMap() => LocaleFontMap.Create(_loader.Font("Latin bold"), null,
            FakeFontLoader.Entry("ja", "Japanese bold", "Japanese outline"), FakeFontLoader.Entry("ko", "East"), FakeFontLoader.Entry("zh-TW", "East"));

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private Locale Of(string code) => _settings.Locales.Find(each => each.Identifier.Code == code);

        private FontLocalizer Text(string name, LocaleFontMap map)
        {
            var text = Made(new GameObject(name)).AddComponent<TextMeshProUGUI>();
            text.font = map.FallbackFont;
            var localizer = text.gameObject.AddComponent<FontLocalizer>(); // OnEnable does not run in EditMode
            localizer.Map = map;
            return localizer;
        }

        private static TMP_FontAsset FontOf(FontLocalizer localizer) => localizer.GetComponent<TMP_Text>().font;
        private static Material MaterialOf(FontLocalizer localizer) => localizer.GetComponent<TMP_Text>().fontSharedMaterial;

        private LocaleService NewService()
        {
            var service = new LocaleService(_saved, _settings, _fonts);
            service.OnLocaleChanged += locale => _raised.Add(locale.Identifier.Code);
            return service;
        }

        private LocaleService Started(string code = "en")
        {
            _settings.Startup = Of(code);
            var service = NewService();
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.InitializeAsync()));
            _raised.Clear();
            return service;
        }

        private static LocaleChangeResult Ended(Task<LocaleChangeResult> change)
        {
            Assert.IsTrue(change.IsCompleted, "ended, with no frame between");
            return change.Result;
        }

        private void AssertWears(string title, string body)
        {
            Assert.AreEqual(title, FontOf(_title).name);
            Assert.AreEqual(body, FontOf(_body).name);
        }

        private void AssertHolds(params string[] names) => CollectionAssert.AreEquivalent(names,
            _loader.Log.Select(each => each.Substring(each.IndexOf(' ') + 1)).Distinct().Where(each => _loader.Held(each) > 0));

        // ── A change ──

        [Test]
        public void AChange_LoadsTheFontsBeforeUnitySwitches()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");

            var change = service.SetLocaleAsync("ja");
            Assert.IsFalse(change.IsCompleted);
            Assert.AreSame(Of("en"), _settings.Selected);
            AssertWears("Latin bold", "Latin medium");
            _loader.End("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(change));
            Assert.AreSame(Of("ja"), _settings.Selected);
            AssertWears("Japanese bold", "Japanese medium");
            Assert.AreSame(_loader.Material("Japanese outline"), MaterialOf(_title));
            Assert.AreSame(_loader.Font("Japanese medium").material, MaterialOf(_body));
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
        }

        [Test]
        public void AChange_PutsTheFontsOn_ThenTells_ThenLetsTheOldOnesGo()
        {
            var service = Started("ja");
            _settings.HoldLoads = true;
            var told = 0;
            service.OnLocaleChanged += _ =>
            {
                told++;
                AssertWears("East", "East");
                Assert.AreEqual("ko", _saved.Load());
                AssertHolds("Japanese bold", "Japanese outline", "Japanese medium", "East");
            };

            var change = service.SetLocaleAsync("ko");
            AssertWears("Japanese bold", "Japanese medium"); // the words are the old ones until the tables are in
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(change));
            Assert.AreEqual(1, told);
            AssertHolds("East");
        }

        [Test]
        public void FontsThatDoNotLoad_ChangeNothing()
        {
            _saved = new FakeLocalePersistence("de");
            var service = Started();
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja' did not load: 'de' stays"));

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.SetLocaleAsync("ja")));

            Assert.AreSame(Of("de"), _settings.Selected);
            CollectionAssert.AreEqual(new[] { "de" }, _settings.Loads, "Unity was never switched");
            Assert.AreEqual("de", _saved.Load());
            CollectionAssert.IsEmpty(_raised);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void FontsThatDidNotLoad_AreLoadedAgain_WhenTheLanguageIsChosenAgain()
        {
            var service = Started();
            _loader.Fail.Add("Japanese bold");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));
            service.SetLocaleAsync("ja");
            _loader.Fail.Clear();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("ja")));

            AssertWears("Japanese bold", "Japanese medium");
        }

        [Test]
        public void OneFontThatFails_EndsTheWaitForTheOthers()
        {
            var service = Started();
            _loader.Fail.Add("Japanese bold");
            _loader.Hold.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.SetLocaleAsync("ja")));

            AssertHolds();
        }

        [Test]
        public void AnotherChoiceWhileTheFontsLoad_EndsTheFirstAtOnce()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");

            var first = service.SetLocaleAsync("ja");
            var last = service.SetLocaleAsync("de");

            Assert.AreEqual(LocaleChangeResult.Superseded, Ended(first));
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(last));
            CollectionAssert.AreEqual(new[] { "de" }, _raised);
            Assert.AreEqual("de", _saved.Load());
            CollectionAssert.DoesNotContain(_settings.Loads, "ja");
            AssertHolds();
            _loader.End("Japanese medium");
            AssertWears("Latin bold", "Latin medium");
        }

        [Test]
        public void AnotherChoiceWhileTheFontsLoad_LetsThemGo_BeforeItsOwnAreIn()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");
            _loader.Hold.Add("East");

            service.SetLocaleAsync("ja");
            var last = service.SetLocaleAsync("ko");

            Assert.IsFalse(last.IsCompleted);
            AssertHolds("East");
            _loader.End("East");
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(last));
        }

        [Test]
        public void AnUnknownCodeWhileTheFontsLoad_EndsNothing()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");

            var change = service.SetLocaleAsync("ja");
            Assert.AreEqual(LocaleChangeResult.NotAvailable, Ended(service.SetLocaleAsync("xx")));
            Assert.IsFalse(change.IsCompleted);
            _loader.End("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(change));
        }

        [Test]
        public void AnotherChoiceWhileTheTablesLoad_ComesInAfterThem_AndBothSetsAreGone()
        {
            var service = Started("ko");
            _settings.HoldLoads = true;

            var first = service.SetLocaleAsync("ja");
            var last = service.SetLocaleAsync("de");
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Superseded, Ended(first));
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(last));
            CollectionAssert.AreEqual(new[] { "de" }, _raised);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void AReplacedLanguage_KeepsItsFontsOnTheWordsThatCameIn_UntilTheNextOneIsIn()
        {
            var service = Started();
            _settings.HoldLoads = true;
            _loader.Hold.Add("East");

            var first = service.SetLocaleAsync("ja");
            TmpFontApplier.Apply(_body.GetComponent<TMP_Text>(), _loader.Font("Japanese medium")); // a LocalizedTmpText, with its words
            var last = service.SetLocaleAsync("ko");
            _settings.EndLoad();
            Assert.AreEqual(LocaleChangeResult.Superseded, Ended(first));
            Assert.AreEqual("Japanese medium", FontOf(_body).name, "Japanese words in another font would be boxes");
            _loader.End("East");
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(last));
            AssertWears("East", "East");
            AssertHolds("East");
        }

        [Test]
        public void TablesThatDoNotLoad_LeaveTheFontsBefore()
        {
            var service = Started("ko");
            _settings.Missing.Add("ja");
            LogAssert.Expect(LogType.Warning, new Regex("tables of 'ja' did not load: 'ko' stays"));

            Assert.AreEqual(LocaleChangeResult.NotLoaded, Ended(service.SetLocaleAsync("ja")));

            Assert.AreSame(Of("ko"), _settings.Selected);
            AssertWears("East", "East");
            AssertHolds("East");
        }

        [Test]
        public void TablesThatDoNotLoad_LetTheFontsGo_OnlyOnceNoTextWearsThem()
        {
            // A LocalizedTmpText wears them with its words, in Unity's own time.
            var service = Started();
            _settings.Missing.Add("ja");
            _settings.HoldLoads = true;
            LogAssert.Expect(LogType.Warning, new Regex("tables of 'ja'"));

            service.SetLocaleAsync("ja");
            TmpFontApplier.Apply(_body.GetComponent<TMP_Text>(), _loader.Font("Japanese medium"));
            _settings.EndLoad();
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
            _settings.EndLoad(); // English again

            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void ALocaleSetOnUnityItself_WhileTheFontsLoad_Decides()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");

            var change = service.SetLocaleAsync("ja");
            _settings.SelectElsewhere(Of("de"));
            _loader.End("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.Superseded, Ended(change));
            Assert.AreSame(Of("de"), _settings.Selected);
            CollectionAssert.IsEmpty(_raised);
            AssertHolds();
        }

        [Test]
        public void ALocaleSetOnUnityItself_WhileTheTablesLoad_LetsTheFontsGo_OnlyOnceNoTextWearsThem()
        {
            var service = Started();
            _settings.HoldLoads = true;

            var change = service.SetLocaleAsync("ja");
            TmpFontApplier.Apply(_body.GetComponent<TMP_Text>(), _loader.Font("Japanese medium")); // as a LocalizedTmpText with its words
            _settings.SelectElsewhere(Of("de"));
            _settings.EndLoad();

            Assert.AreEqual(LocaleChangeResult.Superseded, Ended(change));
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void ALanguageThatLeft_IsLoadedAgain_AsItComesBack()
        {
            var service = Started("ko");
            service.SetLocaleAsync("en");

            service.SetLocaleAsync("ko");

            CollectionAssert.AreEqual(new[] { "load East", "release East", "load East" }, _loader.Log);
            AssertWears("East", "East");
        }

        [Test]
        public void AChangeAskedForInAHandler_ComesInWithItsFonts()
        {
            var service = Started();
            service.OnLocaleChanged += locale =>
            {
                if (locale == Of("ja")) service.SetLocaleAsync("ko");
            };

            service.SetLocaleAsync("ja");

            CollectionAssert.AreEqual(new[] { "ja", "ko" }, _raised);
            AssertWears("East", "East");
            AssertHolds("East");
        }

        [Test]
        public void ALoadThatALoaderCancels_DidNotLoad()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));

            var change = service.SetLocaleAsync("ja");
            _loader.Cancel("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(change));
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("de")), "the next change is not held");
            AssertHolds();
        }

        [Test]
        public void AFontOfSeveralMaps_IsLoadedOnce_AndLetGoOnce()
        {
            var service = Started();

            service.SetLocaleAsync("ko");
            service.SetLocaleAsync("en");

            CollectionAssert.AreEqual(new[] { "load East", "release East" }, _loader.Log);
        }

        [Test]
        public void AFontTwoLanguagesShare_StaysLoaded()
        {
            var service = Started();

            service.SetLocaleAsync("ko");
            service.SetLocaleAsync("zh-TW");

            CollectionAssert.AreEqual(new[] { "load East" }, _loader.Log);
            AssertWears("East", "East");
        }

        [Test]
        public void TheLanguageInForce_ChosenAgain_LoadsNothingAgain()
        {
            var service = Started("ja");
            var before = _loader.Log.Count;

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("ja")));

            Assert.AreEqual(before, _loader.Log.Count);
            AssertWears("Japanese bold", "Japanese medium");
        }

        [Test]
        public void ALanguageWithoutFontsOfItsOwn_LoadsNothing_AndWaitsForNothing()
        {
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.InitializeAsync()));
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("de")));

            CollectionAssert.IsEmpty(_loader.Log);
            AssertWears("Latin bold", "Latin medium");
        }

        [Test]
        public void ALoaderThatThrows_IsLogged_AndTheFontsDidNotLoad()
        {
            var service = Started();
            _loader.Throw = new InvalidOperationException("no such key");
            LogAssert.Expect(LogType.Exception, new Regex("no such key"));
            LogAssert.Expect(LogType.Exception, new Regex("no such key"));
            LogAssert.Expect(LogType.Exception, new Regex("no such key"));
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.SetLocaleAsync("ja")));
        }

        [Test]
        public void FollowingTheDevice_WithFontsThatDoNotLoad_KeepsTheChoice()
        {
            _saved = new FakeLocalePersistence("de");
            var service = Started();
            _settings.Startup = Of("ja");
            _loader.Fail.Add("Japanese bold");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.FollowDeviceAsync()));

            Assert.AreEqual("de", _saved.Load());
            Assert.AreSame(Of("de"), _settings.Selected);
        }

        // ── The start ──

        [Test]
        public void TheStart_LoadsTheFontsBesideTheTables()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.HoldPreload = true;
            _loader.Hold.Add("Japanese medium");
            var service = NewService();

            var start = service.InitializeAsync();
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
            _settings.EndPreload();
            Assert.IsFalse(start.IsCompleted, "the tables are in, a font is not");
            CollectionAssert.IsEmpty(_raised);
            _loader.End("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(start));
            CollectionAssert.AreEqual(new[] { "ja" }, _raised);
            AssertWears("Japanese bold", "Japanese medium");
            Assert.AreEqual(1, _loader.Loads("Japanese medium"));
        }

        [Test]
        public void TheStart_WhereTheFontsDoNotLoad_IsInTheDefaultLanguage_AndTheChoiceStays()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Default = Of("en");
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja' did not load: the start is in 'en'"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.InitializeAsync()));

            Assert.AreSame(Of("en"), _settings.Selected);
            CollectionAssert.AreEqual(new[] { "en" }, _raised);
            Assert.AreEqual("ja", _saved.Load());
            Assert.AreEqual(0, _saved.SaveCount);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void TheStart_WhereTheDefaultLanguageIsNotAvailable_IsInTheFirst()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Default = Made(Locale.CreateLocale("fr"));
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("the start is in 'de'"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.InitializeAsync()));

            CollectionAssert.AreEqual(new[] { "de" }, _raised);
        }

        [Test]
        public void TheStart_InTheDefaultLanguage_WearsItsFonts()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Default = Of("ko");
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("the start is in 'ko'\\.$"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.InitializeAsync()));

            CollectionAssert.AreEqual(new[] { "ko" }, _raised);
            AssertWears("East", "East");
            AssertHolds("East");
        }

        [Test]
        public void TheStart_WhereTheDefaultLanguagesTablesDoNotLoad_WearsTheFallbackFonts()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Default = Of("ko");
            _settings.Missing.Add("ko");
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("the start is in 'ko'"));
            LogAssert.Expect(LogType.Warning, new Regex("tables of 'ko' did not load"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.InitializeAsync()));

            CollectionAssert.AreEqual(new[] { "ko" }, _raised);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void AChoiceWhileTheDefaultLanguageComesIn_Decides()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Default = Of("ko");
            _loader.Fail.Add("Japanese medium");
            _loader.Hold.Add("East");
            var service = NewService();

            var start = service.InitializeAsync();
            Assert.AreSame(Of("ko"), _settings.Selected);
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("de")));

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(start));
            CollectionAssert.AreEqual(new[] { "de" }, _raised);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void TheStart_WhereTheDefaultLanguagesFontsDoNotLoadEither_WearsTheFallbackFonts()
        {
            _settings.Startup = _settings.Default = Of("ja");
            _loader.Fail.Add("Japanese medium");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja' did not load: the start is in 'ja', in the fallback fonts"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.InitializeAsync()));

            CollectionAssert.AreEqual(new[] { "ja" }, _raised);
            AssertWears("Latin bold", "Latin medium"); // not one text in Japanese letters and the next in others
            AssertHolds();
            _loader.Fail.Clear();
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("ja")), "chosen again, it is tried again");
            AssertWears("Japanese bold", "Japanese medium");
        }

        [Test]
        public void TheStart_WhereTheTablesDoNotLoad_WearsTheFallbackFonts()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.Missing.Add("ja");
            LogAssert.Expect(LogType.Warning, new Regex("tables of 'ja' did not load"));
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.NotLoaded, Ended(service.InitializeAsync()));

            CollectionAssert.AreEqual(new[] { "ja" }, _raised);
            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void AChoiceDuringTheStart_DoesNotWaitForTheStartsFonts()
        {
            _saved = new FakeLocalePersistence("ja");
            _loader.Hold.Add("Japanese medium");
            var service = NewService();

            var start = service.InitializeAsync();
            Assert.IsFalse(start.IsCompleted);
            var change = service.SetLocaleAsync("de");

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(change));
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(start));
            CollectionAssert.AreEqual(new[] { "de" }, _raised);
            AssertHolds();
        }

        [Test]
        public void TheStart_WhereUnityHadChosenAnotherLanguage_EndsWithTheChoicesFonts()
        {
            _settings.Startup = Of("ko");
            _ = _settings.InitializeAsync(); // e.g. a LocalizedString on the first screen
            _saved = new FakeLocalePersistence("ja");
            var service = NewService();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.InitializeAsync()));

            AssertWears("Japanese bold", "Japanese medium");
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
        }

        [Test]
        public void AChoiceOfTheStartsLanguage_LoadsAFontAnew_ThatFailedInTheStart()
        {
            _saved = new FakeLocalePersistence("ja");
            _settings.HoldPreload = true;
            _loader.Fail.Add("Japanese bold");
            var service = NewService();

            var start = service.InitializeAsync();
            var change = service.SetLocaleAsync("ja");
            _loader.Fail.Clear();
            _settings.EndPreload();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(change));
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(start));
            Assert.AreEqual(2, _loader.Loads("Japanese bold"));
            _title.Apply(); // the first load is let go by now, and has not taken the second with it
            AssertWears("Japanese bold", "Japanese medium");
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
        }

        // ── The texts ──

        [Test]
        public void ATextThatIsOff_ChangesWithTheOthers()
        {
            _title.gameObject.SetActive(false);
            var service = Started("ja");
            AssertWears("Japanese bold", "Japanese medium");

            service.SetLocaleAsync("en");

            AssertWears("Latin bold", "Latin medium");
            Assert.AreSame(_loader.Font("Latin bold").material, MaterialOf(_title));
        }

        [Test]
        public void ATextMadeLater_WearsTheFontAtOnce()
        {
            Started("ja");

            var late = Text("Late", _bodies);

            Assert.AreEqual("Japanese medium", FontOf(late).name);
        }

        [Test]
        public void AText_FindsItsFontByKey_ThroughAnotherCopyOfItsMap()
        {
            // In a build a scene and a prefab in a bundle each hold a copy of the map they name.
            Started("ja");

            var late = Text("Late", Made(TitleMap()));

            Assert.AreEqual("Japanese bold", FontOf(late).name);
            Assert.AreSame(_loader.Material("Japanese outline"), MaterialOf(late));
        }

        [Test]
        public void AFontThatNobodyLoads_LeavesTheFallbackFont_AndIsLoggedOnce()
        {
            var service = Started("ja");
            var map = Made(LocaleFontMap.Create(_loader.Font("Latin thin"), null, FakeFontLoader.Entry("ja", "Japanese thin")));
            map.name = "Thin";
            LogAssert.Expect(LogType.Warning, new Regex("'Thin'.*'ja'"));
            var logged = 0;
            void Log(string message, string stack, LogType type) => logged++;
            Application.logMessageReceived += Log;
            try
            {
                var text = Text("Thin", map);
                Assert.AreEqual("Latin thin", FontOf(text).name);
                text.Apply();
                service.SetLocaleAsync("ja");
            }
            finally
            {
                Application.logMessageReceived -= Log;
            }

            Assert.AreEqual(1, logged);
        }

        [Test]
        public void ALanguageThatIsNotInForce_IsNoReasonToWarn()
        {
            Started();
            var logged = 0;
            void Log(string message, string stack, LogType type) => logged++;
            Application.logMessageReceived += Log;

            var found = LocaleFonts.TryFind(_titles, Of("ja"), out _, out _, out _); // e.g. a LocalizedTmpText whose words come first

            Application.logMessageReceived -= Log;
            Assert.IsFalse(found);
            Assert.AreEqual(0, logged);
        }

        [Test]
        public void AServiceWithoutMaps_LeavesTheTextsToTheOneWithThem()
        {
            Started("ja");

            var other = new LocaleService(new FakeLocalePersistence(), _settings);
            Assert.AreEqual(LocaleChangeResult.Changed, Ended(other.InitializeAsync()));
            _title.Apply();

            AssertWears("Japanese bold", "Japanese medium");
        }

        [Test]
        public void ATextThatLosesItsMap_WearsWhatItWasMadeWith()
        {
            var service = Started("ja");

            _title.Map = null;

            Assert.AreEqual("Latin bold", FontOf(_title).name);
            var texts = LocaleFonts.TextCount;
            service.SetLocaleAsync("en");
            Assert.AreEqual(1, texts, "it changes with the language no more");
        }

        [Test]
        public void ATextMadeWithAnotherFontThanItsMaps_IsBackInIt_AsItLosesTheMap()
        {
            var text = Made(new GameObject("Thin")).AddComponent<TextMeshProUGUI>();
            text.font = _loader.Font("Latin thin");
            Started("ja");
            var localizer = text.gameObject.AddComponent<FontLocalizer>();
            localizer.Map = _titles;
            Assert.AreEqual("Japanese bold", text.font.name);

            localizer.Map = null;

            Assert.AreEqual("Latin thin", text.font.name);
        }

        [Test]
        public void ACopyThatLosesItsMap_DoesNotStayInALanguagesFont()
        {
            Started("ja");
            var copy = Made(Object.Instantiate(_title.gameObject)).GetComponent<FontLocalizer>();

            copy.Map = null;

            Assert.AreEqual("Latin bold", FontOf(copy).name, "what the text it was copied from was made with is not known");
        }

        [Test]
        public void ATextWhoseOwnFontIsGone_WearsTheFallbackFont_AsItLosesItsMap()
        {
            var text = Made(new GameObject("Thin")).AddComponent<TextMeshProUGUI>();
            text.font = _loader.Font("Latin thin");
            Started("ja");
            var localizer = text.gameObject.AddComponent<FontLocalizer>();
            localizer.Map = _titles;
            Object.DestroyImmediate(_loader.Font("Latin thin")); // as of a copy that was found only after its font had left

            localizer.Map = null;

            Assert.AreEqual("Latin bold", text.font.name);
        }

        [Test]
        public void ACopyMadeInAnotherLanguage_GoesBackToTheFallbackFontsOwnMaterial()
        {
            var service = Started("ja");
            var copy = Made(Object.Instantiate(_title.gameObject)).GetComponent<FontLocalizer>();
            copy.Apply();
            Assert.AreEqual("Japanese bold", FontOf(copy).name);

            service.SetLocaleAsync("en");

            Assert.AreEqual("Latin bold", FontOf(copy).name);
            Assert.AreSame(_loader.Font("Latin bold").material, MaterialOf(copy));
        }

        [Test]
        public void InEditMode_ATextThatNobodySetUp_KeepsItsFont()
        {
            // It may be a scene's that is open and will be saved, with a direct reference to that font.
            var service = Started();
            var copy = Made(Object.Instantiate(_title.gameObject)).GetComponent<FontLocalizer>();

            service.SetLocaleAsync("ja");

            AssertWears("Japanese bold", "Japanese medium");
            Assert.AreEqual("Latin bold", FontOf(copy).name);
        }

        [Test]
        public void AText_GoesBackToTheMaterialItWasMadeWith()
        {
            var text = Made(new GameObject("Outlined")).AddComponent<TextMeshProUGUI>();
            TmpFontApplier.Apply(text, _loader.Font("Latin bold"), _loader.Material("Outline"));
            var localizer = text.gameObject.AddComponent<FontLocalizer>();
            localizer.Map = _titles;
            Assert.AreSame(_loader.Material("Outline"), text.fontSharedMaterial, "nothing to change yet");
            var service = Started("ja");
            Assert.AreEqual("Japanese bold", text.font.name);

            service.SetLocaleAsync("en");

            Assert.AreSame(_loader.Material("Outline"), text.fontSharedMaterial);
        }

        [Test]
        public void AText_WearsTheMapsFallbackMaterial()
        {
            var map = Made(LocaleFontMap.Create(_loader.Font("Latin bold"), _loader.Material("Glow"), FakeFontLoader.Entry("ja", "Japanese bold")));
            var service = Started();
            var text = Text("Glowing", map);
            Assert.AreSame(_loader.Material("Glow"), MaterialOf(text));

            service.SetLocaleAsync("ja");
            Assert.AreSame(_loader.Font("Japanese bold").material, MaterialOf(text));
            service.SetLocaleAsync("en");

            Assert.AreSame(_loader.Material("Glow"), MaterialOf(text));
        }

        [Test]
        public void DestroyedTexts_LeaveTheList()
        {
            var service = Started();
            var before = LocaleFonts.TextCount;
            var hidden = Text("Hidden", _titles); // never enabled: Unity sends it no OnDestroy
            Assert.AreEqual(before + 1, LocaleFonts.TextCount);
            Object.DestroyImmediate(hidden.gameObject);

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("ja")));

            Assert.AreEqual(before, LocaleFonts.TextCount);
        }

        // ── The end ──

        [Test]
        public void Dispose_LetsEverythingGo_AndTheTextsWearTheFallbackFonts()
        {
            Started("ja");

            _fonts.Dispose();
            _fonts.Dispose();

            AssertWears("Latin bold", "Latin medium");
            AssertHolds();
        }

        [Test]
        public void Dispose_LeavesTheLanguagesWithoutFontsOfTheirOwn()
        {
            var service = Started("ja");
            _fonts.Dispose();

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(service.SetLocaleAsync("de")));
        }

        [Test]
        public void Dispose_OfTheNewestOne_LeavesTheFallbackFonts()
        {
            var older = _fonts;
            Started("ko");
            _fonts = new LocaleFonts(_loader, _titles, _bodies);
            Started("ko");

            _fonts.Dispose();
            AssertWears("Latin bold", "Latin medium");
            older.Dispose();

            AssertHolds();
        }

        [Test]
        public void Dispose_DuringAChange_EndsIt()
        {
            var service = Started();
            _loader.Hold.Add("Japanese medium");
            var change = service.SetLocaleAsync("ja");
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));

            _fonts.Dispose();

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(change));
            AssertHolds();
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'ja'"));
            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, Ended(service.SetLocaleAsync("ja")), "nothing loads after it");
            AssertHolds();
        }

        [Test]
        public void Dispose_OfAnOlderOne_LeavesTheNewerOnesTexts()
        {
            var older = _fonts;
            Started("ko");
            using var newer = new LocaleFonts(_loader, _titles, _bodies);
            _fonts = newer;
            _saved = new FakeLocalePersistence("ja");
            Started();
            AssertWears("Japanese bold", "Japanese medium");

            older.Dispose();

            AssertWears("Japanese bold", "Japanese medium");
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
        }

        [Test]
        public void ANewPlay_WithoutADomainReload_StartsAnew()
        {
            Started("ja");
            LocaleFonts.StartAnew(); // Addressables has dropped every load as Play ended
            Assert.AreEqual(0, LocaleFonts.TextCount);
            _title.Apply();
            _body.Apply();
            AssertWears("Latin bold", "Latin medium");
            _loader.Log.Clear();
            _loader.Hold.Add("Japanese medium");
            var start = NewService().InitializeAsync();
            _title.Apply();
            Assert.AreEqual("Latin bold", FontOf(_title).name, "the last Play's language is not in force");
            _loader.End("Japanese medium");

            Assert.AreEqual(LocaleChangeResult.Changed, Ended(start));
            AssertWears("Japanese bold", "Japanese medium");
            AssertHolds("Japanese bold", "Japanese outline", "Japanese medium");
            _fonts.Dispose();
            foreach (var name in new[] { "Japanese bold", "Japanese outline", "Japanese medium" }) Assert.AreEqual(0, _loader.Held(name), "let go once: " + name);
        }

        [UnityTest]
        public IEnumerator EditMode_DoesNotWearTheLastPlaysLanguage()
        {
            yield return new EnterPlayMode();
            var fonts = new LocaleFonts(new FakeFontLoader());
            var locale = Locale.CreateLocale("ja");
            fonts.Wear(locale, fonts.Take(locale));
            Assert.AreSame(locale, LocaleFonts.LocaleInForce);

            yield return new ExitPlayMode();

            Assert.IsNull(LocaleFonts.LocaleInForce);
        }
    }
}
