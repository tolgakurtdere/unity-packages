using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace TK.Localization.Tests
{
    public sealed class TmpRtlTests
    {
        private const string Arabic = "مرحبا";

        private GameObject _go;
        private TextMeshProUGUI _text;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("TmpRtl");
            _text = _go.AddComponent<TextMeshProUGUI>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        [Test]
        public void SetText_Arabic_IsShapedAndLaidOutRightToLeft()
        {
            TmpRtl.SetText(_text, Arabic);

            Assert.IsTrue(_text.isRightToLeftText);
            Assert.AreEqual(RtlText.Fix(Arabic), _text.text);
        }

        [Test]
        public void SetText_DigitsAfterArabic_AreLaidOutLeftToRight()
        {
            TmpRtl.SetText(_text, Arabic);

            TmpRtl.SetText(_text, "100");

            Assert.IsFalse(_text.isRightToLeftText, "right-to-left would show 001");
            Assert.AreEqual("100", _text.text);
        }

        [Test]
        public void SetText_Latin_IsWrittenAsIs_LeftToRight()
        {
            _text.isRightToLeftText = true;

            TmpRtl.SetText(_text, "OK");

            Assert.IsFalse(_text.isRightToLeftText, "right-to-left would show KO");
            Assert.AreEqual("OK", _text.text);
        }

        [Test]
        public void SetText_EmptyOrNull_IsLeftToRight()
        {
            _text.isRightToLeftText = true;
            TmpRtl.SetText(_text, string.Empty);
            Assert.IsFalse(_text.isRightToLeftText);

            _text.isRightToLeftText = true;
            TmpRtl.SetText(_text, null);
            Assert.IsFalse(_text.isRightToLeftText);
        }

        [Test]
        public void SetText_NoText_DoesNothing()
        {
            Assert.DoesNotThrow(() => TmpRtl.SetText(null, Arabic));
        }
    }
}
