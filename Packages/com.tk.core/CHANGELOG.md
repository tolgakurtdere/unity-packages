# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.11.0] - 2026-12-10

Fixes from the code review of 2026-12-09 (findings 1 to 6). Minor version: a silenced release
build now logs errors and exceptions, and a looping game now resumes where its loop is. Plan:
`docs/plans/2026-12-10-tk-core-v0.11.md`.

### Fixed

- **A popup appears at `Time.timeScale = 0`.** `DefaultPopupTransition` advanced on scaled time,
  so a pause screen's popup stayed invisible and its show never completed. It runs on unscaled
  time now, like the transition curtain.
- **A show during a hide leaves the popup shown.** A popup shown again while its hide animation
  ran was deactivated when that animation ended, with `IsShown` still true, so every later show
  was a no-op. A show or hide overtaken by a later one now stops where it is, and clicks stay
  blocked until the later one ends.
- **The popup queue moves on when a queued popup has closed, by `ClosePopup` or by its own
  `SetActivationStateAsync(false)`.** Only `ClosePopup` advanced it, so a queued popup hidden
  directly stalled every popup behind it. The queue now moves on from the popup's own hide, once
  it has fully closed, so the next popup never enters while the last one is still closing, and a
  popup queued twice (a double tap) shows again for its second turn. A popup destroyed while
  queued still waits for the next enqueue, as before.
- **A silenced release build keeps errors and exceptions.** `LogPolicy` set
  `Debug.unityLogger.logEnabled = false`, so exceptions the package catches and reports (for
  example in `NavigationGate`) left no trace, for crash reporters either. It now sets
  `filterLogType = LogType.Error`: logs, warnings and asserts are dropped, errors and exceptions go
  through. The deprecated `AppBootstrapper.disableLogsInReleaseBuilds` fallback does the same. A
  runtime toggle that restored logs with `logEnabled = true` now needs `filterLogType = LogType.Log`.
- **A looping game resumes where its loop is.** With the default wrap policy only the frontier was
  saved, so after the last level every launch started at the last level again. Once an advance has
  wrapped to a lower index, `LevelProgressService` also saves the current index and resumes there.
  The clamp policy, and any game before its first wrap, resume at the frontier as before. A loop
  position left without its frontier, or past it (a progress reset by deleting the key), is ignored.
- **The DOTween and PrimeTween popup transition samples run on unscaled time** too.
- The README's install pin pointed at 0.8.0.

### Added

- `LevelProgressService.ResetProgress()`: starts the progression over, clearing the frontier and
  the loop position.
- `UIBase.OnUIHidden()` (protected virtual): called once a hide has finished. `PopupBase` uses it
  to move the popup queue on.
- `StartupSettings.ApplyLogPolicy(ILogger, LogPolicy, bool isTestBuild, bool isPlayerBuild)`, the
  log step of `Apply`, public so a test can drive it with a logger of its own.
- A PlayMode test assembly, `TK.Core.PlayModeTests`, for the popup transition on real frames.

### Changed

- `ISaveSystem.DeleteAll` and `PlayerPrefsJsonSaveSystem.DeleteAll` document what the PlayerPrefs
  implementation does: it deletes every PlayerPrefs key, other plugins' and SDKs' included.

## [0.10.0] - 2026-11-07

A pool for views that a screen rebuilds as a set. PuzzleHub (game-puzzles) keeps its boards' cells
this way, with nothing in the pool that belongs to the game, so it moves here.
Design: `docs/specs/2026-11-07-tk-core-v0.10-design.md`.

### Added

- **`ViewPool<T>`** (`TK.Core.Utilities`) — `Take` hands out the views it holds in the order they
  were made and makes one only when they run out; `ReturnAll` hides them all and starts again from
  the first. A `created` callback runs once in a view's life, so a subscription is never doubled.
  `All` lists every view made, and `Clear` destroys them all at teardown. It sits beside
  `ObjectPool<T>`, which hands instances out one at a time in no set order.

## [0.9.0] - 2026-11-06

