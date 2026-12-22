# TK Localization

A localization framework built on **Unity Localization** (`com.unity.localization`): per-locale **TMP font
swapping** (font + material), an **RTL text-shaping pipeline** (Arabic/Farsi glyph shaping, tashkeel,
ligatures, rich-text tags) that sets each string's direction from its content, and a clean, injectable
**locale selection + persistence** service. It extracts the genuinely reusable *mechanism* from a comprehensive game localization
system and fixes that code's rough edges — no Odin dependency, correct per-locale font fallback, no silent
null fonts, no fragile persistent-listener wiring, no hardcoded game keys, all pure logic unit-tested.

The **game** supplies the *composition*: the Unity Localization Settings, string tables, locale list, font
assets, and its own table-name / key conventions.

## What's inside

| Module | Location | What it gives you |
| --- | --- | --- |
| Font map | `Runtime/Fonts/LocaleFontMap.cs`, `LocaleFontInfo.cs` | `LocaleFontInfo` — one locale's TMP font + optional material + RTL flag (ScriptableObject). `LocaleFontMap` — locale→font map with a **mandatory Fallback**; `Resolve(locale)` returns the mapped font, else the **requested** locale's fallback chain, else Fallback — never null while Fallback is set. |
| Font components | `Runtime/Fonts/FontLocalizer.cs`, `Runtime/Text/LocalizedTmpText.cs` | `FontLocalizer` — drop-on `TMP_Text` component that applies the locale font/material and re-applies on every locale change (font only). `LocalizedTmpText` — all-in-one: resolves a `LocalizedString`, writes it with the direction its content needs (RTL shaped and right-to-left), and swaps the font — no `LocalizeStringEvent` wiring needed. |
| RTL | `Runtime/Rtl/RtlText.cs` (+ `Runtime/Rtl/` pipeline), `Runtime/Text/TmpRtl.cs` | `TmpRtl.SetText(text, value)` — writes a string to a `TMP_Text` with its direction: RTL content shaped and laid out right-to-left, anything else as is, left-to-right. `RtlText` — pure `IsRtl(string)` / `Fix(string)`, the shaping under it (glyph forms, tashkeel, ligatures, rich-text tags; LTR passes through). The pipeline is adapted from RTLTMPro (MIT; see `Third Party Notices.md`). |
| Locale service | `Runtime/Locale/LocaleService.cs`, `LocaleChangeResult.cs`, `LocaleSelection.cs`, `ILocalePersistence.cs`, `PlayerPrefsLocalePersistence.cs` | `LocaleService` — selection/persistence/init/events over Unity Localization, with changes that can be awaited and a way back to the device's language; `IsRtl` via `CultureInfo` (no hardcoded code list). `ILocalePersistence` seam + `PlayerPrefsLocalePersistence` (game-provided key). `LocaleSelection.Choose` — pure saved→startup→first decision. |

## Install

Add it via Package Manager → **Add package from git URL**:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.localization
```

Pinned to a released version:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.localization#com.tk.localization/0.3.1
```

Its dependencies — `com.unity.localization` and `com.unity.ugui` (which provides TextMeshPro in Unity 6) —
are both on Unity's **default registry**, so there is **no scoped registry to add**; the git URL is all you
need. This package ships the localization *mechanism* only — **the game sets up its own Unity Localization
project**: the Localization Settings asset, Available Locales, String Table Collections, and the TMP font
assets. To see this package's tests in your own project's Test Runner, add `"com.tk.localization"`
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
   assign a **Localized String** (your table + entry) and a **LocaleFontMap** (see **Fonts**). That's it —
   the text and font now follow the selected locale.

To switch language at runtime, `await service.SetLocaleAsync("tr")` (or pass a `Locale`); every component
updates on its own. See the **Integration Examples** sample for a generic language picker.

## Fonts

`LocaleFontMap` is a ScriptableObject (`Assets → Create → TK/Localization/Locale Font Map`) that maps each
locale to a `LocaleFontInfo` (font + optional material + RTL flag). It has a **mandatory Fallback**:

- `Resolve(locale)` returns the mapped `LocaleFontInfo` for that locale; if unmapped, it walks the
  **requested** locale's `GetFallbacks()` chain; if still nothing, it returns **Fallback**.
- With Fallback assigned it **never returns null**, so an unmapped locale still renders with a real font —
  no silent missing-font. If Fallback is left empty, `Resolve` logs an error and returns null (the only null
  path — a config mistake, not per-locale silence).

The font components apply the resolved info to the `TMP_Text`: `font`, and `fontSharedMaterial` only when the
info's Material is set. They leave the text direction alone: it follows each string's content (see **RTL**),
since a score or a Latin word in an Arabic locale must still read left-to-right. The info's RTL flag is not
applied to text; it stays for your own layout (for example mirroring a screen). See the **Font Setup** sample
for the full walkthrough.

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
  anything else uses Unity Localization, and the saved choice is the only language loaded. A `FontLocalizer`, a
  `LocalizedTmpText` or a `LocalizedString` on the first screen counts: it starts Unity Localization as it is
  enabled. So call it from an `Awake` that runs first (`[DefaultExecutionOrder]`, as the bootstrap sample does)
  or in a scene before that one. Called later it still ends in the right language, after two loads.
- `SetLocaleAsync(string)` / `SetLocaleAsync(Locale)` — the player's choice (a language picker). It ends once
  the tables are in, the code is saved and `OnLocaleChanged` was raised:

  | `LocaleChangeResult` | What happened |
  | --- | --- |
  | `Changed` | The language is in. |
  | `NotAvailable` | No such locale. Nothing changed. |
  | `NotLoaded` | Its tables did not load. The language before is selected again; nothing is saved or raised. |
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
- **`FontLocalizer` is font-only.** It applies the locale font/material on locale change but does not set the
  text by itself — use it when the string is managed elsewhere, and write that string with its
  `SetText(value)` (or `TmpRtl.SetText(text, value)`) so RTL content is shaped and laid out right-to-left and
  digits stay left-to-right. For all-in-one, use `LocalizedTmpText`.
- **Assign the map's Fallback.** A `LocaleFontMap` with no Fallback is the one case `Resolve` returns null
  (and logs an error). Always set it.

## v2 reserves

Reserved, not built (no API break expected):

- **Editor auto-wire tool** for bulk-tagging existing prefabs with the localizer components.
- **RTL as a separate `TK.Localization.Rtl` asmdef** if standalone reuse (shaping without Unity
  Localization/TMP) is wanted.
- **Addressable / async font loading** for large per-locale font atlases.
- **A ready-made `LanguageSelector` prefab** (not just the sample script).
- **A `com.tk.core` `ISaveSystem` persistence adapter** as a sample (wiring `ILocalePersistence` to
  core.Save) — kept out of the standalone package.
