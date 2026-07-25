using System;
using TK.Core.Save;
using UnityEngine;

namespace TK.Energy
{
    /// <summary>
    /// A time-regenerating counter resource: <see cref="Current"/> of <see cref="Max"/> units,
    /// one refilling per <c>regenInterval</c> of wall-clock time, spent per action. Generic on
    /// purpose — present it as lives, energy, stamina or tickets. The meter is derived, not
    /// ticked: the count is recomputed from the clock on every access, so hours spent with the
    /// app closed are accounted for with no background work.
    /// Plain class: construct one in your composition root, keep it, and wire game events to it
    /// (this package never subscribes to anything itself).
    /// </summary>
    public sealed class EnergyService
    {
        private readonly ISaveSystem _saveSystem;
        private readonly string _saveKey;
        private readonly Func<DateTime> _utcNow;
        private readonly TimeSpan _regenInterval;
        private readonly EnergyState _state;

        /// <summary>Cap the meter refills to. Fixed for the life of the service.</summary>
        public int Max { get; }

        /// <summary>Raised once per real state movement, never for a no-op.</summary>
        public event Action<EnergyChange> Changed;

        /// <param name="saveSystem">Where the state persists. Package-owned domain state, not a settings toggle.</param>
        /// <param name="max">Cap, at least 1.</param>
        /// <param name="regenInterval">Wall-clock time per regenerated unit; must be positive.</param>
        /// <param name="saveKey">Distinct keys give a game several independent resources.</param>
        /// <param name="utcNow">Clock seam; defaults to <c>DateTime.UtcNow</c>. Inject an NTP-backed provider to harden against device-clock tampering.</param>
        /// <param name="startingAmount">First-run seed, clamped to 0..max. Null starts full.</param>
        public EnergyService(
            ISaveSystem saveSystem,
            int max,
            TimeSpan regenInterval,
            string saveKey = "energy",
            Func<DateTime> utcNow = null,
            int? startingAmount = null)
        {
            _saveSystem = saveSystem ?? throw new ArgumentNullException(nameof(saveSystem));
            if (max < 1) throw new ArgumentOutOfRangeException(nameof(max), "Max must be at least 1.");
            if (regenInterval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(regenInterval), "Regen interval must be positive.");

            Max = max;
            _regenInterval = regenInterval;
            _saveKey = saveKey;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _state = Load(startingAmount);
            // Persisting matters: without it the anchor would restart from "now" on every launch,
            // so a player who relaunches more often than regenInterval would never regenerate.
            if (EnsureAnchorPending()) Save();
        }

        /// <summary>Units available right now (regeneration since the last access included).</summary>
        public int Current
        {
            get
            {
                Advance();
                return _state.count;
            }
        }

        /// <summary>True when the meter is at <see cref="Max"/>.</summary>
        public bool IsFull
        {
            get
            {
                Advance();
                return _state.count >= Max;
            }
        }

        /// <summary>True while an unlimited window is running: play is covered without spending.</summary>
        public bool HasUnlimited
        {
            get
            {
                Advance();
                return _state.unlimitedUntilUtcTicks != 0;
            }
        }

        /// <summary>When the unlimited window ends, or null when none is running.</summary>
        public DateTime? UnlimitedUntilUtc
        {
            get
            {
                Advance();
                return _state.unlimitedUntilUtcTicks == 0
                    ? null
                    : new DateTime(_state.unlimitedUntilUtcTicks, DateTimeKind.Utc);
            }
        }

        /// <summary>
        /// Time until one more unit arrives; <see cref="TimeSpan.Zero"/> when the meter is full.
        /// Poll this from your own UI for a countdown — the package ships no ticker.
        /// </summary>
        public TimeSpan TimeUntilNextUnit
        {
            get
            {
                Advance();
                return RemainingToNextUnit();
            }
        }

        /// <summary>Time until the meter reaches <see cref="Max"/>; zero when it already has.</summary>
        public TimeSpan TimeUntilFull
        {
            get
            {
                Advance();
                if (_state.count >= Max) return TimeSpan.Zero;

                var missing = Max - _state.count;
                return RemainingToNextUnit() + TimeSpan.FromTicks(_regenInterval.Ticks * (missing - 1));
            }
        }

