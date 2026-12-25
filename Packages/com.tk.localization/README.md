# TK Localization

A localization framework built on **Unity Localization** (`com.unity.localization`): **TMP fonts that load and
unload with their language** (font + material, by Addressables), an **RTL text-shaping pipeline** (Arabic/Farsi glyph shaping, tashkeel,
ligatures, rich-text tags) that sets each string's direction from its content, and a clean, injectable
**locale selection + persistence** service. It extracts the genuinely reusable *mechanism* from a comprehensive game localization
system and fixes that code's rough edges — no Odin dependency, correct per-locale font fallback, no silent
null fonts, no fragile persistent-listener wiring, no hardcoded game keys, all pure logic unit-tested.

The **game** supplies the *composition*: the Unity Localization Settings, string tables, locale list, font
assets, and its own table-name / key conventions.

## What's inside

| Module | Location | What it gives you |
| --- | --- | --- |
| Fonts | `Runtime/Fonts/LocaleFontMap.cs`, `LocaleFontInfo.cs`, `LocaleFonts.cs`, `ILocaleFontLoader.cs` | `LocaleFontMap` — one text style's fonts by language: a direct, mandatory fallback font and an Addressables reference for each language that needs its own. `LocaleFonts` — given to the service, it loads a language's fonts before the language comes in and lets the old ones go after it. |
| Font components | `Runtime/Fonts/FontLocalizer.cs`, `Runtime/Text/LocalizedTmpText.cs` | `FontLocalizer` — drop-on `TMP_Text` component that wears the font of the language in force, active or not (font only). `LocalizedTmpText` — all-in-one: resolves a `LocalizedString`, writes it with the direction its content needs (RTL shaped and right-to-left), and puts on the font with it — no `LocalizeStringEvent` wiring needed. |
| RTL | `Runtime/Rtl/RtlText.cs` (+ `Runtime/Rtl/` pipeline), `Runtime/Text/TmpRtl.cs` | `TmpRtl.SetText(text, value)` — writes a string to a `TMP_Text` with its direction: RTL content shaped and laid out right-to-left, anything else as is, left-to-right. `RtlText` — pure `IsRtl(string)` / `Fix(string)`, the shaping under it (glyph forms, tashkeel, ligatures, rich-text tags; LTR passes through). The pipeline is adapted from RTLTMPro (MIT; see `Third Party Notices.md`). |
| Locale service | `Runtime/Locale/LocaleService.cs`, `LocaleChangeResult.cs`, `LocaleSelection.cs`, `ILocalePersistence.cs`, `PlayerPrefsLocalePersistence.cs` | `LocaleService` — selection/persistence/init/events over Unity Localization, with changes that can be awaited and a way back to the device's language; `IsRtl` via `CultureInfo` (no hardcoded code list). `ILocalePersistence` seam + `PlayerPrefsLocalePersistence` (game-provided key). `LocaleSelection.Choose` — pure saved→startup→first decision. |

## Install

Add it via Package Manager → **Add package from git URL**:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.localization
```

Pinned to a released version:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.localization#com.tk.localization/0.5.0
```

Its dependencies — `com.unity.localization`, `com.unity.addressables` and `com.unity.ugui` (which provides
TextMeshPro in Unity 6) — are all on Unity's **default registry**, so there is **no scoped registry to add**; the
git URL is all you need. This package ships the localization *mechanism* only — **the game sets up its own Unity
Localization project**: the Localization Settings asset, Available Locales, String Table Collections, and the TMP
font assets. To see this package's tests in your own project's Test Runner, add `"com.tk.localization"`
to your project's `Packages/manifest.json` `testables`.

## Quickstart

1. Set up Unity Localization in your project (`Edit → Project Settings → Localization`): create the
   Localization Settings, add your locales, and create a String Table Collection with your entries.
2. Bootstrap the locale service once at startup (the player's saved choice → Unity's startup choice → first
   available):

   ```csharp
   // "UI": your String Table Collections, as many as you have
   var service = new LocaleService(new PlayerPrefsLocalePersistence("your.game.localeCode"), "UI");
   await service.InitializeAsync(); // ends once the chosen language's tables are in
   ```

