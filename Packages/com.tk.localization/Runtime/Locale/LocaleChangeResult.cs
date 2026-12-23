namespace TK.Localization
{
    /// <summary>How a change of language asked of <see cref="LocaleService"/> ended.</summary>
    public enum LocaleChangeResult
    {
        /// <summary>The language is selected and its tables are in.</summary>
        Changed = 0,

        /// <summary>No such language in Available. Nothing changed.</summary>
        NotAvailable,

        /// <summary>
        /// Its tables did not load, or an exception stopped the change (it is logged). The language before is
        /// selected again and the saved choice is as it was. At the start there is no language before: the chosen
        /// one stays selected.
        /// </summary>
        NotLoaded,

        /// <summary>A later change was asked for, here or on Unity Localization itself, and decides instead.</summary>
        Superseded,

        /// <summary>
        /// Its fonts did not load (<see cref="LocaleFonts"/>). At a change nothing changed, the saved choice
        /// included. At the start the default language came in instead, and the saved choice stays for the next start.
        /// </summary>
        FontsNotLoaded
    }
}
