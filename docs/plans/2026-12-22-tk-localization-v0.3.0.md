# com.tk.localization 0.3.0 Implementation Plan: a change of language that can be awaited

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before every commit and before the tag. There is no separate spec: the plan is the design record.

**Goal:** four changes in how `LocaleService` changes the language, found while game-puzzles was localized on 0.2.0 and asked for on the owner's word (2026-12-22). The game works around them and waits for nothing here.

## The defects

1. **The change is told too early.** `SetLocale` selects, saves and raises `OnLocaleChanged` before the new language's tables are in. The caller cannot wait and never learns of a failure.
2. **No way back to the device's language** once a choice is saved.
3. **Two changes in a row** overlap: Unity drops the first load and the event is raised for both.
4. **Two loads at a start.** Unity chooses and loads its startup language, then the service selects the saved one.

## What Unity Localization 1.5.12 does (read from its source)

- `SetSelectedLocale` releases every table and drops the initialization that runs, then starts a new one. The dropped one fails ("could not preload asset tables"). So one change runs at a time, and `InitializationOperation` is asked again each frame instead of awaited.
- The initialization succeeds even where a preloaded table did not load. `GetTableAsync` ends with a null table then. So the tables are asked for by name.
- Selecting the locale that is selected does nothing, and a `GetTableAsync` that ended with no table is kept and answered with again. `ReleaseTable` skips it; `ReleaseAllTables` drops it.
- The Locale Selectors are asked in order, once, when the first thing uses the settings. The list belongs to the settings asset, which outlives a Play in the editor.
- A synchronous load inside an operation's own callback is refused. Polling ends outside it.
- In Edit mode the selected locale is written to the machine's `EditorPrefs`. Tests over the real thing are PlayMode only.

## Design

- **`SetLocaleAsync`** selects, waits for the initialization and the game's tables, saves, raises, and answers a `LocaleChangeResult`: `Changed`, `NotAvailable`, `NotLoaded`, `Superseded`. `SetLocale` is the same change without the wait.
- **The game names its string tables** in the constructor. Without them only Unity's own success can be asked.
- **A change that fails changes nothing:** the language last told is selected and loaded again, nothing is saved, nothing is raised. At the start there is no language before, so the chosen one stays, the event is raised (the screens must write something) and the answer is `NotLoaded`.
- **Trying the selected language again** after a load of it that failed releases all string tables first, as a change of locale does, waits for Unity's preload and the game's tables, and calls Unity's `ForceRefresh`, since Unity sees no change that the components on screen would follow.
- **One at a time, the last one kept.** The one that waits is replaced by a later one (`Superseded`); the one that runs ends first, untold, if another waits. An unknown code is no change and replaces none.
- **`FollowDeviceAsync`** asks the Locale Selectors again, with the saved choice cleared meanwhile (a game's own selector may read it), and clears it for good once the language is in.
- **A start that a change replaced** runs again if that change fails: the screens must be told once.
- **The start** puts a selector that answers the saved code first in Unity's list, and takes it out once Unity has chosen. It works if `InitializeAsync` is the first thing to use Unity Localization.
- **A locale set on Unity itself** while a change runs wins: `Superseded`, not told.
- **Play mode's end in the editor** cuts a change off: its task stays open, so no code after an `await` runs in a scene that is gone, and a service that outlives the Play can begin anew.
- A handler's exception is logged; the other handlers and the next change go on.
- **For today's callers:** no signature is removed. `InitializeAsync` returns `Task<LocaleChangeResult>`. The event and the save come later than `SetLocale` returns. `ILocalePersistence.Save(null)` means "no choice", from `FollowDeviceAsync` alone.

## Tests

`LocaleServiceTests` drives the service over a fake that holds each load. `UnityLocalizationTests` (PlayMode, 7) runs it over Unity Localization itself, with settings, locales, a slow preload and slow or missing tables made in memory; the harness has no Addressables content, so real built tables are not covered.

## Release

`package.json` 0.3.0, a `[0.3.0]` changelog entry, the package README and samples, the pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, the test counts in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commits and the tag.

## Rulings

- **No time limit on a load.** A load that never ends holds the changes after it. Local tables always end; a game whose tables come from a server knows its own limit. Cost if wrong: a language picker that does nothing until a restart.
- **`NotLoaded` at the start still raises the event.** Cost if wrong: a handler reads a missing table once, and Unity shows its "no translation" text.
- **The four changes, tests first:** red on stubs, 21 of 70 failed. Re-reading the code before the mutation runs then found three faults, each fixed after a failing test: an unknown code asked for during a change replaced it and left the language neither told nor saved; an exception in a later change left the language of the one it replaced; a locale set on Unity itself during the start was told as the start's.
- **The same language again after a failed start** (reported by the game's session on 2026-12-22, from its own review): reproduced in PlayMode as `NotLoaded` for ever, then fixed. Asking `GetTableAsync` again, as first proposed, is not enough: Unity keeps the failed load.
- **Final review** (one fresh reviewer, Fable at high effort, reading Unity Localization's and Addressables' source; it ran nothing). No critical finding. Each fix below came after a failing test, except the documentation ones.
  - *Important, fixed:* a change asked for before or during the start, which then failed, left `InitializeAsync` with that failure and nothing told: screens never written, and in one order the saved choice not applied.
  - *Minor, fixed:* after a retry the labels on screen kept their old words and the preload was not run again; the mark for a retry could outlive a change of locale; a saved choice that cannot be read threw inside Unity's own start, which then never ends in a normal boot; two locales of one code (Unity's pseudo-locale) were taken for the same one; the end of Play mode threw `TaskCanceledException` into every awaiting `async void`; a PlayMode test asserted less than its name said; the changelog, the README and the bootstrap sample on when `Current` changes and on what starts Unity Localization first.
  - *Kept:* `FollowDeviceAsync` clears the saved choice before it asks the selectors and restores it on failure. An `ILocalePersistence` that ignores a save while it holds no choice (game-puzzles' own does) loses the choice there. Cost if wrong: after a failed change the next start follows the device.
- **Final pass:** 40 single mutations over `LocaleService.cs` and 10 over `UnityLocaleSettings.cs`, run on clones of the package. Those that survived a round got a test, except two that change nothing: one was a condition that was not needed and is gone, the other waits on the initialization's first operation instead of asking again each frame, which ends the same in every case tested. The samples were compiled in a clone. Package counts: 88 localization EditMode tests and 7 PlayMode, 846 EditMode and 17 PlayMode in all, no compile warning. Real built Addressables tables, a device and WebGL were not run.
