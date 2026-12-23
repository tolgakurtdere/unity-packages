# TK Analytics

Backend-agnostic analytics façade: log events, revenue, and user properties through one API that
fans out to any backend (Firebase, Adjust, …), with a consent gate that covers the backends themselves
and loss-free pre-init buffering.
Unifies the `com.tk.iap` / `com.tk.ads` monetization event stream through a single pipeline.

## What's inside

| Module | Location | What it gives you |
| --- | --- | --- |
| Service | `Runtime/AnalyticsService.cs` | `AnalyticsService` — the multi-backend engine. Fans every op out to all backends, gates dispatch on enabled/consent/started, buffers what can't dispatch yet (in order, params preserved), starts no backend before the consent, tells the started ones whether they may collect, and isolates each backend call in try/catch. |
| Interface | `Runtime/IAnalytics.cs` | `IAnalytics` — the API surface: `LogEvent`, `LogPurchase`, `LogAdRevenue`, `SetUserProperty`, `SetUserId`, `SetConsent`, `Flush`, `StartAsync`, and an `IsEnabled` kill-switch. |
| Static façade | `Runtime/Analytics.cs` | `Analytics` — ambient access point (`SetInstance` + the log verbs) so you can log from anywhere. Null-safe: no-ops (one editor warning) until an instance is set. |
| Values | `Runtime/AnalyticsParam.cs`, `AnalyticsEvent.cs` | `AnalyticsParam` — allocation-free typed (String/Long/Double/Bool) parameter via static factories; `AnalyticsEvent` — a name plus its parameters. |
| Revenue | `Runtime/Revenue/` | `AnalyticsPurchase` / `AnalyticsAdRevenue` — neutral, package-owned revenue records (no vendor or IAP/Ads types leak into the API). |
| Seam + backend | `Runtime/Seams/`, `Runtime/Backends/` | `IAnalyticsBackend` — the single interface a backend implements (must not throw). Ships one built-in backend, `ConsoleAnalyticsBackend`; Firebase/Adjust are samples. |

## Install

No scoped registry and no dependencies — this package is install-by-git-URL only. Add it via Package
Manager → **Add package from git URL**:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.analytics
```

Pinned to a released version:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.analytics#com.tk.analytics/0.2.1
```

The Firebase/Adjust backend adapters and the IAP/Ads bridges ship as **samples** (they reference
those SDKs/packages), so nothing here forces a dependency on you — import the `Integration Examples`
sample and adapt only what you use. To see this package's EditMode tests in your own project's Test
Runner, add `"testables": ["com.tk.analytics"]` to your project's `Packages/manifest.json`.

## Quickstart

```csharp
var analytics = new AnalyticsService(new IAnalyticsBackend[] { new ConsoleAnalyticsBackend() });
Analytics.SetInstance(analytics);          // ambient access from anywhere

await analytics.StartAsync();              // ask for the start; does not wait for the consent
analytics.SetConsent(true);               // call after your consent flow: starts the backends, opens the gate

Analytics.LogEvent("level_start", AnalyticsParam.Long("level", 3));
```

`StartAsync` and `SetConsent(true)` are both required before a backend starts or anything dispatches.
The order doesn't matter: the later of the two starts the backends, and the buffer goes out once they
are ready. Everything logged before then is buffered, not lost.

## Consent & buffering

Log calls are gated on three conditions — **started** (every backend has started), **enabled**
(`IsEnabled`), and **consent** — and the consent state drives what happens to what can't dispatch:

| Consent | Your events | The backends |
| --- | --- | --- |
| `Unknown` (default) | Buffered in order (GDPR-safe: nothing is sent before a decision). | None starts. |
| `Granted` | Dispatched live; on the transition the whole buffer goes out in order, parameters intact. | Start if `StartAsync` was called, and are told to collect. |
| `Denied` | The buffer is cleared and new ops are dropped, never sent. | None starts; the started ones are told to stop collecting. |

`IsEnabled` is a runtime kill-switch orthogonal to consent: setting it `false` drops new ops, pauses
the flush (the buffer is kept) and tells the started backends to stop collecting; setting it back
`true` resumes. Use it to hard-stop analytics without touching the user's consent choice.

