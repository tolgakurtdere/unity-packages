using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.TestTools;
using UnityEngine.TextCore;
using Object = UnityEngine.Object;

namespace TK.Localization.PlayModeTests
{
    // A language's fonts, over Unity Localization and Addressables themselves. Turkish and German have a font of their
    // own here, English wears the map's.
    public sealed partial class UnityLocalizationTests
    {
        private const string TurkishKey = "11111111111111111111111111111111";
        private const string GermanKey = "22222222222222222222222222222222";
        private const string NowhereKey = "33333333333333333333333333333333";

        private readonly List<Object> _made = new();
        private SlowAssets _fontAssets;
        private LocaleFonts _fonts;
        private LocaleFontMap _map;

        private void MakeFonts(string germanKey = GermanKey, int frames = LoadFrames)
        {
            _fontAssets = new SlowAssets(frames);
            _fontAssets.Add(TurkishKey, "Turkish", MakeFont("Turkish"));
            _fontAssets.Add(GermanKey, "German", MakeFont("German"));
            _map = LocaleFontMap.Create(MakeFont("Latin"), null,
                new LocaleFontInfo("tr", new AssetReferenceT<TMP_FontAsset>(TurkishKey)),
                new LocaleFontInfo("de", new AssetReferenceT<TMP_FontAsset>(germanKey)));
            _made.Add(_map);
            _fonts = new LocaleFonts(_map);
        }

        private void TearDownFonts()
        {
            _fonts?.Dispose();
            _fonts = null;
            _fontAssets?.Dispose();
            _fontAssets = null;
            foreach (var made in _made) if (made) Object.Destroy(made);
            _made.Clear();
        }

        // By hand: TextMesh Pro makes a font only where its essential resources are imported.
        private TMP_FontAsset MakeFont(string name)
        {
            var font = ScriptableObject.CreateInstance<TMP_FontAsset>();
            JsonUtility.FromJsonOverwrite("{\"m_Version\":\"1.1.0\"}", font);
            var atlas = new Texture2D(8, 8);
            font.name = name;
            font.atlasTextures = new[] { atlas };
            font.material = new Material(Shader.Find("UI/Default")) { mainTexture = atlas };
            var glyph = new Glyph(1, new GlyphMetrics(4, 4, 0, 4, 5), new GlyphRect(0, 0, 4, 4));
            font.glyphTable.Add(glyph);
            foreach (var sign in "…_") font.characterTable.Add(new TMP_Character(sign, glyph));
            _made.AddRange(new Object[] { atlas, font.material, font });
            return font;
        }

        // Inactive until it is set up, as in a prefab.
        private T MakeText<T>(string name, out TMP_Text text) where T : MonoBehaviour
        {
            var made = new GameObject(name);
            _made.Add(made);
            made.SetActive(false);
            text = made.AddComponent<TextMeshProUGUI>();
            text.font = _map.FallbackFont;
            var component = made.AddComponent<T>();
            Set(component, "_map", _map);
            return component;
        }

        private static void Set(object component, string field, object value) =>
            component.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(component, value);

        private LocaleService NewServiceWithFonts()
        {
            var service = new LocaleService(_saved, _fonts, Texts);
            service.OnLocaleChanged += locale => _written.Add(locale.Identifier.Code);
            return service;
        }