3. On a `TMP_Text`, add **`LocalizedTmpText`** (`Add Component → TK Localization → Localized TMP Text`),
   assign a **Localized String** (your table + entry) and, where a language needs a font of its own, a
   **LocaleFontMap** (see **Fonts**). That's it — the text and font now follow the language.

To switch language at runtime, `await service.SetLocaleAsync("tr")` (or pass a `Locale`); every component
updates on its own. See the **Integration Examples** sample for a generic language picker.

## Fonts

Only the fonts of the language in force are in memory. A `LocaleFontMap` is one text style (a title's bold, a
body's medium), an asset (`Assets → Create → TK/Localization/Locale Font Map`) with:

- a **fallback font**, a direct reference that is always in memory: every language without an entry wears it, so
  make your texts with it. It is mandatory. Its material is optional: name it where the style has one of its own,
  such as an outline;
- an **entry** for each language that needs another font: the locale's code, the font as an Addressables reference,
  an optional material, and **Positions Marks** for a language such as Thai (see **Marks** below). A locale without
  an entry takes that of the first of its own fallbacks with one.

Give every map to the service, and it does the rest:

```csharp
[SerializeField] private LocaleFontMap[] _fontMaps;

var fonts = new LocaleFonts(_fontMaps);
var service = new LocaleService(new PlayerPrefsLocalePersistence("your.game.localeCode"), fonts, "UI");
```

**A change of language**, in this order: the new language's fonts load; Unity switches and the tables load; the
choice is saved; every text wears its new font; `OnLocaleChanged` is raised; the old fonts are let go. So a handler
can measure its texts, and can replace what it made of an old font, such as a copy of its material.

- **Fonts that do not load:** the change ends as `FontsNotLoaded` and nothing changed, the saved choice included.
- **Another choice while they load** ends the first at once and does not wait for its fonts.
- **At the start** they load beside the tables. Where they do not load, the project's own language comes in (Unity's
  Project Locale if it is available, else the first available), the saved choice stays for the next start, and
  `InitializeAsync` answers `FontsNotLoaded`. A language whose fonts or tables are not in wears the fallback fonts.
- **A language without an entry** loads nothing and waits for nothing.
- A font that several maps or two languages name is loaded once. There is no time limit on a load.

**The texts.** `LocalizedTmpText` puts on the font with its words; only at the start, where both load together, words
that come first wear the fallback font until it ends. `FontLocalizer` handles the font alone, for words that come from
code:

- It wears its font as it is enabled, and changes with the language **also while it is off**, since the old font
  leaves memory. So does one that was never shown, such as a hidden text in a row you copied with `Instantiate`: the
  package looks for them in the loaded scenes as the language changes. `Apply()` puts the font on before the object
  is ever active.
- A component that is switched off (`enabled`) and never ran is left alone, and an object with `HideFlags.DontSave` is
  not found. Call `Apply()` on such a text and it changes with the others. It matters for a copy: made in a language
  with a font of its own, it wears that font, which leaves memory.
- In Edit mode (a tool, an EditMode test) a text changes with the language once its `Apply()` or `Map` was called, so
  that the texts of a scene you have open are left as they are.
- `Map` can be set from code: a tab's label that turns bold wears the other map's font at once.
- `HoldFont(font)` keeps a font whatever the language, for a language's own name in a list of languages, until
  `FollowLanguage()`. Loading and keeping that font is yours; a small font with only the names' letters is enough.
- `Preview("ja")` (Editor only) puts on that language's font from the project until `EndPreview()`: a test or a tool
  can measure a screen in every language, and nothing is loaded or selected. End it before you save a scene or a
  prefab, or the text keeps a direct reference to that font.
- A text goes back to the fallback font in the map's fallback material, else in the material it was made with. A copy
  made with `Instantiate` while another language is in force cannot know that one, and takes the font's own.

**Marks (Thai).** TextMesh Pro draws a letter's marks all at one height, so in Thai the tone mark covers the vowel mark:
เชื่อมต่อ looks like เชือมต่อ. Turn **Positions Marks** on in that language's entry, in every map. Its texts then have the
font features `mark` and `mkmk`, and lose them with the next font: another language's, the fallback font, a held one.
Their other features stay, and so do marks a text had on by itself.

