using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace TK.Localization.Tests
{
    public sealed class TmpFontApplierTests
    {
        private FakeFontLoader _fonts;
        private GameObject _go;
        private TextMeshProUGUI _text;

        [SetUp]
        public void SetUp()
        {
            _fonts = new FakeFontLoader();
            _go = new GameObject("TmpTarget");
            _text = _go.AddComponent<TextMeshProUGUI>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            _fonts.Dispose();
        }

        [Test]
        public void Apply_PutsTheFontOn_WithItsMaterial()
        {
            TmpFontApplier.Apply(_text, _fonts.Font("Latin"), _fonts.Material("Outline"));

            Assert.AreSame(_fonts.Font("Latin"), _text.font);
            Assert.AreSame(_fonts.Material("Outline"), _text.fontSharedMaterial);
        }

        [Test]
        public void Apply_WithoutAMaterial_TakesTheFontsOwn_AlsoWhereTheFontStays()
        {
            TmpFontApplier.Apply(_text, _fonts.Font("Latin"), _fonts.Material("Outline"));

            TmpFontApplier.Apply(_text, _fonts.Font("Latin"));

            Assert.AreSame(_fonts.Font("Latin").material, _text.fontSharedMaterial);
        }

        [Test]
        public void Apply_LeavesTheTextDirectionAlone()
        {
            _text.isRightToLeftText = true;

            TmpFontApplier.Apply(_text, _fonts.Font("Latin"));

            Assert.IsTrue(_text.isRightToLeftText, "it follows each string's content");
        }

        [Test]
        public void Apply_NoTextOrNoFont_DoesNothing()
        {
            TmpFontApplier.Apply(_text, _fonts.Font("Latin"));

            Assert.DoesNotThrow(() => TmpFontApplier.Apply(_text, null));
            Assert.DoesNotThrow(() => TmpFontApplier.Apply(null, _fonts.Font("Latin")));

            Assert.AreSame(_fonts.Font("Latin"), _text.font);
        }
    }
}
