# TK Core

Reusable core systems for Unity games: a save system, a UI framework (layouts, popups, navigation stack, sliding tab bar, busy overlay), an app flow layer with level progression, and small utilities. Each module lives in its own assembly and can be used à la carte.

## What's inside

| Module | Asmdef | What it gives you |
| --- | --- | --- |
| Utilities | `TK.Core.Utilities` | Small dependency-free helpers: object and view pools, ref-counted locks, a shared bool, renderer color utilities. |
| Save | `TK.Core.Save` | `ISaveSystem` abstraction + a `PlayerPrefsJsonSaveSystem` implementation, so save/load can be swapped (PlayerPrefs, file, cloud) without touching game code. A save that fails to parse is copied to `<key>.corrupt` (when PlayerPrefs has room for it) and logged as an error before `Load` returns the default. |
| UI | `TK.Core.UI` | `UIManager`, `LayoutBase`/`PopupBase`, a navigation/back-button stack, an Addressables-backed `UICatalog`, a busy/task overlay, a pluggable `IUITransition` (dependency-free default, PrimeTween/DOTween adapters available as samples), a config-driven sliding tab bar (`TabBarView` + `LayoutSlideNavigator`, see below), and a `SafeAreaFitter` for notched screens. |
| App | `TK.Core.App` | `AppRootBase`/`AppFlowBase` composition roots (level-free / level-based), `AppContext` service registry, `NavigationGate` transition lock, `LevelProgressService` (index-based level progression), `SceneLoader`, `AppBootstrapper`, and an `AppLifecycleRelay` for pause/focus/quit events. |

## Install

Add via Package Manager → "Install package from git URL":

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.core
```

To pin a specific released version, add the version tag:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.core#com.tk.core/0.11.0
```

To see this package's EditMode tests in your own project's Test Runner, add `"testables": ["com.tk.core"]` to your project's `Packages/manifest.json`.

## Quickstart

Subclass `AppFlowBase` to define what "show the menu" and "start level N" mean for your game:

```csharp
using TK.Core.App;
using UnityEngine;

public class MyGameFlow : AppFlowBase
{
    [SerializeField] private int levelCount = 10;

    protected override int LevelCount => levelCount;

    protected override async Awaitable ShowMenuAsync()
    {
        // e.g. UIManager.Instance.ShowLayoutAsync<MenuLayout>("Menu");
        await Awaitable.NextFrameAsync();
    }

    protected override async Awaitable StartLevelAsync(int levelIndex)
    {
        await SceneLoader.LoadGameAsync($"Level_{levelIndex}");
        // e.g. UIManager.Instance.ShowLayoutAsync<GameplayLayout>("Gameplay");
    }

    // Called from a Win popup, a level-select button, etc.
    public void OnWinButtonPressed() => _ = PlayNextLevelAsync();
    public void OnRetryButtonPressed() => _ = RetryLevelAsync();
    public void OnMenuButtonPressed() => _ = ReturnToMenuAsync();
}
```

`AppFlowBase` handles the transition lock (`IsTransitioning`/`CanNavigate`, drops re-entrant navigation calls), the boot policy on `Start` (override `TryGetResumeState` to resume a session, or `OnBootAsync` to replace resume-or-menu entirely), and wiring up `AppContext` + `LevelProgressService` in `Awake`.

Two things `AppFlowBase` deliberately does **not** own:

- **UI.** `ShowMenuAsync` is a semantic state hook, not a UI call — `TK.Core.App` never references
  `TK.Core.UI`; implement it with whatever UI you use (or none). `AppFlowBase` itself targets
  **level-based games**: if yours isn't (endless, one-run arcade), subclass `AppRootBase` instead —
  see the adoption tiers below.
- **Scene topology.** The Splash → Main → Game additive layout is opt-in at three levels: the flow
  base never calls `SceneLoader`; `AppBootstrapper` is optional (and its scene names are serialized
  fields); every `SceneLoader` method takes scene-name parameters.

## Startup settings

`Application.targetFrameRate` defaults to **30 on mobile**, and `QualitySettings.vSyncCount` is ignored on Android — so a game that never sets it ships at half the frame rate its panel can do, with nothing in the profiler to explain why. `StartupSettings` owns that decision, plus screen sleep and log suppression, and applies all three **before the splash screen** (`AppBootstrapper.Start()` runs after the engine splash is already up, which is too late).