- **The language needs an entry.** The fallback font has no such setting.
- **The font asset needs the positions.** Make it with **Get Font Features** on, in the Font Asset Creator, and for a
  dynamic one in its own settings and in TMP Settings too. Then look in its inspector: **Mark To Mark Adjustment Table**
  must have records of tone marks on vowels. Not every font has them: Kanit, Mali and Google Sans do, Tahoma and Arial
  Unicode do not, and with those the setting does not help.
- **A tone mark before `ำ`** (น้ำ, ซ้ำ, ต่ำ) needs `ํ` (U+0E4D) and `า` (U+0E32) in the font asset itself, not in a
  fallback of it; without them it is drawn as before. Add `ํ` to the letters of a static atlas: a game's own words may
  not have it. The word is drawn with one character more and `text.text` stays, so an effect that shows a text letter
  by letter must count `textInfo.characterCount`. It is not done in the text of an input field, in a text with a `textPreprocessor` of its
  own, nor for words written with TextMesh Pro's `SetText` with numbers, a `StringBuilder` or a `char[]`. Inside a
  rich-text tag it is done too, so do not name a link with such a word.
- **Lines get higher.** One line of such words was 13 to 19 % higher in Kanit Medium and 21 to 32 % in Mali ExtraLight. A
  box that grows with its words gets taller, and auto-size in a tight one draws them smaller: 11 to 16 % and 17 to 24 %.
  Look at your tight boxes in that language.
- **A font you put on yourself:** `HoldFont(font, material, positionsMarks: true)`. A text that shows a localized
  text's words with no component of its own takes all of it with `TmpFontApplier.Copy(source, target)`, again after
  each change. Call them once the text has been active: TextMesh Pro sets the features of a text made from code anew
  as it wakes.

**Bundles.** A font leaves memory only as its Addressables bundle does, and a bundle stays while any asset in it is in
use. Keep each language's fonts and materials in bundles of their own: a group for the fonts alone, set to **Pack
Separately** (a new group packs all it holds together), or a group for each language.
`Tools → TK → Localization → Check Font Bundles` lists the bundles that hold a language's fonts with another's or with
other assets, and the fonts that are not in Addressables; a player build logs the same as warnings, and
`FontBundles.FindProblems()` gives it to a check of your own. Name a language's font nowhere but in the maps: a direct
reference keeps it in memory, and the check does not look for one. In the Editor, with Addressables' "Use Asset
Database" mode, nothing is unloaded.

**Signs every font needs:** `…` (U+2026) and `_` (U+005F). TextMesh Pro looks for both in each font it puts on (it
draws an underline and a strikethrough with `_`), and where one is missing it keeps the one of the font before, which
may have left memory.

`new LocaleFonts(loader, maps)` takes an `ILocaleFontLoader` of your own in place of Addressables, so that a test can
hold a load back or fail it. The `LocaleFonts` is yours to `Dispose()` where the part of your game that made it ends
before the game does: every font is let go. The **Font Setup** sample is the full walkthrough.

## RTL

Write any string you set from code with `TmpRtl.SetText`:

```csharp
TmpRtl.SetText(label, value); // RTL content: shaped + isRightToLeftText = true; anything else: as is, false
```

The shaped text and TMP's right-to-left mode belong together: `RtlText.Fix` keeps the first letter first,
and `isRightToLeftText` places it rightmost. A shaped string in a left-to-right box reads backwards, and a
score in a right-to-left box shows `001` for `100`, so set both from the string, never from the locale.
Digits inside RTL text — ASCII, Persian (`۱۲`) or Arabic-Indic (`١٢`) — read left-to-right.
**`LocalizedTmpText` does this for you** for each resolved string.

A string's direction comes from its first letter outside rich-text tags, as a paragraph's does under the
Unicode bidi rule: a string that starts with a Latin word (`"VIP عضوية"`) is laid out left-to-right and its
Arabic is not shaped. Start RTL strings with their RTL text. `RtlText.IsRtl` / `RtlText.Fix` are the pure
pieces under `TmpRtl`; `Fix` returns non-RTL input (including null/empty) unchanged. The shaper reuses a
static buffer and is **main-thread-affine** — call it from Unity's main thread.