A component that any game on a notched screen needs and the package did not have. PuzzleHub
(game-puzzles) wrote its own, with nothing in it that belongs to the game, so it moves here.
Design: `docs/specs/2026-11-06-tk-core-v0.9-design.md`.

### Added

- **`SafeAreaFitter`** (`TK.Core.UI`) — keeps a stretched rect on the screen's safe area, clear of
  a notch and a home bar, with the background left outside it. `top`, `bottom`, `left` and `right`
  choose the edges that follow the area (a closed edge stays at the edge of the screen), and
  `padding` adds space on those edges, as offsets rather than in the anchors. It writes only when
  the area (compared at a tolerance of 0.0005) or a setting changes, so an anchor moved by hand
  stays put. A read of no size, NaN or infinity counts as the full screen, so no anchor is ever
  NaN. `ReadFrom` swaps the read for a test or a fake notch; null gives the screen's back.

## [0.8.0] - 2026-11-05

What PuzzleHub (game-puzzles), a level-based consumer of the package, needs before it adopts
it: the layout twin of `LoadPopupAsync`, and three defects its audit found in the UI and save
code it shares with this package. Approved design: `docs/specs/2026-11-03-tk-core-v0.8-design.md`.

### Added

- **`UIManager.LoadLayoutAsync<T>(reference)` and `LoadLayoutAsync<T>(key)`** — load a layout
  (cached) without showing it, so a screen is loaded, initialized, then shown with `ShowLayout`,
  never set up during its own show animation. The layout twin of `LoadPopupAsync`.
- **`UIManager.InstantiateUIAsync` / `ReleaseUIInstance`** (protected virtual) — the layout and
  popup loads' Addressables calls as a seam: EditMode tests complete loads by hand, and a game
  with another asset pipeline can override them. The transition curtain keeps its own path.

### Fixed

- **The busy overlay survives layout changes.** `ShowLayout` and `CloseActivePopupsAsync` closed
  every popup on the back stack, `TaskOverlayPopup` included, while its `ShowTask` holders still
  thought it was up, so a scene load behind a layout change ran unguarded. The overlay is now its
  holders' alone to hide, and while it is up it stays on top of the back stack: a layout or popup
  shown meanwhile goes just below it, so a back press stays swallowed until the work ends.
- **One load per reference.** A request for a UI whose load was still in flight instantiated a
  second copy, the first never released (two quick back presses, two pause popups). It now waits
  for that load and gets its instance, or its exception; a load that ends, either way, leaves
  nothing pending. In Queue mode the one instance is still queued twice, as a cached one always
  was, so it shows again after its first close: a back path wants `Immediate`.
- **A failed UI load ends in an error and null, not a `NullReferenceException`.** Addressables
  reports a failed instantiation as a null result, not as an exception. The manager now logs an
  error, the request and every request waiting for it get null (`ShowTask` returns `Guid.Empty`,
  as documented), and the next request tries again.
- **An unreadable save is kept and reported.** `PlayerPrefsJsonSaveSystem.Load` returned the
  default with a warning when a save failed to parse, and the caller's next save erased the text
  for good. It now copies the text to `<key>.corrupt` (`PlayerPrefsJsonSaveSystem.CorruptSuffix`;
  the latest unreadable text) and logs an error, then returns the default. If the copy fails
  (PlayerPrefs is capped on some platforms, 1 MB on WebGL), the error says so.

### Behaviour changes

- `IsFocused` is false for every UI below a shown busy overlay.
- An Optional popup is discarded while the busy overlay is up, a layout change in between or not
  (before, a layout change knocked the overlay off the stack, so an Optional popup shown after it
  appeared).
- A request for another component type than the one an in-flight load of the same reference is
  for gets `InvalidCastException`, as a request against the cached instance always did. If the
  first request's type is the one the prefab lacks, that request releases the instance and the
  waiting one gets null.
- A failed parse logs an error, not a warning: a Unity test that loads a corrupt save on purpose
  needs `LogAssert.Expect(LogType.Error, …)`.
- A `ShowTask` hold that is never released now blocks input for good: a layout change used to
  close the overlay, which hid such a leak. Release every hold in a `finally`.
