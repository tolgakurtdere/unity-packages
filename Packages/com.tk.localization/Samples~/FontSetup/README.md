# Font Setup

A walkthrough for a language that needs a font of its own (Japanese, Arabic, …): the font loads with the language
and leaves memory with it. There is no script to import here: it is assets, and components you drop on TMP objects.

## 1. Prepare the fonts

Make a **TMP Font Asset** for each script, with its letters in the atlas: `Window → TextMeshPro → Font Asset
Creator`. One font can serve several languages (one Latin font for `en`, `fr`, `de` and `tr`). Put `…` (U+2026) and
`_` (U+005F) in every font: TextMesh Pro looks for both in each font it puts on, and where one is missing it keeps the
one of the font before, which may have left memory.

For Thai, turn on **Get Font Features** and add `ํ` (U+0E4D) to the letters. Not every font has the positions of its
marks: the package README, under **Marks**, says how to see it.

The font most of your languages share is the **fallback font**. Make your texts with it. It is in the build and in
memory all the time, so it is not an Addressables asset.

## 2. Put the other fonts in Addressables

`Window → Asset Management → Addressables → Groups`: make a group for the languages' fonts, add each font (and its
material preset, if it has one), and set the group's **Bundle Mode** to **Pack Separately**. A font leaves memory
only as its bundle does, so it must not share one with another language's fonts, nor with your screens. Name these
fonts nowhere else: a direct reference in a scene or a prefab keeps them in the build and in memory.

`Tools → TK → Localization → Check Font Bundles` tells you where a language's fonts share a bundle.

## 3. Create a `LocaleFontMap` for each text style

`Assets → Create → TK/Localization/Locale Font Map`:

- **Fallback Font** — the shared font. Mandatory. **Fallback Material** — only if the style has one of its own.
- **Entries** — one for each language that needs another font: its **Locale Code**, the **Font**, and optionally a
  **Material**. **Positions Marks** is for a language that stacks marks on a letter, such as Thai.

For English, Turkish, Arabic and Japanese, with a bold for titles and a medium for the rest:

| Map | Fallback Font | Entries |
| --- | --- | --- |
| `Title` | `Latin Bold` | `ar` → `Arabic Bold`, `ja` → `Japanese Bold` |
| `Body` | `Latin Medium` | `ar` → `Arabic Medium`, `ja` → `Japanese Medium` |

English and Turkish have no entry: they wear the fallback fonts, and nothing is loaded for them.

## 4. Give the maps to the service

```csharp
[SerializeField] private LocaleFontMap[] _fontMaps; // Title, Body

var service = new LocaleService(persistence, new LocaleFonts(_fontMaps), "UI");
var result = await service.InitializeAsync();
```

A language now comes in with its fonts or not at all: `SetLocaleAsync` answers `FontsNotLoaded` where one did not
load, and the language stays as it was.

## 5. Attach the components

On each `TMP_Text`:

- **`LocalizedTmpText`** (`Add Component → TK Localization → Localized TMP Text`) — assign a **Localized String**
  and the text's **map**. It writes the words, shaped for RTL, and puts on the font in the same call.
- **`FontLocalizer`** (`Add Component → TK Localization → Font Localizer`) — where the words come from code: it puts
  on the font alone. Write the words with its `SetText(string)`, so that RTL text is shaped and laid out
  right-to-left and digits stay left-to-right, and write them again on the service's `OnLocaleChanged`: the font is
  on by then.

## Notes

- A locale without an entry takes that of the first of its own fallbacks with one (the Locale asset's Fallback).
- A text that is off changes with the others, also one that was never shown. One made later gets its font as it is
  enabled. To have the font before that, to measure the text while you set it up, call `Apply()`.
- See the **Integration Examples** sample for the `LocaleService` bootstrap and a language picker.
