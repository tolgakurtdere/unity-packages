# com.tk.remoteconfig 0.1.1 Implementation Plan: a config value reads the same on every phone

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** neither the text of a parameter nor the reading of a list depends on the phone's language. Asked for by the owner (2026-12-23) after com.tk.analytics 0.2.1, together with a look through the other packages for the same.

## The defects

- `ConfigParam<T>.ToString()` writes a decimal by the current culture: `0,25` in Turkish.
- `RemoteConfigParsing.ParseIntList` reads each number by the current culture. Under a culture with another minus sign a `-1` in the list is no number and is left out without a word. **No phone meets this today:** in the runtimes of Unity 6000.3.6f1 and 6000.5.6f1 all 209 specific cultures have the plain "-", and IL2CPP's table holds no other minus sign. It is fixed as a precaution.

## Fix

Both use the invariant culture. `ToString()` goes through `Convert.ToString(value, CultureInfo.InvariantCulture)`, which also gives an empty text for a missing string, as before.

## Tests

EditMode, red first: a double and a float parameter's text with the culture set to `tr-TR`; a list with a negative number under a culture whose minus sign is U+2212. The other types' texts are pinned beside them.

## The other packages

Read for texts, parses, comparisons and case changes that follow the culture:

| Package | Found |
| --- | --- |
| analytics | fixed in 0.2.1 |
| ads | two debug logs in the samples (`AdsDemo`, `FirebaseAdRevenueReporterExample`) write the revenue by the culture; the ad SDKs get the typed value. The retry delays in the logs are whole seconds. Kept for the next version, in ROADMAP |
| iap | `IapPurchaseButton`'s old price follows the phone's language: fair for a text the player reads, and left as it is. The store writes the price beside it by its own rules, so the two can differ in form (`$4.99` beside `USD 9,98`). The purchase record writes and reads whole numbers from zero up, which every culture writes alike |
| notification | iOS ids are whole numbers from zero up: alike in every culture |
| haptics | reads with the invariant culture already |
| core, audio, localization, energy, toolbar | nothing anyone could see (audio's key drawer compares a suffix by the culture, in the editor and with plain letters) |

Firebase's Unity SDK 12.10.1 reads a Remote Config number with the invariant culture (its `ConfigValue.DoubleValue` and `LongValue`), so the Firebase sample gives the right value.

## Release

`package.json` 0.1.1, a `[0.1.1]` changelog entry, the pins and versions in the package README, root `README.md`, `QUICKSTART.md` and `ROADMAP.md`, the EditMode count (961) in `QUICKSTART.md`, this plan in `docs/README.md`.

## Rulings

- **Final review** (one fresh reviewer, Fable at high effort, by reading alone, over the change and all packages' code): nothing critical or important, and no flaw of this kind that the table misses. Its minor notes corrected three sentences above. 43 remoteconfig EditMode tests pass, no compile warning. No mutation round and no device build for two one-line fixes.
