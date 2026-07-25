using System;
using System.Collections.Generic;
using NUnit.Framework;
using TK.Energy;

namespace TK.Energy.Tests
{
    [TestFixture]
    public class EnergyServiceTests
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
        public void FirstRun_StartsFull()
        {
            var service = NewService();

            Assert.AreEqual(5, service.Current);
            Assert.AreEqual(5, service.Max);
            Assert.IsTrue(service.IsFull);
        }

        [Test]
        public void FirstRun_HonorsExplicitStartingAmount_Clamped()
        {
            Assert.AreEqual(2, NewService(startingAmount: 2).Current);
            Assert.AreEqual(0, NewService(startingAmount: -7, saveKey: "b").Current);
            Assert.AreEqual(5, NewService(startingAmount: 99, saveKey: "c").Current);
        }

        [Test]
        public void Constructor_RejectsInvalidConfiguration()
        {
            Assert.Throws<ArgumentNullException>(() => new EnergyService(null, 5, Interval));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyService(_save, 0, Interval));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyService(_save, 5, TimeSpan.Zero));
        }

        [Test]
        public void TryConsume_SpendsAndReportsChange()
        {
            var service = NewService();

            Assert.IsTrue(service.TryConsume());

            Assert.AreEqual(4, service.Current);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(5, _changes[0].Previous);
            Assert.AreEqual(4, _changes[0].Current);
            Assert.AreEqual(EnergyChangeReason.Consumed, _changes[0].Reason);
        }

        [Test]
        public void TryConsume_ShortOfAmount_ReturnsFalseAndChangesNothing()
        {
            var service = NewService(startingAmount: 1);

            Assert.IsFalse(service.TryConsume(2));

            Assert.AreEqual(1, service.Current, "A failed consume must not partially spend.");
            Assert.IsEmpty(_changes, "A failed consume must not raise Changed.");
        }

        [Test]
        public void TryConsume_AtZero_ReturnsFalseSilently()
        {
            var service = NewService(startingAmount: 0);

            // Running out is normal, not a fault: no exception, no error log, just false.
            Assert.IsFalse(service.TryConsume());
            Assert.IsFalse(service.CanSpend());
        }

        [Test]
        public void TryConsume_MultipleUnitsAtOnce()
        {
            var service = NewService();

            Assert.IsTrue(service.TryConsume(3));

            Assert.AreEqual(2, service.Current);
        }

        [Test]
        public void TryConsume_NegativeAmount_Throws()
        {
            var service = NewService();

            Assert.Throws<ArgumentOutOfRangeException>(() => service.TryConsume(-1));
        }

        [Test]
        public void CanSpend_TracksTheCount()
        {
            var service = NewService(startingAmount: 2);

            Assert.IsTrue(service.CanSpend());
            Assert.IsTrue(service.CanSpend(2));
            Assert.IsFalse(service.CanSpend(3));
        }

        [Test]
        public void Consume_StartsTheRegenClock_ButConsecutiveConsumesDoNotRestartIt()
        {
            var service = NewService();

            service.TryConsume();
            Assert.AreEqual(Interval, service.TimeUntilNextUnit);

            // Ten minutes later, two more losses in a row.
            _now += TimeSpan.FromMinutes(10);
            service.TryConsume();
            service.TryConsume();

            Assert.AreEqual(TimeSpan.FromMinutes(20), service.TimeUntilNextUnit,
                "A pending regen must keep running — restarting it would make the player wait interval x N.");
            Assert.AreEqual(2, service.Current);
        }

        [Test]
        public void PartialFirstRunSeed_StartsTheRegenClock()
        {
            // A meter seeded below Max must regenerate: without a pending anchor it would sit
            // dead forever, and at a seed of 0 nothing could ever start it (spending needs units).
            var service = NewService(startingAmount: 2);

            Assert.AreEqual(Interval, service.TimeUntilNextUnit);

            _now += Interval;
            Assert.AreEqual(3, service.Current);
        }

        [Test]
        public void ZeroSeed_IsNotDeadlocked()
        {
            var service = NewService(startingAmount: 0);

            _now += Interval;

            Assert.AreEqual(1, service.Current, "A zero-seeded meter must still refill on its own.");
        }

        [Test]
        public void FullMeter_HasNoPendingRegen()
        {
            var service = NewService();

            Assert.AreEqual(TimeSpan.Zero, service.TimeUntilNextUnit);
        }

        [Test]
        public void Refill_AddsUnitsClampedToMax_AndCarriesTheSource()
        {
            var service = NewService(startingAmount: 1);

            service.Refill(2, "ad");

            Assert.AreEqual(3, service.Current);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.Refilled, _changes[0].Reason);
            Assert.AreEqual("ad", _changes[0].Source);

            service.Refill(99, "iap");
            Assert.AreEqual(5, service.Current, "Refill must clamp to Max.");
        }

        [Test]
        public void Refill_WhenAlreadyFull_IsANoOp()
        {
            var service = NewService();

            service.Refill(1, "ad");

            Assert.AreEqual(5, service.Current);
            Assert.IsEmpty(_changes, "Refilling a full meter changes nothing, so it must not raise Changed.");
        }

        [Test]
        public void RefillToMax_FillsAndClearsThePendingRegen()
        {
            var service = NewService();
            service.TryConsume(3);
            _changes.Clear();

            service.RefillToMax("iap");

            Assert.AreEqual(5, service.Current);
            Assert.AreEqual(TimeSpan.Zero, service.TimeUntilNextUnit, "A full meter has nothing pending.");
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual("iap", _changes[0].Source);
        }

        [Test]
        public void Refill_NegativeAmount_Throws()
        {
            var service = NewService();

            Assert.Throws<ArgumentOutOfRangeException>(() => service.Refill(-1));
        }

        [Test]
        public void State_SurvivesAReload()
        {
            var first = NewService();
            first.TryConsume(2);

            var reloaded = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.AreEqual(3, reloaded.Current);
            Assert.AreEqual(Interval, reloaded.TimeUntilNextUnit, "The pending regen must survive too.");
        }

        [Test]
        public void DistinctSaveKeys_AreIndependentResources()
        {
            var lives = NewService(saveKey: "lives");
            var tickets = NewService(max: 4, saveKey: "tickets");

            lives.TryConsume(2);

            Assert.AreEqual(3, lives.Current);
            Assert.AreEqual(4, tickets.Current, "A second resource must not see the first one's spending.");

            var reloadedTickets = new EnergyService(_save, 4, Interval, "tickets", () => _now);
            Assert.AreEqual(4, reloadedTickets.Current);
        }

        [Test]
        public void ReadingDoesNotWrite()
        {
            var service = NewService();
            service.TryConsume();
            var writesAfterConstruction = _save.SaveCalls;

            _ = service.Current;
            _ = service.IsFull;
            _ = service.CanSpend();
            _ = service.TimeUntilNextUnit;

            Assert.AreEqual(writesAfterConstruction, _save.SaveCalls,
                "Reads must not persist — only real state movement writes.");
        }
    }
}
