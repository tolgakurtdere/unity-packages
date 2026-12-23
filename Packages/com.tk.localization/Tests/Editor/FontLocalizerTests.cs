using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;

namespace TK.Localization.Tests
{
    public sealed class FontLocalizerTests
    {
        private const string Arabic = "مرحبا";

        private GameObject _go;
        private TextMeshProUGUI _text;
        private FontLocalizer _localizer;

        [SetUp]
        public void SetUp()
        {
            LocaleFonts.StartAnew();
            _go = new GameObject("FontLocalizer");
            _text = _go.AddComponent<TextMeshProUGUI>();
            _localizer = _go.AddComponent<FontLocalizer>(); // OnEnable does not run in EditMode
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _fonts?.Dispose();
            _fonts = null;
            LocaleFonts.StartAnew();
        }

        [Test]
        public void SetText_Arabic_IsShapedAndLaidOutRightToLeft()
        {
            _localizer.SetText(Arabic); // e.g. wired to a LocalizeStringEvent's Update String

            Assert.IsTrue(_text.isRightToLeftText);
            Assert.AreEqual(RtlText.Fix(Arabic), _text.text);
        }

        [Test]
        public void SetText_DigitsAfterArabic_AreLaidOutLeftToRight()
        {
            _localizer.SetText(Arabic);

            _localizer.SetText("100");

            Assert.IsFalse(_text.isRightToLeftText);
            Assert.AreEqual("100", _text.text);
        }

        // ── The font ── (what it wears with the language is in LanguageFontsTests)

        private FakeFontLoader _fonts;

        private LocaleFontMap Map(string font, string material = null)
        {
            _fonts ??= new FakeFontLoader();
            return LocaleFontMap.Create(_fonts.Font(font), material == null ? null : _fonts.Material(material));
        }

        [Test]
        public void Apply_BeforeAnyLanguage_WearsTheFallbackFont()
        {
            _localizer.Map = Map("Latin", "Glow");

            Assert.AreSame(_fonts.Font("Latin"), _text.font);
            Assert.AreSame(_fonts.Material("Glow"), _text.fontSharedMaterial);
        }

        [Test]
        public void Map_SetFromCode_IsWornAtOnce_AlsoWhileInactive()
        {
            _localizer.Map = Map("Latin medium");
            _go.SetActive(false);

            var bold = Map("Latin bold");
            _localizer.Map = bold;

            Assert.AreSame(bold, _localizer.Map);
            Assert.AreSame(_fonts.Font("Latin bold"), _text.font);
        }

        [Test]
        public void Map_WithoutAFallbackFont_IsAnError_AndTheTextKeepsItsFont()
        {
            _localizer.Map = Map("Latin");
            var empty = LocaleFontMap.Create(null, null);
            empty.name = "Empty";
            LogAssert.Expect(LogType.Error, new Regex("'Empty'"));

            _localizer.Map = empty;

            Assert.AreSame(_fonts.Font("Latin"), _text.font);
        }

        [Test]
        public void HoldFont_StaysWhateverTheMapSays_UntilFollowLanguage()
        {
            _localizer.Map = Map("Latin");

            _localizer.HoldFont(_fonts.Font("Names"), _fonts.Material("Glow"));
            _localizer.Apply();
            _localizer.Map = Map("Latin bold");
            Assert.AreSame(_fonts.Font("Names"), _text.font);
            Assert.AreSame(_fonts.Material("Glow"), _text.fontSharedMaterial);

            _localizer.FollowLanguage();
            Assert.AreSame(_fonts.Font("Latin bold"), _text.font);
        }

        [Test]
        public void HoldFont_Stays_WhereTheMapIsTakenAway()
        {
            var map = Map("Latin");
            _text.font = _fonts.Font("Latin"); // what it is made with
            _localizer.Map = map;
            _localizer.HoldFont(_fonts.Font("Names"));

            _localizer.Map = null;

            Assert.AreSame(_fonts.Font("Names"), _text.font);
        }

        [Test]
        public void HoldFont_NeedsNoMap()
        {
            _fonts = new FakeFontLoader();

            _localizer.HoldFont(_fonts.Font("Names"));
            _localizer.Apply();

            Assert.AreSame(_fonts.Font("Names"), _text.font);
        }

        [Test]
        public void Preview_WearsThatLanguagesFont_UntilItEnds_AndLoadsNothing()
        {
            const string folder = "Assets/TKLocalizationTestTemp";
            AssetDatabase.DeleteAsset(folder); // left by a run that was cut off
            AssetDatabase.CreateFolder("Assets", "TKLocalizationTestTemp");
            try
            {
                var font = FakeFontLoader.MakeFont("Japanese");
                AssetDatabase.CreateAsset(font, folder + "/Japanese.asset");
                AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
                AssetDatabase.AddObjectToAsset(font.material, font);
                var outline = new Material(font.material);
                AssetDatabase.CreateAsset(outline, folder + "/Outline.mat");
                AssetDatabase.SaveAssets();
                _fonts = new FakeFontLoader();
                string Guid(Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
                _localizer.Map = LocaleFontMap.Create(_fonts.Font("Latin"), null, new LocaleFontInfo("ja",
                    new AssetReferenceT<TMP_FontAsset>(Guid(font)), new AssetReferenceT<Material>(Guid(outline))));
                _go.SetActive(false);

                _localizer.Preview("ja");
                _localizer.Apply(); // as a screen does that sets itself up
                Assert.AreSame(font, _text.font);
                Assert.AreEqual(outline, _text.fontSharedMaterial);

                _localizer.Preview("de");
                Assert.AreSame(_fonts.Font("Latin"), _text.font);

                _localizer.Preview("ja");
                _localizer.EndPreview();
                Assert.AreSame(_fonts.Font("Latin"), _text.font);
                Assert.AreSame(_fonts.Font("Latin").material, _text.fontSharedMaterial);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void Preview_LeavesAFontThatIsHeld()
        {
            _localizer.Map = Map("Latin");
            _localizer.HoldFont(_fonts.Font("Names"));

            _localizer.Preview("ja");

            Assert.AreSame(_fonts.Font("Names"), _text.font);
        }
    }
}
