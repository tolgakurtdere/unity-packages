using System;
using Newtonsoft.Json;
using UnityEngine;

namespace TK.Core.Save
{
    /// <summary>
    /// ISaveSystem implementation using PlayerPrefs with JSON serialization.
    /// Suitable for local development; can be swapped for cloud storage later.
    /// A save that fails to parse is copied to <c>key + CorruptSuffix</c> and logged as an error
    /// before <see cref="Load{T}"/> returns the default, so the caller's next save cannot erase it
    /// unnoticed.
    /// </summary>
    public class PlayerPrefsJsonSaveSystem : ISaveSystem
    {
        /// <summary>
        /// Suffix of the key an unreadable save's text is kept under (the latest unreadable text;
        /// <see cref="Delete"/> leaves it, <see cref="DeleteAll"/> clears it).
        /// </summary>
        public const string CorruptSuffix = ".corrupt";

        public void Save<T>(string key, T data)
        {
            var json = JsonConvert.SerializeObject(data);
            PlayerPrefs.SetString(key, json);
            PlayerPrefs.Save();
        }

        public T Load<T>(string key, T defaultValue = default)
        {
            if (!PlayerPrefs.HasKey(key))
                return defaultValue;

            var json = PlayerPrefs.GetString(key);
            try
            {
                var result = JsonConvert.DeserializeObject<T>(json);
                return result ?? defaultValue;
            }
            catch (Exception exception)
            {
                // The caller usually saves its default over this key next; keep the text first (B-29).
                string copy;
                try
                {
                    PlayerPrefs.SetString(key + CorruptSuffix, json);
                    PlayerPrefs.Save();
                    copy = $"Kept its text under '{key}{CorruptSuffix}'";
                }
                catch (Exception copyFailure)
                {
                    // PlayerPrefs is capped on some platforms (WebGL: 1 MB); Load must still return the default.
                    copy = $"Could not keep its text ({copyFailure.GetType().Name}: {copyFailure.Message})";
                }

                Debug.LogError($"[SaveSystem] Failed to deserialize key '{key}' ({exception.GetType().Name}: {exception.Message}). " +
                               $"{copy}; returning default.");
                return defaultValue;
            }
        }

        public bool HasKey(string key)
        {
            return PlayerPrefs.HasKey(key);
        }

        public void Delete(string key)
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Deletes every PlayerPrefs key, not only this system's: other plugins and SDKs that keep
        /// state in PlayerPrefs (a consent choice, a selected locale) lose theirs too. To reset only
        /// the game's progress, <see cref="Delete"/> its keys instead.
        /// </summary>
        public void DeleteAll()
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
        }
    }
}