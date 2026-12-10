# com.tk.toolbar 0.1.1 + com.tk.energy 0.1.1 Implementation Plan: no project save on Play exit; what moving the clock back does

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before every commit and before the tags. These patches have no separate spec: the plan is the design record.

**Goal:** the last two items of the code review of 2026-12-09, checked against `faa3615` and approved by the owner on 2026-12-10: the toolbar finding (a code fix with EditMode tests by reflection), and finding 19 for energy (docs only, decision D3: name the case and recommend the NTP clock).

## com.tk.toolbar 0.1.1

**The defect (toolbar finding, partly confirmed).** On every exit from Play mode the toolbar wrote `lastKnownTimeScale = default` into the `ToolbarSettings` asset, marked it dirty and called `AssetDatabase.SaveAssets()`. The value written is usually already stored, so the asset itself rarely changed; the real side effect is that `SaveAssets` is project-wide, so every unsaved asset in the project was written to disk on each Play exit. The per-developer churn in version control came from the slider, which wrote each drag into the shared asset and marked it dirty, so the next save committed it. The README documented only the timeScale reset.

**Fix (as revised after the final review):** the slider shows the real `Time.timeScale`, which the editor keeps across domain reloads (such as entering Play mode). The slider, the reset button and the play-mode reset set `Time.timeScale` and touch no asset; the play-mode reset no longer calls `SaveAssets`. The first version kept the value in `SessionState`, which showed the configured default rather than the real time scale in a new session and after an inspector change. An internal `SettingsLoader` seam (with `InternalsVisibleTo("TK.Toolbar.Editor.Tests")`) lets the tests supply their own settings. `ToolbarSettings.lastKnownTimeScale` stays (removing a public field would be a minor version), documented as no longer used.

**Tests:** the package's first, in a new `Tests/Editor` assembly (`TK.Toolbar.Editor.Tests`; the harness already lists the package as testable). They drive the private callbacks by reflection with in-memory settings (default 1.5, not the 1 the toolbar falls back to) supplied through the seam, and an unrelated `PhysicsMaterial` asset under `Assets/TKToolbarTestTemp`, deleted after each test; TearDown restores the seam and `Time.timeScale` and refreshes the toolbar:

| Test | Asserts |
| --- | --- |
| `MovingTheSlider_SetsTimeScale_AndLeavesTheSettingsAlone` | `Time.timeScale` follows; the settings stay clean and their field unchanged |
| `Reset_RestoresTheConfiguredDefault_AndLeavesTheSettingsAlone` | Time scale back to the configured 1.5; the settings clean |
| `EnteringPlayMode_KeepsTheSliderValue` | Only leaving Play mode resets (unchanged rule, now covered) |
| `LeavingPlayMode_RestoresTheConfiguredDefault_AndSavesNothing` | Time scale back to 1.5; the unrelated dirty asset is still dirty (no project-wide save); the settings clean and unchanged |

Manual checks in an open editor: a real Play exit, and the slider showing `Time.timeScale` when the toolbar is rebuilt (`MainToolbarSlider` exposes its value only through a private field).

## com.tk.energy 0.1.1

**Finding 19 (documented limit, with a gap in the docs).** `GrantUnlimited` stores an absolute end time and the window ends only when the clock reaches it, so setting the device clock back a year stretches a 15-minute window over a year of real time. The anchor clamp, which stops a lockout when the clock goes back, has the mirror effect: setting the clock back and then forward refills up to `Max`, as a forward roll does. The README's Cheat resistance section already said the service trusts its clock and pointed to the NTP `utcNow` seam, but it named neither case, and the window's gain, unlike a regeneration cheat's, has no limit.

**Fix (D3, docs only):** the Cheat resistance section names both cases and says the NTP clock closes them. No code or test change.

## Release

Toolbar: `package.json` 0.1.1, a `[0.1.1]` changelog entry, the package README (play-mode reset, tests). Energy: `package.json` 0.1.1, a `[0.1.1]` changelog entry, the README section and its install pin. Both: the install pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, the root README's list of packages with tests, the EditMode count in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commits and the two tags.

## Rulings

- **Task 1:** red on the current code (first version of the tests): the slider test failed on the dirty asset, and the others failed for want of the new code. The mutation passes below re-create each 0.1.0 write (the slider and the reset writing the asset, the play-mode reset saving the project) and each is caught. `EnteringPlayMode_KeepsTheSliderValue` guards the unchanged rule.
- **Task 1:** the tests create a temporary folder under `Assets` in whichever project runs them, and delete it in TearDown. A project-wide save can only be seen on a persistent asset. Cost if wrong: a leftover folder holding one `PhysicsMaterial` if a run is killed mid-test; it shadows nothing.
- **Task 2:** a first pass of 9 mutations over the `SessionState` version: none survived.
- **Final review** (one fresh reviewer, Fable at high effort, which also read the 6000.3.6f1 editor IL for `MainToolbar.Refresh` and `SessionState`): no Critical finding; the fix and the energy claims confirmed. Re-graded:
  - *Important, fixed:* the tests read the toolbar's settings through `FindAssets`, so in a project with its own `ToolbarSettings` they could read that one (two failures on correct code, or a 0.1.0 regression missed). They now supply in-memory settings through the internal seam.
  - *Minor, fixed:* the energy README still pinned 0.1.0; with no session value the slider showed the configured default instead of the real `Time.timeScale` (it now shows `Time.timeScale`, which also removed the session key); the tests left the open editor's toolbar stale (TearDown refreshes it); a default of 1 equal to the fallback hid a settings-ignoring mutation (now 1.5); "the NTP clock closes both" now says the provider must not fall back to the device clock; a changelog wording.
  - *Deferred minor:* the toolbar rebuild's use of `Time.timeScale` and its clamp is not unit-tested (Unity's slider keeps the value in a private field); it is a manual check.
- **Final pass:** 10 single mutations over `EditorToolbar.cs` (the slider writing the asset or not setting `Time.timeScale`; the reset writing the asset, not setting `Time.timeScale`, or ignoring the configured default; the loader ignoring the seam; the play-mode reset saving the project, not resetting, or resetting on any play-mode change; the reset button doing nothing). All compiled; none survived; each failed only the tests it should, and every test failed under at least one. The file was restored and its hash matched. Package counts: 4 toolbar tests (new), 741 EditMode, 10 PlayMode.
