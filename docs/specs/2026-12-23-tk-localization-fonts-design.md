# com.tk.localization 0.4.0 Design: a language's fonts come and go with the language

## Why

A game in Japanese, Korean and Traditional Chinese needs fonts of about 8 MB in memory for each language. Today a `LocaleFontMap` names its fonts directly, so every language's font is in the build's memory at once. Asked for by game-puzzles (Tidy Grids) at the owner's word (2026-12-23), whose 1.0 waits for it: the studio's Unity Game Template has a localization package, based on this one's 0.2.0, that loads fonts by Addressables, and the owner wants that brought here rather than written again in the game.

## Goals

- Only the fonts of the language in force are in memory.
- A language comes in whole: its fonts and its words together, or not at all.
- A language that needs no font of its own pays nothing: no load, no wait, no frame at the start.
- `LocaleService`'s present members keep their signatures and their rules (0.3.x): the last choice wins, a change that fails changes nothing.

**Not goals:** fonts from a server as a feature of its own (it works, with no time limit of ours), a fallback font for single letters, a language popup, CSV tools or a setup check like the template's.

## Approaches

1. **The template's rule on this package's service (chosen).** Maps by language code with Addressables references; the service loads a language's fonts before it switches and lets the old ones go after. The parts that do not fit are done this package's way: `Task`, a constructor instead of a settings asset in `Resources`, the last choice wins instead of calls that wait in turn.
2. **Each text loads its own font** (the template does this beside 1). Every text holds a handle, a text made during a change shows the old font for some frames, and a text pooled for later keeps a font in memory. With one owner none of that arises.
3. **Direct fonts beside Addressables ones in one map.** Two ways to do one thing, and a font named directly is in memory in every language. No project uses the old maps (searched on 2026-12-23), so nothing is lost by dropping it.

## The public API

```csharp
// One map for each text style (a title's bold, a body's medium). An asset; the fallback font is a direct reference.
public sealed class LocaleFontMap : ScriptableObject
{
    public TMP_FontAsset FallbackFont { get; }                 // mandatory: every language without an entry
    public Material FallbackMaterial { get; }                  // optional
    public IReadOnlyList<LocaleFontInfo> Entries { get; }
    public LocaleFontInfo Find(string localeCode);             // null: the fallback font
    public LocaleFontInfo Resolve(Locale locale);              // the code, then the locale's own fallbacks; null: the fallback font
    public static LocaleFontMap Create(TMP_FontAsset fallbackFont, Material fallbackMaterial, params LocaleFontInfo[] entries);
}

[Serializable]
public sealed class LocaleFontInfo
{
    public LocaleFontInfo(string localeCode, AssetReferenceT<TMP_FontAsset> font, AssetReferenceT<Material> material = null);
    public string LocaleCode { get; }
    public AssetReferenceT<TMP_FontAsset> Font { get; }
    public AssetReferenceT<Material> Material { get; }         // optional
}

// The fonts of the maps, given to the service. One owner of every load.
public sealed class LocaleFonts : IDisposable
{
    public LocaleFonts(params LocaleFontMap[] maps);
    public LocaleFonts(ILocaleFontLoader loader, params LocaleFontMap[] maps);
    public void Dispose();                                     // lets everything go; texts wear their fallback font
}

public sealed class LocaleService
{
    // new, beside the two there are
    public LocaleService(ILocalePersistence persistence, LocaleFonts fonts, params TableReference[] stringTables);
}

public enum LocaleChangeResult { Changed, NotAvailable, NotLoaded, Superseded, FontsNotLoaded }   // the last is new

public sealed class FontLocalizer : MonoBehaviour
{
    public LocaleFontMap Map { get; set; }                     // set: the text wears the new map's font at once
    public void Apply();                                       // what is in force now; also while the object is inactive
    public void HoldFont(TMP_FontAsset font, Material material = null);   // whatever the language
    public void FollowLanguage();                              // ends HoldFont
    public void SetText(string value);                         // as today
#if UNITY_EDITOR
    public void Preview(string localeCode);                    // that language's font, from the project, until EndPreview
    public void EndPreview();
#endif
}

// For a game's tests: hold a load back, or fail it.
public interface ILocaleFontLoader { ILocaleFontLoad<T> Load<T>(object key) where T : UnityEngine.Object; }
public interface ILocaleFontLoad<T> where T : UnityEngine.Object
{
    Task<T> Asset { get; }                                     // null where it did not load
    void Release();                                            // once; also while it loads
}

public static class TmpFontApplier { public static void Apply(TMP_Text text, TMP_FontAsset font, Material material = null); }
```

`LocalizedTmpText` keeps its members. `LocaleFontInfo` stops being an asset of its own and loses its right-to-left flag, which nothing read (`LocaleService.IsRtl` answers that).

## How it behaves

