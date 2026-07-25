# TK Energy

A time-regenerating counter resource: `Current` of `Max` units, one refilling per `regenInterval`
of wall-clock time, spent per action. Generic on purpose — present it as lives, energy, stamina or
tickets; the package owns the mechanism, your game names it. The meter is derived, not ticked: the
count is recomputed from the clock on every access, so hours spent with the app closed are accounted
for with no background work and no ticker.

## What's inside

| Module | Type | What it gives you |
| --- | --- | --- |
| Service | `EnergyService` | Plain class, no `MonoBehaviour`. `Current`/`Max`/`IsFull`, `CanSpend`/`TryConsume`, `Refill`/`RefillToMax`, the unlimited window (`GrantUnlimited`/`HasUnlimited`/`UnlimitedUntilUtc`), countdown reads (`TimeUntilNextUnit`/`TimeUntilFull`), `Refresh()`, and the `Changed` event. |
| Change event | `EnergyChange` | Readonly struct payload of `Changed`: `Previous`, `Current`, `Reason`, `Source`. |
| Change reason | `EnergyChangeReason` | `Consumed` / `Regenerated` / `Refilled` / `UnlimitedGranted` / `UnlimitedExpired`. |
| Persisted shape | `EnergyState` | The `ISaveSystem`-round-tripped state (`count`, `nextUnitAtUtcTicks`, `unlimitedUntilUtcTicks`) — you never construct this yourself; documented here only because it explains the persistence model below. |

## Install

**Requires `com.tk.core`** (used for `ISaveSystem`) — install it first if it isn't already in your
project:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.core
```

Then add this package via Package Manager → **Add package from git URL**:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.energy
```

Pinned to a released version:

```
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.energy#com.tk.energy/0.1.0
```

To see this package's EditMode tests in your own project's Test Runner, add
`"testables": ["com.tk.energy"]` to your project's `Packages/manifest.json` (alongside
`com.tk.core`'s entry, if you added that too).

## Quickstart

Construct one `EnergyService` per resource in your composition root and keep it — this package
never subscribes to anything itself, so every hookup below is your own game-side wiring:

```csharp
using TK.Energy;

var energy = new EnergyService(
    saveSystem: Context.SaveSystem,      // reuse the app's ISaveSystem — don't construct a second one
    max: 5,
    regenInterval: TimeSpan.FromMinutes(30));

int current = energy.Current;    // units available right now (regenerates lazily on read)
bool canPlay = energy.CanSpend(); // true if 1 unit is spendable (or an unlimited window is running)
bool spent = energy.TryConsume(); // spends 1 unit; false and no-op if short — not an error
energy.Refill(1, "ad");           // grant units; source is your own tag, forwarded on Changed
energy.GrantUnlimited(TimeSpan.FromHours(2), "iap");
```

### Consumer wiring (game-shikaku, reference)

```csharp
// composition root
_energy = new EnergyService(Context.SaveSystem, max: 5, regenInterval: TimeSpan.FromMinutes(30));
Context.OnAppFocus += hasFocus => { if (hasFocus) _energy.Refresh(); };
Context.OnGameEnded += result => { if (result == GameEndResult.Lose) _energy.TryConsume(); };

// gate: core 0.2.0's veto hook already exists for exactly this
protected override Awaitable<bool> OnBeforeLevelStartAsync(int levelIndex)
{
    if (_energy.CanSpend()) return CompletedAwaitable(true);
    _ = ShowOutOfEnergyPopupAsync();
    return CompletedAwaitable(false);
}

// refills
rewardedAdCompleted += () => _energy.Refill(1, "ad");
unlimitedPurchased  += () => _energy.GrantUnlimited(TimeSpan.FromHours(2), "iap");

// analytics, entirely game-side
_energy.Changed += change =>
    Analytics.LogEvent("energy_changed", ("reason", change.Reason), ("source", change.Source));
```

## How regeneration works

Persisted state is three fields: `count`, `nextUnitAtUtcTicks` (0 = nothing pending — the meter is
full) and `unlimitedUntilUtcTicks` (0 = no window running). Every read or mutation that depends on
time (`Current`, `IsFull`, `HasUnlimited`, `UnlimitedUntilUtc`, `TimeUntilNextUnit`, `TimeUntilFull`,
`CanSpend`, `TryConsume`, `Refill`, `RefillToMax`, `GrantUnlimited`, `Refresh`) calls a private
`Advance()` first, so the count is always brought up to date with the wall clock before anything
else happens — **derived from the clock, no background tick, offline time counted**: three hours
spent with the app closed are credited correctly on the very next read, with no work done while it
was closed. (`Max` is a plain constructor-fixed value and needs no such refresh.)

- **Leftover time carries.** When a unit regenerates, the anchor advances by exactly one
  `regenInterval` rather than restarting from "now" — so time already served past the unit boundary
  counts toward the next one instead of being discarded.
- **The anchor starts only when none is already pending.** Consuming, a partial `startingAmount`
  seed, or a `Refill` landing short of `Max` all leave the meter below `Max` — and a private
  `EnsureAnchorPending()` guard (called from the constructor, from `TryConsume`, and from `Refill`'s
  below-`Max` branch) starts the clock in exactly that case. This matters for correctness: if
  consuming always restarted a running anchor, losing three units in a row would cost
  `regenInterval × 3` before the first one came back, instead of one interval. The constructor's call
  is also persisted immediately — otherwise the anchor would restart from "now" on every launch, and
  a player who relaunches more often than `regenInterval` would never regenerate.
