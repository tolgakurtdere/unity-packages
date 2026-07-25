using System;
using System.Collections.Generic;
using NUnit.Framework;
using TK.Energy;

namespace TK.Energy.Tests
{
    [TestFixture]
    public class EnergyUnlimitedTests
    {
        private FakeSaveSystem _save;
        private DateTime _now;
        private List<EnergyChange> _changes;

        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

        [SetUp]
        public void SetUp()
        {
            _save = new FakeSaveSystem();
            _now = new DateTime(2026, 7, 25, 12, 0, 0, DateTimeKind.Utc);
            _changes = new List<EnergyChange>();
        }

        private EnergyService NewService(int max = 5, int? startingAmount = null, string saveKey = "energy")
        {
            var service = new EnergyService(_save, max, Interval, saveKey, () => _now, startingAmount);
            service.Changed += change => _changes.Add(change);
            return service;
        }

        [Test]
        public void GrantUnlimited_ActivatesAWindow_AndReportsTheSource()
        {
            var service = NewService();

            service.GrantUnlimited(TimeSpan.FromHours(2), "iap");

            Assert.IsTrue(service.HasUnlimited);
            Assert.AreEqual(_now.AddHours(2), service.UnlimitedUntilUtc);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.UnlimitedGranted, _changes[0].Reason);
            Assert.AreEqual("iap", _changes[0].Source);
        }

        [Test]
        public void WhileUnlimited_ConsumeSucceedsWithoutSpending()
        {
            var service = NewService(startingAmount: 2);
            service.GrantUnlimited(TimeSpan.FromHours(1));

            Assert.IsTrue(service.TryConsume());
            Assert.IsTrue(service.TryConsume(99), "Even an amount over the count is covered.");

            Assert.AreEqual(2, service.Current, "The window covers play; nothing is spent.");
        }

        [Test]
        public void WhileUnlimited_CanSpendIsTrueEvenAtZero()
        {
            var service = NewService(startingAmount: 0);
            service.GrantUnlimited(TimeSpan.FromHours(1));

            Assert.IsTrue(service.CanSpend());
            Assert.IsTrue(service.CanSpend(10));
        }

