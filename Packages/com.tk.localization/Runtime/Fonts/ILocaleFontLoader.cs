using System.Threading.Tasks;
using UnityEngine;

namespace TK.Localization
{
    /// <summary>
    /// Loads a language's fonts and their materials for <see cref="LocaleFonts"/>. Addressables by default; a game's
    /// tests can hold a load back, or fail it, with one of their own.
    /// </summary>
    public interface ILocaleFontLoader
    {
        /// <summary>Asked once for each key, however many maps name it, until that load is released.</summary>
        /// <param name="key">The reference's <c>RuntimeKey</c>.</param>
        ILocaleFontLoad<T> Load<T>(object key) where T : Object;
    }

    /// <summary>One font or material that loads, or is loaded.</summary>
    public interface ILocaleFontLoad<T> where T : Object
    {
        /// <summary>Ends with the asset, or with null where it did not load. One that is cancelled or fails did not load.</summary>
        Task<T> Asset { get; }

        /// <summary>Called once, also for a load that still runs or that failed.</summary>
        void Release();
    }
}
