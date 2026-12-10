# TK Haptics

Cross-platform haptic feedback for Unity games: `Impact` / `Selection` / `Notification` with an enable toggle, per-type throttling, and native iOS (Taptic) + Android (Vibrator) backends behind a testable seam with a no-op fallback. Thin — the game supplies nothing beyond an on/off preference.

## Install

Standalone — no dependencies, no other `com.tk.*` package required.

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.haptics
```

Pinned to a version:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.haptics#com.tk.haptics/0.2.1
```

## Quickstart

Construct once at your composition root, register/bind:

```csharp
using TK.Haptics;

var haptics = new HapticService();
Context.Register(haptics);
Haptics.Bind(haptics);          // optional static sugar: Haptics.Selection() anywhere
```

Fire feedback:

```csharp
Haptics.Selection();                       // light tick — selection / button press
Haptics.Impact(HapticImpact.Medium);       // Light / Medium / Heavy
Haptics.Notification(HapticNotification.Success);  // Success / Warning / Error
```

**Settings wiring (the game owns the toggle + its persistence):**

```csharp
haptics.Enabled = settings.VibrationEnabled;                 // push the saved value on init
settings.Changed += () => haptics.Enabled = settings.VibrationEnabled;
```

`Enabled` is plain runtime state — the package never persists it (that's why it needs no save system and no `com.tk.core`). Persist the one bool in your own settings store. `haptics.Changed` fires if code elsewhere toggles it, so a reactive settings UI can mirror it.

## Android permission

The package declares `android.permission.VIBRATE` itself, via `Plugins/Android/TKHaptics.androidlib` whose manifest Unity merges into your app's. **You do not need to touch your `AndroidManifest.xml`.**

This has to be shipped by the package because the backend reaches the platform `Vibrator` through raw JNI, and Unity only auto-injects that permission when it detects `Handheld.Vibrate()` usage — which this package never calls. Without the permission the failure is invisible: `hasVibrator()` needs no permission and keeps reporting the device as capable, while every `vibrate()` throws `SecurityException`. If a build ever ends up without it anyway, the first denied call sets `IsSupported` to `false` for the session and logs an error, so the problem surfaces instead of hiding.

Confirm on a real build with:

```
adb shell dumpsys package <your.package.name> | grep -i vibrate
```

## Usage classification, the OS vibration setting & the bypass

On API 33+ every vibration goes out with a `VibrationAttributes` usage that says what it actually is:

| Call | Usage | Why |
| --- | --- | --- |
| `Selection()` | `USAGE_TOUCH` | It *is* touch feedback — a user who turned the OS touch-vibration setting off is respected |
| `Impact(...)` | `USAGE_MEDIA` | Gameplay content feedback, not a UI tick |
| `Notification(...)` | `USAGE_NOTIFICATION` | Win/fail is an event notification |

This matters on devices (notably MIUI / HyperOS) where the system **touch vibration** setting is off: unclassified vibrations all default to `USAGE_TOUCH` and get dropped as `ignored_for_settings` — silently, nothing throws. With classification, `Impact` and `Notification` play regardless of that setting; only `Selection` stays under it. Below API 33 (where the public attributes overload doesn't exist) behavior is the pre-0.2.0 one: everything counts as touch.

Verify on your target devices with `adb shell dumpsys vibrator_manager`: recent entries show `Usage=` and a `status:` — `finished` played, `ignored_for_settings` means the system dropped it.

**Can a game override the user's OS vibration setting entirely?** Not through this package, and as far as we can tell not through any public API. Android's public `VibrationAttributes` exposes exactly one flag (`FLAG_BYPASS_INTERRUPTION_POLICY`), which does not cover vibration intensity; `AudioAttributes` exposes no bypass either and masks non-public bits in its builder. Setting the non-public bypass bit directly was measured on an Android 14 device: it survives `VibrationAttributes.Builder` (`getFlags()` reads it back) but is stripped crossing into the vibrator service, so nothing changes — a switch that silently does nothing. It is therefore deliberately **not** part of the API. Classify honestly instead: that is what the usage table above does, and it is what actually un-gates gameplay and notification haptics.

**`SystemTouchVibrationDisabled`** (best-effort, Android) reports that OS setting so your settings screen can *hint* instead of confusing the player:

```csharp
if (haptics.SystemTouchVibrationDisabled)
    ShowHint("Titreşim sistem ayarlarından kapalı");   // don't hide the toggle — IsSupported owns that
```

## Verification is device-only

Haptics fire **only on a real iOS/Android device** — never in the Editor, play mode, or CI. In the Editor `IsSupported` is `false` and every call is a silent no-op. So: unit tests cover the logic (enable gate, throttle, taxonomy dispatch) via a fake backend, but the actual buzz must be checked on a phone build.

## Gotchas

- **Check `IsSupported` before showing a Vibration toggle** — it's `false` in the Editor, on non-mobile targets, on Android devices without a vibrator, and on iOS devices without haptics (iPad, iPod touch, iPhones before the iPhone 7), so you can hide the setting where haptics don't exist. The package only reports it: hiding the toggle is the game's job. **Read it live rather than caching it at boot:** on Android it can flip to `false` mid-session if a vibrate call is denied (see **Android permission**).
- **The Editor is always a no-op** (`NullHapticBackend`). Don't expect feedback in play mode; build to a device.
- **Throttle:** an identical haptic repeated within `HapticThrottleSeconds` (default 0.03 s) is dropped; distinct haptics don't throttle each other. Set `HapticThrottleSeconds = 0` to disable.
- **The throttle is a spam guard, not an effect scheduler.** A phone has one vibrator: a new effect *supersedes* the one still playing (`cancelled_superseded` in dumpsys). A predefined tick runs ~76 ms on real hardware, so a rapid stream that passes the 30 ms throttle (e.g. drag-boundary impacts every ~50–70 ms) plays each effect only partially — which often *feels* right for a drag. If you want every effect to complete during such a stream, raise `HapticThrottleSeconds` to at least the effect length (~0.08 s) for that interaction.
- **Android** maps to predefined effects (API 29+) / amplitude one-shots (API 26+) / plain vibration below, classified by usage on API 33+ (see above); a device without a vibrator reports `IsSupported = false`. **iOS** uses `UIFeedbackGenerator` via an embedded native plugin — the advisory/bypass members exist there but are inert (iOS has no equivalent setting). `UIFeedbackGenerator` plays only on the iPhone 7 and later, so `IsSupported` is `false` on iPad, iPod touch and the iPhone 6s, 6s Plus and SE (1st gen), read from the device model (`SystemInfo.deviceModel`). An identifier in an unknown format keeps `IsSupported = true`. Apple Pencil Pro haptics on iPad are not covered (they need `UICanvasFeedbackGenerator` or a generator attached to a view, iOS 17.5+, which the package does not use).
- The service holds no `IDisposable` resources; no teardown call needed.
- **Standalone** — `Enabled` is game-owned runtime state, so the package has zero dependencies. Persist the toggle in your own settings store (one bool).
