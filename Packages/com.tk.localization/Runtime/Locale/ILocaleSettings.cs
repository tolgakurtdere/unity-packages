using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

[assembly: InternalsVisibleTo("TK.Localization.Editor")]
[assembly: InternalsVisibleTo("TK.Localization.Tests")]
[assembly: InternalsVisibleTo("TK.Localization.PlayModeTests")]

namespace TK.Localization
{
    /// <summary>The part of Unity Localization that <see cref="LocaleService"/> uses; a test seam.</summary>
    internal interface ILocaleSettings
    {
        /// <summary>Starts Unity Localization and ends once its locales are in and it has chosen one, whose tables may still load.</summary>
        Task<Locale> ChosenAsync();

        /// <summary>The project's own language, or null. Read it once the locales are known.</summary>
        Locale Default { get; }

        /// <summary>Ends once Unity Localization is not initializing and its locales are in. False if that failed.</summary>
        Task<bool> InitializeAsync();

        /// <summary>Ends once the selected locale's tables are in; false if they are not, or any of <paramref name="stringTables"/> is missing.</summary>
        Task<bool> LoadAsync(IReadOnlyList<TableReference> stringTables);

        /// <summary>Whether <see cref="Available"/> can be read: before that Unity loads the locales in a blocking call.</summary>
        bool LocalesKnown { get; }

        IReadOnlyList<Locale> Available { get; }

        /// <summary>Setting it makes Unity load that locale's tables. Never while a load runs: Unity drops the load that is overtaken.</summary>
        Locale Selected { get; set; }

        /// <summary>From here on Unity's startup choice asks for this code first; null to stop.</summary>
        void AskFirst(Func<string> savedCode);

        /// <summary>What Unity's startup selectors choose now, or null.</summary>
        Locale AskStartupSelectors();
    }
}
