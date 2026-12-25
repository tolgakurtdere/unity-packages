# com.tk.localization 0.5.0 Implementation Plan: a language's marks go where its font says

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** Thai reads right in a localized text. A tone mark stands above the vowel mark, not on it, and nothing changes in any other language. Asked for by the owner (2026-12-25), who approved the design below, the words with `ำ` included.

## The defect

TextMesh Pro places a mark by the font's own positions only where the text's `fontFeatures` has `mark` (a mark on its letter) and `mkmk` (a mark on a mark). By default a text has `kern` alone, and the package never touched the list. So in เชื่อมต่อ, เริ่ม and ที่นี่ the tone mark was drawn over the vowel: 4 of 4 such pairs, with Kanit Medium, Mali ExtraLight and Tahoma alike.

**Measured in the editor** (6000.3.6f1), on fonts made as TextMesh Pro makes them:

| | mark + mkmk on |
| --- | --- |
| Kanit Medium, Mali ExtraLight | 0 of 4 pairs overlap |
| The same with "Get Font Features" off | no records in the font asset, 4 of 4 overlap |
| Mali filled with it on, then made static | the records stay, 0 of 4 |
| Tahoma | 4 of 4: its records place no tone mark on a vowel |

By the font files, Google Sans has the records too, and Arial Unicode has not.

**A tone mark before `ำ`** (น้ำ, ซ้ำ, ต่ำ) stays wrong with both features on. `ำ` (U+0E33) is one character, a circle and an `า`, and TextMesh Pro does not take it apart as a text engine does. Written as circle, tone, `า` (U+0E4D, tone, U+0E32) it is right with both features on, and as wrong as before without them.

**Height.** A raised mark needs room. One line of the sample words is 13 to 19 % higher in Kanit Medium and 21 to 32 % in Mali ExtraLight; auto-size in a box of one line draws it 11 to 16 % and 17 to 24 % smaller.

## Design

- **`LocaleFontInfo.PositionsMarks`**, off by default: set in the entry of a language that needs it. The map's fallback font has no such setting, so such a language needs an entry.
- **`TmpFontApplier.Apply(text, font, material, positionsMarks)`** puts it on with the font and takes it off with the next one: another language's, the fallback font, a held one. `mark` and `mkmk` alone come and go. The list is replaced, not changed, since texts may share one.
- **A text saved before there were font features** has a lone 0, which TextMesh Pro turns into its kerning as it wakes, only where the 0 is alone. It becomes `kern` as the marks go on. Where they do not, the list is not touched.
- **A text's own marks stay.** The package remembers, by text (a `ConditionalWeakTable`), which of the two it turned on, and turns off those alone. So a text with `mark` or `mkmk` on by hand or from TMP Settings has them in every language, as in 0.4.1. A copy made in a font whose entry positions marks has them from the language.
- **`ThaiSaraAm`**, a `textPreprocessor` set and taken off with the setting: it has "tone, `ำ`" drawn as "circle, tone, `า`". `text.text` stays, and it does not matter who wrote the words, save for the calls of TextMesh Pro's that go past a preprocessor (the README names them). It does nothing where the font asset has no U+0E4D or U+0E32.
- **`TmpFontApplier.Copy(source, target)`** for a text that shows a localized text's words with no component of its own. `Instantiate` copies the features by itself, and the copy's component sets the rest.
- **`HoldFont(font, material, positionsMarks)`**, off by default.

## Approaches not taken

- **Every text always has both features on.** It would change the layout of every language with marks, and the height of its lines, at an update.
- **The words changed as they are written** (`TmpRtl.SetText`), as for RTL. The font in force is not known there (the words come before it), and `text.text` would not be what the game wrote.

## Tests

EditMode, red first: on with the language and off with the next, other features and a shared list untouched; an old text's kerning; a text's own marks; copies, also one that is first set up as the language leaves; a held font, a lost map, `Copy`; the parts of `ำ`, a font without them, a game's own preprocessor, an input field. By the owner's rule on tests (looks are temporary) they are deleted before the commit, so the package's counts stay.

On real fonts, in the editor, not kept: the four sample words before and after as pictures, `fontFeatures` in another language and after the return from Thai.

## Release

`package.json` 0.5.0, a `[0.5.0]` changelog entry, the package README and the Font Setup sample, the pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, this plan in `docs/README.md`. Then an independent review, the package's tests in both modes, and the owner's approval before the commits and the tag.

## Rulings

- **An old text whose kerning was off gets it on as Thai comes in, if it never woke before.** TextMesh Pro does not tell the old setting, and it was on by default. Cost if wrong: such a text is kerned until its scene is left.
- **Only a tone mark right before `ำ` is taken apart.** Without one, as in ทำ, the character is drawn right as it is. Cost if wrong: a circle a little off its best place on a tall letter.
- **An input field's own text is left as it is**, since the field finds the caret's place in the string by the characters that are drawn. Its placeholder is not. Cost if wrong: น้ำ as before while it is typed.
- **No warning for a font asset without mark positions.** The README says how to see it in the inspector. A count of records would not find a font like Tahoma, which has records but not these. Cost if wrong: a setting that does nothing, seen at the first look at the screen.
- **A tag's value is not spared:** a link named with such a word gets another name as it is drawn. The README says so. Cost if wrong: a link in Thai that its game does not find.
- **Marks put on a text from code before it first wakes** are lost as TextMesh Pro sets its defaults. The components put them on again as they are enabled; after a direct `Apply` or `Copy` nobody does, and the README says so.
- **Where TMP Settings turns both marks on by default**, a text made from code, set up in Thai before it wakes, loses them as Thai leaves. Cost if wrong: that text's marks, in a project that needed no setting.
- **Final review** (one fresh reviewer, Fable at high effort, reading TextMesh Pro's source in six Unity versions; it ran nothing). No critical finding, one important, six minor.
  - *Important:* `Apply` turned off marks it had not turned on, so a game that never uses the setting could lose those of TMP Settings. Now it turns off only its own (fixed after failing tests).
  - *Minor, in the runtime:* a text with nothing changed but the preprocessor was not drawn again; a hidden copy kept its marks where the fonts were disposed, and with them it was not known as a copy (after a failing test); the words were taken apart anew at every frame of a fade.
  - *Minor, in the documents:* tags, a text that never woke, and what the font asset must have.
- **Final pass:** all 191 EditMode tests with the temporary ones, then 170 without them, and 26 PlayMode, no compile warning. Only this package's tests were run, since nothing depends on it. In the editor, on fonts made from Kanit Medium: 4 of 4 pairs overlapped with the setting off and none with it on, on a 3D text and a UI text; น้ำ was drawn in its parts with `text.text` unchanged; Japanese and the return to English had `kern` alone and the same mesh as before Thai. In a built player (macOS, Mono; `fontcheck/run.sh`) fonts still came and went with English, Japanese and Korean, and nothing was logged; it has no Thai. A phone and IL2CPP were not run.