The pipeline is adapted from RTLTMPro, under the MIT license; see `Third Party Notices.md`.

## Locale selection

`LocaleService` owns selection and persistence over Unity Localization:

- `InitializeAsync()` — the start. It selects the player's saved code if still available, else Unity
  Localization's startup choice, else the first available locale, and ends once that language's tables are in.
  It raises `OnLocaleChanged` and **saves nothing**: only the player's own choice is saved. Call it before
  anything else uses Unity Localization, and the saved choice is the only language loaded. A `LocalizedTmpText` or
  a `LocalizedString` on the first screen counts: it starts Unity Localization as it is enabled (a `FontLocalizer`
  does not). So call it from an `Awake` that runs first (`[DefaultExecutionOrder]`, as the bootstrap sample does)
  or in a scene before that one. Called later it still ends in the right language, after two loads.
- `SetLocaleAsync(string)` / `SetLocaleAsync(Locale)` — the player's choice (a language picker). It ends once
  the tables are in, the code is saved and `OnLocaleChanged` was raised:

  | `LocaleChangeResult` | What happened |
  | --- | --- |
  | `Changed` | The language is in. |
  | `NotAvailable` | No such locale. Nothing changed. |
  | `NotLoaded` | Its tables did not load. The language before is selected again; nothing is saved or raised. |
  | `FontsNotLoaded` | Its fonts did not load (see **Fonts**). Nothing changed. |
  | `Superseded` | A later change was asked for and decides instead. |

  Localized components follow Unity's own event, so on a `NotLoaded` they switch to the new locale and back.

- `SetLocale(string)` / `SetLocale(Locale)` — the same change without the wait. `SetLocale(string)` returns
  `false` and does nothing if the code isn't available. While Unity still loads its locales, at the start, it
  cannot tell yet: it returns `true`, and a code that turns out not to be available is logged. The save and the
  event come later, once the tables are in, so do not count on them on the next line.
- `FollowDeviceAsync()` — back to the device's language: asks Unity's Locale Selectors again and clears the
  saved choice. If it fails, the saved choice stays. `FollowsDevice` is true while no choice is saved, for a
  picker's "Device language" row.
- **Name your string tables.** `new LocaleService(persistence, "UI", "Dialogue")` waits for these tables on
  each change and answers `NotLoaded` where one is missing. Unity's own initialization waits only for the
  tables marked Preload, and succeeds even when one of them failed to load, so without the names the service
  cannot tell. At the start a missing table is logged and answered as `NotLoaded`, but the event is still
  raised: there is no language before to keep. Choosing the same language again then releases the string
  tables, loads them again, raises the event and refreshes the localized components on screen.
- **One change at a time.** Unity drops a load that another change overtakes, so a change asked for while one
  runs waits; only the last one is kept, and `OnLocaleChanged` is raised once, for it. `Current` is the new
  locale while its tables load. A load that never ends holds the changes after it: put your own limit on the
  wait if your tables come from a server.
- In the editor, a change that Play mode's end cuts off never ends: no code after its `await` runs.
- Change the language through the service. A locale set on `LocalizationSettings.SelectedLocale` directly wins
  over a change that runs (`Superseded`), and is neither saved nor told by `OnLocaleChanged`.
- **The device language is Unity's to read.** The startup choice comes from the Localization Settings'
  **Locale Selectors** (by default Command Line, then System Locale, then Specific Locale). The System Locale
  Selector reads the device language with its region and script (iOS preferred languages, Android
  language tags, then the system culture) and falls back to parent cultures; how well a region or script
  variant matches depends on the tag the OS reports. Keep it in the list if you want the device language.
- **Do not add Unity's `PlayerPrefLocaleSelector`** alongside `LocaleService`: it saves every startup pick
  itself, which brings back the sticky automatic choice. Persistence belongs to `ILocalePersistence`.
