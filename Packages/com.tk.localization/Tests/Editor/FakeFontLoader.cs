using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TextCore;
using Object = UnityEngine.Object;

namespace TK.Localization.Tests
{
    // Hands out made-up fonts and materials by name. A name in Hold loads until End, one in Fail does not load.
    // Log tells every load and release in order.
    internal sealed class FakeFontLoader : ILocaleFontLoader, IDisposable
    {
        public readonly HashSet<string> Hold = new();
        public readonly HashSet<string> Fail = new();
        public readonly List<string> Log = new();
        public Exception Throw;

        /// <summary>The names let go while a text still wore them: such a text would draw with a font that is gone.</summary>
        public readonly List<string> LetGoWhileWorn = new();

        private static readonly Dictionary<string, string> s_names = new();
        private readonly Dictionary<string, Object> _assets = new();
        private readonly List<(string name, Action end, Action cancel)> _held = new();

        /// <summary>A reference is by GUID: this name's.</summary>
        public static string Key(string name)
        {
            using var md5 = MD5.Create();
            var key = new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(name))).ToString("N");
            s_names[key] = name;
            return key;
        }

        public static LocaleFontInfo Entry(string code, string font, string material = null) => new(code,
            new AssetReferenceT<TMP_FontAsset>(Key(font)),
            material == null ? null : new AssetReferenceT<Material>(Key(material)));

        public TMP_FontAsset Font(string name)
        {
            if (!_assets.TryGetValue(name, out var font)) _assets[name] = font = MakeFont(name);
            return (TMP_FontAsset)font;
        }

        public Material Material(string name)
        {
            if (!_assets.TryGetValue(name, out var material)) _assets[name] = material = new Material(Font(name + "'s font").material) { name = name };
            return (Material)material;
        }

        // By hand: TextMesh Pro makes a font only where its essential resources are imported.
        public static TMP_FontAsset MakeFont(string name)
        {
            var font = ScriptableObject.CreateInstance<TMP_FontAsset>();
            JsonUtility.FromJsonOverwrite("{\"m_Version\":\"1.1.0\"}", font); // else TextMesh Pro upgrades it as an old one
            var atlas = new Texture2D(8, 8);
            font.name = name;
            font.atlasTextures = new[] { atlas };
            font.material = new Material(Shader.Find("UI/Default")) { name = name + " material", mainTexture = atlas };
            // TextMesh Pro looks for these in each font it puts on, and then in settings that a project may not have.
            var glyph = new Glyph(1, new GlyphMetrics(4, 4, 0, 4, 5), new GlyphRect(0, 0, 4, 4));
            font.glyphTable.Add(glyph);
            foreach (var sign in "…_") font.characterTable.Add(new TMP_Character(sign, glyph));
            return font;
        }

        public ILocaleFontLoad<T> Load<T>(object key) where T : Object
        {
            var name = s_names[(string)key];
            Log.Add("load " + name);
            if (Throw != null) throw Throw;
            var load = new FontLoad<T>(this, name);
            if (Hold.Contains(name)) _held.Add((name, load.End, load.Cancel));
            else load.End();
            return load;
        }

        public void End(string name) => Take(name).ForEach(each => each.end());
        public void Cancel(string name) => Take(name).ForEach(each => each.cancel());

        private List<(string name, Action end, Action cancel)> Take(string name)
        {
            var held = _held.FindAll(each => each.name == name);
            _held.RemoveAll(each => each.name == name);
            return held;
        }

        public int Loads(string name) => Log.Count(each => each == "load " + name);
        public int Held(string name) => Loads(name) - Log.Count(each => each == "release " + name);

        public void Dispose()
        {
            foreach (var asset in _assets.Values)
            {
                if (asset is TMP_FontAsset font && font)
                {
                    Object.DestroyImmediate(font.atlasTexture);
                    Object.DestroyImmediate(font.material);
                }

                if (asset) Object.DestroyImmediate(asset);
            }
        }

        private sealed class FontLoad<T> : ILocaleFontLoad<T> where T : Object
        {
            private readonly FakeFontLoader _loader;
            private readonly string _name;
            private readonly TaskCompletionSource<T> _asset = new();

            public FontLoad(FakeFontLoader loader, string name)
            {
                _loader = loader;
                _name = name;
            }

            public Task<T> Asset => _asset.Task;

            public void End() => _asset.TrySetResult(_loader.Fail.Contains(_name) ? null
                : typeof(T) == typeof(Material) ? (T)(Object)_loader.Material(_name) : (T)(Object)_loader.Font(_name));

            public void Cancel() => _asset.TrySetCanceled();

            public void Release()
            {
                _loader.Log.Add("release " + _name);
                if (_asset.Task.Status != TaskStatus.RanToCompletion || !_asset.Task.Result) return;
                var asset = _asset.Task.Result;
                foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
                    if (text.font == asset || text.fontSharedMaterial == asset) _loader.LetGoWhileWorn.Add(_name);
            }
        }
    }
}
