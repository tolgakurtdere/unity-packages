# com.tk.localization 0.2.0 Implementation Plan: direction from content, Unity's device language, the RTLTMPro notice

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before every commit and before the tag. This release has no separate spec: the plan is the design record.

**Goal:** fix findings 12, 13 and 14 of the code review of 2026-12-09, checked against `faa3615` and approved by the owner on 2026-12-10 as a minor version: 12 stops `FontLocalizer` setting text direction, and 13 changes the documented saved → device → first order and the automatic save.

## The defects and the fixes

1. **Text direction came from the locale, while shaping came from the content (12).** `RtlText.Fix` keeps the first letter first (`LigatureFixer` walks the string backwards, then `RtlText` reverses it again), which is the order TMP's right-to-left mode expects: that mode places each glyph to the left of the one before. RTLTMPro, which the pipeline is ported from, sets `isRightToLeftText` exactly when it shapes. Here `TmpFontApplier` set the flag from the locale's `LocaleFontInfo`, and `LocalizedTmpText` shaped from the content:
   - in an Arabic locale, `"100"` showed as `001` and `"OK"` as `KO`, including scores and timers that code writes under a `FontLocalizer`;
   - with no font map assigned (an optional field), `LocalizedTmpText` shaped Arabic but left the flag off, so it read backwards;
   - `RtlText`'s docs and the README said the output was for a left-to-right text box.

   **Fix:** a new public `TmpRtl.SetText(TMP_Text, string)` writes a string with the direction its content needs (shaped and right-to-left when `RtlText.IsRtl`, as is and left-to-right otherwise). `LocalizedTmpText` uses it, map or no map. `TmpFontApplier`, and so `FontLocalizer`, apply font and material only. `LocaleFontInfo.RightToLeft` stays, documented for game-side layout. The docs say a string's first letter decides its direction (the Unicode bidi paragraph rule, and the ported `IsRTLInput`), so a string that starts with a Latin word is left-to-right and not shaped; that detection is unchanged.

2. **The device language was read without region or script, and the pick was saved (13).** `InitializeAsync` used `CultureInfo.CurrentCulture.TwoLetterISOLanguageName` and matched codes exactly, so `zh-TW`, `zh-Hans` or `pt-BR` locales could never be chosen, and it overrode Unity's own `SystemLocaleSelector`, which reads iOS's preferred language or Android's language tag and falls back to parent cultures. It then saved its pick through `SetLocale`, so the wrong pick won on every later launch. **Fix:** init applies the saved choice if still available, else keeps Unity's startup choice (the selected locale after `LocalizationSettings` initializes, which its Locale Selectors chose), else the first locale, raises `OnLocaleChanged` once, and saves nothing. Only `SetLocale` saves. `LocaleSelection.Choose` keeps its logic; its second parameter is renamed `startupCode`.
   Saves that 0.1.0 made at first launch cannot be told from a player's choice, so they still win; the README says so and gives the way out (a new persistence key, which drops earlier explicit choices).

3. **The RTLTMPro port carried no licence notice (14).** The files under `Runtime/Rtl/` are adapted from RTLTMPro (MIT, Copyright (c) 2018 Mohamad Narimani). **Fix:** `Third Party Notices.md` at the package root with the MIT text (taken from the reference copy in BT5, `RTLSupport/LICENSE.md`), linked from the README and the changelog.

Added after the final review:

4. **`FontLocalizer.SetText(string)`**, so a `LocalizeStringEvent` (whose Update String is a `UnityEvent<string>` and cannot call the static two-argument `TmpRtl.SetText`) or code can keep using a `FontLocalizer` with RTL text. Without it, the 0.1.0 pairing of `LocalizeStringEvent` + `FontLocalizer`, and code that shaped with `RtlText.Fix` under a `FontLocalizer`, read backwards after the upgrade with no drop-in fix. The changelog and README now carry explicit upgrade notes, and the two sample READMEs and QUICKSTART route the string through it.
5. **Persian and Arabic-Indic digits inside RTL text read in the right order** (older than this release, and in RTLTMPro too). With `preserveNumbers: true`, `RtlTextUtils.IsNumber` counted only ASCII digits, so `LigatureFixer` treated `۱۲` / `١٢` as letters and the screen showed `۲۱` / `٢١`. Now all three digit sets count as numbers in that branch; `GlyphFixer`'s digit conversion is gated separately and unchanged.
6. **Init waits for Unity's reload when it switches to the saved choice** (older than this release). Setting the selected locale restarts Unity Localization's initialization operation; init now awaits it again before it returns and raises `OnLocaleChanged`, so the saved locale's tables are ready. It sets the locale only when it differs from the startup choice.