- An Optional popup discarded while another request shares its in-flight load releases the
  instance that request is about to use, as it always did for a cached instance: do not mix
  Optional with other modes on one reference.

## [0.7.0] - 2026-07-24

Pre-covered boot: the game-shikaku 0.6.0 acceptance observed the "boot breath" — with the boot
menu show wrapped in `RunUnderCurtainAsync`, the player watches open → cover → open at app
start. Approved design: `docs/specs/2026-07-24-tk-core-v0.7-pre-covered-boot-design.md`. The
design rests on a boot-sequencing fact: the game flow's `OnBootAsync` starts while the splash
scene is still loaded, so a curtain covered instantly inside that window is revealed
already-opaque — the player sees one animated reveal and never a closing animation, and
half-built MainScene frames cannot leak.

### Added

- **`UIManager.CoverCurtainInstantlyAsync()`** — covers WITHOUT animation and takes one
  ref-counted hold; release with `HideCurtainAsync`. On the no-catalog fallback path it
  completes synchronously in the same frame (the boot guarantee); a catalog prefab loads
  first (typically 1–2 frames, inside the splash window — documented residual). The open side
  is always animated: there is deliberately no instant-open door (a game that wants every
  open instant sets `HideDuration = 0` on its prefab; per-call instant open would be an
  additive method later, the seam member already ships).
- **Seam pair `ShowInstantly()` / `HideInstantly()`** on `ITransitionCurtainView` /
  `TransitionCurtainView` (both abstract), implemented by `FadeCurtainView` as synchronous
  snaps. Both members land in ONE seam break while the seam has no external implementers;
  `HideInstantly`'s first consumer is the controller's failure recovery (`TryForceOpen`),
  which now snaps open deterministically instead of fire-and-forgetting an animated hide at a
  possibly-broken view.
- **`TransitionCurtainController.CoverInstantlyAsync()`** — rides the existing hold/waiter
  machinery; a one-shot instant flag is consumed per cover pass (an instant request during an
  in-flight animated cover joins it; among coalesced demands, any instant wish makes that
  cover instant; the flag cannot leak into a later cover).

### Breaking (seam only)

- Custom `TransitionCurtainView` subclasses and raw `ITransitionCurtainView` implementers must
  add the two instant members (each is typically 1–2 lines). Consumers of the shipped views
  are unaffected. Same seam-break-in-a-minor precedent as com.tk.notification 0.2.0.

### Notes

- Boot wiring is game-side composition (the App→UI boundary stands): cover at the top of
  `OnBootAsync`, release in `finally` — the menu-show `RunUnderCurtainAsync` in between runs
  unchanged. See the README's boot subsection for the exact snippet.

## [0.6.0] - 2026-07-23

The transition curtain — a visual mask for scene/state swaps. Driven by game-shikaku's level
start/restart and menu return, which run `SceneLoader` unload/load with no cover: the screen
hard-cuts in one frame. The logical gating already existed (`NavigationGate`); this is its visual
layer. Approved design: `docs/specs/2026-07-23-tk-core-v0.6-transition-curtain-design.md`.
ROADMAP candidate "com.tk.transitions" shipped here instead of as a standalone package.

### Added

- **`UIManager.RunUnderCurtainAsync(work, minCoverSeconds = 0f)`** — closes the curtain, runs the
  work, reopens in `finally`. Fully covered before the work starts (no swap frame leaks); ALWAYS
  reopens even when the work throws (the exception still propagates), so a failed transition can
  never soft-lock a black screen. `minCoverSeconds` (unscaled) keeps the curtain closed at least
  that long when the work finishes early; an exception skips the remaining hold.
  `ShowCurtainAsync`/`HideCurtainAsync` expose manual ref-counted control.
- **`"TransitionCurtain"` catalog key + silent code fallback** — a catalog prefab supplies the
  visual (logo, pattern — anything); with no entry, a plain black fade curtain is generated in
  code. Unlike `"TaskOverlay"`, no warning: the fallback is a legitimate default. The catalog
  prefab IS the config surface — duration/color live on the prefab, no settings asset.