**What a backend gathers by itself.** An SDK such as Firebase logs first opens, sessions and screens
without being asked, so holding your events back is not enough. The service calls every started
backend's `SetCollectionEnabled`: on while the consent is granted **and** `IsEnabled` is true, off
otherwise. A backend hears the state in force right after it has started, "off" included (Firebase
keeps the switch between launches), and then every change, always before the events that follow it.

**No backend starts before the consent.** `StartAsync` never waits for it: without a consent it returns
a completed task, and `SetConsent(true)` starts the backends at that moment. To wait for them after
that, await `StartAsync()` again; it returns the start under way. `AnalyticsService.IsStarted` (not on
`IAnalytics`) turns true once all of them have started. If the player takes the consent back in the
middle of a start, the backends that have not begun stay off until the next `SetConsent(true)`. Each
one is initialized once per session. `IsEnabled = false` does not hold a start back: with the consent
granted the backends start and are told "off" at once.

The service can only hold back what it starts. An SDK that starts elsewhere (your own bootstrap, a
prefab, Android's manifest) has to wait for the consent there; for Firebase, read on.

## Firebase and the player's consent

**On Android Firebase starts with the app, before any C# code.** Its library adds a content provider
(`FirebaseInitProvider`) to your manifest, and Android runs that first. Add these lines inside
`<application>` in `Assets/Plugins/Android/AndroidManifest.xml` (**Player Settings → Publishing
Settings → Custom Main Manifest**), with `xmlns:tools="http://schemas.android.com/tools"` on
`<manifest>`:

```xml
<!-- Nothing is collected until the service says so. -->
<meta-data android:name="firebase_analytics_collection_enabled" android:value="false" />
<meta-data android:name="firebase_crashlytics_collection_enabled" android:value="false" />
<!-- Firebase does not start with the app; the first C# call to it does, after the consent. -->
<provider
    android:name="com.google.firebase.provider.FirebaseInitProvider"
    android:authorities="${applicationId}.firebaseinitprovider"
    tools:node="remove" />
```

The two values alone do not keep Firebase quiet:

- Firebase still starts, and its other products go by switches of their own. Cloud Messaging, for one,
  registers the device with Google at the start (`firebase_messaging_auto_init_enabled`).
- Firebase keeps the last value it was told between launches, and that one wins over the manifest. Take
  a player who said yes in an earlier launch and says no in this one before any backend has started:
  the service does not start Firebase to say no, so a Firebase that started by itself goes on collecting.

Look at the built app once: `FirebaseInitProvider` must not be in its merged manifest (Android Studio's
APK Analyzer shows it).

With the provider removed, Firebase does not run, and so sends Google nothing, until the consent. The
price: Crashlytics does not record a crash that comes before Firebase starts. If the game uses Cloud
Messaging, test a push that arrives while the app is closed.

**On iOS** Firebase starts with the first C# call to it, so there is nothing to remove. The same two
values go into `Info.plist` as `FIREBASE_ANALYTICS_COLLECTION_ENABLED` and
`FirebaseCrashlyticsCollectionEnabled`, both `false` (from a `[PostProcessBuild]` script, with Unity's
`PlistDocument`).

**Crashlytics has a switch of its own**, which `SetAnalyticsCollectionEnabled` does not touch. With the
values above it reports nothing until you turn it on, so add it to your copy of the Firebase sample:

```csharp
public void SetCollectionEnabled(bool enabled)
{
    FirebaseAnalytics.SetAnalyticsCollectionEnabled(enabled);
    Crashlytics.IsCrashlyticsCollectionEnabled = enabled;   // using Firebase.Crashlytics;
}
```

Crashlytics keeps its value between launches too, and turning it off applies from the next launch. While
it is off, reports stay on the device and go out if it is turned on later.

**Anything else that uses Firebase starts it as well**, such as Remote Config or a reporter that logs
straight to Firebase. Have it wait for the consent, or accept that Firebase runs from then on.

## Backends

`AnalyticsService` fans every operation out to all backends and isolates each call in try/catch, so
one throwing backend never blocks the others (the exception is logged and the rest still run). Write
your own by implementing `IAnalyticsBackend`:

```csharp
public sealed class MyBackend : IAnalyticsBackend
{
    public string Name => "MyBackend";
    public Task InitializeAsync() => Task.CompletedTask;     // start the SDK; called after the consent
    public void SetCollectionEnabled(bool enabled) { /* what the SDK gathers by itself, on or off */ }
    public void LogEvent(AnalyticsEvent evt) { /* map evt.Parameters, must not throw */ }
    public void LogPurchase(AnalyticsPurchase p) { /* map to a native purchase/revenue call */ }
    public void LogAdRevenue(AnalyticsAdRevenue a) { /* map to a native ad-revenue call */ }
    public void SetUserProperty(string key, string value) { }
    public void SetUserId(string userId) { }
    public void Flush() { }
}
```

A backend **must not throw** (the service catches and logs, but fail safe on your side too). One with
no native revenue API can map `LogPurchase`/`LogAdRevenue` onto a `LogEvent` internally; one that
doesn't care about a call simply no-ops. Leave `SetCollectionEnabled` empty only if the SDK gathers
nothing by itself. See the `Integration Examples` sample for real `FirebaseAnalyticsBackend` and
(selective) `AdjustAnalyticsBackend` adapters.

## Monetization bridges

`com.tk.iap`'s `IPurchaseReporter` and `com.tk.ads`'s `IAdRevenueReporter` are natural producers —
the `Integration Examples` sample ships one-line bridges that forward them into analytics:

```csharp
iapOptions.Reporter        = new AnalyticsPurchaseReporter(analytics);
adsOptions.RevenueReporter = new AnalyticsAdRevenueReporter(analytics);
```

This package has **no dependency** on iap/ads — the bridges are samples you copy into a project that
has all three. They're the "one analytics pipeline for everything" alternative to iap/ads' own
direct-to-Firebase reporter samples: use those to report straight to Firebase, or use these to fan
the same purchase/revenue events out to every configured analytics backend at once. Wire one path per
producer, not both. A reporter that logs straight to Firebase does not pass through this package's
consent gate.

## Revenue

`LogPurchase(AnalyticsPurchase)` and `LogAdRevenue(AnalyticsAdRevenue)` take neutral, package-owned
structs (no vendor or IAP/Ads types in the API) — each backend maps them onto its native revenue API:
`FirebaseAnalyticsBackend` emits a GA4 `purchase` / `ad_impression` event, `AdjustAnalyticsBackend`
calls `AdjustEvent.SetRevenue` / `Adjust.TrackAdRevenue`. `AnalyticsPurchase.Price` is a `double`
(localized price) and the bridge converts from `com.tk.iap`'s `decimal`.

## Gotchas

- **Main-thread-affine.** The service holds no locks — call it from Unity's main thread. Background
  callers (e.g. an SDK callback on an arbitrary thread) must marshal to the main thread first.
- **The static `Analytics` façade no-ops until `SetInstance`.** Calls before an instance is set are
  dropped (with a one-time editor warning) so untested/isolated scenes never `NullReference` — wire
  `Analytics.SetInstance(...)` at bootstrap.
- **Call `StartAsync` + `SetConsent` at bootstrap.** Until both complete the gate, everything buffers;
  it's loss-free, but no backend starts and nothing reaches one until then. `await StartAsync()` alone
  does not mean that the backends run; `AnalyticsService.IsStarted` does.
- **`SetConsent(true)` can start the backends**, on the thread that calls it. A consent SDK that calls back
  on another thread has to be brought to the main thread first.
- **At-least-once purchase redelivery.** If you use the IAP bridge, `OnPurchaseConfirmed` can fire
  again for a transaction already reported (crash-recovery) — dedupe by `TransactionId` downstream
  before counting a paid conversion.
- **`params AnalyticsParam[]` allocates.** The array-based `LogEvent(name, params …)` overload
  allocates per call — fine at normal event frequency, but avoid it on a per-frame hot path.
