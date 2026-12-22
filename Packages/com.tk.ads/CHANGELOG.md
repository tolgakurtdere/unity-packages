# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.3] - 2026-12-22

A full-screen show always ends, and a reward that arrives after the close is paid. Driver:
game-puzzles' pre-release review of Tidy Grids, which found both by reading 0.2.2; neither has been
seen on a device. Plan: `docs/plans/2026-12-22-tk-ads-v0.2.3.md`.

### Fixed

- **A show the SDK never reports the end of no longer hangs.** `ShowInterstitialAsync` and
  `ShowRewardedAsync` completed only on Hidden or DisplayFailed; if one never came, the task never
  completed, every later show was refused and the audio mute was never popped. In play mode a hidden
  `TK.Ads.FrameTicker` now drives a watchdog that counts running frames: with no Displayed, a show
  ends as failed to show after 15 s; once the ad's own pause of the player has been seen, 15 s of
  running frames with no Hidden end it as closed; a displayed ad that does not pause the player, or
  one the user came back to from outside the app, is ended only after 120 s. An ad that keeps the
  player paused is never cut. A late end or reward of a show ended this way does not touch the next
  show.
- **A reward that arrives after Hidden is no longer lost.** Both MAX bridges send the reward and the
  hidden events from different threads (iOS: `dispatch_async` on a concurrent queue; Android: a
  three-thread executor). A rewarded Hidden with no reward now pops the mute and reloads at once,
  then waits up to 1 s for the reward before answering `Cancelled`; any new show is refused during
  that wait.
- A Hidden or DisplayFailed with no show of that format in progress no longer pops the audio mute.

### Changed

- **Seam contract:** a custom `IAdsGateway` must raise `InterstitialDisplayed` / `RewardedDisplayed`;
  the service did not use them before. No signatures change.
- In play mode a rewarded ad closed without a reward answers `Cancelled` about 1 s after the close.
  Outside play mode (EditMode tests) nothing drives the watchdog, so there is no bound and that
  answer comes at once, as in 0.2.2.

## [0.2.2] - 2026-12-10

### Fixed

- **A failed load of a banner that holds an ad no longer takes it off the screen.** The retry
  called `CreateBanner` again whatever the banner's state, and both MAX bridges hide an ad view
  that is created a second time, then stop its auto-refresh when the next ad loads into the hidden
  view. When MAX reports a failed auto-refresh through the load-failed callback (the bridges
  forward every banner load failure; the native SDK is not in the package to confirm refreshes),
  a visible banner was gone for the session while `IsBannerVisible` read true. A banner that
  holds an ad (shown, hidden, or held by `ShouldShowBanner`) is now left to MAX's own refresh;
  only a banner with no ad yet is retried, and not if it loaded during the back-off.
- **The banner's retry honours `ShouldLoadBanner`.** A retry the gate drops is started again only
  by the first `ShowBanner()` after the gate opens, as the interstitial's is by a show request; a
  banner that loads anyway after the drop is not created a second time.

### Changed

- The package README's EditMode test count is current (it still said 66).

## [0.2.1] - 2026-12-10

### Fixed

- **A `ShouldLoadInterstitial` gate that opens during the session now starts a load.** A gate closed
  at init (for example `level >= 5`) left nothing loaded once it opened: show requests returned
  false and nothing started a load, so the session had no interstitials. The same happened when a
  failed load's retry found the gate closed. A show request whose gates pass, with nothing ready
  and no load on its way, now starts the load, also while pacing holds the show. With MAX that
  request returns false while the ad loads, and a later one can show it (`FakeAdsGateway` in auto
  mode fills at once and shows it in the same call). A load already on its way, or waiting out a
  failed load's back-off, is not started again, including the back-off of a failed load the
  service did not start. An ad that reads not ready with no load on its way (for example one that
  expired) is loaded again the same way.
- **A `ShouldLoadBanner` gate that opens during the session now creates the banner on
  `ShowBanner()`.** The banner the gate kept from init was never created, and the intent waited for
  a load that never came. `ShowBanner()` now creates it, and shows it when it loads.
- **`ShowBanner()` after `DestroyBanner()` honours `ShouldLoadBanner`.** The re-create path skipped
  the gate, so a banner destroyed after a remove-ads purchase came back on the next `ShowBanner()`
  if only `ShouldLoadBanner` was gated.
- **A banner that loads while `ShouldShowBanner` is closed is shown once the gate opens.** The load
  was dropped, and MAX does not refresh a banner that is not shown, so `ShowBanner()` waited for a
  load that never came. The load is now kept, and the first `ShowBanner()` after the gate opens
  shows the banner.
- **A late load of a destroyed banner is ignored.** It marked the banner loaded, so a `ShowBanner()`
  with `ShouldLoadBanner` closed told the gateway to show a banner that no longer existed, and
  `IsBannerVisible` read true.

### Changed

