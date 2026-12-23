# com.tk.analytics 0.2.1 Implementation Plan: a number reads the same on every phone

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** the texts this package writes hold numbers in one form, whatever language the phone is in. Passed on by game-puzzles' session at the owner's word (2026-12-23), seen on a Samsung SM-A276B in Turkish: `duration_seconds=65,2166676`.

## The defect

`AnalyticsParam.ToString()` and the console backend's `LogPurchase` and `LogAdRevenue` format doubles by the current culture. In Turkish, German or French a decimal comes out with a comma, so a log cannot be searched or read by a script the same way everywhere. Only texts are touched: the backends get typed values, and the Firebase sample hands them on as such.

## Fix

The three texts are written with `FormattableString.Invariant`. The package writes no other number and no date; its samples write none.

## Tests

EditMode, red first, with the current culture set to `tr-TR`: a double parameter's text, and the console backend's purchase and ad revenue lines.

## Release

`package.json` 0.2.1, a `[0.2.1]` changelog entry, the pins and versions in the package README, root `README.md`, `QUICKSTART.md` and `ROADMAP.md`, the EditMode count (958) in `QUICKSTART.md`, this plan in `docs/README.md`.

## Rulings

- **The number format itself stays** (a double's shortest text, such as `65.2166676`). Cost if wrong: a rounding that a reader of the log did not ask for.
- **Final review** (one fresh reviewer, Fable at high effort, by reading alone): nothing critical or important, and no other text in the package that follows the culture. 64 analytics EditMode tests pass, no compile warning. No mutation round and no device build: the change touches three log texts.