- **`TransitionCurtainView` seam + `FadeCurtainView` default** — custom visual with a plain fade
  needs no code (stock `FadeCurtainView` on your own prefab; the CanvasGroup fade covers the whole
  hierarchy); subclass only for custom animation behavior. `FadeCurtainView` fades over UNSCALED
  time (a `timeScale = 0` pause must not freeze the curtain) and jumps synchronously at zero
  duration.
- **`TransitionCurtainController`** — the plain-class orchestrator behind the UIManager API
  (ref-count, exception safety, min-cover), reusable by compositions that bypass UIManager.
- Curtain sits BELOW the TaskOverlay (first sibling in its container), so the delayed busy spinner
  still appears above the curtain when covered work runs long. Back input is suppressed while
  covered via the existing suppression stack; the visual blocks raycasts.

### Notes

- TaskOverlay, SceneLoader, NavigationGate, TK.Core.App: unchanged. Wiring the curtain into flow
  verbs is game-side composition (wrap `StartLevelAsync`/`ShowMenuAsync` bodies in
  `RunUnderCurtainAsync`).
- The animated path is play-mode-only; EditMode covers the controller state machine, the
  zero-duration fade, and the fallback factory. Consumer play-mode verification: game-shikaku.
- Destroyed curtain views (scene reloads) are detected and lazily re-resolved instead of being
  called into.

## [0.5.0] - 2026-07-23

Startup platform policy moves into the package. Driven by a measured ceiling in game-shikaku's first Android build: a flat 30 FPS across 155 s of play on a 120 Hz panel, because Unity leaves `Application.targetFrameRate` at the mobile default of 30 and `QualitySettings.vSyncCount` is ignored on Android, so no quality level ever raised it. Approved design: `docs/specs/2026-07-22-tk-core-v0.5-startup-settings-design.md`. Device-verified in game-shikaku on a 120 Hz Android device with the game's own bootstrap removed: **16.66 ms mean frame time (60.0 FPS)**, 91 of 126 frames landing on exactly two vsyncs, and `KEEP_SCREEN_ON` present on the player window — so the `BeforeSplashScreen` hook runs in a player and survives IL2CPP managed stripping at **Low**, which the Editor cannot demonstrate. The `TK_TEST_BUILD` path was proven separately on a non-development build (Unity reporting `Build type 'Release'`) whose logs appear in logcat.

### Added

- **`StartupSettings`** — **Assets → Create → TK → Startup Settings**, loaded from `Resources/TKStartupSettings` and applied at `RuntimeInitializeOnLoadMethod(BeforeSplashScreen)`. That timing is the point: `AppBootstrapper.Start()` runs after the engine splash is already up, so a rate set there leaves the splash and the first frames at the platform default. It covers:
  - **Frame rate** — `PlatformDefault` / `Fixed` / `MatchRefreshRate` / `HalfRefreshRate`, held per `mobile` and `standalone` profile. `MatchRefreshRate` and `HalfRefreshRate` exist for panels a fixed rate does not divide into: 60 lands on a whole refresh at 120 Hz and 60 Hz but beats against 90 Hz.
  - **`Screen.sleepTimeout`** — `LeaveDefault` / `NeverSleep` / `SystemSetting`, for games the player reads without touching the screen.
  - **Log suppression** — `LeaveDefault` / `DisableInReleaseBuilds` / `DisableInAllPlayerBuilds`. `DisableInReleaseBuilds` keeps **test build** logs, where a test build is a Unity Development Build *or* any build compiled with the **`TK_TEST_BUILD`** scripting define — pipelines that ship test builds without ticking Development Build just add that symbol. It is a define rather than an asset field because scripting defines resolve at compile time; `StartupSettings.IsTestBuild` exposes the resolved answer.
  - **`sleepTimeout` defaults to `NeverSleep`** — the common case for anything the player reads without touching the screen. Set it to `LeaveDefault` to leave the OS idle timer alone.
  - **No asset ⇒ nothing is written.** The documented way to keep every platform default; existing projects are unaffected until they opt in. In the Editor and in development builds the package logs once when no asset is found — opting out is legitimate, but a misnamed or misplaced asset would otherwise be indistinguishable from it, and a silent no-op is the failure mode nobody notices.