`LocaleService` gains an internal seam (`ILocaleSettings`, with `UnityLocaleSettings` over `LocalizationSettings`, and `InternalsVisibleTo("TK.Localization.Tests")`), so its selection and saving can be tested in EditMode. A subclass of `LocalizationSettings` was not used: `SetSelectedLocale` is not virtual and, in edit mode, writes the editor locale to `EditorPrefs`, which are shared by every project on the machine.

## Tests

EditMode, in `Tests/Editor/`:

| Test | Asserts |
| --- | --- |
| `LocaleServiceTests.Initialize_WithNoSavedChoice_KeepsUnitysStartupChoice_AndSavesNothing` | `zh-TW` from the startup choice is kept; nothing saved |
| `LocaleServiceTests.Initialize_WithASavedChoice_SelectsIt_AndSavesNothing` | The saved code wins; nothing saved |
| `LocaleServiceTests.Initialize_WithASavedChoiceNoLongerAvailable_KeepsTheStartupChoice` | An unavailable saved code falls to the startup choice |
| `LocaleServiceTests.Initialize_WithNoStartupChoice_SelectsTheFirstAvailable` | No startup choice: the first locale; nothing saved |
| `LocaleServiceTests.Initialize_RaisesOnLocaleChangedOnce_WithTheChosenLocale` | One event, with the chosen locale |
| `LocaleServiceTests.SetLocale_SelectsAndSavesThePlayersChoice` | `SetLocale` selects and saves once |
| `LocaleServiceTests.SetLocale_UnknownCode_ReturnsFalse_AndChangesNothing` | Unchanged behaviour, now covered |
| `LocalizedTmpTextTests.Digits_AreLaidOutLeftToRight_InAnRtlLocale` | `"100"` after a right-to-left state is left-to-right and unchanged |
| `LocalizedTmpTextTests.Arabic_WithNoFontMap_IsShapedAndLaidOutRightToLeft` | Shaped and right-to-left with no map |
| `TmpRtlTests.SetText_*` (5) | Arabic shaped and right-to-left; digits after Arabic, Latin, empty and null left-to-right; a null text is ignored |
| `TmpFontApplierTests.Apply_LeavesTheTextDirectionAlone` | Replaces `Apply_SetsRightToLeftDirection`: an RTL info leaves the flag alone |
| `RtlTextTests.Fix_KeepsLogicalOrder_ForTmpsRightToLeftMode` | `Fix("بت")` is ba's initial form then ta's final form, first letter first |

Added after the final review:

| Test | Asserts |
| --- | --- |
| `FontLocalizerTests.SetText_Arabic_IsShapedAndLaidOutRightToLeft` / `SetText_DigitsAfterArabic_AreLaidOutLeftToRight` | `FontLocalizer.SetText` pairs text and direction |
| `RtlTextTests.Fix_LeavesPersianDigitsReadableInRightToLeftMode` / `Fix_LeavesArabicIndicDigitsReadableInRightToLeftMode` | Native digits come out reversed at the end, so RTL mode shows them in order |
| `RtlTextTests.Fix_LeavesAsciiDigitsReadableInRightToLeftMode` | The same for ASCII digits (unchanged; now pinned) |
| `RtlTextTests.Fix_KeepsRichTextTagsAroundTheText` | `<b>` first and `</b>` last (unchanged; now pinned) |
| `LocaleServiceTests.Initialize_SwitchingToTheSavedChoice_WaitsForUnitysReload_BeforeRaisingTheEvent` | Init does not finish or raise the event until the reload completes |
| `LocaleServiceTests.Initialize_KeepingTheStartupChoice_WaitsOnce` | No second wait when the locale does not change |
| `LocaleServiceTests.Initialize_WithAStartupChoiceNotAvailable_SelectsTheFirst` / `Initialize_WithNoLocales_SelectsNothing_AndRaisesNothing` | Edge cases of the startup choice |

`Initialize_WithASavedChoiceNoLongerAvailable_KeepsTheStartupChoice` also asserts that the stale saved code is kept and nothing is saved.

