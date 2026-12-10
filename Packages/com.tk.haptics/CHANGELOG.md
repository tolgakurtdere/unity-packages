# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] - 2026-12-10

`IsSupported` now tells the truth on iOS. Driver: the code review of 2026-12-09. Plan: `docs/plans/2026-12-10-tk-haptics-v0.2.1.md`.

### Fixed

- **`IsSupported` is `false` on iOS devices without haptics.** It used to be `true` on every iOS device, but `UIFeedbackGenerator` plays only on the iPhone 7 and later, so iPads, iPod touch and the iPhone 6s, 6s Plus and SE (1st gen) showed a Vibration toggle that did nothing. The iOS backend now reads the device model (`SystemInfo.deviceModel`, for example `iPad13,1` or `iPhone9,1`) and returns `false` for `iPad`, `iPod`, and `iPhone` models before `iPhone9`. Any other identifier, including one in an unknown format, stays `true` as before, because `HapticService` skips every call while `IsSupported` is `false`. The model is read once, on first use; if that first read throws (Development builds do when `SystemInfo` is read off the main thread or from a `MonoBehaviour` field initializer), it counts as supported and the next read decides, so the backend still never throws into game code. Checked on iOS Simulator builds (iPad: `false`, iPhone: `true`); the Simulator plays no haptics, and the iPhone path is otherwise unchanged.
- **Games:** the package only reports `IsSupported`; a Vibration toggle disappears on these devices only if the game hides it where `IsSupported` is `false`.

## [0.2.0] - 2026-07-23

