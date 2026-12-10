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
https://github.com/tolgakurtdere/unity-packages.git?path=Packages/com.tk.energy#com.tk.energy/0.1.1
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

**Where you spend is a design decision, not a default.** The `OnGameEnded(Lose)` hookup above is the
simplest one — a run ends in failure, a unit burns — and it is right for a game where a failed level
is simply over. It is wrong as soon as the game has a paid continue or play-on: the player pays to
keep going, the run has not ended, and charging again on the eventual loss burns two units for one
attempt. That was the first consumer's finding (game-shikaku, 2026-07-27), and the fix is game-side:
spend where *your* game decides an attempt is consumed — on level entry, on the first failure only,
or after a continue is declined. The package deliberately subscribes to nothing, so this stays your
call.

Two other things the first integration hit, both worth designing for up front:

- **A veto that shows a popup must leave a way out.** `OnBeforeLevelStartAsync` returning `false`
  cancels the entry; if the popup can be dismissed without either a refill or a route back to the
  menu, the player is stuck staring at a level they cannot enter. Wire dismiss → menu, and after a
  refill re-enter through your normal play verb rather than resuming the vetoed call.
- **A rewarded-ad refill and the gate are separate steps.** `Refill` grants the unit; it does not
  retry the entry.

### Constructor

| Parameter | Default | Precondition / behavior |
| --- | --- | --- |
| `saveSystem` | *(required)* | Throws `ArgumentNullException` if null. Reuse the app's one `ISaveSystem` instance — don't construct a second one. |
| `max` | *(required)* | Throws `ArgumentOutOfRangeException` if `< 1`. Fixed for the life of the service — no setter in v1. |
| `regenInterval` | *(required)* | Throws `ArgumentOutOfRangeException` if `<= TimeSpan.Zero`. Wall-clock time per regenerated unit. |
| `saveKey` | `"energy"` | Distinct keys give a game several independent resources from the same package. Two `EnergyService`s constructed with the **same** key are two independent **in-memory** copies of the same save slot, not a shared one — whichever saves last simply overwrites the other (last-write-wins), so don't do this by accident. |
| `utcNow` | `null` → `() => DateTime.UtcNow` | Clock seam. Inject an NTP-backed provider to harden against device-clock tampering (see Cheat resistance below). |
| `startingAmount` | `null` → starts full | Clamped to `0..max`. Honoured **only on first run**: once a save exists under `saveKey`, `Load` returns the saved state early, so changing `startingAmount` in a later update is a silent no-op for existing players — it only affects players who install after the change. |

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
- **A read is not always pure.** Every getter above calls `Advance()` first, so any of them —
  `Current`, `IsFull`, `TimeUntilNextUnit`, `TimeUntilFull`, `CanSpend`, not just the mutating
  methods — can persist through `ISaveSystem` and raise `Changed` synchronously, on a plain read,
  with no state change from your side. This isn't only true for unlimited-window expiry (below); a
  pending regeneration crossing its anchor on the very read that observes it does the same. Avoid
  re-entering the service from inside a `Changed` handler (e.g. calling back into this
  `EnergyService` while handling a `Changed` raised by that same `Advance()`) — doing so partway
  through an expiry-triggered raise can interact badly with the anchor clamp.
- **`TimeUntilNextUnit`** is `TimeSpan.Zero` when full, otherwise the remaining time to the anchor.
  **`TimeUntilFull`** is `TimeUntilNextUnit` plus one whole `regenInterval` for every additional unit
  still missing beyond the next one.
- **A loaded save is range-checked, nothing more.** If either persisted tick field is outside
  `DateTime`'s valid range, it's discarded back to 0 rather than used — because constructing a
  `DateTime` from an out-of-range tick value would throw, discarding is the only safe direction.
  This is **not** a tamper defense: a hand-edited, **in-range** far-future value (e.g.
  `unlimitedUntilUtcTicks` set to a date decades out) passes through unchanged and grants free play
  until then. Stopping that needs an encrypting or signing `ISaveSystem` (see Cheat resistance
  below), not this check.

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

Moving the clock **back** has two effects of its own:

- **An unlimited window stretches.** `GrantUnlimited` stores the window's absolute end time, and the
  window ends only when the clock reaches it; nothing clamps it. Grant 15 minutes, set the clock back a
  year, and the window runs for a year of real time.
- **Regeneration can be banked the other way round.** The anchor clamp, which keeps a clock set back
  from locking the player out, moves the next unit to one interval after the earlier time and saves
  it; setting the clock forward again then refills up to `Max`, the same gain as a forward roll.

A regeneration cheat gains at most `Max` units per jump; the window's gain has no limit. The NTP clock
below closes both, as long as the provider never falls back to the device clock (for example when it
cannot sync, offline at launch).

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

The package ships 54 EditMode tests — `EnergyDataTypeTests` (2), `EnergyServiceTests` (20),
`EnergyRegenTests` (11), `EnergyUnlimitedTests` (21) — covering persistence round-trips (including an
app-closed-for-hours simulation via an injected clock), the anchor rules above, `Refill`/`RefillToMax`
clamping, the unlimited window, and `Changed` event correctness. All run with an injected clock, so
nothing waits on real time. Add `"testables": ["com.tk.energy"]` to your project's manifest (see
Install above) to run them from your own Test Runner.

## Gotchas

- **`Max` is fixed at construction.** There is no setter in v1 — a meter-upgrade feature ("+1 life")
  needs a new `EnergyService` (or a future package version); see the ROADMAP.
- **`CanSpend` never throws; `TryConsume`/`Refill`/`GrantUnlimited` do on an invalid argument.**
  `CanSpend` checks `amount < 0` before the unlimited-window branch and simply returns `false` — it
  will never hand back a `true` that `TryConsume` would then throw on. But calling `TryConsume` or
  `Refill` directly with a negative amount throws `ArgumentOutOfRangeException` regardless of window
  state; gate with `CanSpend` first rather than trusting a raw negative through.
  `GrantUnlimited(duration)` likewise throws if `duration` isn't positive — zero included, not just
  negative.
- **Running out is not an error.** `TryConsume` returns `false` and changes nothing when short —
  nothing is logged. Gate with `CanSpend` first if you want to avoid the call entirely. Symmetrically,
  a `Refill` that moves nothing (a zero amount, or any amount on an already-full meter) raises
  nothing either — gate on `IsFull` first if you need to detect that case yourself.
- **Distinct `saveKey`s give you independent resources** from the same package — construct a second
  `EnergyService` with a different `saveKey` for a second counter (e.g. lives + tickets).
- **`Refresh()` is optional.** Every read is already lazy and self-updating, so nothing requires
  calling it. It exists for the case where you want a `Changed` notification without needing a
  return value (e.g. repainting UI on app resume), and — like every other member — it raises
  `Changed` only when time actually moved something; calling it when nothing changed is a silent
  no-op.
- **The package never touches `TK.Core.App`.** It has no opinion on app focus or level gating — wire
  `Refresh()` to your own resume hook and `CanSpend`/`TryConsume` to your own level-start/loss hooks
  (see Consumer wiring above).
- **No countdown ticker ships in v1.** Poll `TimeUntilNextUnit` yourself (see above); a ref-counted
  ticker helper is recorded in the ROADMAP, gated on a second consumer wanting the same loop.
