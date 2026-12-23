# com.tk.analytics 0.2.0 Implementation Plan: the player's consent reaches the backends themselves

> **For agentic workers:** run this plan inline (superpowers:executing-plans). The owner's approval comes before the commits and before the tag. There is no separate spec: the plan is the design record.

**Goal:** a "no" from the player, or `IsEnabled = false`, also stops what a backend gathers by itself, and no backend starts before the player's "yes". Asked for by the owner (2026-12-23), who left the details of the design open.

## The defect

0.1.0's gate holds back the package's own events alone.

- `IAnalyticsBackend` has no call that tells a backend of the consent. After `SetConsent(false)`, or with `IsEnabled = false`, Firebase goes on gathering first opens, sessions and screens.
- `StartAsync` starts every backend whatever the consent is.

## Design

**One new member on the seam:** `void SetCollectionEnabled(bool enabled)`. Collection is on while the consent is `Granted` and `IsEnabled` is true.

- A backend is told the state in force right after its `InitializeAsync` ends, "off" included, and then at every change, for as long as it lives. Firebase keeps the switch between launches, so an "on" of an earlier launch has to be turned off by a call.
- A change is told once: setting the same consent again tells nothing.
- "On" is told before the buffered events go out, since a backend whose collection is off may drop them. On a "no" the buffer is cleared first.
- The call is isolated like every other: a backend that throws does not keep the others from hearing it.

**A start waits for the consent.** `StartAsync` asks for the start. With the consent granted it starts the backends and its task ends when they are ready, as before. Without it, it returns a task that has already ended, and `SetConsent(true)` starts the backends at that moment. A second `StartAsync` after that returns the running start, for a caller that wants to wait for it.

- Backends still start one after another. A consent taken back in between keeps the rest from starting; they start with the next "yes". A backend that was starting is told "off" as soon as it is ready. No backend is initialized twice.
- `IsStarted` is true once every backend has started, so it stays false after a `StartAsync` that waits for the consent.
- `IsEnabled` does not hold a start back (rulings).

`IAnalytics` keeps its signatures. A class that implements `IAnalyticsBackend` has to add the member, hence 0.2.0.

**Console backend:** one log line per change. **Firebase sample:** `FirebaseAnalytics.SetAnalyticsCollectionEnabled`. **Adjust sample:** `Adjust.Enable()` / `Adjust.Disable()`, and an optional `AdjustConfig` with which the adapter starts Adjust itself, at the first "on".

## What was read, and where

| Fact | Source |
| --- | --- |
| On Android `FirebaseInitProvider` calls `FirebaseApp.initializeApp` before `Application.onCreate` | firebase-common 21.0.0's manifest, firebase-android-sdk's source |
| Without it, the first use of Firebase from C# creates the app (`FirebaseApp.DefaultInstance`, then `initializeApp` with the options in the resources) | Firebase Unity 12.10.1's assemblies, firebase-cpp-sdk's `app_android.cc` |
| On iOS the app is created by that same first use | `app_ios.mm` |
| Analytics reads the stored switch first, then the manifest's `firebase_analytics_collection_enabled` | play-services-measurement-impl 22.4.0's bytecode; Firebase's guide says the same of iOS |
| Crashlytics has its own stored switch, then `firebase_crashlytics_collection_enabled` / `FirebaseCrashlyticsCollectionEnabled` | `DataCollectionArbiter.java`, `FIRCLSDataCollectionArbiter.m`; Firebase's guide: an opt-out applies from the next launch |
| Two manifest values and a `tools:node="remove"` in a library's manifest, as Unity's is, take the provider out of the app's and keep the values | two apps built with Unity 6000.3.6f1 (Analytics 22.4.0, Crashlytics NDK 19.4.2, Messaging 24.1.1) and the README's lines: `FirebaseInitProvider` is in the one without the last line and not in the other, both values are in both |
| `Adjust.Enable`/`Disable` may come before `InitSdk`, and the state is stored | Adjust Unity 5.5.0, android_sdk v5.5.0's `AdjustInstance.java` and `ActivityHandler.java`, ios_sdk v5.5.0's `Adjust.m` |

**One claim of the request was not confirmed:** that Firebase asks Google for an id as it starts even with collection off. In the versions above, Analytics, Crashlytics and Sessions ask for the installation id only while their collection is on. Cloud Messaging does ask at the start, by a switch of its own (`firebase_messaging_auto_init_enabled`). The README states it that way. The design does not depend on it.

