# com.tk.haptics 0.2.1 Implementation Plan: `IsSupported` is false on iOS devices without haptics

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before every commit and before the tag. This patch has no separate spec: the plan is the design record.

**Goal:** the haptics item of the code review of 2026-12-09 (reported as "report only", confirmed against `faa3615`, minor), approved by the owner on 2026-12-10 after the rest of the review pass shipped.

## The defect

`IosHapticBackend.IsSupported` returns `true` on every iOS device, and `TKHaptics.mm` checks nothing. `UIFeedbackGenerator` plays only on the iPhone 7 and later: iPads, iPod touch and the iPhone 6s, 6s Plus and SE (1st generation) have no haptics through it. Unity's iOS trampoline targets iOS 15, which those three iPhones still run. A game that follows the README ("check `IsSupported` before showing a Vibration toggle") shows a toggle that does nothing on those devices. game-puzzles builds for iPhone and iPad (`targetDevice: 2`) and has a Haptics switch in its settings. The package fix alone does not hide that switch: game-puzzles shows it unconditionally (`SettingsPopup.cs`) and pins 0.2.0, so it needs the new pin and a check of `IsSupported`. The calls themselves are harmless. The XML doc ("Always supported on iOS hardware") contradicts the `IHapticBackend` contract ("true when this backend actually produces haptics"), so this is a bug, not a design choice.