**A change** (`SetLocaleAsync`, `FollowDeviceAsync`):

1. The language's fonts load, for every map, each font once however many maps name it. Unity still has the old language.
2. Unity switches, and the tables load.
3. The choice is saved.
4. Every text that wears a map's font wears the new one, active or not.
5. `OnLocaleChanged` is raised. What a game made from an old font, such as a copy of its material, can be replaced here.
6. The old language's fonts are let go.

- **Fonts that do not load:** `FontsNotLoaded`. Unity was never switched, nothing is saved or raised, and what did load is let go.
- **Another choice while the fonts load:** the first ends at once as `Superseded` and lets its fonts go; it does not wait for them. While the tables load, Unity's load has to end first, as in 0.3.x.
- **A load let go while it runs** is released when it ends: Addressables cannot take back an operation that runs.
- **A font two languages share** stays: the new language takes it before the old one lets it go.

**The start:** as soon as Unity has chosen the language, its fonts load beside the tables. Where they do not load, the default language comes in instead: Unity's Project Locale, else the first available. The saved choice stays, so that the next start tries again; `OnLocaleChanged` is raised for the default language and `InitializeAsync` answers `FontsNotLoaded`. If the default's own fonts do not load either, it comes in with the fallback fonts: a game must have a language. The same holds where the fonts are in and a table is not (`NotLoaded`, raised as in 0.3.x): the texts wear their fallback fonts, since the words are not that language's.

**A language without an entry** goes through none of this: its fonts are in at once, in the same frame.

**The texts.**

- `FontLocalizer` follows the service, no longer Unity's own event, and never reads `LocalizationSettings`: today it asks for the selected locale as it is enabled, which blocks the frame while Unity still starts. Before the start has ended, and in a game that has no `LocaleService` with fonts, it wears the fallback font.
- Every text that ever wore a map's font is kept in a list until it is destroyed, so one that is off, pooled, or was set up before it was ever shown changes with the others. A text that is off must not keep the old font: it is gone from memory after the change.
- `LocalizedTmpText` wears the new font together with its new words, in Unity's callback, as today. At the start the fonts load beside the tables, so words that come first wear the fallback font until the start ends.
- **A loaded font is found by its Addressables key, never by the map's object.** In a build a scene and an Addressables bundle each hold their own copy of a map, so the map a screen names is not the object the service was given. The maps given to the service only say what to load. Where nothing loaded the key of an entry in force, the text wears the fallback font and it is logged once.
- A text that goes back to its fallback font wears the map's fallback material; where the map names none, the material it was made with, if it was made with that font, else the font's own. A copy of a text made while another language is in force was made with that language's font, so it wears the fallback font's own material: a style with a material of its own names it on the map.
- A preview lasts through `Apply()`, since screens call it as they are set up. `EndPreview()` ends it.
- **More than one `LocaleFonts`, and Play without a domain reload:** the statics start anew at `SubsystemRegistration`. The texts wear what the last one used has in force: an older one's end takes nothing from it, and at its own end they wear their fallback fonts. The statics also start anew as Play ends, so that a tool or a test in Edit mode does not wear the last Play's language.

**Bundles.** A font leaves memory only when its bundle does, and a bundle stays while anything in it is in use, so a language's fonts must not share one with another's or with other assets. A menu command (Tools > TK > Localization > Check Font Bundles) lists the bundles that do, over every map in the project, and a player build logs the same as a warning. It changes nothing by itself.

## Limits

- No time limit on a load, as for tables (0.3.0's ruling); a game bounds its own wait. A font load that never ends does not hold the next choice.
- A locale set on `LocalizationSettings.SelectedLocale` itself does not bring its fonts. The README already says to change the language through the service.
- With Unity's `LocalizeStringEvent` and a `FontLocalizer`, the words can come a frame or more before the font. `LocalizedTmpText` has no such gap at a change.
- In the Editor, with Addressables' "Use Asset Database" mode, fonts are never unloaded.
- A copy made from a text in another language's font and never enabled is not in the list of texts. After a change it holds a font that is gone, TextMesh Pro logs a warning as it is enabled, and it wears the right font in the same call (seen in the built player). Its `Apply()` puts it in the list.

## Dependency

`com.unity.addressables` 2.8.1 becomes a direct dependency, the version `com.tk.core` and `com.tk.audio` name. Unity Localization already brings Addressables in.

## Tests

- EditMode, over a loader that holds and fails loads: the order of a change, each failure, a choice that replaces another at each point, the start, the counts of loads and releases, the texts' own members.
- PlayMode, over Unity Localization and Addressables themselves, with fonts that take frames: the same order with real texts, active, inactive and never enabled.
- Once, by hand, on a clone of the harness: fonts in built bundles, and that the old language's font is gone from memory after a change; the maps given from a scene of the build, the text in an Addressables prefab.
