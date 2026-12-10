using NUnit.Framework;
using TMPro;
using UnityEngine;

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
            _go = new GameObject("FontLocalizer");
            _text = _go.AddComponent<TextMeshProUGUI>();
            _localizer = _go.AddComponent<FontLocalizer>(); // OnEnable does not run in EditMode
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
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
    }
}