        /// <summary>True when <paramref name="amount"/> units could be spent right now.</summary>
        public bool CanSpend(int amount = 1)
        {
            Advance();
            // Validity first: a negative amount is never spendable, window or not — otherwise
            // the documented "gate with CanSpend, then TryConsume" pattern would hand callers a
            // true that TryConsume answers with an exception.
            if (amount < 0) return false;
            if (_state.unlimitedUntilUtcTicks != 0) return true;
            return _state.count >= amount;
        }

        /// <summary>
        /// Spends <paramref name="amount"/> units if they are available. Returns false and changes
        /// nothing when short — running out is a normal outcome, not an error, so nothing is logged.
        /// </summary>
        public bool TryConsume(int amount = 1)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");

            Advance();
            if (amount == 0) return true;
            // A running window covers play without touching the meter.
            if (_state.unlimitedUntilUtcTicks != 0) return true;
            if (_state.count < amount) return false;

            var previous = _state.count;
            _state.count -= amount;

            // Starts the clock only when nothing is pending: restarting a running regen on every
            // consume would make N losses in a row cost interval x N before the first unit returns.
            EnsureAnchorPending();

            Save();
            Raise(previous, EnergyChangeReason.Consumed, null);
            return true;
        }

        /// <summary>
        /// Grants units, clamped to <see cref="Max"/>. <paramref name="source"/> is your own tag
        /// (e.g. "ad", "iap") — it is passed through on <see cref="Changed"/> and reported nowhere
        /// by this package.
        /// </summary>
        public void Refill(int amount, string source = null)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");

            Advance();
            if (amount == 0) return;

            var previous = _state.count;
            // long arithmetic: amount is caller-supplied and only validated >= 0, so a huge value
            // (e.g. int.MaxValue) would overflow int addition and wrap negative, and a negative
            // count escapes every downstream guard and gets persisted, bricking the meter.
            _state.count = (int)Math.Min((long)_state.count + amount, Max);
            if (_state.count == previous) return;

            if (_state.count >= Max) _state.nextUnitAtUtcTicks = 0;
            else EnsureAnchorPending();