        [UnityTest]
        public IEnumerator Fonts_ComeWithTheLanguage_OnEveryText_AndGoWithIt()
        {
            MakeFonts();
            MakeText<FontLocalizer>("On", out var on).gameObject.SetActive(true);
            var pooled = MakeText<FontLocalizer>("Pooled", out var off).gameObject;
            pooled.SetActive(true);
            pooled.SetActive(false);
            MakeText<FontLocalizer>("Set up before it is shown", out var hidden).Apply();
            var label = MakeText<LocalizedTmpText>("With its words", out var words);
            Set(label, "_string", new LocalizedString(Texts, "play"));
            label.gameObject.SetActive(true);
            var closed = MakeText<LocalizedTmpText>("With its words, off", out var closedWords);
            Set(closed, "_string", new LocalizedString(Texts, "play"));
            closed.gameObject.SetActive(true);
            closed.gameObject.SetActive(false);
            var texts = new[] { on, off, hidden, words, closedWords };
            void AssertAllWear(string font)
            {
                foreach (var text in texts) Assert.AreEqual(font, text.font.name, text.name);
            }

            var service = NewServiceWithFonts();
            yield return Until(service.InitializeAsync());
            closed.gameObject.SetActive(true); // it has had words and a font, and is off again
            for (var frame = 0; frame < 10 && closedWords.text != "play in en"; frame++) yield return null;
            closed.gameObject.SetActive(false);
            AssertAllWear("Latin");
            var seen = new List<string>();
            service.OnLocaleChanged += _ =>
            {
                AssertAllWear(on.font.name);
                seen.Add(on.font.name + " on, unloaded: " + string.Join(" ", _fontAssets.Unloaded));
            };

            var change = service.SetLocaleAsync("tr");
            while (!change.IsCompleted)
            {
                var languageOfTheWords = words.text == "play in tr" ? "Turkish" : "Latin";
                Assert.AreEqual(languageOfTheWords, words.font.name, "the words and their font come in one frame");
                yield return null;
            }

            Assert.AreEqual(LocaleChangeResult.Changed, change.Result);
            Assert.AreEqual("play in tr", words.text);
            AssertAllWear("Turkish");
            MakeText<FontLocalizer>("Later", out var later).gameObject.SetActive(true);
            Assert.AreEqual("Turkish", later.font.name, "as it is enabled");

            yield return Until(service.SetLocaleAsync("de"));
            AssertAllWear("German");
            yield return Until(service.SetLocaleAsync("en"));
            AssertAllWear("Latin");

            CollectionAssert.AreEqual(new[] { "Turkish on, unloaded: ", "German on, unloaded: ", "Latin on, unloaded: Turkish" }, seen);
            CollectionAssert.AreEqual(new[] { "Turkish", "German" }, _fontAssets.Unloaded);
            CollectionAssert.AreEqual(new[] { "Turkish", "German" }, _fontAssets.Asked, "each once");
            Assert.IsFalse(_fontAssets.Blocked);
        }

        [UnityTest]
        public IEnumerator Fonts_ComeWithTheWordsOfATable_ThatIsInBeforeTheChangeIsTold()
        {
            MakeFonts();
            var label = MakeText<LocalizedTmpText>("With its words", out var words);
            Set(label, "_string", new LocalizedString(Texts, "play"));
            var service = new LocaleService(_saved, _fonts, Texts, LateTexts);
            yield return Until(service.InitializeAsync());
            label.gameObject.SetActive(true);

            var change = service.SetLocaleAsync("tr");
            var wordsCameFirst = false;
            while (!change.IsCompleted)
            {
                if (words.text == "play in tr")
                {
                    wordsCameFirst = true;
                    Assert.AreEqual("Turkish", words.font.name);
                }

                yield return null;
            }

            Assert.AreEqual(LocaleChangeResult.Changed, change.Result);
            Assert.IsTrue(wordsCameFirst);
        }

        [UnityTest]
        public IEnumerator Fonts_AreToldOutsideAddressablesOwnCallback()
        {
            // Addressables refuses a synchronous load inside of it, and a handler may need one.
            _saved.Code = "tr";
            MakeFonts(frames: 4 * LoadFrames); // the last to come in, so the start is told as they do
            var service = NewServiceWithFonts();
            TMP_FontAsset loaded = null;
            service.OnLocaleChanged += _ => loaded = Addressables.LoadAssetAsync<TMP_FontAsset>(GermanKey).WaitForCompletion();

            yield return Until(service.InitializeAsync());

            Assert.IsTrue(loaded);
        }

        [UnityTest]
        public IEnumerator Fonts_LoadBesideTheTables_AtTheStart()
        {
            _saved.Code = "tr";
            MakeFonts(frames: 3 * LoadFrames);
            var besideTheTables = false;
            _fontAssets.OnAsked = () => besideTheTables = !LocalizationSettings.InitializationOperation.IsDone;
            MakeText<FontLocalizer>("Text", out var text).gameObject.SetActive(true);
            Assert.AreEqual("Latin", text.font.name);
            yield return null;
            CollectionAssert.IsEmpty(_preload.Asked, "a text that is enabled does not start Unity Localization");
            var service = NewServiceWithFonts();

            var start = service.InitializeAsync();
            yield return Until(start);

            Assert.AreEqual(LocaleChangeResult.Changed, start.Result);
            Assert.IsTrue(besideTheTables);
            CollectionAssert.AreEqual(new[] { "Turkish" }, _fontAssets.Asked);
            CollectionAssert.AreEqual(new[] { "tr" }, _written);
            Assert.AreEqual("Turkish", text.font.name);
        }

        [UnityTest]
        public IEnumerator Fonts_DoNotMakeTheStartBlockTheFrame_WhereALocaleWasSetOnUnityBeforeItsLocalesAreIn()
        {
            // A map looks through the locale's fallbacks, which Unity finds in its list of locales.
            MakeFonts();
            _assets = new LocaleAssets(_locales.List);
            _settings.SetAvailableLocales(_assets.Provider);
            LocalizationSettings.SelectedLocale = _locales.List[0];
            var service = NewServiceWithFonts();

            var start = service.InitializeAsync();
            Assert.IsFalse(_assets.Blocked);
            yield return Until(start);

            Assert.IsFalse(_assets.Blocked);
            Assert.AreEqual(LocaleChangeResult.Changed, start.Result);
        }

