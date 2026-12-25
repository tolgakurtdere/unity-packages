using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

namespace TK.Localization
{
    /// <summary>
    /// The fonts of the game's <see cref="LocaleFontMap"/>s, given to <see cref="LocaleService"/>: it loads a
    /// language's fonts before the language comes in and lets those of the one before go after it, so that only the
    /// fonts of the language in force are in memory. The maps say what to load; a text finds its font by the
    /// Addressables key, through whatever copy of the map it holds.
    /// </summary>
    public sealed class LocaleFonts : IDisposable
    {
        // One font or material that loads or is loaded, and how many sets of fonts have taken it.
        internal sealed class Held
        {
            public object Key;
            public int Count;
            public Object Asset;
            public Task<bool> Loaded;
            public Action Release;
            public bool Failed => Loaded.IsCompleted && !Asset;
        }

        /// <summary>One language's fonts over all the maps, taken and let go together.</summary>
        internal sealed class Set
        {
            private readonly TaskCompletionSource<bool> _loaded = new();
            internal readonly List<Held> Fonts = new();

            public Set(Locale locale) => Locale = locale;
            public Locale Locale { get; }

            /// <summary>Ends with true once all are in, with false as soon as one is not to be had.</summary>
            public Task<bool> Loaded => _loaded.Task;

            internal void End(bool loaded) => _loaded.TrySetResult(loaded);
            internal void Cancel() => _loaded.TrySetCanceled();
        }

        // The one whose fonts the texts wear: the last that a service has loaded a language with.
        private static LocaleFonts s_worn;
        private static readonly HashSet<ILanguageText> s_texts = new();
        private static readonly HashSet<string> s_warned = new();
        private static int s_play;

        private readonly ILocaleFontLoader _loader;
        private readonly LocaleFontMap[] _maps;
        private readonly Dictionary<object, Held> _held = new();
        private readonly List<Set> _taken = new();
        private Locale _locale; // the language in force, or none yet
        private Set _inForce;   // its fonts, or none where they or its words did not load
        private bool _disposed;
        private int _play = s_play;

        /// <param name="maps">Every map the game's texts name. A font that no map here names is never loaded.</param>
        public LocaleFonts(params LocaleFontMap[] maps) : this(new AddressablesFontLoader(), maps) { }

        /// <param name="loader">In place of Addressables, for a game's tests.</param>
        /// <param name="maps">Every map the game's texts name.</param>
        public LocaleFonts(ILocaleFontLoader loader, params LocaleFontMap[] maps)
        {
            _loader = loader ?? throw new ArgumentNullException(nameof(loader));
            _maps = maps ?? Array.Empty<LocaleFontMap>();
        }

        /// <summary>
        /// Lets every font go, and the texts wear their fallback fonts; where a newer one of these is in use, they keep
        /// what that one has in force. No language with fonts of its own can come in after it. It is the game's to
        /// call, where the part that made it ends before the game does.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            _locale = null;
            _inForce = null;
            WearAll();
            if (s_worn == this) s_worn = null;
            foreach (var set in _taken.ToArray())
            {
                LetGo(set);
                set.End(false);
            }
        }

        // ── For the service ──

        /// <summary>Takes a language's fonts: those that are not in yet begin to load.</summary>
        internal Set Take(Locale locale)
        {
            if (_play != s_play)
            {
                // Outlived a Play, whose end dropped every load.
                _play = s_play;
                _held.Clear();
                _taken.Clear();
                _locale = null;
                _inForce = null;
            }

            var set = new Set(locale);
            var entries = new List<LocaleFontInfo>();
            foreach (var map in _maps)
            {
                var entry = map ? map.Resolve(locale) : null;
                if (entry != null) entries.Add(entry);
            }

            if (_disposed)
            {
                set.End(entries.Count == 0);
                return set;
            }

            // A service without fonts, beside the game's, does not take the texts from it.
            if (_maps.Length > 0 || s_worn == null) s_worn = this;
            _taken.Add(set);
            foreach (var entry in entries)
            {
                Take<TMP_FontAsset>(set, entry.Font.RuntimeKey);
                if (entry.HasMaterial) Take<Material>(set, entry.Material.RuntimeKey);
            }

            EndOnceLoaded(set);
            return set;
        }

        private void Take<T>(Set set, object key) where T : Object
        {
            // One that failed is loaded anew; a set that took it before keeps its own.
            if (!_held.TryGetValue(key, out var held) || held.Failed) _held[key] = held = Load<T>(key);
            set.Fonts.Add(held);
            held.Count++;
        }

        private Held Load<T>(object key) where T : Object
        {
            var held = new Held { Key = key };
            try
            {
                var load = _loader.Load<T>(key);
                held.Release = load.Release;
                held.Loaded = LoadAsync(load, held);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                held.Loaded = Task.FromResult(false);
            }

            return held;
        }

        private static async Task<bool> LoadAsync<T>(ILocaleFontLoad<T> load, Held held) where T : Object
        {
            var playing = Application.isPlaying;
            try
            {
                held.Asset = await load.Asset;
            }
            catch (OperationCanceledException) when (!playing || Application.isPlaying)
            {
                // By a game's own loader, and not as Play ended: it did not load.
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Debug.LogException(exception);
            }

            return held.Asset;
        }

        private static void EndOnceLoaded(Set set)
        {
            var left = set.Fonts.Count;
            if (left == 0) set.End(true);
            foreach (var held in set.Fonts) WatchAsync(held.Loaded);

            async void WatchAsync(Task<bool> loaded)
            {
                try
                {
                    if (!await loaded) set.End(false);
                    else if (--left == 0) set.End(true);
                }
                catch (OperationCanceledException)
                {
                    set.Cancel(); // Play has ended in the editor
                }
            }
        }