        [Test]
        public void GrantUnlimited_WhileActive_ExtendsInsteadOfReplacing()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromHours(1));

            _now += TimeSpan.FromMinutes(30);
            service.GrantUnlimited(TimeSpan.FromHours(1));

            Assert.AreEqual(_now.AddMinutes(90), service.UnlimitedUntilUtc,
                "The second grant stacks onto the remaining 30 minutes.");
        }

        [Test]
        public void Expiry_IsDetectedLazily_AndReported()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromHours(1));
            _changes.Clear();

            _now += TimeSpan.FromHours(2);

            Assert.IsFalse(service.HasUnlimited);
            Assert.IsNull(service.UnlimitedUntilUtc);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.UnlimitedExpired, _changes[0].Reason);
        }

        [Test]
        public void AfterExpiry_ConsumingSpendsAgain()
        {
            var service = NewService(startingAmount: 3);
            service.GrantUnlimited(TimeSpan.FromMinutes(10));

            _now += TimeSpan.FromMinutes(20);
            Assert.IsTrue(service.TryConsume());

            Assert.AreEqual(2, service.Current);
        }

        [Test]
        public void RegenerationContinuesUnderneathAWindow()
        {
            var service = NewService();
            service.TryConsume(3);              // 2 of 5, regen pending
            service.GrantUnlimited(TimeSpan.FromHours(3));

            _now += TimeSpan.FromHours(1);      // two intervals

            Assert.AreEqual(4, service.Current, "The meter keeps refilling while the window runs.");
            Assert.IsTrue(service.HasUnlimited);
        }

        [Test]
        public void UnlimitedWindow_SurvivesAReload()
        {
            var first = NewService();
            first.GrantUnlimited(TimeSpan.FromHours(2), "iap");

            _now += TimeSpan.FromMinutes(30);
            var reloaded = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.IsTrue(reloaded.HasUnlimited);
            Assert.AreEqual(_now.AddMinutes(90), reloaded.UnlimitedUntilUtc);
        }

        [Test]
        public void GrantUnlimited_NonPositiveDuration_Throws()
        {
            var service = NewService();

            Assert.Throws<ArgumentOutOfRangeException>(() => service.GrantUnlimited(TimeSpan.Zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => service.GrantUnlimited(TimeSpan.FromMinutes(-5)));
        }

        [Test]
        public void CorruptUnlimitedTicks_AreDiscardedInsteadOfGrantingForeverFreePlay()
        {
            // long.MaxValue is representable but far beyond DateTime's range, so "now >= until"
            // would be false forever: the window would never expire and the getter would throw.
            _save.Save("energy", new EnergyState { count = 0, unlimitedUntilUtcTicks = long.MaxValue });

            var service = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.IsFalse(service.HasUnlimited);
            Assert.IsNull(service.UnlimitedUntilUtc);
            Assert.IsFalse(service.CanSpend(), "A discarded window must not keep granting free play.");
        }

        [Test]
        public void NegativeUnlimitedTicks_AreDiscarded()
        {
            _save.Save("energy", new EnergyState { count = 3, unlimitedUntilUtcTicks = -1L });

            var service = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.IsFalse(service.HasUnlimited);
            Assert.AreEqual(3, service.Current);
        }

        [Test]
        public void CanSpend_NegativeAmount_IsFalseEvenWhileUnlimited()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromHours(1));

            Assert.IsFalse(service.CanSpend(-1),
                "CanSpend must never green-light an amount TryConsume would throw on.");
        }

        [Test]
        public void GrantUnlimited_OnAnExpiredButUnobservedWindow_StartsFromNow()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromMinutes(10));   // ends at +10m

            // Nobody reads anything in between: the constructor never advances, so a purchase can
            // be the first touch after the lapse.
            _now += TimeSpan.FromMinutes(20);
            service.GrantUnlimited(TimeSpan.FromHours(1), "iap");

            Assert.AreEqual(_now.AddHours(1), service.UnlimitedUntilUtc,
                "A lapsed window must not shorten the new purchase.");
        }

        [Test]
        public void Expiry_IsPersisted_SoItIsNotRedetectedOnEveryLaunch()
        {
            var first = NewService();
            first.GrantUnlimited(TimeSpan.FromHours(1));

            _now += TimeSpan.FromHours(2);
            Assert.IsFalse(first.HasUnlimited);   // observes and clears the window

            var reloaded = new EnergyService(_save, 5, Interval, "energy", () => _now);
            var reloadedChanges = new List<EnergyChange>();
            reloaded.Changed += change => reloadedChanges.Add(change);

            Assert.IsFalse(reloaded.HasUnlimited);
            Assert.IsEmpty(reloadedChanges,
                "The expiry was already persisted, so a fresh service must not re-announce it.");
        }

        [Test]
        public void Refill_StillAddsUnitsWhileUnlimited()
        {
            var service = NewService();
            service.TryConsume(3);                              // 2 of 5
            service.GrantUnlimited(TimeSpan.FromHours(1));
            _changes.Clear();

            service.Refill(2, "ad");

            Assert.AreEqual(4, service.Current, "A window covers play; it does not swallow grants.");
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.Refilled, _changes[0].Reason);
            Assert.AreEqual("ad", _changes[0].Source);
        }

        [Test]
        public void TimeUntilNextUnit_ReportsTheRealCountdownWhileUnlimited()
        {
            var service = NewService();
            service.TryConsume();                               // regen pending
            service.GrantUnlimited(TimeSpan.FromHours(3));

            _now += TimeSpan.FromMinutes(10);

            Assert.AreEqual(TimeSpan.FromMinutes(20), service.TimeUntilNextUnit,
                "The window must not hide the regen countdown the UI shows.");
        }

        [Test]
        public void Expiry_FiresAtTheExactEndTick()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromHours(1));

            _now += TimeSpan.FromHours(1);                      // exactly the end instant

            Assert.IsFalse(service.HasUnlimited, "The window ends AT its end tick, not after it.");
        }

        [Test]
        public void UnlimitedUntilUtc_DetectsExpiryWhenItIsTheFirstAccess()
        {
            var service = NewService();
            service.GrantUnlimited(TimeSpan.FromHours(1));
            _changes.Clear();

            _now += TimeSpan.FromHours(2);

            Assert.IsNull(service.UnlimitedUntilUtc,
                "Reading the end time must itself bring the window up to date.");
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.UnlimitedExpired, _changes[0].Reason);
        }

        [Test]
        public void Refill_WithAnEnormousAmount_ClampsInsteadOfOverflowing()
        {
            // count + amount in int arithmetic wraps negative for large amounts, and a negative
            // count escapes every downstream guard and gets persisted — bricking the meter.
            var service = NewService(startingAmount: 1);

            service.Refill(int.MaxValue, "grant");

            Assert.AreEqual(5, service.Current);
            Assert.IsTrue(service.IsFull);
        }

        [Test]
        public void ExpiryAndRegeneration_InOneRead_ReportBothInOrder()
        {
            // The only path where expiry and regeneration land in one Advance() — the composition
            // of the regen and unlimited mechanisms. It is also the only path that could write
            // twice, so the save count is asserted here rather than left to a one-off measurement.
            var service = NewService(startingAmount: 2);
            service.GrantUnlimited(TimeSpan.FromMinutes(10));
            _changes.Clear();
            var writesBefore = _save.SaveCalls;

            _now += TimeSpan.FromMinutes(40);   // window lapsed at +10m; one regen interval at +30m

            Assert.AreEqual(3, service.Current);
            Assert.AreEqual(writesBefore + 1, _save.SaveCalls,
                "Expiry and regeneration in one Advance() must persist once, not once per mechanism.");
            Assert.AreEqual(2, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.UnlimitedExpired, _changes[0].Reason);
            Assert.AreEqual(_changes[0].Previous, _changes[0].Current, "Expiry moves no units.");
            Assert.AreEqual(EnergyChangeReason.Regenerated, _changes[1].Reason);
            Assert.AreEqual(2, _changes[1].Previous);
            Assert.AreEqual(3, _changes[1].Current);
        }

        [Test]
        public void UnlimitedEvents_ReportNoCountMovement()
        {
            var service = NewService(startingAmount: 3);
            service.GrantUnlimited(TimeSpan.FromMinutes(10));

            Assert.AreEqual(3, _changes[0].Previous);
            Assert.AreEqual(3, _changes[0].Current);
            Assert.IsNull(_changes[0].Source, "A grant with no source tag reports none.");

            _changes.Clear();
            _now += TimeSpan.FromMinutes(20);
            _ = service.HasUnlimited;

            Assert.AreEqual(EnergyChangeReason.UnlimitedExpired, _changes[0].Reason);
            Assert.AreEqual(_changes[0].Previous, _changes[0].Current,
                "Granting or expiring a window moves no units.");
            Assert.IsNull(_changes[0].Source);
        }
    }
}
