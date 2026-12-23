# com.tk.localization 0.4.0 Implementation Plan: a language's fonts come and go with the language

> **For agentic workers:** run this plan inline (superpowers:executing-plans), tests first. The owner's approval comes before the commits and before the tag. The design is [`specs/2026-12-23-tk-localization-fonts-design.md`](../specs/2026-12-23-tk-localization-fonts-design.md).

**Goal:** the design's fonts by Addressables, for game-puzzles' 1.0. The owner approved the design on 2026-12-23. The game's session then checked it against its screens and asked for six changes, all taken into the design: fonts found by key and not by the map's object, the material of a copied text, a preview that lasts, fallback fonts at a start without its tables, the statics, and dead texts leaving the list.

## Tasks

1. **The maps and the loads.** `LocaleFontMap`, `LocaleFontInfo`, `ILocaleFontLoader`, the Addressables loader, `LocaleFonts`: one owner that counts what is held by key and knows what is in force.
2. **The service.** `LocaleService` takes the fonts before it switches, beside the tables at a start, and lets the old ones go after `OnLocaleChanged`. `ILocaleSettings` says when Unity has chosen its locale and what the project's locale is.
3. **The texts.** `FontLocalizer` and `LocalizedTmpText` wear what is in force; every text that ever wore a map's font changes with the language.
4. **The bundle check** in the Editor: a menu command and a warning at a player build.
5. **A check by hand** with built bundles on a clone of the harness.
6. **Release:** `package.json` 0.4.0 with `com.unity.addressables` 2.8.1, changelog, README, the Font Setup and Integration samples, pins, versions, test counts, `docs/README.md`.

## Rulings

- **The old maps' form is dropped, not kept beside the new one.** No project had one (searched on 2026-12-23). Cost if wrong: such a project makes its maps anew.
- **No time limit on a font's load,** as for tables. Unlike a table's, one that never ends does not hold the next choice. Cost if wrong: a language that never comes in, until another is chosen or the game restarts.
- **A copy of a text that was never enabled stays unknown to the package.** Unity could tell of it by a serialization callback, which also runs on loading threads and for prefabs themselves; too much machinery for a text that wakes in the right font anyway (seen in the built player). Cost if wrong: one warning of TextMesh Pro's.
- **The bundle check warns and never stops a build:** the game works, and holds more in memory than it has to.
- **Checked in a built player** (macOS, Mono, on a clone of the harness; `tk-verify/tools/fontcheck`): Japanese and Korean fonts with atlases of 2048 by 2048 in bundles of their own, the maps given by a scene of the build, the texts in an Addressables prefab. The prefab's map was another object than the scene's and its texts wore the right font; after each change the old font and its atlas were gone from memory.
- **Final review** (one fresh reviewer, Fable at high effort, reading Unity Localization's, Addressables' and TextMesh Pro's source; it ran nothing). No critical finding, one important, 24 minor.
  - *Important, fixed after a failing test:* the statics outlived a Play into Edit mode, so a tool or a test there put the last Play's language on a text.
  - *Minor, in the runtime, each fixed after a failing test:* a locale set on Unity itself while the tables load let fonts go that a text wore; a game's own loader that cancels a load ended the service's queue; a second service without fonts took the texts from the first; a text that loses its map kept a font that leaves; the start could block the frame where a locale was set on Unity before its locales were in and a map looked through its fallbacks (that test was not seen to fail; its mutation is caught).
  - *Minor, in the bundle check, after a failing test:* a font beside other assets, such as screens in the default group, was not reported.
  - *Minor, in the documents:* the step from Addressables 1 to 2, the signs `…` and `_` in every font, what a preview does to a prefab that is saved, whose the `Dispose` is, and claims that were too wide.
  - *Kept as stated limits:* the copy above; a component removed without its text; direct references to a language's font, which the check does not look for.
- **Final pass:** 98 single mutations over the changed code, run on clones of the package. Those that survived a round got a test, or showed code that was not needed and is gone. Three are left that change nothing a test could see: a disposed instance that stays referenced, a list of released fonts that is released twice, and a start that takes the same fonts a second time. Package counts: 166 localization EditMode tests and 19 PlayMode, 924 EditMode and 29 PlayMode in all, no compile warning. The samples were compiled in a clone. A phone, IL2CPP and WebGL were not run for this version.
