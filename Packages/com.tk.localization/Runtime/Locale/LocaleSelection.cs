using System.Collections.Generic;

namespace TK.Localization
{
    /// <summary>
    /// Pure locale-choice policy: saved (if available) → startup (if available) → first available → null.
    /// Codes match exactly.
    /// </summary>
    public static class LocaleSelection
    {
        /// <param name="savedCode">The player's saved choice, or null.</param>
        /// <param name="startupCode">
        /// <see cref="LocaleService"/> passes Unity Localization's startup choice (its Locale Selectors, which
        /// read the device language with region and script).
        /// </param>
        /// <param name="availableCodes">The available locale codes, in order.</param>
        public static string Choose(string savedCode, string startupCode, IReadOnlyList<string> availableCodes)
        {
            if (availableCodes == null || availableCodes.Count == 0) return null;
            if (!string.IsNullOrEmpty(savedCode) && Contains(availableCodes, savedCode)) return savedCode;
            if (!string.IsNullOrEmpty(startupCode) && Contains(availableCodes, startupCode)) return startupCode;
            return availableCodes[0];
        }

        private static bool Contains(IReadOnlyList<string> list, string code)
        {
            for (var i = 0; i < list.Count; i++)
                if (list[i] == code) return true;
            return false;
        }
    }
}
