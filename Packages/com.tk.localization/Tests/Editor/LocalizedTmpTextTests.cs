using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace TK.Localization.Tests
{
    /// <summary>
    /// LocalizedTmpText's string callback, driven directly: in EditMode its OnEnable never runs, so the test
    /// sets the cached TMP_Text and calls the callback the LocalizedString would call.
    /// </summary>
    public sealed class LocalizedTmpTextTests
    {
        private const string Arabic = "مرحبا";

        private GameObject _go;
        private TextMeshProUGUI _text;
        private LocalizedTmpText _component;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("LocalizedTmpText");
            _text = _go.AddComponent<TextMeshProUGUI>();
            _component = _go.AddComponent<LocalizedTmpText>();
            typeof(LocalizedTmpText).GetField("_text", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(_component, _text);
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private void Deliver(string value) =>
            typeof(LocalizedTmpText).GetMethod("OnStringChanged", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_component, new object[] { value });

        [Test]
        public void Digits_AreLaidOutLeftToRight_InAnRtlLocale()
        {
            _text.isRightToLeftText = true; // as an Arabic locale left it

            Deliver("100");

            Assert.IsFalse(_text.isRightToLeftText, "right-to-left would show 001");
            Assert.AreEqual("100", _text.text);
        }

        [Test]
        public void Arabic_WithNoFontMap_IsShapedAndLaidOutRightToLeft()
        {
            Deliver(Arabic);

            Assert.IsTrue(_text.isRightToLeftText, "the shaped text is in TMP's right-to-left order");
            Assert.AreEqual(RtlText.Fix(Arabic), _text.text);
        }
    }
}