Vibrations now say what they are, so the OS stops muting the wrong ones. Driver: on MIUI with the system touch-vibration setting off, every 0.1.x call was dropped as `ignored_for_settings`, because unclassified vibrations all default to `USAGE_TOUCH`. Device-verified on a Redmi Note 12 Pro 5G (Android 14, API 34) with that setting **off**: `USAGE_TOUCH` 14/14 still `ignored_for_settings` (the user's preference is respected), `USAGE_MEDIA` 26 played, `USAGE_NOTIFICATION` 9/9 played — the complaint that started this is fixed without overriding anyone. With the setting back on, all three usages play; the Editor stays a no-op.

### Added

- **Per-usage `VibrationAttributes` on Android API 33+** (the level the public `vibrate(effect, attributes)` overload exists at; below 33, behavior is unchanged): `Selection()` → `USAGE_TOUCH`, `Impact(...)` → `USAGE_MEDIA`, `Notification(...)` → `USAGE_NOTIFICATION`. Honest classification alone un-gates gameplay/notification haptics from the OS touch-vibration setting; `Selection` keeps respecting it by default.
- **`SystemTouchVibrationDisabled`** (service + façade) — best-effort live read of the OS touch-vibration setting for settings-screen hints. Deliberately separate from `IsSupported` (which keeps meaning permission + hardware): no public Android API detects settings-gating, so this is advisory, false wherever it can't be read.

### Changed (breaking)

- **Seam: `IHapticBackend` gains `SystemTouchVibrationDisabled { get; }`.** Custom-backend authors implement it (an inert version is one line — see `NullHapticBackend`); consumers of the shipped backends see only the additive service/façade API.

### Investigated and deliberately not shipped

- **An opt-in flag to override the user's OS vibration setting.** Prototyped, then measured on an Android 14 device and dropped rather than shipped. Android's public API has no such bypass: `VibrationAttributes` exposes only `FLAG_BYPASS_INTERRUPTION_POLICY` (which doesn't cover intensity), and the `AudioAttributes` route masks non-public bits in its builder. Setting the non-public bit directly *does* survive `VibrationAttributes.Builder` — `getFlags()` reads it back as expected — but is stripped crossing into the vibrator service, so `dumpsys` showed `Flags=0` on every usage and no vibration changed. Since an app cannot detect the stripping at runtime, shipping the switch would have meant a public API that silently does nothing. The usage classification above is the part that actually works, and it addresses the same complaint.

## [0.1.1] - 2026-07-23

Android haptics never fired: the package shipped an Android backend without declaring the permission that backend needs, and then hid the failure. Device-verified on a Redmi Note 12 Pro 5G (Android 14, ARM64): the merged manifest now carries `android.permission.VIBRATE` (`granted=true`), and `Selection`, `Impact` and `Notification` all reach the vibrator service and complete (`status: finished`). The `Enabled` gate was confirmed to stop calls before the backend entirely — nine button presses with the toggle off produced not one request to the vibrator service.

### Fixed

- **`android.permission.VIBRATE` is now declared by the package** — `Plugins/Android/TKHaptics.androidlib`, whose manifest Unity merges into the app's. The backend reaches the `Vibrator` through raw JNI, and Unity only auto-injects that permission when it detects `Handheld.Vibrate()` usage, so nothing ever declared it and every `vibrate()` call threw `SecurityException` on device. Consumers need no manifest edit. The library ships its own `build.gradle`: AGP 8 requires every library module to declare a namespace, and Unity's `libTemplate.gradle` fills that token from the very `package` attribute AGP 8 forbids — so the module has to name its namespace in Gradle instead. That build file also re-declares `sourceSets { main { manifest.srcFile 'AndroidManifest.xml' } }`, which the replaced template used to provide; without it AGP would look for `src/main/AndroidManifest.xml`, find nothing, and merge no permission while still reporting a successful build.
- **A denied vibrate call now demotes `IsSupported` to `false` for the session and logs an error.** Previously `IsSupported` came from `hasVibrator()` — a capability query needing no permission — so it stayed `true` while the `SecurityException` was swallowed into a `LogWarning` that release builds suppress by default (`com.tk.core`'s `disableLogsInReleaseBuilds` is on by default). The result was a Vibration toggle sitting over a dead backend with no signal at all. **Read `IsSupported` live rather than caching it at boot.**
- **Docs corrected.** The `AndroidHapticBackend` XML doc claimed "Device-verified." for a path that had never vibrated on a device. Replaced with what is true, and the README now documents the shipped permission and the runtime demotion. The MIUI note was wrong too and is corrected against device evidence: the system touch-vibration setting **does** gate direct `Vibrator.vibrate()` calls. With it off, calls reach the service and return `ignored_for_settings`, because the package sends no `VibrationAttributes` and the platform therefore files them under `USAGE_TOUCH`.

## [0.1.0] - 2026-07-08

Thin cross-platform haptic feedback. Approved design: `docs/specs/2026-07-08-tk-haptics-design.md`. Logic is unit-tested via a fake backend; the actual haptics are **device-only** (never fire in the Editor). Editor-verified in game-shikaku (wired to the settings Vibration toggle; `IsSupported` false and every call a safe no-op in-editor without throwing); real on-device buzz is confirmed on the game's device build.

### Added

- **`HapticService`** — `Impact(Light/Medium/Heavy)`, `Selection()`, `Notification(Success/Warning/Error)` (the iOS `UIFeedbackGenerator` taxonomy). `Enabled` (game-owned runtime state + `Changed` event — the game persists the one bool), `IsSupported`, and a per-type unscaled-time throttle (`HapticThrottleSeconds`, default 0.03; identical haptics throttle, distinct ones don't). Every call is a no-op when disabled, throttled, or unsupported.
- **`IHapticBackend`** seam with three impls: `AndroidHapticBackend` (Vibrator — predefined effects on API 29+, amplitude one-shots on API 26+, plain vibration below; JNI calls guarded), `IosHapticBackend` (`UIFeedbackGenerator` via an embedded `Plugins/iOS/TKHaptics.mm`), and `NullHapticBackend` (Editor / unsupported platforms). The real backends compile only under their platform defines.
- **`Haptics`** static façade — `Bind`/`Unbind` + mirrored calls; warn-once no-op when unbound; domain-reload-off reset.

### Notes

- Standalone: zero dependencies and no `com.tk.*` prerequisite. `Enabled` is game-owned runtime state (the game persists it), which is why no save-system seam / `com.tk.core` reference is needed.
