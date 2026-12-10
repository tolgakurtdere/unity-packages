# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.1] - 2026-12-10

### Documentation

- The README's Cheat resistance section names what moving the device clock **back** does: an
  unlimited window keeps its absolute end time, so with the clock set back a year a 15-minute window
  runs for a year of real time (its gain has no limit), and the anchor clamp lets a back-then-forward
  roll refill up to `Max`. The NTP clock seam closes both, as long as the provider never falls back to
  the device clock. The README's install pin is now 0.1.1. No code change.

## [0.1.0] - 2026-07-25

First release. A time-regenerating counter resource — lives, energy, stamina or tickets, depending
on what your game calls it. Approved design: `docs/specs/2026-07-25-tk-energy-design.md`. The
ROADMAP candidate `com.tk.lives` was renamed on the way in: the mechanism is skin-neutral, so the
package is too.

### Added

- **`EnergyService`** — plain class, no MonoBehaviour: `Current` / `Max` / `IsFull`, `CanSpend`,
  `TryConsume`, `Refill(amount, source)`, `RefillToMax(source)`, `GrantUnlimited(duration, source)`,
  `TimeUntilNextUnit`, `TimeUntilFull`, `Refresh()`, and a `Changed` event carrying
  `EnergyChange { Previous, Current, Reason, Source }`.
- **Wall-clock regeneration with no background tick.** The count is derived on access from the
  stored count plus a next-unit anchor, so hours spent with the app closed are credited on the next
  read. Leftover time carries into the next unit instead of being discarded, and consuming starts
  the clock only when nothing is already pending — otherwise N losses in a row would cost
  interval × N before the first unit returned.
- **Unlimited window** — `GrantUnlimited` covers play without spending, stacks when granted again,
  and expires lazily; regeneration and refills continue underneath it.
- **Seams instead of dependencies.** Persistence goes through core's `ISaveSystem` (distinct
  `saveKey`s give a game several independent resources); time comes from an injected
  `Func<DateTime>` that defaults to `DateTime.UtcNow` and accepts an NTP-backed provider for
  hardening. The package references `TK.Core.Save` only — never the App module, ads, IAP or
  analytics. Consuming on loss, gating level entry, refilling from a rewarded ad and reporting to
  analytics are all one-line game-side wiring.

### Notes

- Client-side cheat resistance is a corrupted-anchor clamp plus the cap. It does not defeat a
  device-clock roll-forward; the README documents the NTP clock and encrypted-save mitigations.
  The package is deliberately not server-authoritative. Loaded save ticks are also range-checked
  (an out-of-range value is discarded to 0), but that is a load-time safety check, not a tamper
  defense — an in-range hand-edited value (e.g. a far-future unlimited-window expiry) passes
  through unchanged and needs the encrypted-save mitigation above.
- No countdown ticker ships in v1: `TimeUntilNextUnit` is polled by your own UI. A ref-counted
  ticker helper is recorded in the ROADMAP, gated on a second consumer wanting the same loop.
