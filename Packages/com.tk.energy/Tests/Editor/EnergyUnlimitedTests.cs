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
    }
}