Create it via **Assets → Create → TK → Startup Settings** and put it in a `Resources` folder named `TKStartupSettings`. **With no asset the package writes nothing** — every platform default stands, so adopting core never forces a frame rate on you. In the Editor and in development builds it logs once when it finds no asset: writing nothing is a legitimate choice, but an asset that is misnamed or sitting outside a `Resources` folder would otherwise look exactly like a deliberate opt-out.

| Frame-rate mode | Effect |
| --- | --- |
| `PlatformDefault` | Writes nothing — mobile stays at Unity's 30 |
| `Fixed` | The profile's value; 60 lands on a whole refresh at 120 Hz and 60 Hz |
| `MatchRefreshRate` | Follows the panel — **the way out on 90 Hz**, where a fixed 60 beats against the refresh |
| `HalfRefreshRate` | Half the panel — a battery cadence that still lands on whole refreshes |

There are two profiles, `mobile` and `standalone`, picked by the **active build target** (the `UNITY_ANDROID` / `UNITY_IOS` defines) rather than `Application.isMobilePlatform`. That distinction matters in the Editor: with an Android target selected you get the mobile profile in Play mode, so what you test is what the device gets.

`sleepTimeout` is `LeaveDefault` / `NeverSleep` / `SystemSetting`, and **defaults to `NeverSleep`** — anything the player reads without touching the screen (a puzzle board) otherwise dims mid-level on the OS idle timer. Switch it to `LeaveDefault` if you want the OS timer untouched.

`logs` is `LeaveDefault` / `DisableInReleaseBuilds` / `DisableInAllPlayerBuilds`. "Disable" drops logs, warnings and asserts only: **errors and exceptions still go through**, so an exception the package catches and reports reaches the device log and any crash reporter listening to it (before 0.11.0, a silenced build kept nothing). It does this with `Debug.unityLogger.filterLogType = LogType.Error`, so a debug menu that brings logs back at run time sets `filterLogType = LogType.Log`; `logEnabled` stays true. `DisableInReleaseBuilds` keeps every log in **test builds**, which is exactly when you need them — a device-only failure is invisible without them. A build counts as a test build when either:

- it is a Unity **Development Build** (`Debug.isDebugBuild`), or
- it is compiled with the **`TK_TEST_BUILD`** scripting define.

The define exists because plenty of pipelines ship test builds without ticking Development Build, marking them with their own symbol instead. Add `TK_TEST_BUILD` to those build configurations (Player Settings → Scripting Define Symbols) alongside whatever you already use, and their logs survive. It has to be a define rather than a field on the asset: scripting defines are resolved at compile time, so no string on a ScriptableObject can drive an `#if`. `StartupSettings.IsTestBuild` exposes the resolved answer if you want to branch on it yourself.

**Editor caveat:** the hook runs in the Editor too and the values *are* applied, so a PlayMode test can assert `Application.targetFrameRate`. But the Game view has its own vsync — actual Editor frame pacing is not governed by this. Measure frame times on a device.

**Migrating from `AppBootstrapper.disableLogsInReleaseBuilds`:** that field is deprecated and now applies only when no `StartupSettings` asset exists, so upgrading changes nothing until you opt in. Move the intent to the asset's `logs`. Worth knowing when you do: the old field was guarded by `#if !UNITY_EDITOR`, so despite its name it silenced **development** builds too.

## App adoption tiers

The App module is opt-in at three tiers — each is a superset of the previous, and none forces the
next:

| Tier | You use | When |
| --- | --- | --- |
| **`AppContext` only** | `new AppContext(save)` + `Register`/`Get`, plus `AppLifecycleRelay` added manually | You want the service container + lifecycle events and nothing else — any game shape, your own root. |
| **`AppRootBase`** | Subclass; override `OnBootAsync()` (and optionally `CreateSaveSystem`/`RegisterServices`) | You also want the save seam, service registration, relay wiring, and the `RunTransitionAsync` transition lock — but **no level concepts** (endless / one-run games). Define your own verbs (e.g. `StartNewRunAsync`) over the inherited lock. |
| **`AppFlowBase`** | Subclass; override `ShowMenuAsync`/`StartLevelAsync`/`LevelCount` | Level-based games: adds `LevelProgress`, the Play/Retry/Return verbs, resume, and the level lifecycle hooks. |

