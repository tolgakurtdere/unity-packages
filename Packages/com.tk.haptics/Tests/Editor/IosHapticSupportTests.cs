using NUnit.Framework;

namespace TK.Haptics.Tests
{
    [TestFixture]
    public class IosHapticSupportTests
    {
        [TestCase("iPad7,5")]
        [TestCase("iPad13,1")]
        [TestCase("iPod9,1")]
        [TestCase("iPhone8,1")] // iPhone 6s
        [TestCase("iPhone8,2")] // iPhone 6s Plus
        [TestCase("iPhone8,4")] // iPhone SE (1st generation)
        public void ADeviceWithoutHaptics_IsNotSupported(string deviceModel)
        {
            Assert.IsFalse(IosHapticSupport.IsSupported(deviceModel));
        }

        [TestCase("iPhone9,1")] // iPhone 7
        [TestCase("iPhone9,4")] // iPhone 7 Plus
        [TestCase("iPhone10,3")]
        [TestCase("iPhone12,8")]
        [TestCase("iPhone17,1")]
        [TestCase("iPhone30,1")]
        public void AnIphone7OrLater_IsSupported(string deviceModel)
        {
            Assert.IsTrue(IosHapticSupport.IsSupported(deviceModel));
        }

        [TestCase("iPhone7,2")] // iPhone 6
        [TestCase("iPhone8")]
        public void AnOlderIphoneInAnyFormat_IsNotSupported(string deviceModel)
        {
            Assert.IsFalse(IosHapticSupport.IsSupported(deviceModel));
        }

        [Test]
        public void AnIphone7WithoutTheMinorNumber_IsSupported()
        {
            Assert.IsTrue(IosHapticSupport.IsSupported("iPhone9"));
        }

        [Test]
        public void AModelReadThatThrows_CountsAsSupported_AndIsNotCached()
        {
            // Development builds throw when SystemInfo is read off the main thread or from a
            // MonoBehaviour field initializer; the next read on the main thread must still decide.
            bool? cached = null;

            Assert.IsTrue(IosHapticSupport.Resolve(ref cached, () => throw new UnityEngine.UnityException("main thread only")));
            Assert.IsNull(cached);

            Assert.IsFalse(IosHapticSupport.Resolve(ref cached, () => "iPad13,1"));
            Assert.AreEqual(false, cached);
        }

        [Test]
        public void TheModelIsReadOnce()
        {
            bool? cached = null;
            var reads = 0;

            IosHapticSupport.Resolve(ref cached, () => { reads++; return "iPad13,1"; });

            Assert.IsFalse(IosHapticSupport.Resolve(ref cached, () => { reads++; return "iPhone9,1"; }));
            Assert.AreEqual(1, reads);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("arm64")]
        [TestCase("iPhone")]
        [TestCase("iPhoneX")]
        [TestCase("iPhone99999999999,1")]
        public void AnIdentifierInAnUnknownFormat_StaysSupported(string deviceModel)
        {
            Assert.IsTrue(IosHapticSupport.IsSupported(deviceModel));
        }
    }
}