- **The anchor clears at `Max`** (a full meter has nothing pending), and re-establishes itself the
  next time something drops the count below `Max`.
- **A corrupted or tampered anchor is clamped**, never trusted outright: if the stored next-unit time
  is further out than `now + regenInterval`, it's reset to `now + regenInterval` — and that
  correction is persisted immediately, even on a read where no unit was actually credited. Without
  persisting the correction, a corrupt anchor would be re-clamped from scratch on every launch, and a
  player whose sessions are shorter than one interval would never regenerate — the exact lockout the
  clamp exists to prevent.
- **`TimeUntilNextUnit`** is `TimeSpan.Zero` when full, otherwise the remaining time to the anchor.
  **`TimeUntilFull`** is `TimeUntilNextUnit` plus one whole `regenInterval` for every additional unit
  still missing beyond the next one.
- **A loaded save is sanitized.** If either persisted tick field is outside `DateTime`'s valid range
  (a corrupt or tampered value), it's discarded back to 0 rather than used — this is what stops a
  tampered save from granting a never-expiring unlimited window (constructing a `DateTime` from an
  out-of-range tick value would also throw, so discarding is the safe direction either way).

### Unlimited window

`GrantUnlimited(duration, source)` starts a window, or — if one is already running — extends it by
adding `duration` on top of its current expiry rather than restarting from now. While a window is
active, `CanSpend` is always `true` and `TryConsume` succeeds without decrementing `Current`.
Everything else keeps working underneath it: regeneration still runs and `Refill` still adds units,
so a window that expires on a partly-filled meter leaves a sane state, and `TimeUntilNextUnit` keeps
reporting the real regen countdown rather than hiding it. Expiry is detected lazily on the next read
(any public member) and raises `Changed` with `EnergyChangeReason.UnlimitedExpired`.

### No ticker by design

The package ships no countdown UI and runs no coroutine or `Update`. Poll `TimeUntilNextUnit` from
your own UI — a few lines is enough:

```csharp
void Update()
{
    var remaining = energy.TimeUntilNextUnit;
    countdownLabel.text = remaining > TimeSpan.Zero ? remaining.ToString(@"mm\:ss") : "Full";
}
```

## Cheat resistance

Stated honestly: the anchor clamp and the `Max` cap are the package's **only** built-in defenses, and
they do **not** stop a player who moves the device clock forward, banks the regenerated units, and
moves the clock back — no purely local scheme can catch that. The package is deliberately **not
server-authoritative**.

Two mitigations exist, and both are game-side:

- **Inject an NTP-backed clock.** The `utcNow` constructor parameter is exactly this seam — sync once
  against a time server, then advance from `Time.realtimeSinceStartup` so changing the device clock
  doesn't move game time:

  ```csharp
  var energy = new EnergyService(Context.SaveSystem, max: 5, regenInterval: TimeSpan.FromMinutes(30),
      utcNow: () => NtpTimeProvider.UtcNow);
  ```

- **Pass an encrypting or signing `ISaveSystem`.** The service persists through whatever `ISaveSystem`
  you construct it with — an implementation that encrypts or signs its payload makes the save itself
  harder to hand-edit.

Neither is shipped by this package (the first would make it network-dependent and untestable; the
second is a property of your save backend, not this service), but the seams for both already exist.

## Testing

The package ships 52 EditMode tests — `EnergyDataTypeTests` (2), `EnergyServiceTests` (20),
`EnergyRegenTests` (11), `EnergyUnlimitedTests` (19) — covering persistence round-trips (including an
app-closed-for-hours simulation via an injected clock), the anchor rules above, `Refill`/`RefillToMax`
clamping, the unlimited window, and `Changed` event correctness. All run with an injected clock, so
nothing waits on real time. Add `"testables": ["com.tk.energy"]` to your project's manifest (see
Install above) to run them from your own Test Runner.

## Gotchas

- **`Max` is fixed at construction.** There is no setter in v1 — a meter-upgrade feature ("+1 life")
  needs a new `EnergyService` (or a future package version); see the ROADMAP.
- **`CanSpend` never throws; `TryConsume`/`Refill`/`GrantUnlimited` do on a negative argument.**
  `CanSpend` checks `amount < 0` before the unlimited-window branch and simply returns `false` — it
  will never hand back a `true` that `TryConsume` would then throw on. But calling `TryConsume` or
  `Refill` directly with a negative amount throws `ArgumentOutOfRangeException` regardless of window
  state; gate with `CanSpend` first rather than trusting a raw negative through.
  `GrantUnlimited(duration)` likewise throws if `duration` isn't positive.
- **Running out is not an error.** `TryConsume` returns `false` and changes nothing when short —
  nothing is logged. Gate with `CanSpend` first if you want to avoid the call entirely.
- **Distinct `saveKey`s give you independent resources** from the same package — construct a second
  `EnergyService` with a different `saveKey` for a second counter (e.g. lives + tickets).
- **The package never touches `TK.Core.App`.** It has no opinion on app focus or level gating — wire
  `Refresh()` to your own resume hook and `CanSpend`/`TryConsume` to your own level-start/loss hooks
  (see Consumer wiring above).
- **No countdown ticker ships in v1.** Poll `TimeUntilNextUnit` yourself (see above); a ref-counted
  ticker helper is recorded in the ROADMAP, gated on a second consumer wanting the same loop.
