# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.3.1] - 2026-12-23

### Fixed

- **`SetLocale(string)` no longer blocks the frame while Unity Localization loads its locales.** It read the list
  of locales to answer whether the code is available, and Unity then loads them in a blocking call; on WebGL it
  answered `false` for a code that exists. Now it asks for the change and answers `true`, and a code that turns
  out not to be available is logged. Once the locales are in it answers as before.
- **The service waits for the locales in two rarer cases too**, where any change of language or the start could
  block the frame: a locale set on Unity Localization itself before its locales were in, and, in the editor, a
  service that outlives a Play.

### Changed

- The summaries of `Available`, `Current`, `CurrentCulture` and `IsRtl` say to read them once `InitializeAsync`
  has ended: before that Unity blocks the frame, and on WebGL the first gives an incomplete list and the others
  throw.

## [0.3.0] - 2026-12-22

### Added

- **A change that can be awaited:** `SetLocaleAsync(string)` and `SetLocaleAsync(Locale)` end once the
  language's tables are in, the choice is saved and `OnLocaleChanged` was raised. The answer is a
  `LocaleChangeResult`: `Changed`, `NotAvailable`, `NotLoaded` (the language before is selected again) or
  `Superseded` (a later change decides).
- **The game's string tables:** `new LocaleService(persistence, "UI", "Dialogue")`. A change waits for these
  tables and is `NotLoaded` where one is missing. Unity Localization's initialization succeeds even where a
  table failed to load, so without them the service cannot see it.
- **`FollowDeviceAsync()`** goes back to the device's language: it asks Unity's Locale Selectors again and
  clears the saved choice. `FollowsDevice` says whether a choice is saved.

### Changed

- **`OnLocaleChanged` is raised when the new language's tables are in, and the choice is saved then.**
  `SetLocale` raised it, and saved, before it returned, while the tables were still loading, so a handler that
  read a string made Unity load the table in a blocking call. **Upgrading:** `SetLocale` still takes the same
  arguments and answers the same, but code right after it can no longer count on the event or the save:
  await `SetLocaleAsync`, or use the event. `Current` is the new locale at once, as before,
  once Unity Localization is initialized and while no other change runs.
- **A change that fails changes nothing.** It is logged, the language before is selected again, nothing is
  saved and the event is not raised.
- **A language whose tables failed at the start can be chosen again.** Unity ignores the choice of the locale it
  has and answers with the load that failed; the service now makes it load again, and what is on screen follows.
- **One change runs at a time.** Two in a row made Unity drop the first load and raised the event for both.
  Now the last one asked for is kept and the event is raised once, for it.
- **One language is loaded at a start.** `InitializeAsync` gives Unity the saved choice before Unity chooses;
  until now Unity loaded the startup language first and the saved one after it. This needs `InitializeAsync`
  to be the first thing that uses Unity Localization.
- `InitializeAsync` returns `Task<LocaleChangeResult>` (it was `Task`); `await` works as before. A change asked
  for during the start decides, and the start ends after it.
- An exception in an `OnLocaleChanged` handler is logged and the other handlers still run; it used to reach the
  caller of `SetLocale`.
- **`ILocalePersistence.Save` may now be given null**, by `FollowDeviceAsync` alone: no choice is saved any
  more, and `Load` must then answer null or empty. `PlayerPrefsLocalePersistence` does. A game with an
  `ILocalePersistence` of its own must accept it before it calls `FollowDeviceAsync`.

## [0.2.0] - 2026-12-10

### Added

- **`FontLocalizer.SetText(string)`** — writes a string through `TmpRtl.SetText` on the component's text;
  wire a `LocalizeStringEvent`'s Update String to it to keep that pairing working.
- **`TmpRtl.SetText(TMP_Text, string)`** — writes a string with the direction its content needs: RTL
  content is shaped by `RtlText.Fix` and laid out right-to-left, anything else is written as is,
  left-to-right. Use it for every string written from code.
- `Third Party Notices.md` — the RTL pipeline under `Runtime/Rtl/` is adapted from RTLTMPro (MIT,
  Copyright (c) 2018 Mohamad Narimani); its license text now ships with the package.

### Changed