## Tests

EditMode, red first, over the recording fake backend, which gets a start the test ends by hand.

- *Start:* events wait until every backend has started; a start that fails late does not stop the others; none without a consent, and the task has ended; none after a "no"; a later "yes" starts them and sends the buffer; a "yes" without `StartAsync` starts nothing; a second `StartAsync` waits for a start under way; a backend is initialized once over "yes", "no", "yes"; a consent taken back during a start stops the rest, and the next "yes" goes on from there; a "no" that comes while the last one starts; a service without backends. What waited in the buffer before a "no" is not sent by a later "yes".
- *Collection:* told "on" after the start and before the first event; "off" and "on" with the consent and with `IsEnabled`; "off" as it starts with `IsEnabled = false`; "off" to one that was starting as the consent was taken back; nothing twice; nothing to one that has not started; the others told when one throws; a change made from inside a backend's call.
- The console backend's two lines.

The samples need SDKs that the harness does not have. They are compiled on a copy of it with Firebase Unity 12.10.1's own assemblies and Adjust 5.5.0's own scripts, together with the README's code.

## Release

`package.json` 0.2.0, a `[0.2.0]` changelog entry, the package README ("Consent & buffering", the backend example, a new "Firebase and the player's consent"), both samples' READMEs, the pins and versions in root `README.md`, `QUICKSTART.md` and `ROADMAP.md`, the test counts in `QUICKSTART.md`, this plan in `docs/README.md`. Then an independent review (Fable, high effort), the package's tests, and the owner's approval before the commits and the tag. No package depends on this one, so only its own tests run.

## Rulings

- **`IsEnabled = false` does not hold a start back.** The request ties the start to the consent alone, and 0.1.0 started then too. The backend is told "off" as soon as it is ready, which also turns off an "on" that Firebase kept from an earlier launch. Cost if wrong: one more condition, and a game that wants no start with the switch off calls `StartAsync` later.
- **A player who says "no" before anything has started is not passed on to Firebase**, since passing it on would start Firebase. If Firebase kept an "on" from an earlier launch and its provider is still in the manifest, it goes on gathering. The README says so, and that taking the provider out closes it. Cost if wrong: a game that leaves the provider in.
- **`IsStarted` stays on `AnalyticsService`.** On `IAnalytics` it would break every other implementation of it, for a value that the bootstrap alone needs, which holds the service. Cost if wrong: one property.
- **The Adjust sample starts Adjust at the first "on", not in `InitializeAsync`.** With the kill-switch off at the start, Adjust would otherwise run for a moment before it is told "off". Cost if wrong: none seen; both SDKs take `Enable` before `InitSdk`.
- **No default body for the new member.** A backend that has nothing to switch says so with an empty method; a silent default would hide the defect this version fixes. Cost if wrong: one line in each backend.
- **Final review** (one fresh reviewer, Fable at high effort; it built the runtime and the tests outside Unity and ran its own scenarios and mutations). No critical finding and no defect in the state machine; one important, six minor.
  - *Important:* the changelog told users of 0.1.0 to add the manifest lines and did not say that they turn Crashlytics off for every player until the game's backend turns it on. Changelog and QUICKSTART say so now.
  - *Minor, in the runtime:* a kill-switch turned off from inside a backend's call did not pause the rest of a flush (fixed after a failing test). A "no" from inside such a call still lets the event in hand reach the backends after it; left, since the call that carries it has begun.
  - *Minor, in the tests:* nothing held that events wait for every backend, nor that a "no" clears the buffer (0.1.0's test of that name passed without it). Both have a test.
  - *Minor, in the samples and documents:* Adjust's start (above); what "started" means; the count, this plan's row in `docs/README.md`; that the provider's removal depends on the order in which manifests are merged, so the README says to look at the built app; the calling thread of `SetConsent`, and bootstraps that awaited `StartAsync` for Firebase's sake.
- **Final pass:** 23 single mutations over `AnalyticsService.cs`, all caught. An earlier round showed a call and a condition that did nothing (`TryFlushQueue` in `SetConsent`, `!IsStarted` in the single flight); they are gone. 62 analytics EditMode tests, no compile warning. Only this package's tests were run, since nothing depends on it; 956 EditMode in all follow from the counts of localization 0.4.1. The samples and the README's code compile with the real SDK assemblies. **Not run:** Firebase or Adjust themselves, on a phone or an iPhone; that waits for the first game that takes them in.