            Save();
            Raise(previous, EnergyChangeReason.Refilled, source);
        }

        /// <summary>Fills the meter to <see cref="Max"/>.</summary>
        public void RefillToMax(string source = null) => Refill(Max, source);

        /// <summary>
        /// Starts an unlimited window, or extends a running one by <paramref name="duration"/>.
        /// While it runs, play costs nothing; regeneration and refills carry on underneath.
        /// </summary>
        public void GrantUnlimited(TimeSpan duration, string source = null)
        {
            if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration), "Duration must be positive.");

            Advance();

            var from = _state.unlimitedUntilUtcTicks != 0
                ? new DateTime(_state.unlimitedUntilUtcTicks, DateTimeKind.Utc)
                : _utcNow();
            _state.unlimitedUntilUtcTicks = (from + duration).Ticks;

            Save();
            Raise(_state.count, EnergyChangeReason.UnlimitedGranted, source);
        }

        /// <summary>
        /// Recomputes the meter now, raising <see cref="Changed"/> if time moved it. The
        /// arithmetic is lazy anyway — this exists so a game can repaint UI on resume, e.g.
        /// <c>context.OnAppFocus += hasFocus =&gt; { if (hasFocus) energy.Refresh(); };</c>
        /// </summary>
        public void Refresh() => Advance();

        // Brings the meter up to date with the wall clock. Called at the top of every public
        // member: the count is a function of (stored count, stored anchor, now), so nothing has
        // to run while the app is closed. Persists and raises ONLY when something moved.
        private void Advance()
        {
            var now = _utcNow();

            // Tracked alongside anchorChanged below so expiry, the anchor clamp/clear, and a
            // regenerated count all fold into the same single Save() at the bottom of this method
            // — never more than one write per Advance() call, however many of the three moved.
            var unlimitedChanged = false;

            if (_state.unlimitedUntilUtcTicks != 0 && now.Ticks >= _state.unlimitedUntilUtcTicks)
            {
                _state.unlimitedUntilUtcTicks = 0;
                unlimitedChanged = true;
                Raise(_state.count, EnergyChangeReason.UnlimitedExpired, null);
            }

            if (_state.nextUnitAtUtcTicks == 0)
            {
                // Nothing regen-related pending: still persist an expiry detected just above,
                // since this early return is the only exit that reaches it.
                if (unlimitedChanged) Save();
                return;
            }

            var anchorChanged = false;

            // A save that claims the next unit is further out than one whole interval is corrupt
            // or tampered with; clamp it so the player can never be locked out permanently.
            var maxAnchorTicks = (now + _regenInterval).Ticks;
            if (_state.nextUnitAtUtcTicks > maxAnchorTicks)
            {
                _state.nextUnitAtUtcTicks = maxAnchorTicks;
                anchorChanged = true;
            }

            var previous = _state.count;
            while (_state.count < Max && now.Ticks >= _state.nextUnitAtUtcTicks)
            {
                _state.count++;
                // Advance by exactly one interval rather than restarting from now, so the
                // leftover time already served carries into the next unit instead of being lost.
                _state.nextUnitAtUtcTicks += _regenInterval.Ticks;
            }

            if (_state.count >= Max && _state.nextUnitAtUtcTicks != 0)
            {
                _state.nextUnitAtUtcTicks = 0;
                anchorChanged = true;
            }

            if (_state.count == previous)
            {
                // The clamp (or the at-Max clear) rewrote the anchor without moving the count,
                // and/or an expiry above changed the unlimited state. Any of that must still be
                // persisted, in one write: otherwise a corrupt anchor is re-clamped from scratch
                // every launch and a player with sessions shorter than the interval never
                // regenerates — the lockout the clamp exists to prevent.
                if (anchorChanged || unlimitedChanged) Save();
                return;
            }

            Save();
            Raise(previous, EnergyChangeReason.Regenerated, null);
        }

        private TimeSpan RemainingToNextUnit()
        {
            if (_state.nextUnitAtUtcTicks == 0) return TimeSpan.Zero;

            var remaining = new DateTime(_state.nextUnitAtUtcTicks, DateTimeKind.Utc) - _utcNow();
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        private EnergyState Load(int? startingAmount)
        {
            if (_saveSystem.HasKey(_saveKey))
            {
                var loaded = _saveSystem.Load<EnergyState>(_saveKey);
                if (loaded != null)
                {
                    loaded.count = Mathf.Clamp(loaded.count, 0, Max);
                    loaded.nextUnitAtUtcTicks = SanitizeTicks(loaded.nextUnitAtUtcTicks);
                    loaded.unlimitedUntilUtcTicks = SanitizeTicks(loaded.unlimitedUntilUtcTicks);
                    return loaded;
                }
            }

            return new EnergyState { count = Mathf.Clamp(startingAmount ?? Max, 0, Max) };
        }

        // A tick value outside DateTime's range cannot be a real timestamp — it is a corrupt or
        // tampered save. Discarding it is the safe direction: an unlimited window that could never
        // expire would grant free play forever, and constructing a DateTime from it would throw.
        private static long SanitizeTicks(long ticks)
            => ticks < 0 || ticks > DateTime.MaxValue.Ticks ? 0 : ticks;

        // The class invariant is "count < Max implies a pending anchor". Consuming is not the only
        // way to fall below Max — a partial first-run seed, a refill that lands short, or a game
        // raising Max in an update all get there too, and an anchorless sub-Max meter never
        // regenerates again. Returns true when it started the clock, so callers can persist.
        private bool EnsureAnchorPending()
        {
            if (_state.count >= Max || _state.nextUnitAtUtcTicks != 0) return false;

            _state.nextUnitAtUtcTicks = (_utcNow() + _regenInterval).Ticks;
            return true;
        }

        private void Save() => _saveSystem.Save(_saveKey, _state);

        private void Raise(int previous, EnergyChangeReason reason, string source)
            => Changed?.Invoke(new EnergyChange(previous, _state.count, reason, source));
    }
}