`NavigationGate` — the drop-on-reentry transition lock behind `RunTransitionAsync` — is also a
standalone class: construct one directly in composition-first setups that skip the bases entirely.

**UIManager scene setup:** add a `UIManager` component to a persistent scene object, assign its layout/popup/task-overlay `RectTransform` containers, and create a `UICatalog` asset (`Create → TK → UI Catalog`) with your layout/popup Addressable references, then assign it to `UIManager.Catalog`. String-keyed APIs (`ShowLayoutAsync<T>(string key)`, `ShowPopupAsync<T>(string key)`) resolve against that catalog.

**Back input:** Escape / gamepad East / the Android back button pop the top of the navigation stack. `UIManager.BackInputEnabled` is the game's durable master switch (the package never writes it — turn it off and it stays off); flows that must not be interrupted suspend back input temporarily via the ref-counted `PushBackInputSuppression()`/`PopBackInputSuppression()` pair instead. The tab bar does this automatically around slides.

## Loading layouts and popups

`ShowLayoutAsync` and `ShowPopupAsync` load (cached; by catalog key or `AssetReferenceGameObject`)
and show in one call. A screen that needs data is loaded, initialized, then shown — never set up
after it is shown, which changes its content during its show animation:

```csharp
var results = await UIManager.Instance.LoadLayoutAsync<ResultsLayout>("Results");
results.Bind(score);                         // set up before it shows
await UIManager.Instance.ShowLayout(results);
```

`LoadPopupAsync` with `ShowPopup` does the same for popups. A first load returns the UI hidden; a
UI loaded before comes back from the cache as it is. A request for a UI whose load is still in
flight waits for that load instead of instantiating a second copy, so two quick back presses no
longer make two instances (in Queue mode the one instance is still queued twice, as a cached one
always was).

The busy overlay (`ShowTask` / `HideTask`) is not a screen: layout changes and
`CloseActivePopupsAsync` leave it up, and while it is up it stays on top of the back stack, so a
back press is swallowed until its last holder releases it. A hold that is never released blocks
input for good, so release it in a `finally`.

## Tab bar

A config-driven sliding tab bar for main-menu-style screens (Home / Shop / Daily …). Layout instances are loaded once and slid horizontally instead of re-instantiated; a tap mid-slide retargets the motion from wherever it is.

