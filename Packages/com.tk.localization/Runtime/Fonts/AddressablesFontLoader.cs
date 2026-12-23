using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TK.Localization
{
    /// <summary>
    /// The default <see cref="ILocaleFontLoader"/>. It loads by key, never through the <c>AssetReference</c>: the
    /// reference sits in an asset that all share, and holds one load alone.
    /// </summary>
    internal sealed class AddressablesFontLoader : ILocaleFontLoader
    {
        public ILocaleFontLoad<T> Load<T>(object key) where T : Object =>
            new FontLoad<T>(Addressables.LoadAssetAsync<T>(key));

        private sealed class FontLoad<T> : ILocaleFontLoad<T> where T : Object
        {
            private readonly AsyncOperationHandle<T> _load;

            public FontLoad(AsyncOperationHandle<T> load)
            {
                _load = load;
                Asset = LoadAsync();
            }

            public Task<T> Asset { get; }

            private async Task<T> LoadAsync()
            {
                await Frames.UntilAsync(() => _load.IsDone);
                return _load.IsValid() && _load.Status == AsyncOperationStatus.Succeeded ? _load.Result : null;
            }

            // One that still runs goes on, since an operation holds itself until it ends, and is unloaded then.
            public void Release()
            {
                if (_load.IsValid()) Addressables.Release(_load);
            }
        }
    }
}