- The profile is chosen by the **active build-target defines** (`UNITY_ANDROID` / `UNITY_IOS`), not `Application.isMobilePlatform` — so with a mobile target selected the Editor exercises the same profile the device will get, and a PlayMode assertion on the applied rate holds.
- Decision logic is exposed as pure statics (`ResolveTargetFrameRate`, `ResolveSleepTimeout`, `ShouldDisableLogs`), so the whole matrix is unit-tested without a device and without mutating global engine state (+16 EditMode tests).

### Changed

- **`AppBootstrapper.disableLogsInReleaseBuilds` is deprecated** — it now applies only when no `StartupSettings` asset exists. It is deliberately *not* removed: deleting it would have switched release logging back on for any project that upgrades without creating the asset. Move the intent to the asset's `logs`. Note what the old field actually did: guarded by `#if !UNITY_EDITOR`, it silenced **development** builds too, despite the name — which is how device-only failures stayed invisible even in a test build. `DisableInReleaseBuilds` keys on `Debug.isDebugBuild` and leaves them alone.

## [0.4.0] - 2026-07-07

Magic Sort-style selected-tab animation, promoted as a first-class presenter. Additive; play-mode verified in game-shikaku (bar reflow incl. edge tabs, label fade, sprite swap, rapid-retarget, per-tab icons — zero presenter warnings) before tagging. Approved design: `docs/specs/2026-07-07-tk-core-animated-tab-presenter-design.md`.

### Added

