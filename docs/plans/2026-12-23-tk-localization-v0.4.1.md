# com.tk.localization 0.4.1 Implementation Plan: a copy that was never shown changes with the language

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** a text copied with `Instantiate` and not shown yet never wakes in a font that has left memory, and no game has to call anything for it. Asked for by game-puzzles' session at the owner's word (2026-12-23), as a public call that puts the font on a whole copy; the owner chose the design below in its place.

## The defect

A list copies a row whose hidden texts (a tick, a lock, a "done" word) wear the font of the language in force. Unity calls nothing on a copy that is not active, so the package's list of texts does not have it. After a change of language the copy holds a font that is gone; as it is shown, TextMesh Pro logs a warning, and the text wears the right font in the same call. In a project without a TMP Settings asset TextMesh Pro throws there. 0.4.0 stated this as a limit, with the advice to call `Apply()` on the copy; the game does so in six places. `LocalizedTmpText` had the same gap and no call to close it.

## Approaches

1. **The package looks for the texts as the language changes (chosen).** `Object.FindObjectsByType` finds those that are not active too. Nothing for a game to call or to forget. It costs a search at each change.
2. **A public call for a copy's root** (the wish). It works only where a game remembers it, in every list and pool.
3. **A serialization callback, which Unity does call on a copy.** It also runs on loading threads and for prefabs themselves (0.4.0's ruling): too much machinery.

**The cost, measured** in a built player (macOS, Mono; `MEASURE=1 tk-verify/tools/fontcheck/run.sh`): 0.3 to 0.5 ms to find about 200 texts among 5,200 scripts, and under 0.2 ms to put another font on 200 hidden ones. No phone was measured; a change of language took 81 to 187 ms on the game's.

## Design

- `LocaleFonts.WearAll`, which every change, the start and `Dispose` go through before a font is let go, adds the `FontLocalizer`s and `LocalizedTmpText`s it finds in the loaded scenes to those in the list.
- **In Play mode alone.** In Edit mode the search would find the texts of whatever scene is open, and a tool or a test would leave a language's font on them, to be saved as a direct reference that keeps the font in memory in every language. There a text changes once its `Apply()` or `Map` was called, as in 0.4.0.
- **A component that is switched off and never was on is left alone**, as in 0.4.0: switching it off is how a scene says that the text keeps its font.
- `LocalizedTmpText` finds its `TMP_Text` as it needs it; a copy that was never enabled has not looked for it.
- **A copy that loses its map** (`Map = null`) wears that map's fallback font. It went back to the font it was made with, which for a copy is the font of the language it was copied in. The same holds for a text whose own font is gone.
- **The search call is another one from Unity 6000.5 on**, where the old one is obsolete. Both were compiled against the assemblies of 6000.0.62f1, 6000.3.25f1 and 6000.5.6f1.
- No signature changes.

## Tests

PlayMode, over Unity Localization and Addressables themselves: a row with a `FontLocalizer` on a UI text and on a 3D one and a `LocalizedTmpText`, copied while hidden in one language, wears the next language's font before it is shown (red first: it kept the font that was gone); a copy in another scene and one in `DontDestroyOnLoad`; a component that was never switched on, one that was switched off after it ran, one without a map; the end of the fonts, by hand and with their scene, which logs nothing. EditMode: a text nobody set up keeps its font; a copy that loses its map (red first), and a text made with a font of its own.

In a built player (`fontcheck/run.sh`), since TextMesh Pro does nothing as a text wakes in the harness, which has no TMP Settings: hidden copies of a UI text, a 3D text and a `LocalizedTmpText`, made in Japanese and opened in Korean.

## Release

`package.json` 0.4.1, a `[0.4.1]` changelog entry, the package README and the Font Setup sample's notes, the pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, the test counts in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the package's tests in both modes, the player check, and the owner's approval before the commits and the tag.

## Rulings

- **No public call beside the search.** `Apply()` stays for a text that needs its font before it is shown, and the game that asked for the call found that none of its six places needs more (its session read them, 2026-12-23). Cost if wrong: a loop in a game, as today.
- **A switched-off component on a copy, and an object with `HideFlags.DontSave`, stay out of the search's reach.** The README says so and what to do. Cost if wrong: TextMesh Pro looks for another font as such a text is shown.
- **`LocalizedTmpText.Wear` does not check for a missing `TMP_Text` any more.** Unity refuses to add the component to an object without one (tried in PlayMode), and does not let the text be removed before it. Cost if wrong: an exception in the log at each change, for that object alone.
- **Checked in a built player** (macOS, Mono): with 0.4.0 the three hidden copies logged three warnings of TextMesh Pro's as they were opened, with this version none, and each is drawn with the Korean font's material. In one run on a busy computer the Japanese font was still in memory 30 frames after a change to English and gone at the next change; in the runs after it (156 changes, most with four players at once) every old font was gone one frame after the change. How the fonts are let go was not touched.
- **Final review** (one fresh reviewer, Fable at high effort, reading TextMesh Pro's source and Unity's assemblies; it ran nothing). No critical finding and no defect in the search, one important, seven minor.
  - *Important, on what the tests prove:* in the harness TextMesh Pro does nothing as a text wakes, so a test there could not show that waking logs nothing. The player check does now, for all three kinds of text.
  - *Minor, in the runtime:* the search call is obsolete in Unity 6000.5; a copy that loses its map stayed in a language's font (fixed after failing tests); the missing `TMP_Text` (above).
  - *Minor, in the documents:* a test count, a cost that was measured on texts that did not change, the two cases out of the search's reach, and the changelog's wording.
  - A second look at the fixes found the text whose own font is gone (fixed after a failing test).
- **Final pass:** 14 single mutations over the changed lines, run on clones of the package. Two that nothing caught got a test each: a component switched off after it ran, and a text without a map. Package counts: 170 localization EditMode tests and 26 PlayMode, no compile warning. Only this package's tests were run, since nothing depends on it; 928 EditMode and 36 PlayMode in all follow from the counts of 0.4.0. A phone, IL2CPP and WebGL were not run for this version.
