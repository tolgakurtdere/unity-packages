using System;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace TK.Localization
{
    /// <summary>
    /// One language's font in a <see cref="LocaleFontMap"/>. It is named by its Addressables reference alone, so it
    /// is in memory only while its language is in force.
    /// </summary>
    [Serializable]
    public sealed class LocaleFontInfo
    {
        [Tooltip("The locale's code, such as ja or zh-TW.")]
        [SerializeField] private string _localeCode;
        [SerializeField] private AssetReferenceT<TMP_FontAsset> _font;
        [Tooltip("Optional. Empty: the font's own material.")]
        [SerializeField] private AssetReferenceT<Material> _material;

        public LocaleFontInfo() { }

        public LocaleFontInfo(string localeCode, AssetReferenceT<TMP_FontAsset> font, AssetReferenceT<Material> material = null)
        {
            _localeCode = localeCode;
            _font = font;
            _material = material;
        }

        public string LocaleCode => _localeCode;
        public AssetReferenceT<TMP_FontAsset> Font => _font;

        /// <summary>Optional; may be null or empty.</summary>
        public AssetReferenceT<Material> Material => _material;

        internal bool HasFont => _font != null && _font.RuntimeKeyIsValid();
        internal bool HasMaterial => _material != null && _material.RuntimeKeyIsValid();
    }
}