- **`TabBarConfig`** (`Create → TK → UI Tab Bar Config`): ordered `{layoutKey, label, icon}` entries — keys usually match your `UICatalog` layout keys, the icon is optional and per-tab — plus `TabTransitionSettings` (min/max duration, extra-step multiplier, easing, unscaled time).
- **`TabBarView`**: a persistent shell that lives *outside* every layout. Builds one button per entry from a serialized template and raises `TabSelected(layoutKey)`; switching layouts is your composition layer's job. Button visuals go through `ITabButtonPresenter` — put your own presenter on the template to replace them without touching `TabBarView`. Two are included:
  - `DefaultTabButtonPresenter` — minimal color swap (plus the config icon when an icon `Image` is assigned).
  - `AnimatedTabButtonPresenter` — the full selected-state treatment: background sprite swap, bottom-pivot scale pop with a soft out-back curve, layout-aware width growth, and a label that fades in only on the selected tab. Curve, durations, sprites, colors, and widths are all serialized; subclass and override `ApplyProgress` to add channels on top of its timing/reentrancy engine. **Bar setup it expects:** a `HorizontalLayoutGroup` on the button container (child alignment Lower Center, padding for edge safety) and, when width animation is wanted, a `LayoutElement` on the button template — width animates via `preferredWidth`, so the layout group makes room and the growing button can never overlap neighbors or leave the screen. Template pivot must be `(0.5, 0)` so scale grows up + sideways only (the presenter warns when it isn't).
- **`LayoutSlideNavigator`**: registry of loaded layouts + the slide engine. `SlideThroughAsync(orderedLayouts, startPosition, targetIndex, settings, shouldInterrupt)` slides through every layout between the (possibly fractional) start position and the target in one continuous motion. `SetLayoutsInteractable(false)` blocks content input on every registered layout via `UIBase.SetRaycastsBlocked` — the tab bar itself stays live, so rapid taps retarget instead of hitting buttons on a half-slid screen.
- **`IOrderedTabTransition`**: the animation seam (`DefaultOrderedTabTransition` moves the strip with the configured easing). `shouldInterrupt` is polled once per frame *before* positions are applied; on interrupt the reached fractional position is reported via `TabTransitionResult.InterruptedAt` so the caller can retarget from it.
- **Tween-library adapters**: the `PrimeTween Tab Bar Animations` and `DOTween Tab Bar Animations` samples (Package Manager → TK Core → Samples) ship an animated button presenter and an `IOrderedTabTransition` adapter per library — copied into your project on import, yours to restyle.

Behavioral contracts (play-mode verified in a shipping consumer; the EditMode tests pin them):

- **Interrupted slides do not settle.** Layouts keep their offsets so the next slide retargets seamlessly from the fractional position. Whoever *abandons* navigation (cancellation, or a failed load with no follow-up request) owns the cleanup: `SettleAsync()` re-centres the last fully shown layout and hides the rest.
- **Completed slides hide every registered layout except the target** — not just the slide range. That is the load-bearing cleanup for layouts left offset by earlier interrupts; do not "optimize" it away.
- **`Current` only ever points at a layout that fully arrived** (or was adopted via `SetCurrent`), never at an abandoned slide target.
- **Entries from boot or a non-tab screen** go through `UIManager.ShowLayout(...)` as usual, then `SetCurrent(target, index)` adopts the result into the navigator.

One piece intentionally stays in your game: the single-flight request coalescing (latest-tap-wins with a generation counter bumped by every request *and* cancellation, content input locked around the whole sequence including chained retargets, settle-on-abandon in a `finally`). It glues these seams to your layout loading/binding, so its shape is game-specific — implement it in your composition layer against the contracts above.

## Transition curtain

A visual mask for scene/state swaps — closes before a transition starts, reopens after, so a
`SceneLoader` unload/load (or any other multi-step swap) never hard-cuts the screen mid-frame. It
composes with the tab bar's suppression and the task overlay rather than replacing either: the
curtain's timing contract is the opposite of `TaskOverlay`'s (below), so they stay separate
components that happen to stack.

```csharp
await UIManager.Instance.RunUnderCurtainAsync(async () =>
{
    await SceneLoader.UnloadGameAsync();
    await SceneLoader.LoadGameAsync(SceneLoader.GAME_SCENE);
});
```

`RunUnderCurtainAsync(work, minCoverSeconds = 0f)` awaits the curtain fully closed, runs `work`,
and reopens it in a `finally` — even when `work` throws, so a failed transition can never soft-lock
a black screen. `minCoverSeconds` (unscaled) holds the curtain closed at least that long when
`work` finishes early (branding/breathing room). For manual control outside the wrapper,
`ShowCurtainAsync`/`HideCurtainAsync` are ref-counted: every `Show` must pair with one `Hide`.

Resolution follows the same pattern as the task overlay: `UIManager` looks up the `"TransitionCurtain"`
catalog key; with no entry it silently builds a plain black fade curtain in code (`UIManager.CreateFallbackCurtain`)
— unlike a missing `"TaskOverlay"` entry, this is not a warning, it's a legitimate default. **The
catalog prefab IS the config surface**: duration and color live on the prefab's inspector, there is
no separate settings asset.

Two customization tiers:

- **Custom visual, stock fade (no code):** build a prefab with `FadeCurtainView` at the root and
  any hierarchy under it (logo, pattern, background art) — its `CanvasGroup` fade covers the whole
  hierarchy. Register it under the `"TransitionCurtain"` catalog key. This is also how you change
  the defaults (`ShowDuration`/`HideDuration`, color): edit the prefab.
- **Custom animation (script):** subclass `TransitionCurtainView` (implement `ShowAsync`/`HideAsync`
  against the `ITransitionCurtainView` contract — Animator, DOTween/PrimeTween, wipe, slide,
  anything), put it on a prefab, register it in the catalog. The one rule: when `ShowAsync` returns,
  the screen must be fully hidden. Since 0.7.0, subclasses also implement `ShowInstantly()`/
  `HideInstantly()` — synchronous snaps to the same fully-covered/fully-open end states, no
  animation, no frame yield.

**Contrast with `TaskOverlay`:** the two have opposite timing contracts, which is why they're
separate components rather than one generalized class. `TaskOverlay` shows *late* (a 1 s grace so
short waits never flash) and hides *instantly* — it's busy feedback. The curtain covers *early*
(fully opaque before the work starts, awaited to completion) and opens *late* — it's there to mask
the swap, not to report progress. They compose without knowing about each other: the curtain is
parented as the first sibling under the task-overlay container, so `TaskOverlay`'s delayed spinner
always renders above the curtain when covered work runs long.

This ordering is a structural guarantee, not something you configure: the curtain is always
inserted at sibling index 0 of the task-overlay container, so a `TaskOverlay` busy spinner — when
the game's catalog has a `"TaskOverlay"` entry — always draws on top of it. The guarantee holds
even in games with no `"TaskOverlay"` catalog entry; there's simply nothing above the curtain to
draw.

Game-side flow wiring looks like this (game-shikaku reference — the curtain wraps an existing
`AppFlowBase` verb body, already inside `NavigationGate`'s transition lock):

```csharp
protected override Awaitable StartLevelAsync(int levelIndex) =>
    UIManager.Instance.RunUnderCurtainAsync(async () =>
    {
        _bindings.CancelTabNavigation();
        tabBar.SetVisible(false);
        GameplayLaunchContext.Set(/* unchanged */);
        await SceneLoader.UnloadGameAsync();
        await SceneLoader.LoadGameAsync(SceneLoader.GAME_SCENE);
        await _bindings.ShowGameplayHudAsync(levelIndex);
    });
// ShowMenuAsync wraps the same way.
```

### Pre-covered boot

Wrapping the boot menu show in `RunUnderCurtainAsync` alone still shows the "boot breath": the
player watches open → cover → open at app start. The game flow's `OnBootAsync` starts while the
splash scene is still loaded, so a curtain covered *instantly* inside that window is revealed
already-opaque once the splash goes — the player sees exactly one animated reveal instead.

```csharp
protected override async Awaitable OnBootAsync()
{
    await UIManager.Instance.CoverCurtainInstantlyAsync();   // splash still up; same-frame cover
    try { await base.OnBootAsync(); }                        // menu builds behind the curtain
    finally { await UIManager.Instance.HideCurtainAsync(); } // the single animated reveal
}
```

`ShowMenuAsync`'s existing `RunUnderCurtainAsync` wrapper stays byte-identical — it runs
already-covered, so its Show returns instantly and its Hide only drops the hold count.

On the no-catalog fallback path, `CoverCurtainInstantlyAsync` completes synchronously in the same
frame — the boot guarantee is absolute. With a `"TransitionCurtain"` catalog prefab registered,
the prefab load happens first (typically 1–2 frames, local Addressables) before the snap — inside
the splash window in practice, but a documented residual rather than an engineered guarantee.

There is deliberately no instant-*open* door: a public "open with a hard cut" button would invite
exactly the cut the curtain exists to eliminate. A game that wants every open instant sets
`HideDuration = 0` on its curtain prefab instead.

## Safe area

`SafeAreaFitter` keeps a rect on the screen's safe area, clear of a notch and a home bar. Put it on
the stretched rect that holds a layout's content, and leave the background outside that rect so it
still reaches the edges of the screen:

```
Layout
├── Background
└── SafeArea       stretched, with SafeAreaFitter
    └── (content)
```

The rect's parent has to fill the screen: the fitter writes anchors, and anchors are the parent's.

- **`top`, `bottom`, `left`, `right`** (on by default) choose the edges that follow the safe area.
  A closed edge stays at the edge of the screen: a bottom bar that runs under the home indicator,
  say.
- **`padding`** (0 by default) adds space on the open edges, in canvas units. It goes in the
  offsets, not the anchors, and a closed edge does not get it.

It checks the area every frame and writes only when the area or a setting changes, so a rotation
applies on its own and an anchor moved by hand stays put.

To try a notch without a device, give it a read of your own, normalized from the left and the
bottom. It takes effect on the next frame:

```csharp
fitter.ReadFrom(() => new Rect(0f, 0.05f, 1f, 0.9f));
fitter.ReadFrom(null); // back to the screen
```

## View pool

`ViewPool<T>` keeps the views a screen rebuilds as a set, such as a board's cells or a list's rows,
so a rebuild reuses them instead of instantiating again:

```csharp
var cells = new ViewPool<CellView>(cellPrefab, container, cell => cell.Clicked += OnCellClicked);

cells.ReturnAll();             // hide them all at the start of a rebuild
foreach (var data in rows)
    cells.Take().Bind(data);   // the same views in the same order; new ones only when they run out
```

The third argument runs once in a view's life, so a subscription goes there and is never doubled. A
view is not reset: whoever takes it clears what its last use left. `All` lists every view made,
taken or not, and `Clear` destroys them all at teardown. Destroying a single view yourself breaks
the pool: `ReturnAll` and `Take` fail on it.

When instances come and go one at a time, use `ObjectPool<T>`, which hands them back in no set order.

## À la carte

Every module is its own asmdef, so you can reference just what you need:

- `TK.Core.Utilities` has no dependencies.
- `TK.Core.Save` has no dependencies.
- `TK.Core.UI` depends on `TK.Core.Utilities` (plus `UnityEngine.UI`, Input System, Addressables).
- `TK.Core.App` depends only on `TK.Core.Save` — **it does not depend on `TK.Core.UI`**. You can use the app flow layer with your own UI, or the UI framework without the app flow layer.

## Extending

- **Custom popup transitions:** override `PopupBase.CreateTransition()` to swap the dependency-free `DefaultPopupTransition` for a tween-library adapter. See the `PrimeTween Popup Transition` and `DOTween Popup Transition` samples (Package Manager → TK Core → Samples) for `IUITransition` implementations you can copy into your project and adapt.
- **Custom save backend:** override `AppFlowBase.CreateSaveSystem()` to return your own `ISaveSystem` (cloud save, file-based, etc.) instead of the default `PlayerPrefsJsonSaveSystem`.
- **Custom boot policy:** override `AppFlowBase.OnBootAsync()` to boot into something other than resume-or-menu — straight into a level, a consent/tutorial flow first, etc. The public verbs (`PlayCurrentLevelAsync`, ...) are safe to call from it.
- **Multiple progression tracks / advance policy:** construct extra `LevelProgressService` instances with distinct `saveKey`s (e.g. Main + Master tracks; register them in `RegisterServices`), and/or pass `LevelAdvancePolicies.Clamp` — or your own `LevelAdvancePolicy` delegate — instead of the default wrap-after-last. A new session starts at the frontier (`MaxUnlockedIndex`) until an advance wraps to a lower index; from then on the service also saves the current index (under `saveKey + ".position"`) and a new session resumes there, so a looping game does not restart at its last level every launch. From then on a level-select replay moves that point too, since it is where the player is. Levels added later in an update are reached when the loop gets past the old last level. To start over, call `ResetProgress()`, which clears both keys; a loop position left without its frontier, or past it, is ignored.
- **Lives/energy gates and pre-level interstitials:** override `AppFlowBase.OnBeforeLevelStartAsync(levelIndex)` — it runs inside the transition lock before every level entry the base initiates (the Play/Retry verbs and boot-resume); return `false` to veto the start (e.g. out of lives → show the refill popup and return `false`). No verb overriding needed.
- **Post-level flows (interstitial, reward grant, autosave):** override `AppFlowBase.OnAfterLevelEndAsync(result)` — it runs right after the synchronous `OnGameEnded` hook on every game end.
- **Game services:** override `AppFlowBase.RegisterServices(AppContext context)` to `context.Register<T>(...)` your own services (analytics, ads, IAP, ...), then resolve them elsewhere with `context.Get<T>()`/`context.TryGet<T>()`.

## Gotchas

`TK.Core.App.AppContext` collides with `System.AppContext` (a BCL type). If a file needs both `using System;` and `using TK.Core.App;`, disambiguate with:

```csharp
using AppContext = TK.Core.App.AppContext;
```