- The `AdsOptions` gates document when they are read, and the README says they take effect on the
  next call.
- After an interstitial closes, its reload is requested before `InterstitialClosed` is raised, so a
  show request from an `InterstitialClosed` handler finds the load on its way and starts no second
  one.

## [0.2.0] - 2026-07-24

Consumer-feedback minor from the first real game integration (game-shikaku): the integration itself
was clean (pacing, reward latching, mute push/pop all behaved), but the game had to write its own
editor/test-build fake gateway — a thing every consumer would otherwise rewrite.

### Added

- **`FakeAdsGateway` (runtime)** — the official no-network `IAdsGateway` for editor runs, test
  builds, and demos; wire it as the service's gateway (e.g. behind
  `#if UNITY_EDITOR || TK_TEST_BUILD`) and the full ads flow runs without the MAX SDK or any
  scoped-registry setup. Auto mode (default): loads fill immediately and every show resolves
  itself synchronously (Displayed → RewardReceived → Hidden) for unattended end-to-end runs.
  Manual mode (`AutoResolveShows = false`): shows stop at Displayed and wait for
  `CompleteRewarded` / `CancelRewarded` / `CloseInterstitial` / `FailInterstitial` /
  `FailRewarded`. Knobs: `FailInit`, per-format `*Fill` toggles (no-fill paths),
  `ConsentDialogResult`, `ClickBanner()`, and `RaiseRevenue(AdRevenueInfo)` for exercising
  revenue reporters. All events fire synchronously on the caller's thread.

### Changed

- The AdsDemo sample now runs on `FakeAdsGateway` in manual mode and its in-sample
  `DemoAdsGateway` was deleted — the sample demonstrates exactly the class consumers ship with.

### Internal

- The package tests' own recording double was renamed `FakeAdsGateway` → `RecordingAdsGateway`
  (test assembly only, no public impact) so the official runtime name is unambiguous.

## [0.1.2] - 2026-07-05

### Changed

- Bumped AppLovin MAX to 8.6.4 (API re-verified against the new SDK source — no drift).
- Declared `com.unity.nuget.newtonsoft-json` 3.2.2 as a direct dependency (the IntegrationExamples
  sample now uses it).
- **Samples**: `IntegrationExamples`' `LevelLadderPacingResolverExample` now parses its remote-config
  JSON with Newtonsoft (`JsonConvert`) instead of `JsonUtility`.

## [0.1.1] - 2026-07-04

### Fixed

- **Banner**: `DestroyBanner()` is now reversible — a later `ShowBanner()` re-creates the banner and
  auto-shows it once it loads, instead of silently staying gone.
- **Fullscreen ads**: hardened interstitial/rewarded task completion against re-entrancy — the
  completion source is now cleared before the task is completed, so a continuation that immediately
  requests another ad of the same format can no longer hang.
- **Consent**: `ShowConsentDialogAsync` now treats MAX's "form not required" (consent already
  resolved) outcome as success rather than failure.

## [0.1.0] - 2026-07-04

### Added

- **Service**: `AdsService` facade — single-flight init lifecycle, intent-based banner visibility,
  close-anchored interstitial pacing with post-rewarded cooldown, reward-latch semantics, per-format
  exponential retry backoff (cap 64s, canceled on destroy/teardown), and balanced audio muting around
  fullscreen ads.
- **Settings**: `AdsSettings` `ScriptableObject` — per-platform (Android/iOS) ad unit ids for
  banner/interstitial/rewarded, banner position/background color, default pacing seconds, with editor
  validation warning on empty ad unit ids.
- **Options**: `AdsOptions` — code-side composition (gateway override, revenue reporter, pacing
  resolver, policy delegates, audio mute setter, test clock/retry-scale seams).
- **Policy** (all independently unit-tested): `InterstitialPacer` (min-interval + post-rewarded
  cooldown, values resolved at check time), `BannerIntent` (single source of truth for banner
  visibility, surviving load latency), `LoadRetryPolicy` (per-format exponential backoff).
- **Seams**: `IAdsGateway` (ad-network seam), `IAdRevenueReporter` (analytics/backend revenue
  reporting), `IAdsPacingResolver` (remote-config overrides for pacing), both optional via
  `AdsOptions`.
- **Gateway**: `MaxAdsGateway`, the AppLovin MAX 8.6.2-backed implementation — every SDK callback
  marshaled to the Unity main thread via `MainThreadDispatcher`; `ShowConsentDialogAsync` wraps MAX's
  CMP re-prompt API for existing users.
- **Samples**: `AdsDemo` (editor-runnable demo on an in-sample fake gateway with `[ContextMenu]`
  triggers for every ad format and outcome) and `IntegrationExamples`
  (`IAdRevenueReporter`/`IAdsPacingResolver` reference implementations: a Firebase `ad_impression`
  reporter and a level-ladder pacing resolver).
- Package README and this changelog.