`LocalizedTmpTextTests` drive the component's string callback by reflection, since its `OnEnable` never runs in EditMode. Seeing the text on screen, and the device's real language on iOS and Android, need Play mode and devices.

## Release

`package.json` 0.2.0; a `[0.2.0]` changelog entry; `Third Party Notices.md`; the package README (font components, RTL, locale selection, the upgrade note, gotchas), the two sample READMEs; the install pins in the package README, root `README.md` and `QUICKSTART.md`; the version in root `README.md` and `ROADMAP.md`; the EditMode count in `QUICKSTART.md`; this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commit and the tag.

## Rulings

- **Task 1:** red on the current code: the five `Initialize_*` tests (the harness culture picked `en`, and init saved), both `LocalizedTmpTextTests` and `Apply_LeavesTheTextDirectionAlone` failed on the expected assertions. `Fix_KeepsLogicalOrder_ForTmpsRightToLeftMode` passed, which confirms the review's reading that the shaped text is for TMP's right-to-left mode; it now pins it. The `TmpRtl` tests were red by compile error until the class existed.
- **Task 1:** the first-letter rule for direction is kept. Making any RTL letter turn a string right-to-left would flip English UI strings that hold an Arabic name. Cost if wrong: a translated Arabic string that starts with a Latin word reads wrong until the translation starts with its Arabic text.
- **Task 1:** `OnLocaleChanged` is still raised once by init, as in 0.1.0, although init no longer changes the locale when it keeps the startup choice. Games may refresh on it after init. Cost if wrong: one redundant refresh at startup.
- **Task 1:** the RTLTMPro link in the notice is the one the ported code carries (`github.com/mnarimani/RTLTMPro`, in `TashkeelFixer.cs`); the upstream repository was not fetched. Cost if wrong: a stale link next to a correct licence text.
- **Task 2:** 12 single mutations over five files (`LocaleService`: init saving, init reading the device culture, no init event, the saved code ignored, `SetLocale` not saving; `TmpRtl`: no flag, always right-to-left, no shaping, no null guard; `LocalizedTmpText` back to its 0.1.0 line; `TmpFontApplier` setting direction again; `RtlText.Fix` without its final reverse). All compiled; none survived; each failed only the tests it should. `SetLocale_UnknownCode_ReturnsFalse_AndChangesNothing` failed under none, since it guards unchanged code; the final pass adds a mutation for it. The files were restored and their hashes matched.
- **Final review** (one fresh reviewer, Fable at high effort, which also compiled `Runtime/Rtl/` with `dotnet` and ran about 45 strings through it): no Critical finding; claims 12 and 13 confirmed against TMP and Unity Localization 1.5.12, and no 0.1.0 `LocalizedTmpText` case found broken. Re-graded:
  - *Important, fixed (fix 4):* `FontLocalizer` users lost RTL direction on upgrade, with no drop-in for `LocalizeStringEvent`, and two sample READMEs still recommended that pairing.
  - *Important, older than this release, fixed (fix 5):* native digits reversed. Ruling: the same defect as finding 12 for another kind of digit, and the docs this release writes promise that digits read correctly. Cost if wrong: one divergence from upstream RTLTMPro in the shaper.
  - *Minor, fixed:* init returned before Unity reloaded for the saved locale (fix 6); a stale sample comment; the README's claim that region variants are always found (softened, since it depends on the OS tag), plus a warning against Unity's `PlayerPrefLocaleSelector`, which saves every startup pick itself; CS1734 from a `paramref` in a class summary; a cref naming one `SetLocale` overload; "in an Arabic locale" in the changelog (it was the font info's flag); test gaps (stale saved code, startup choice not available, no locales, ASCII digits and tag order pinned).
  - *Deferred minor:* `LocalizedTmpTextTests` still use reflection on private members (sound, and a rename fails loudly), rather than making the callback internal.
- **Final pass:** 21 single mutations over eight files (the first 12, plus: init not waiting for the reload, init always setting the locale, no null guard in init, `Choose` trusting an unavailable startup code, `SetLocale(string)` without its guard, native digits not counted, `FontLocalizer.SetText` writing plain text or without finding its text). All compiled; none survived; each failed only the tests it should, and every new test failed under at least one. The files were restored and their hashes matched. Package counts: 48 localization tests (from 23), 720 EditMode, 10 PlayMode.