- **Upgrading from 0.3.x, with a `LocaleFontMap`:** make the maps anew (see **Fonts**) and give them to the service;
  without them the texts wear the fallback fonts. A `FontLocalizer` now follows the service, not Unity's own event.
- **Upgrading from 0.3.x, with or without font maps:** `com.unity.addressables` 2.8.1 is a dependency now. Unity
  Localization asks for 1.25.0 alone, so a project with nothing else on Addressables 2 moves from 1.x to 2.x by this
  update: read Addressables' upgrade guide, and build its content again.
- **Upgrading from 0.2.0:** `OnLocaleChanged` and the save now come after the new tables, not before
  `SetLocale` returns. An `ILocalePersistence` of your own must accept `Save(null)` ("no choice") before you
  call `FollowDeviceAsync`. The rest is in the changelog.
- **Upgrading from 0.1.0 (direction):** `FontLocalizer` no longer sets `isRightToLeftText` from the font
  info. Code that shaped text with `RtlText.Fix` and relied on that flag now reads backwards: write it
  with `FontLocalizer.SetText(value)` or `TmpRtl.SetText(text, value)` instead. A `LocalizeStringEvent`
  feeding a `FontLocalizer` should call `FontLocalizer.SetText` from its **Update String** (or switch the
  label to `LocalizedTmpText`).
- **Upgrading from 0.1.0 (saved locale):** 0.1.0 also saved the locale it picked at first launch, so on devices that ran
  it the saved code wins as if the player had chosen it, including a wrong pick for a region-variant locale.
  The package cannot tell those saves from a player's choice. A game that shipped 0.1.0 with region or
  script variants can move to a new persistence key once (players' earlier explicit choices are then dropped,
  and each device starts again from Unity's startup choice).
- `Current` / `CurrentCulture` / `Available` / `IsRtl` — `IsRtl` is `CurrentCulture.TextInfo.IsRightToLeft`
  (culture-driven, **no hardcoded `"ar"` list**). Never throws on an unknown code. Read these four once
  `InitializeAsync` has ended: they answer at once, so before that Unity loads its locales in a blocking call,
  and on WebGL, which has none, `Available` is incomplete and the others throw.

Persistence is a seam: `ILocalePersistence` with the default `PlayerPrefsLocalePersistence`, whose
**PlayerPrefs key is the game's choice** (namespace it to your app). Swap in your own storage (e.g. a save
system) by implementing the interface — the package stays standalone (no `com.tk.core` dependency).

## Gotchas

- **Main-thread-affine.** Unity Localization, TMP, and the RTL shaper are main-thread. Call the service and
  components from Unity's main thread (marshal from background callbacks first).
- **You provide the Unity Localization project config.** This package is the mechanism, not the content:
  create the Localization Settings, locales, String Table Collections, and font assets yourself. Without
  Available Locales, `InitializeAsync` has nothing to select.
- **`LocalizedTmpText` needs no `LocalizeStringEvent`.** It subscribes to its `LocalizedString.StringChanged`
  (Unity's own event — fires immediately and on every locale change), so string + RTL + font all refresh
  automatically. Don't also add a `LocalizeStringEvent` to the same field.
- **`FontLocalizer` is font-only.** It does not set the text by itself — use it when the string is managed
  elsewhere, and write that string with its `SetText(value)` (or `TmpRtl.SetText(text, value)`) so RTL content is
  shaped and laid out right-to-left and digits stay left-to-right. With a `LocalizeStringEvent` the words can come a
  frame or more before the font. For all-in-one, use `LocalizedTmpText`.
- **Assign the map's fallback font.** Without it a text keeps the font it has, and an error is logged.

## v2 reserves

Reserved, not built (no API break expected):

- **Editor auto-wire tool** for bulk-tagging existing prefabs with the localizer components.
- **RTL as a separate `TK.Localization.Rtl` asmdef** if standalone reuse (shaping without Unity
  Localization/TMP) is wanted.
- **A ready-made `LanguageSelector` prefab** (not just the sample script).
- **A `com.tk.core` `ISaveSystem` persistence adapter** as a sample (wiring `ILocalePersistence` to
  core.Save) — kept out of the standalone package.
