# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] - 2026-12-23

### Fixed

- `AnalyticsParam.ToString()` and the console backend's purchase and ad revenue lines write a decimal with a
  point on every phone. They followed the phone's language, so Turkish gave `duration_seconds=65,2166676`.
  Only texts were touched: backends get typed values, as before.

## [0.2.0] - 2026-12-23

The player's consent now reaches the backends themselves. In 0.1.0 it held back this package's own events
alone: after `SetConsent(false)` or `IsEnabled = false` Firebase went on gathering first opens, sessions
and screens, and `StartAsync` started every backend before the player was asked.

### Added

- **Backend seam (breaking for your own backends)**: `IAnalyticsBackend.SetCollectionEnabled(bool)`. On while
  the consent is granted and `IsEnabled` is true. Every started backend is told the state in force right after
  it has started, "off" included, and then every change, before the events that follow it.
- `ConsoleAnalyticsBackend` logs `collection on` / `collection off`.
- **README**: "Firebase and the player's consent": what Android's manifest needs, since Firebase starts there
  before any C# code; Crashlytics' own switch; iOS.

### Changed

- **No backend starts before the consent.** `StartAsync` without one returns a completed task and starts
  nothing; `SetConsent(true)` starts the backends then. A consent taken back during a start keeps the
  remaining backends from starting. `IsStarted` is true only once every backend has started.
- **Samples**: `FirebaseAnalyticsBackend` uses `FirebaseAnalytics.SetAnalyticsCollectionEnabled`.
  `AdjustAnalyticsBackend` uses `Adjust.Enable()` / `Adjust.Disable()`, and starts Adjust after the consent if
  you pass it an `AdjustConfig`.

### Upgrading

- Add `SetCollectionEnabled` to your own `IAnalyticsBackend` classes and to your copies of the samples.
- With Firebase on Android, add the manifest lines from the README. Without them Firebase still starts with
  the app.
- **Those lines also turn Crashlytics off, for every player**, until your backend sets
  `Crashlytics.IsCrashlyticsCollectionEnabled` in `SetCollectionEnabled`; the Firebase sample does not, since
  Crashlytics is a package of its own. Crashes that come before Firebase starts are not recorded any more.
- The end of `await StartAsync()` no longer means that the backends run. Code that relied on it, such as a
  Remote Config fetch that needs Firebase's dependency check, should read `AnalyticsService.IsStarted`, or
  await `StartAsync()` again after the consent.
- `SetConsent(true)` can now start the backends, on the thread that calls it: call it on the main thread.

### Fixed

- `IsEnabled = false` set from inside a backend's call while the buffer goes out now pauses the rest of it.

## [0.1.0] - 2026-07-05

### Added

- **Service**: `AnalyticsService` — multi-backend façade that fans every operation out to all backends,
  gates dispatch on enabled/consent/started, and buffers whatever cannot dispatch yet (in order, with
  parameters preserved). Each backend call is isolated in try/catch so one throwing backend never
  blocks the others.
- **Interface**: `IAnalytics` — `LogEvent`, `LogPurchase`, `LogAdRevenue`, `SetUserProperty`,
  `SetUserId`, `SetConsent`, `Flush`, `StartAsync`, and an `IsEnabled` runtime kill-switch.
- **Static façade**: `Analytics` — ambient access point (`SetInstance`/`ClearInstance` + the log verbs)
  for logging from anywhere; null-safe (no-ops with a one-time editor warning) until an instance is set.
- **Values**: `AnalyticsParam` (allocation-free typed String/Long/Double/Bool parameter),
  `AnalyticsEvent`, and neutral, package-owned `AnalyticsPurchase` / `AnalyticsAdRevenue` revenue
  records (no vendor or IAP/Ads types in the public API).
- **Backend seam**: `IAnalyticsBackend` — the single interface a backend implements (must not throw).
  The package ships one built-in backend, `ConsoleAnalyticsBackend`, which writes every call to the
  Unity console; Firebase and Adjust are samples.
- **Samples**: `AnalyticsDemo` (editor-runnable demo on the Console backend with ContextMenu triggers
  and the consent/buffer flow) and `IntegrationExamples` (`FirebaseAnalyticsBackend` /
  `AdjustAnalyticsBackend` adapters plus `AnalyticsPurchaseReporter` / `AnalyticsAdRevenueReporter`
  bridges wiring the com.tk.iap / com.tk.ads reporter seams into analytics).
- Package README and this changelog.
