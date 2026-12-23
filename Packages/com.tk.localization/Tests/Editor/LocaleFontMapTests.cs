using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;

namespace TK.Localization.Tests
{
    public sealed class LocaleFontMapTests
    {
        private readonly List<Object> _made = new();
        private LocaleFontMap _map;

        [SetUp]
        public void SetUp()
        {
            _map = LocaleFontMap.Create(null, null, FakeFontLoader.Entry("ja", "Japanese"), FakeFontLoader.Entry("zh-TW", "Chinese"));
            _made.Add(_map);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var made in _made) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private Locale Make(string code, params Locale[] fallbacks)
        {
            var locale = Locale.CreateLocale(code);
            foreach (var fallback in fallbacks) locale.Metadata.AddMetadata(new FallbackLocale(fallback));
            _made.Add(locale);
            return locale;
        }

        [Test]
        public void ALanguageWithAnEntry_HasItsFont()
        {
            Assert.AreEqual(FakeFontLoader.Key("Japanese"), _map.Find("ja").Font.RuntimeKey);
            Assert.AreSame(_map.Find("ja"), _map.Resolve(Make("ja")));
        }

        [Test]
        public void ALanguageWithoutAnEntry_HasNone_WhichMeansTheFallbackFont()
        {
            foreach (var code in new[] { "en", "tr", "zh", "zz", "", null }) Assert.IsNull(_map.Find(code), code);
            Assert.IsNull(_map.Resolve(Make("en")));
            Assert.IsNull(_map.Resolve(null));
        }

        [Test]
        public void ALanguageWithoutAnEntry_TakesThatOfTheFirstOfItsFallbacksWithOne()
        {
            var hongKong = Make("zh-HK", Make("zh-MO"), Make("zh-TW"), Make("ja"));

            Assert.AreSame(_map.Find("zh-TW"), _map.Resolve(hongKong));
        }

        [Test]
        public void AnEntryThatNamesNoFont_IsNone()
        {
            var map = LocaleFontMap.Create(null, null, new LocaleFontInfo("ja", null), new LocaleFontInfo("ko", new AssetReferenceT<TMP_FontAsset>("")), null);
            _made.Add(map);

            Assert.IsNull(map.Find("ja"));
            Assert.IsNull(map.Find("ko"));

            var none = LocaleFontMap.Create(null, null, null);
            _made.Add(none);
            Assert.IsNull(none.Find("ja"));
        }
    }
}
