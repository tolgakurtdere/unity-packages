using System.Collections.Generic;
using TK.Core.Save;
using UnityEngine;

namespace TK.Energy.Tests
{
    /// <summary>
    /// In-memory ISaveSystem that really serializes (JsonUtility), so "reload" in a test is a
    /// genuine round-trip rather than handing the same object reference back.
    /// </summary>
    public sealed class FakeSaveSystem : ISaveSystem
    {
        private readonly Dictionary<string, string> _data = new();

        /// <summary>How many times Save was called — lets tests assert a read did NOT write.</summary>
        public int SaveCalls { get; private set; }

        public void Save<T>(string key, T data)
        {
            _data[key] = JsonUtility.ToJson(data);
            SaveCalls++;
        }

        // Diverges from PlayerPrefsJsonSaveSystem.Load: that implementation catches a
        // deserialization failure (logs a warning, returns defaultValue) and also coalesces a
        // null result to defaultValue. This fake does neither — malformed JSON propagates the
        // exception out of Load, and a null result comes back as null. A "corrupt save falls
        // back to a fresh meter" test written against this fake would not reflect production.
        public T Load<T>(string key, T defaultValue = default)
            => _data.TryGetValue(key, out var json) ? JsonUtility.FromJson<T>(json) : defaultValue;

        public bool HasKey(string key) => _data.ContainsKey(key);

        public void Delete(string key) => _data.Remove(key);

        public void DeleteAll() => _data.Clear();
    }
}