Sources for the device facts: Apple's Human Interface Guidelines, *Playing haptics* (the feedback generators play on supported iPhone models); Microsoft's Xamarin.iOS guide to haptic feedback (iPhone 7 and 7 Plus and later); Apple Developer Forums thread 701938 (the iPhone 7's engine is not reachable through Core Haptics). Not checked on a physical iPhone 6s, SE or iPod touch.

## Fix

A new internal `IosHapticSupport.IsSupported(string deviceModel)`, outside any platform define so EditMode tests reach it, and `IosHapticBackend.IsSupported` read once from `SystemInfo.deviceModel` through `IosHapticSupport.Resolve`, which caches the answer. A first read that throws counts as supported and is not cached (added after the final review, below).

- **Why the model identifier.** On iOS `SystemInfo.deviceModel` is the hardware identifier (`hw.machine`: `iPhone9,1`, `iPad13,1`); on the Simulator Unity reports the simulated device's identifier (`SIMULATOR_MODEL_IDENTIFIER`). Both read from the 6000.3.6f1 trampoline, `Classes/Unity/DeviceSettings.mm`, `UnityDeviceModel`. Its device table maps `iPhone8,1/8,2/8,4` to the 6s, 6s Plus and SE (1st gen), and `iPhone9,x` to the iPhone 7 and 7 Plus.
- **The rule.** False only for devices known to have no haptics: an identifier starting with `iPad` or `iPod`, or `iPhone` with a major number below 9. Anything else counts as supported, as every iOS device did in 0.2.0, including an identifier in an unexpected format. That matters because `HapticService` skips every call while `IsSupported` is false, so a wrong `false` would silence a phone that works.
- **Alternatives rejected.** `UIDevice.userInterfaceIdiom` in the native plugin covers the iPad only and cannot be tested in EditMode. `CHHapticEngine.capabilitiesForHardware.supportsHaptics` reports Core Haptics, which the iPhone 7 lacks although `UIFeedbackGenerator` plays on it, so it would silence the iPhone 7 and 7 Plus.
- **Not covered.** Apple Pencil Pro haptics on iPad come from `UICanvasFeedbackGenerator` or a generator attached to a view (`impactOccurredAtLocation:`, iOS 17.5), which the package does not use. An iOS app running on an Apple silicon Mac ("Designed for iPad") was not checked: unless its identifier starts with `iPad`, the rule keeps `true` there, as before.

## Tests

`TK.Haptics.Tests` reaches the helper through `InternalsVisibleTo`. One test fixture, `IosHapticSupportTests`, run as `[TestCase]`s:

| Case | Expected |
| --- | --- |
| `iPad7,5`, `iPad13,1` | false |
| `iPod9,1` | false |
| `iPhone8,1`, `iPhone8,2`, `iPhone8,4` (6s, 6s Plus, SE 1st gen) | false |
| `iPhone7,2` (6), `iPhone8` (no minor number) | false |
| `iPhone9` (no minor number) | true |
| `iPhone9,1`, `iPhone9,4` (7, 7 Plus) | true |
| `iPhone10,3`, `iPhone12,8`, `iPhone17,1`, `iPhone30,1` | true |
| null, empty, `arm64`, `iPhone`, `iPhoneX`, `iPhone99999999999,1` (unknown formats, overflow) | true |

Two tests of `Resolve`: a read that throws gives `true` and caches nothing, and the next read decides (`AModelReadThatThrows_CountsAsSupported_AndIsNotCached`); the model is read once (`TheModelIsReadOnce`).

The backend itself compiles only for iOS builds (device or Simulator), so the harness never builds it.

**Simulator check:** an iOS Simulator build of a small scene that logs `SystemInfo.deviceModel` and `new HapticService().IsSupported`, run on an iPad simulator (expected false) and an iPhone simulator (expected true). It also proves that the iOS-only backend compiles. The Simulator plays no haptics, and the iPhone's haptics code path is unchanged.

## Release

`package.json` 0.2.1, a `[0.2.1]` changelog entry, the package README (`IsSupported` on iOS) and its install pin; the install pins in root `README.md` and `QUICKSTART.md`, the versions in root `README.md` and `ROADMAP.md`, the EditMode count in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the full gate in EditMode and PlayMode, and the owner's approval before the commits and the tag.

## Rulings

- **Task 1:** red on a stub that returned `true`: the six no-haptics cases failed, the rest passed (34 tests, 6 failures).
- **Task 1:** the backend reads the model on first use, not in a field initializer, so a service built in a `MonoBehaviour` field initializer does not call `SystemInfo` from Unity's constructor. Cost if wrong: none; the value never changes while the app runs.
- **Task 2:** 12 single mutations over `IosHapticSupport.cs` in two passes (no iPad or iPod rule; empty or unknown prefix read as unsupported; threshold 8 or 10; `>` for `>=`; `==` for `>=`; a parse failure read as unsupported; the comma cut removed or cut to one digit; the whole rule replaced by `true`). All compiled; none survived; every new test failed under at least one. The file was restored and its hash matched.
- **Simulator check (done):** the probe project (the package by `file:` path, one scene, a Development build) built for the iOS Simulator SDK with Unity 6000.3.6f1 and Xcode 26.6 with no errors, so the iOS-only backend compiles. On two simulators created for the check and deleted afterwards (iOS 26.5): an iPad (A16) reported `model=iPad15,7 supported=False`; an iPhone 17 reported `model=iPhone18,3 supported=True`, and its `Selection`, `Impact` and `Notification` calls reached the native plugin with no exception. Repeated on the final code with two fresh simulators: reading `SystemInfo.deviceModel` directly from a worker thread threw `UnityException` (the Development-build check the review found), the service's first `IsSupported` read from a worker returned `true` without throwing, and the main-thread read then gave `false` on the iPad and `true` on the iPhone.
- **Final review** (one fresh reviewer, Fable at high effort; it also ran a copy of the rule under .NET in six cultures over Unity's whole device table and 200k random strings, and read the iOS player libraries with `nm`/`strings` and the CoreModule with `monodis`): no Critical finding. Re-graded:
  - *Important, fixed (re-graded up from Minor):* in an iOS Development build, `SystemInfo.deviceModel` throws when read off the main thread or from a `MonoBehaviour` field initializer (the checks exist in `libiPhone-lib-dev.a`, not in the release library), so a first `IsSupported` read there threw `UnityException` into game code, where 0.2.0 returned `true`. A field initializer such as `bool _showToggle = Haptics.IsSupported;` is plausible, and Development builds are the team's test builds. `IosHapticSupport.Resolve` now catches, returns `true` and caches nothing; two new tests, red on a stub without the catch or the cache (40 tests, 2 failures), then green.
  - *Important, docs:* the game the plan cites still shows its switch after this ships: game-puzzles shows `hapticSwitch` unconditionally and pins 0.2.0. The defect paragraph, the changelog and the package README now say the game must hide the toggle; game-puzzles is told at release.
  - *Minor, fixed:* test gaps (an iPhone below major 8, an overflowing number, identifiers without a minor number; all pass on the code, they pin it); the README's `IsSupported` list lost the non-mobile case and QUICKSTART did not name iOS devices without haptics; the README named only `UICanvasFeedbackGenerator` for Apple Pencil Pro; the plan said the backend compiles only for device builds (it compiles for the Simulator too); the device facts were stated without sources (now listed above).
  - *Deferred minor:* no test compiles the backend wiring itself (`IosHapticBackend.IsSupported` calling `Resolve`); reverting it to `=> true` passes the suite. Covered by the Simulator check, which is a manual step: repeat it when the backend changes.
  - *Deferred minor, pre-existing:* `TKHaptics.mm` creates generators with `initWithStyle:` and `init`, which the iPhoneOS 26.5 headers mark as to-be-deprecated in favour of the view-attached constructors. No warning today.
- **Final pass:** 5 single mutations over `Resolve` (the catch returning `false`, caching, or rethrowing; the cache never set; the cache ignored). All compiled; none survived; both new tests failed under at least one. The file was restored and its hash matched. Package counts: 40 haptics tests, 764 EditMode, 10 PlayMode; the gate ran 765 EditMode (with the Addressables doc stub) and 10 PlayMode, all green, no compile warning.
- **After the gate:** an XML doc comment that the `Resolve` insertion had left above the wrong method was moved back above `IsSupported` (comments only); the haptics tests were re-run, 40 green.