        /// <summary>A language is in force, and every text wears its fonts, or the fallback fonts where there is no set.</summary>
        /// <returns>The fonts of the language before, to be let go once the change is told.</returns>
        internal Set Wear(Locale locale, Set set)
        {
            var before = _inForce;
            _locale = locale;
            _inForce = set;
            WearAll();
            return before;
        }

        /// <summary>Lets a set go. No text may wear it: see <see cref="WearAll"/>.</summary>
        internal void LetGo(Set set)
        {
            if (set == null || !_taken.Remove(set)) return;
            foreach (var held in set.Fonts)
            {
                if (--held.Count > 0) continue;
                if (_held.TryGetValue(held.Key, out var current) && current == held) _held.Remove(held.Key);
                try { held.Release?.Invoke(); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
        }

        // ── For the texts ──

        /// <summary>The language in force, or null: before the first one the texts wear their fallback fonts.</summary>
        internal static Locale LocaleInForce => s_worn?._locale;

        internal static int TextCount => s_texts.Count;

        /// <summary>From here on this text changes with the language, active or not, until it is destroyed.</summary>
        internal static void Join(ILanguageText text) => s_texts.Add(text);

        internal static void Leave(ILanguageText text) => s_texts.Remove(text);

        /// <summary>
        /// Every text wears what is in force. One that is off too: it would keep a font that leaves memory. A
        /// destroyed one goes from the list here: Unity tells nobody of one that was never active.
        /// </summary>
        internal static void WearAll()
        {
            var texts = new HashSet<ILanguageText>(s_texts);
            // A copy that was never active is not in the list, and wears the font of the text it was made from. Not in
            // Edit mode: a text there may be an open scene's, which would be saved with a reference to that font.
            if (Application.isPlaying)
            {
                FindIn<FontLocalizer>(texts);
                FindIn<LocalizedTmpText>(texts);
            }

            foreach (var text in texts)
            {
                if (!(Object)text)
                {
                    s_texts.Remove(text);
                    continue;
                }

                try { text.WearLanguage(); }
                catch (Exception exception) { Debug.LogException(exception, (Object)text); }
            }
        }

        private static void FindIn<T>(HashSet<ILanguageText> texts) where T : MonoBehaviour, ILanguageText
        {
#if UNITY_6000_5_OR_NEWER
            var found = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
#else
            var found = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
            foreach (var text in found)
                if (text.enabled) texts.Add(text); // one whose component was never switched on is left alone
        }

        /// <summary>The map's font for a locale, if it is loaded; else the map's fallback font is the one to wear.</summary>
        internal static bool TryFind(LocaleFontMap map, Locale locale, out TMP_FontAsset font, out Material material, out bool positionsMarks)
        {
            font = null;
            material = null;
            positionsMarks = false;
            if (s_worn == null) return false;
            var isInForce = LocaleService.Same(s_worn._locale, locale);
            if (isInForce && s_worn._inForce == null) return false; // its fonts or its words did not load: whole or not at all
            var entry = map.Resolve(locale);
            if (entry == null) return false;

            font = s_worn.Find(entry.Font.RuntimeKey) as TMP_FontAsset;
            if (font)
            {
                if (entry.HasMaterial) material = s_worn.Find(entry.Material.RuntimeKey) as Material;
                positionsMarks = entry.PositionsMarks;
                return true;
            }

            // Its language is in with its fonts, and this one is not among them.
            if (isInForce && s_warned.Add(map.name + entry.LocaleCode))
                Debug.LogWarning($"[LocaleFonts] The font of '{map.name}' for '{entry.LocaleCode}' is not loaded, so its " +
                                 "texts wear the fallback font. Give the map to the LocaleFonts of the LocaleService.");
            return false;
        }

        /// <summary>Whether a font is one that leaves with its language.</summary>
        internal static bool IsALanguages(TMP_FontAsset font)
        {
            if (s_worn == null) return false;
            foreach (var held in s_worn._held.Values)
                if (held.Asset == font) return true;
            return false;
        }

        /// <summary>Whether this is a language's font that comes with its mark positions; also where that language is just leaving.</summary>
        internal static bool PositionsMarks(TMP_FontAsset font)
        {
            if (s_worn == null || !font) return false;
            foreach (var map in s_worn._maps)
            {
                if (!map) continue;
                foreach (var entry in map.Entries)
                    if (entry != null && entry.PositionsMarks && entry.HasFont && s_worn.Find(entry.Font.RuntimeKey) == font) return true;
            }

            return false;
        }

        private Object Find(object key) => _held.TryGetValue(key, out var held) ? held.Asset : null;

        /// <summary>A Play begins, maybe without a domain reload.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void StartAnew()
        {
            s_play++;
            s_worn = null;
            s_texts.Clear();
            s_warned.Clear();
        }

#if UNITY_EDITOR
        // Play ends without a domain reload, and Edit mode is no part of it: a tool or a test there would put the last
        // Play's language on a text.
        [UnityEditor.InitializeOnLoadMethod]
        private static void StartAnewAfterPlay() => UnityEditor.EditorApplication.playModeStateChanged += change =>
        {
            if (change == UnityEditor.PlayModeStateChange.EnteredEditMode) StartAnew();
        };
#endif
    }

    /// <summary>A component whose text wears the font of the language in force.</summary>
    internal interface ILanguageText
    {
        void WearLanguage();
    }
}
