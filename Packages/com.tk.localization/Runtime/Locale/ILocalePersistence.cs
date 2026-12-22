namespace TK.Localization
{
    /// <summary>Persists the user's chosen locale code. Implementations decide the storage + key.</summary>
    public interface ILocalePersistence
    {
        /// <summary>The saved locale code, or null (or empty) if there is none.</summary>
        string Load();

        /// <summary>Saves the player's choice, or clears it: null means no choice, the device's language is followed.</summary>
        void Save(string localeCode);
    }
}