- **UI**: `AnimatedTabButtonPresenter` — dependency-free, curve-driven selected-state animation: background **sprite swap** (at t=0, motion plays over the new art; null sprite fields keep the prefab's art), **scale pop** from a bottom-centre pivot (warns when the pivot isn't `(0.5, 0)` — never auto-fixes, that would shift position), **layout-aware width growth** via `LayoutElement.preferredWidth` (the bar's `HorizontalLayoutGroup` slides neighbors aside — overlap and off-screen are impossible by construction; warns and skips the channel when no `LayoutElement` is present), and **label fade** via TMP alpha (`showLabelOnlyWhenSelected`, never `SetActive`). Retargets always start from the components' current live values (rapid tab spam never jumps); a generation counter drops the superseded loop; scale/width lerp unclamped for overshoot while colors clamp; default easing is a soft out-back built in code (fast start, ~6% overshoot at t≈0.7). `protected virtual ApplyProgress(float)` is the single write point — the subclass seam and the frame-free test seam.
- **UI**: per-tab icons — `TabBarConfig.Entry` gains an optional `Sprite icon`; `TabButtonData` gains an `Icon` property and a 4-arg constructor (the 3-arg one stays, zero break); `TabBarView` passes it through; both presenters apply it when an icon `Image` is assigned.

## [0.3.1] - 2026-07-07

Hardening pass over the 0.3.0 tab bar from its post-release review. No API breaks; additive surface only.

### Added

- **UI**: back-input control on `UIManager`, two independent levels — `BackInputEnabled` (default `true`) is the game's durable master switch and is never written by the package, while `PushBackInputSuppression()`/`PopBackInputSuppression()` (ref-counted, backed by `RefCountLock`) serve temporary flow windows; `IsBackInputActive` combines both and gates the Escape / gamepad East / Android back polling. `LayoutSlideNavigator.SetLayoutsInteractable` suppresses via push/pop for the slide window (raycast blocking cannot cover key input — a back press mid-slide used to route to a half-slid layout in the navigation stack), so a game that disabled back handling entirely stays disabled through tab navigation.
- **UI**: `TabBarView` errors loudly in `Start` when an `Awake` override skipped `base.Awake()` (Unity invokes only the most-derived `Awake`, so the forgotten base call otherwise means a silently empty tab bar — the exact hazard of thin subclass shims).
- **UI samples**: `PrimeTween Tab Bar Animations` + `DOTween Tab Bar Animations` — per library, an animated `ITabButtonPresenter` (background/label color crossfade + scale pop; honors the `instant` flag the color-swap default ignores) and an `IOrderedTabTransition` adapter. The adapters let the tween library drive a linear 0→1 progress while `TabTransitionSettings.Evaluate` shapes it, so motion matches the built-in default exactly and the full interrupt contract is preserved (poll-before-apply, reached-position reporting, mid-motion teardown guard). Samples are copied into `Assets/` on import and are yours to edit.

### Fixed

- **UI**: `TabBarView.Awake` now skips config entries with an empty or duplicate `layoutKey` with an error (previously a duplicate silently orphaned the first button — its presenter never received `SetSelected` updates again; Unity's grow-a-list-by-duplicating-the-previous-entry makes this an easy authoring slip).
- **UI**: `DefaultOrderedTabTransition` detects a layout destroyed while the motion runs (scene teardown, released tab) and reports `InterruptedAt(currentPosition)` instead of throwing `MissingReferenceException` mid-apply.
- **UI**: `LayoutSlideNavigator.Register` warns when a layout's parent differs from the captured `Container` — slide math assumes one shared container, and a mismatch previously misbehaved silently.
- **UI**: `TabTransitionSettings.GetDeltaTime` clamps the frame delta to 0.1 s (one frame at 10 FPS): the multi-second `unscaledDeltaTime` spike on the first frame after app pause/resume no longer teleports a running slide to completion, while genuinely slow devices are unaffected.
- **UI**: `LayoutSlideNavigator`'s arrive fast path now uses a 0.005 position epsilon (≈5 px on a 1080-wide strip) instead of `Mathf.Approximately`: an interrupt landing at e.g. 0.998 of the target no longer runs a full `MinDuration` slide (with content input locked) for invisible motion, so rapid tab-tapping feels snappier.

## [0.3.0] - 2026-07-07

The UI module gains a sliding tab bar system, promoted from its first real consumer (game-shikaku) after play-mode verification there. Purely additive: no existing public API changed.

### Added

- **UI**: `UIBase.SetRaycastsBlocked(bool)` — blocks/unblocks pointer input on the UI's CanvasGroup without changing visibility. The access seam for input-locking flows (the tab system uses it); alpha/interactable stay under package control.
- **UI**: tab bar module (`Runtime/UI/TabBar/`):
  - `TabBarView` — config-driven persistent tab bar: builds buttons from `TabBarConfig`, raises `TabSelected(layoutKey)`, `SetSelected`/`SetVisible`/`GetTabIndex`/`TryGetTabKey`, exposes the config's `TransitionSettings`. `SetSelected` with an unknown key logs a warning.
  - `TabBarConfig` (`Create → TK → UI Tab Bar Config`) — ordered `{layoutKey, label}` entries + `TabTransitionSettings`.
  - `TabTransitionSettings` — min/max duration, extra-step multiplier, easing curve, unscaled-time flag (`CalculateDuration`/`Evaluate`/`GetDeltaTime`).
  - `TabButtonData` / `ITabButtonPresenter` / `DefaultTabButtonPresenter` — button-visuals seam with a color-swap default.
  - `IOrderedTabTransition` / `DefaultOrderedTabTransition` / `TabTransitionResult` — the slide-animation seam. Contract: `shouldInterrupt` is polled once per frame BEFORE positions are applied; on interrupt the reached fractional position is reported so the caller can retarget from it.
  - `LayoutSlideNavigator` — layout registry + fractional visual position + `SlideThroughAsync`/`SettleAsync`/`SetLayoutsInteractable`. Interrupted slides keep their offsets (the next slide retargets seamlessly); whoever abandons navigation owns the `SettleAsync()`; completed slides hide every registered layout except the target; `Current` never points at an abandoned slide target.
- **App**: `AppRootBase.CompletedAwaitable()` / `CompletedAwaitable(bool)` — now `protected static` (previously private to `AppFlowBase`): completed Awaitables for gated verbs (`IsTransitioning ? CompletedAwaitable() : ...`) and hook defaults, without game-side copies.

### Changed

- `TK.Core.UI` asmdef references `Unity.TextMeshPro` (ships inside `com.unity.ugui`, already a dependency). `TabBarView`/`TabBarConfig`/`DefaultTabButtonPresenter` are non-sealed so a consuming game can migrate existing prefabs via thin subclass shims.

### Notes

- The single-flight tab-navigation coalescing loop (latest-request-wins generation counter, input lock around the whole sequence, settle-on-abandon in a `finally`) intentionally stays game-side composition glue; the README documents the contracts a game loop must uphold.

## [0.2.0] - 2026-07-06

The App module now has three adoption tiers — `AppContext` only → `AppRootBase` (level-free) → `AppFlowBase` (level preset). Pure decomposition: existing `AppFlowBase` subclasses compile and behave unchanged (every pre-existing test passes unmodified).

### Added

- **App**: `AppRootBase` — level-free composition root: `AppContext` + save seam + `RegisterServices` + `AppLifecycleRelay` + the transition lock + abstract `OnBootAsync()` + `OnGameEnded`. Subclass it for endless / one-run games and define your own verbs over `RunTransitionAsync`.
- **App**: `NavigationGate` — the drop-on-reentry transition lock as a standalone class (`RunAsync` / `IsTransitioning` / `CanNavigate`; exceptions logged and always release the gate). `AppRootBase.RunTransitionAsync` is now backed by it.
- **App**: level lifecycle hooks on `AppFlowBase` — `OnBeforeLevelStartAsync(int)` (runs inside the lock before every level entry the base initiates: the Play/Retry verbs and boot-resume; return `false` to veto — the lives/energy-gate and pre-level-interstitial seam) and `OnAfterLevelEndAsync(GameEndResult)` (runs after the sync `OnGameEnded` hook on every game end). Defaults are no-ops.
- **App**: `OnContextCreated()` hook on `AppRootBase` (runs right after `AppContext` exists, before `RegisterServices`) — `AppFlowBase` uses it to construct `LevelProgress`, preserving the 0.1.x `Awake` order.

### Changed

- **App**: `AppFlowBase` now derives from `AppRootBase`. `OnBootAsync` is abstract on the root; `AppFlowBase` overrides it with the unchanged resume-or-menu default. No public API changes — a `base.OnBootAsync()` call from a game override still means resume-or-menu.

## [0.1.1] - 2026-07-06

Additive quick wins from the first real game integration (game-shikaku). No breaking changes.

### Added

- **App**: `AppFlowBase.OnBootAsync()` — overridable boot policy; the default (resume-or-menu) is unchanged, and the public verbs are safe to call from an override.
- **App**: `LevelProgressService` multi-track support — optional `saveKey` constructor parameter (default `"level_progress"`, unchanged) so multiple instances don't collide, plus a pluggable `LevelAdvancePolicy` seam with `LevelAdvancePolicies.Wrap` (default, current behavior) and `Clamp` built-ins.
- **App**: `AppBootstrapper` serialized scene-name overrides (`mainSceneName`, `splashSceneName`; defaults unchanged) and a skip-splash-delay-in-editor toggle (default off).
- **App/UI**: `SceneLoader` / `UIManager` statics now reset at play-mode entry via `RuntimeInitializeOnLoadMethod`, so Enter Play Mode with domain reload disabled starts clean.

### Changed

- README: documented that `ShowMenuAsync` is a semantic state hook (App never references UI), that the Splash → Main → Game scene topology is opt-in at three levels, and that the App module targets level-based games (non-level games should use `AppContext` + their own root).

## [0.1.0] - 2026-07-03

### Added

- **Utilities** module: object pooling, ref-counted locks, a shared bool, renderer color utilities.
- **Save** module: `ISaveSystem` abstraction with a `PlayerPrefsJsonSaveSystem` implementation.
- **UI** module: `UIManager`, `LayoutBase`/`PopupBase`, navigation/back-button stack, Addressables-backed `UICatalog`, task/busy overlay, and a pluggable `IUITransition` with a dependency-free `DefaultPopupTransition`.
- **App** module: `AppFlowBase` composition root, `AppContext` service registry, `LevelProgressService`, `SceneLoader`, `AppBootstrapper`, `AppLifecycleRelay`.
- Samples: PrimeTween and DOTween `IUITransition` adapters for `PopupBase.CreateTransition()`.
- Package README and this changelog.
