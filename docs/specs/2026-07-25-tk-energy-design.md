# com.tk.energy 0.1.0 — Design: time-regenerating counter resource

Approved by Tolgahan 2026-07-25. Trigger: game-shikaku is adding a life system, so the ROADMAP's
long-parked `com.tk.lives` candidate ("build only when a second game actually needs it") now has a
real consumer. Reference material reviewed during the brainstorm: the BT5 project's `LifeManager` /
`EternalLifeManager` / `NtpTimeProvider` (functionally strong, but game-specific and not
UPM-shaped) — what was adopted from them, and what was deliberately not, is recorded below.

## Locked decisions

1. **Generic counter resource, not "lives".** One mechanism: an integer count with a max, refilling
   one unit per fixed interval of wall-clock time, consumed per action, capped, with an optional
   unlimited window. "Lives", "energy", "stamina", "tickets" are the same mechanism under different
   skins — the package owns the mechanism, the game names it. API stays neutral
   (`Current`/`Max`/`TryConsume`/`Refill`).
2. **Package name `com.tk.energy`.** Weighed against `com.tk.lives` (most concrete but the narrowest
   read — wrong for a game that calls it energy) and `com.tk.regen` (skin-neutral but vague about
   *what* regenerates). "Energy" is the familiar F2P term for a play-gating resource that refills
   over time, and is neutral enough that a game can present it as hearts.
3. **Depends on `com.tk.core`** (`TK.Core.Save` only — same asmdef reference shape as `com.tk.iap`).
   The state is package-owned domain state, not a settings toggle, so it persists through the
   injected `ISaveSystem` — the suite convention already used by `LevelProgressService` and iap
   entitlements. Rejected: standalone (haptics-style), which would make every consumer rebuild
   persistence plumbing the core already provides.
4. **Pure service, no presentation.** `EnergyService` plus its clock/persistence seams. No
   MonoBehaviour, no GameObject creation, no UI, no countdown ticker. Gating and display are game
   composition.
5. **No wiring to other packages.** The package never subscribes to `OnGameEnded`, rewarded ads, or
   IAP. Those are one-line game-side hookups (see Consumer wiring), keeping the package free of
   `com.tk.ads` / `com.tk.iap` dependencies.

## Adopted from the BT5 reference

- **Regen anchor is only set when none is pending.** BT5's `SetNextLifeRegenerationTime` sets the
  next-unit time only `if (NextLifeTime <= UtcNow)`. Without this the package is outright *wrong*:
  losing three units in a row would restart the timer each time, so the player waits 3 × interval
  for the first unit instead of one. Correctness, not preference.
- **Anchor clamp.** A persisted next-unit time further out than `now + interval` is clamped to
  `now + interval`. Guards against a corrupted or tampered save locking the player out forever.
- **Refill source tag.** `Refill(amount, source)` carries an optional origin string
  (`"ad"`, `"iap"`, `"time"`, `"coins"`) surfaced on the change event. The package does **not**
  depend on analytics — the game forwards it to its own. Adopted now because adding it later would
  break the event signature, and "where do units come from" is the question a play-gating resource
  exists to answer.
- **NTP clock pattern documented, not shipped.** BT5's `NtpTimeProvider` (syncs once against
  `time.google.com`, then advances via `Time.realtimeSinceStartup`, so changing the device clock
  does not move game time) is the real defense against clock tampering. It is a self-bootstrapping
  MonoBehaviour singleton doing UDP I/O — embedding it would make this package network-dependent
  and untestable. Instead the injected `utcNow` seam accepts exactly this: the README shows
  `utcNow: () => NtpTimeProvider.UtcNow` as the recommended hardening, and states plainly what the
  built-in defense does and does not cover.

**Deliberately not adopted:** BT5's ref-counted per-second countdown ticker
(`IncreaseTimerNeed`/`DecreaseTimerNeed` + a spawned `Timer` MonoBehaviour). It exists because that
service must *push* remaining time to UI; here `TimeUntilNextUnit` is *pulled*, so a game's own
`Update` covers it in a few lines. Recorded in ROADMAP as trigger-gated: promote a ticker helper
when a second consumer has written the same loop (the same promotion discipline that produced the
core 0.3.0 tab bar).

**Counter-example noted:** BT5's `LoseLife()` logs an *error* when no lives remain. Running out is
normal, not a fault. `TryConsume` returns `false` silently; callers gate with `CanSpend` first.

## Components

### `EnergyService` (plain class, namespace `TK.Energy`)

```csharp
public EnergyService(
    ISaveSystem saveSystem,
    int max,
    TimeSpan regenInterval,
    string saveKey = "energy",
    Func<DateTime> utcNow = null,   // default: () => DateTime.UtcNow
    int? startingAmount = null);    // null = start full on first run; clamped to 0..max

public int Current { get; }                      // derived from the wall clock on read
public int Max { get; }
public bool IsFull { get; }
public bool HasUnlimited { get; }
public DateTime? UnlimitedUntilUtc { get; }
public TimeSpan TimeUntilNextUnit { get; }       // Zero when full
public TimeSpan TimeUntilFull { get; }           // Zero when full

public bool CanSpend(int amount = 1);            // true while unlimited, regardless of Current
public bool TryConsume(int amount = 1);          // no-op + true while unlimited; false if short
public void Refill(int amount, string source = null);
public void RefillToMax(string source = null);
public void GrantUnlimited(TimeSpan duration, string source = null);  // extends if already active
public void Refresh();                           // recompute + raise Changed if anything moved

public event Action<EnergyChange> Changed;
```