- **Text direction follows each string's content, not the locale.** `RtlText.Fix` keeps the first letter
  first, for TMP's right-to-left mode, but the direction came from the locale's `LocaleFontInfo`: under a
  font info marked Right To Left `"100"` showed as `001` and `"OK"` as `KO` (scores and timers written under a
  `FontLocalizer` too), and with no font map assigned `LocalizedTmpText` shaped Arabic but left it
  left-to-right, reading backwards. `LocalizedTmpText` now sets `isRightToLeftText` from each string
  (through `TmpRtl`), map or no map, and **`FontLocalizer` / `TmpFontApplier` no longer set direction**
  (font and material only). `LocaleFontInfo.RightToLeft` stays, for game-side layout.
  **Upgrading:** text that code shaped with `RtlText.Fix` under a `FontLocalizer` relied on the flag and
  now reads backwards: write it with `FontLocalizer.SetText` or `TmpRtl.SetText`. A `LocalizeStringEvent`
  feeding a `FontLocalizer` should call `FontLocalizer.SetText` from its Update String.
- **`LocaleService.InitializeAsync` keeps Unity Localization's startup choice and saves nothing.** It
  read `CultureInfo.CurrentCulture.TwoLetterISOLanguageName` (no region or script) and matched codes
  exactly, so `zh-TW`, `zh-Hans` or `pt-BR` locales were never chosen, and it saved its pick, which then
  won on every later launch. It now applies the player's saved choice if still available, else keeps
  Unity's startup choice (its Locale Selectors; the System Locale Selector reads the device language
  with region and script), else the first locale, and saves only `SetLocale` calls. Saves made by 0.1.0
  at first launch still win; see the README's upgrade note.
- When init switches to the saved choice, it now waits for Unity Localization to reload for that locale
  before it returns and raises `OnLocaleChanged` (it returned while the new locale's tables loaded).
- `LocaleSelection.Choose`'s second parameter is renamed `deviceCode` → `startupCode` (positional calls
  are unaffected).
- Docs: `RtlText` no longer says its output is for a left-to-right text box, and says that a string's
  first letter decides its direction.

### Fixed

- **Persian and Arabic-Indic digits inside RTL text read in the right order.** The shaper counted only
  ASCII digits as numbers, so `"سطح ۱۲"` showed `۲۱` (a change from RTLTMPro, which has the same rule).

### Internal

- `LocaleService` reads Unity Localization through an internal seam, so its selection and saving are
  covered by EditMode tests.

## [0.1.0] - 2026-07-05

### Added

- `LocaleFontInfo` / `LocaleFontMap` — per-locale TMP font bundle (font + optional material + RTL flag) and
  a locale→font map with a **mandatory Fallback**. `Resolve(locale)` returns the mapped font, else the
  **requested** locale's `GetFallbacks()` chain, else Fallback — never null while Fallback is set (fixes the
  reference's wrong-locale fallback and silent-null-font defects).
- `FontLocalizer` — drop-on `TMP_Text` component that applies the active locale's font/material/direction and
  re-applies on `SelectedLocaleChanged` (font only; text managed elsewhere).
- `LocalizedTmpText` — all-in-one component: resolves a `LocalizedString`, RTL-shapes it, writes it to the
  `TMP_Text`, and applies the locale font. Uses `LocalizedString.StringChanged`, so no `LocalizeStringEvent`
  wiring is required. Both components self-subscribe in `OnEnable` and unsubscribe in `OnDisable`.
- `RtlText` — pure `IsRtl(string)` / `Fix(string)` RTL text-shaping pipeline (Arabic/Farsi glyph forms,
  tashkeel, ligatures), preserving rich-text tags and reversing for display; LTR passes through. Self-
  contained — no Unity Localization dependency.
- `LocaleService` — locale selection/persistence/init/events over Unity Localization: `InitializeAsync`
  (saved → device → first available), `SetLocale(string)` / `SetLocale(Locale)`, `Current`, `CurrentCulture`,
  `Available`, `IsRtl` (via `CultureInfo`, no hardcoded code list), and `OnLocaleChanged`. Never throws on an
  unknown code.
- `ILocalePersistence` seam plus `PlayerPrefsLocalePersistence` (game-provided key) and the pure
  `LocaleSelection.Choose` decision helper.
- Samples: **Font Setup** (walkthrough for building a `LocaleFontMap` and wiring the components) and
  **Integration Examples** (`LocaleBootstrapExample`, a generic `LanguageSelectorExample`, and a game-owned
  `GameLocalizationFacadeExample` over string tables).

[0.2.0]: https://github.com/tolgakurtdere/unity-packages/releases/tag/com.tk.localization/0.2.0
[0.1.0]: https://github.com/tolgakurtdere/unity-packages/releases/tag/com.tk.localization/0.1.0
