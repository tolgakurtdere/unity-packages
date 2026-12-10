using System;
using System.Globalization;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("TK.Haptics.Tests")]

namespace TK.Haptics
{
    /// <summary>
    /// Which iOS devices <c>UIFeedbackGenerator</c> plays on, read from the hardware model identifier
    /// (<c>SystemInfo.deviceModel</c>: <c>iPhone9,1</c>, <c>iPad13,1</c>; on the Simulator, the simulated
    /// device's identifier). Kept outside the iOS define so EditMode tests reach it.
    /// </summary>
    internal static class IosHapticSupport
    {
        // iPhone9,x is the iPhone 7, the first iPhone UIFeedbackGenerator plays on.
        private const int FirstIphoneWithHaptics = 9;

        /// <summary>
        /// The backend's <c>IsSupported</c>: reads the model once and caches the answer. A read that
        /// throws counts as supported and is not cached: Development builds throw when SystemInfo is
        /// read off the main thread or from a MonoBehaviour field initializer, the seam must never throw
        /// into game code, and a later read on the main thread decides.
        /// </summary>
        internal static bool Resolve(ref bool? cached, Func<string> readModel)
        {
            if (cached.HasValue) return cached.Value;

            string deviceModel;
            try
            {
                deviceModel = readModel();
            }
            catch (Exception)
            {
                return true;
            }

            var supported = IsSupported(deviceModel);
            cached = supported;
            return supported;
        }

        /// <summary>
        /// False only for devices known to have no haptics: iPad, iPod touch, and iPhones before the
        /// iPhone 7 (the 6s, 6s Plus and SE 1st generation still run iOS 15). Anything else, including an
        /// identifier in an unexpected format, counts as supported, as every iOS device did before 0.2.1:
        /// <see cref="HapticService"/> skips every call while IsSupported is false, so a wrong false
        /// would silence a phone that works.
        /// </summary>
        internal static bool IsSupported(string deviceModel)
        {
            if (string.IsNullOrEmpty(deviceModel)) return true;
            if (deviceModel.StartsWith("iPad", StringComparison.Ordinal)) return false;
            if (deviceModel.StartsWith("iPod", StringComparison.Ordinal)) return false;
            if (!deviceModel.StartsWith("iPhone", StringComparison.Ordinal)) return true;

            var generation = deviceModel.Substring("iPhone".Length);
            var comma = generation.IndexOf(',');
            if (comma >= 0) generation = generation.Substring(0, comma);

            return !int.TryParse(generation, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
                   || major >= FirstIphoneWithHaptics;
        }
    }
}
