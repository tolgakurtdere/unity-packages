# com.tk.localization 0.3.1 Implementation Plan: an early SetLocale does not block the frame

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** no change of language asked of `LocaleService` makes Unity load its locales in a blocking call, `SetLocale(string)` first of all. Seen in the source by game-puzzles' session after its device run of 0.3.0 (2026-12-23); that game calls `SetLocaleAsync` alone and is not affected.

## The defect

`SetLocale(string)` answers whether the code is available, so it reads `Available` first. Asked for before Unity Localization has loaded its locales, that read (Unity Localization 1.5.12, `LocalesProvider.Locales`) calls `WaitForCompletion` on the load and blocks the frame. On WebGL, which has no such wait, it logs an error and answers with the list as it is, so a code that exists gets `false` and the change is lost.

`SetLocaleAsync` waits for the initialization first, which waits for the locales in the normal order of things. The review and the design found two cases where it does not help, and any change or the start reads the list too early:

- A locale set on `LocalizationSettings.SelectedLocale` before the locales are in. Unity then has its locale, and its initialization ends without the list.
- In the editor, a service that outlives a Play: `_localesKnown` was set after its first initialization and stayed true while the next Play loads the locales again.

`Available` and `Current` have the same trait by their nature: they answer at once. (`Current` is `LocalizationSettings.SelectedLocale`, a synchronous load of an operation that waits for the locales; on WebGL Addressables throws there.)

## Design

- **`SetLocale(string)` reads the list only once it is in.** While it loads, the change is asked for and the answer is `true`; if the code turns out not to be available, it is logged and nothing changes. A null or empty code is `false` at any time.
- **Whether the list is in is asked of Unity** (`ILocaleSettings.LocalesKnown`): the preload operation of its locales provider, the very thing the blocking read waits for. A provider with nothing to preload is always ready, and so is Edit mode, where Unity's list does not wait. It replaces the service's own `_localesKnown`.
- **The service's wait for the initialization waits for the list too**, in the same loop. In the normal order it is in by then, so no frame is added.
- **`Available`, `Current`, `CurrentCulture` and `IsRtl` keep reading at once**, and their summaries and the README say to read them after `InitializeAsync`.
- No signature changes.

## Tests

`LocaleServiceTests`: the fake throws where the locales are read before they are in. `UnityLocalizationTests` (PlayMode): Unity's own `LocalesProvider` over locales that Addressables loads through a provider that takes frames and records a blocking wait. Each was red first and the PlayMode ones showed the blocking call itself, except the one for a provider with nothing to load, which was right all along and was added when a mutation survived.

## Release

`package.json` 0.3.1, a `[0.3.1]` changelog entry, the package README, the pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, the test counts in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commits and the tag.

## Rulings

- **`true` for a code nobody can check yet.** The other answers are worse: `false` says the change was refused when it was not, and waiting is the defect. Cost if wrong: a game that relies on `false` for an unknown code in its first frames gets a log line instead.
- **An unknown code asked for while the locales load can still replace a change that waits** behind a running one, as with `SetLocaleAsync` since 0.3.0: nobody can tell yet that it is no change. It takes three calls before the locales are in, the last with a code the game does not have. Cost if wrong: the language of the one before is not chosen, and the unknown code is in the log.
- **Final review** (one fresh reviewer, Fable at high effort, reading Unity Localization's and Addressables' source; it ran nothing). No critical or important finding, six minor ones, all fixed, the two in the runtime after a failing test:
  - the locale set on Unity before its locales are in (above);
  - in Edit mode, asking for the load emptied a list filled in memory and filled it again;
  - the changelog said `SetLocaleAsync` was not affected at all; a summary said that any code answers `true`, though an empty one does not;
  - one test had no unknown code in it, though its name said so; the PlayMode helper could complete a load after a failed test had ended.
- **Final pass:** 14 single mutations over the changed lines (8 in `LocaleService.cs`, 6 in `UnityLocaleSettings.cs`), none survived. Package counts: 95 localization EditMode tests and 10 PlayMode, 853 EditMode and 20 PlayMode in all, no compile warning. A device and WebGL were not run for this version.
