using NUnit.Framework;
using TK.Localization;

namespace TK.Localization.Tests
{
    public sealed class RtlTextTests
    {
        // Arabic "marhaba" (hello). Isolated code points on input; shaping + reversal must change it.
        private const string Arabic = "مرحبا";

        [Test]
        public void Fix_KeepsLogicalOrder_ForTmpsRightToLeftMode()
        {
            // ba + ta: shaped to ba's initial form and ta's final form, first letter first. TMP's
            // right-to-left mode then places the first glyph rightmost; a left-to-right box would show
            // them reversed.
            Assert.AreEqual("\uFE91\uFE96", RtlText.Fix("\u0628\u062A"));
        }

        // In TMP's right-to-left mode the string is drawn last character leftmost, so a number reads correctly
        // when its digits come out reversed at the end of the shaped text.
        [Test]
        public void Fix_LeavesAsciiDigitsReadableInRightToLeftMode()
        {
            Assert.That(RtlText.Fix("مرحبا 100"), Does.EndWith(" 001"));
        }

        [Test]
        public void Fix_LeavesPersianDigitsReadableInRightToLeftMode()
        {
            // "level 12" with Persian digits; without the fix the screen shows 21.
            Assert.That(RtlText.Fix("سطح \u06F1\u06F2"), Does.EndWith(" \u06F2\u06F1"));
        }

        [Test]
        public void Fix_LeavesArabicIndicDigitsReadableInRightToLeftMode()
        {
            Assert.That(RtlText.Fix("المستوى \u0661\u0662"), Does.EndWith(" \u0662\u0661"));
        }

        [Test]
        public void Fix_KeepsRichTextTagsAroundTheText()
        {
            var result = RtlText.Fix("<b>" + Arabic + "</b>");

            Assert.That(result, Does.StartWith("<b>"));
            Assert.That(result, Does.EndWith("</b>"));
        }

        [Test]
        public void IsRtl_ArabicString_True()
        {
            Assert.IsTrue(RtlText.IsRtl(Arabic));
        }

        [Test]
        public void IsRtl_EnglishString_False()
        {
            Assert.IsFalse(RtlText.IsRtl("Hello"));
        }

        [Test]
        public void IsRtl_EmptyOrNull_False()
        {
            Assert.IsFalse(RtlText.IsRtl(string.Empty));
            Assert.IsFalse(RtlText.IsRtl(null));
        }

        [Test]
        public void Fix_LtrInput_Unchanged()
        {
            Assert.AreEqual("Hello 123", RtlText.Fix("Hello 123"));
        }

        [Test]
        public void Fix_Empty_ReturnsInput()
        {
            Assert.AreEqual(string.Empty, RtlText.Fix(string.Empty));
            Assert.IsNull(RtlText.Fix(null));
        }

        [Test]
        public void Fix_ArabicInput_NonEmpty_AndTransformed()
        {
            string result = RtlText.Fix(Arabic);

            Assert.IsFalse(string.IsNullOrEmpty(result), "Shaped Arabic output should be non-empty.");
            Assert.AreNotEqual(Arabic, result, "Shaping + reversal should change the raw Arabic input.");
        }

        [Test]
        public void Fix_PreservesRichTextTag()
        {
            string result = RtlText.Fix("<b>" + Arabic + "</b>");

            StringAssert.Contains("<b>", result);
            StringAssert.Contains("</b>", result);
        }

        [Test]
        public void Fix_IsDeterministic()
        {
            // Guards the shared static buffer against cross-call contamination:
            // two calls on the same input must produce identical output.
            string first = RtlText.Fix(Arabic);
            string second = RtlText.Fix(Arabic);

            Assert.AreEqual(first, second);
        }
    }
}