        [UnityTest]
        public IEnumerator Fonts_OfAChangeWithoutItsTables_LeaveTheWordsAndTheirFontAsTheyWere()
        {
            _saved.Code = "tr";
            _tables.Missing.Add("de");
            MakeFonts();
            var label = MakeText<LocalizedTmpText>("With its words", out var words);
            Set(label, "_string", new LocalizedString(Texts, "play"));
            var service = NewServiceWithFonts();
            yield return Until(service.InitializeAsync());
            label.gameObject.SetActive(true);
            for (var frame = 0; frame < 10 && words.text != "play in tr"; frame++) yield return null;
            Assert.AreEqual("Turkish", words.font.name);
            LogAssert.ignoreFailingMessages = true; // Unity logs the table it did not find in its own words

            var change = service.SetLocaleAsync("de");
            while (!change.IsCompleted)
            {
                Assert.IsTrue(words.font, "never without a font");
                yield return null;
            }

            Assert.AreEqual(LocaleChangeResult.NotLoaded, change.Result);
            for (var frame = 0; frame < 10 && words.text != "play in tr"; frame++) yield return null;
            Assert.AreEqual("play in tr", words.text);
            Assert.AreEqual("Turkish", words.font.name);
            CollectionAssert.AreEqual(new[] { "German" }, _fontAssets.Unloaded);
        }

        [UnityTest]
        public IEnumerator Fonts_ThatAreNowhere_LeaveTheStartInTheProjectsLanguage()
        {
            _saved.Code = "de";
            LocalizationSettings.ProjectLocale = _locales.GetLocale(new LocaleIdentifier("tr"));
            MakeFonts(germanKey: NowhereKey);
            LogAssert.Expect(LogType.Error, new Regex(NowhereKey)); // Addressables' own
            LogAssert.Expect(LogType.Warning, new Regex("fonts of 'de' did not load: the start is in 'tr'"));
            MakeText<FontLocalizer>("Text", out var text).gameObject.SetActive(true);
            var service = NewServiceWithFonts();

            var start = service.InitializeAsync();
            yield return Until(start);

            Assert.AreEqual(LocaleChangeResult.FontsNotLoaded, start.Result);
            Assert.AreEqual("tr", service.Current.Identifier.Code);
            CollectionAssert.AreEqual(new[] { "tr" }, _written);
            Assert.AreEqual("Turkish", text.font.name);
            Assert.AreEqual("de", _saved.Code);
        }

        [UnityTest]
        public IEnumerator Fonts_OfAChangeThatIsReplaced_AreNotWaitedFor_AndGoAsTheirLoadEnds()
        {
            MakeFonts(frames: 6 * LoadFrames);
            var service = NewServiceWithFonts();
            yield return Until(service.InitializeAsync());
            _written.Clear();

            var first = service.SetLocaleAsync("tr");
            yield return null;
            var last = service.SetLocaleAsync("en");
            Assert.AreEqual(LocaleChangeResult.Superseded, first.Result);
            yield return Until(last);

            Assert.AreEqual(LocaleChangeResult.Changed, last.Result);
            CollectionAssert.AreEqual(new[] { "en" }, _written);
            CollectionAssert.IsEmpty(_fontAssets.Unloaded, "it still loads: Addressables cannot take that back");
            for (var frame = 0; frame < 60 && _fontAssets.Unloaded.Count == 0; frame++) yield return null;
            CollectionAssert.AreEqual(new[] { "Turkish" }, _fontAssets.Unloaded);
        }

        [UnityTest]
        public IEnumerator Fonts_CostALanguageWithoutItsOwn_NoFrameAtTheStart()
        {
            var frames = new List<int>();
            for (var round = 0; round < 2; round++)
            {
                if (round == 1)
                {
                    LocalizationSettings.Instance = _before;
                    MakeSettings();
                    MakeFonts();
                }

                var service = round == 0 ? new LocaleService(_saved, Texts) : new LocaleService(_saved, _fonts, Texts);
                var start = service.InitializeAsync();
                var began = Time.frameCount;
                yield return Until(start);
                Assert.AreEqual(LocaleChangeResult.Changed, start.Result);
                frames.Add(Time.frameCount - began);
            }

            CollectionAssert.AreEqual(new[] { 10, 10 }, frames, "what 0.3.1 took, which knew no fonts");
            CollectionAssert.IsEmpty(_fontAssets.Asked);
        }
    }
}