`EnergyChange` is a small readonly struct: `Previous`, `Current`, `Reason`
(`Consumed` / `Regenerated` / `Refilled` / `UnlimitedGranted` / `UnlimitedExpired`) and `Source`
(the caller's tag, null for regen).

### Regen model — lazy, no background tick

Persisted state is three fields: `count`, `nextUnitAtUtcTicks` (0 = none pending), and
`unlimitedUntilUtcTicks` (0 = none). Ticks (`long`) rather than `DateTime` so the value survives
any `ISaveSystem` JSON implementation unambiguously.

Every read recomputes:

1. If `count >= max` or no anchor is pending → nothing regenerates.
2. Otherwise, while `now >= nextUnitAt` and `count < max`: `count++`, and advance the anchor by one
   interval — so leftover time carries into the next unit instead of being discarded.
3. On reaching `max`, the anchor is cleared (a full meter has no pending unit).
4. Clamp: if the loaded anchor is later than `now + regenInterval`, it is reset to
   `now + regenInterval` — **and that rewrite is persisted even when no unit was credited**
   (amended 2026-07-25, Task 3 review). Without persisting, a corrupt anchor is re-clamped from
   scratch on every launch, so a player whose sessions are shorter than one interval never
   regenerates — the exact lockout the clamp exists to prevent.

Consuming sets the anchor to `now + regenInterval` **only if none is pending** (adopted rule
above). This is all pure arithmetic over injected time — fully unit-testable with no waiting.

**Anchor establishment is not consumption's job alone** (amended 2026-07-25, after the Task 2
review found a deadlock in the original draft). The class invariant is *count < max implies a
pending anchor*, and three paths reach a sub-max meter without ever consuming: a first-run
`startingAmount` below max, a `Refill` landing short of max on an anchorless state, and a shipped
game raising `max` in an update so every previously-full save loads as sub-max. If only
`TryConsume` ever set the anchor, such a meter would never regenerate — and at
`startingAmount: 0` it would be *unrecoverable*, since escaping requires a spend and spending
requires units. One guarded helper therefore starts the clock at every site that can leave the
meter below max: the constructor (persisting the result — otherwise the anchor restarts on each
launch and a player who relaunches more often than the interval never regenerates), `TryConsume`,
and `Refill`.

The app being closed is irrelevant: the count is a function of the clock and the stored anchor, so
three hours offline yields the correct number on the next read. `Refresh()` exists only so a game
can force a `Changed` on resume (e.g. from `AppContext.OnAppFocus`) to repaint UI; the arithmetic
itself needs no prompting. This is why the package references `TK.Core.Save` only and never
`TK.Core.App` — the focus hookup is one game-side line, matching how iap avoids depending on the
app module.

### Unlimited window

While active: `CanSpend` is always true and `TryConsume` succeeds without decrementing (BT5's
eternal-life semantics). Everything else keeps its normal meaning — regen continues underneath and
`Refill` still adds units, so a window that expires on a partly-filled meter leaves a sane state,
and `TimeUntilNextUnit` keeps reporting the real regen countdown rather than hiding it.
`GrantUnlimited` on an already-active window extends it. Expiry is detected lazily on the next read
and raises `Changed` with `UnlimitedExpired`.

## Persistence & cheat resistance

State saves through `ISaveSystem` under `saveKey` after every mutation. Distinct keys give a game
several independent resources (lives + tickets) from the same package.

Client-side defenses are the anchor clamp and the cap. They do **not** stop a determined player who
moves the device clock forward, banks regenerated units, and moves it back — no purely local scheme
can. Two documented mitigations, both game-side by design: inject an NTP-backed `utcNow` (BT5's
provider fits the seam as-is), and/or pass an `ISaveSystem` implementation that encrypts or signs
its payload (BT5 wraps values in `SafeInt` + obfuscated PlayerPrefs). The package is explicitly not
server-authoritative, and the README says so.

A loaded save's `nextUnitAtUtcTicks`/`unlimitedUntilUtcTicks` are also range-checked against
`DateTime`'s valid range and discarded to 0 if outside it — but that guard exists because
constructing a `DateTime` from an out-of-range tick would throw, not as a tamper defense: an
**in-range** hand-edited value (e.g. an `unlimitedUntilUtcTicks` decades in the future) passes
through verbatim. Only the encrypting/signing `ISaveSystem` mitigation above defends against that.

## Consumer wiring (game-shikaku, reference)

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

## Untouched

`com.tk.core`, `com.tk.ads`, `com.tk.iap`, `com.tk.analytics` — zero changes. This is a new,
additive package.

## Verification

- **Harness (EditMode), all with an injected clock — no real waiting:** partial-interval progress;
  multiple units across a long gap; stopping at max; leftover time carrying to the next anchor;
  anchor cleared at full; anchor set on consume only when none pending (the three-consecutive-losses
  case); anchor clamp on a corrupted future value; `TryConsume` short → false with no mutation;
  `Refill` clamped to max; unlimited window (consume is a no-op, extension stacks, expiry restores
  normal behavior, regen continues underneath); `Changed` fires once per real transition with the
  right `Reason`/`Source`; persistence round-trip through `FakeSaveSystem` including an
  app-closed-for-hours simulation; two services on distinct `saveKey`s stay independent; first-run
  seeding (default full vs. an explicit `startingAmount`, clamped).
- **PlayMode / consumer (game-shikaku):** lose → decrement, wait → regenerate, rewarded-ad refill,
  unlimited window blocks consumption, and a real close-and-reopen with wall-clock time passing.

## Versioning

New package `com.tk.energy` **0.1.0**; single dependency `com.tk.core` (Save module). Eleventh
package in the suite.

## Deferred (recorded, trigger-gated)

- **Per-second countdown ticker helper** — promote when a second consumer writes the same UI loop.
- **Mutable `Max`** (meter upgrades) — additive when a game wants it; `Max` is constructor-fixed in v1.
- **Server-authoritative validation** — out of scope; the package is a local mechanism.
