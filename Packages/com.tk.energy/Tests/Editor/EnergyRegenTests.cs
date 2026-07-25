using System;
using System.Collections.Generic;
using NUnit.Framework;
using TK.Energy;

namespace TK.Energy.Tests
{
    [TestFixture]
    public class EnergyRegenTests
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
        public void PartialInterval_RegeneratesNothing()
        {
            var service = NewService();
            service.TryConsume();   // consuming is what starts the regen clock
            _changes.Clear();

            _now += TimeSpan.FromMinutes(29);

            Assert.AreEqual(4, service.Current);
            Assert.AreEqual(TimeSpan.FromMinutes(1), service.TimeUntilNextUnit);
            Assert.IsEmpty(_changes);
        }

        [Test]
        public void OneInterval_RegeneratesOneUnit_AndReportsIt()
        {
            var service = NewService();
            service.TryConsume(2);
            _changes.Clear();

            _now += Interval;

            Assert.AreEqual(4, service.Current);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreEqual(EnergyChangeReason.Regenerated, _changes[0].Reason);
            Assert.IsNull(_changes[0].Source, "Regeneration has no caller-supplied source.");
        }

        [Test]
        public void LongGap_RegeneratesEveryWholeInterval_AndStopsAtMax()
        {
            var service = NewService();
            service.TryConsume(4);   // 1 left
            _changes.Clear();

            _now += TimeSpan.FromHours(10); // far more than 4 intervals

            Assert.AreEqual(5, service.Current);
            Assert.AreEqual(TimeSpan.Zero, service.TimeUntilNextUnit, "A full meter clears its anchor.");
            Assert.AreEqual(1, _changes.Count, "A single catch-up reports one change, not one per unit.");
            Assert.AreEqual(1, _changes[0].Previous);
            Assert.AreEqual(5, _changes[0].Current);

            service.TryConsume();
            Assert.AreEqual(4, service.Current,
                "A cleared anchor means the spend starts a fresh interval instead of being instantly refunded.");
        }

        [Test]
        public void LeftoverTime_CarriesIntoTheNextUnit()
        {
            var service = NewService();
            service.TryConsume(2);

            // 45 minutes = one whole interval plus 15 minutes already served.
            _now += TimeSpan.FromMinutes(45);

            Assert.AreEqual(4, service.Current);
            Assert.AreEqual(TimeSpan.FromMinutes(15), service.TimeUntilNextUnit,
                "The 15 minutes already served must count toward the next unit, not be discarded.");
        }

        [Test]
        public void RegenerationSurvivesTheAppBeingClosed()
        {
            var first = NewService();
            first.TryConsume(3);

            // App closed for two hours; a brand-new service reads the same save.
            _now += TimeSpan.FromHours(2);
            var reloaded = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.AreEqual(5, reloaded.Current, "Four intervals passed offline — the meter is full again.");
        }

        [Test]
        public void CorruptedFarFutureAnchor_IsClampedToOneInterval()
        {
            _save.Save("energy", new EnergyState
            {
                count = 0,
                nextUnitAtUtcTicks = _now.AddYears(5).Ticks
            });

            var service = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.AreEqual(TimeSpan.FromMinutes(30), service.TimeUntilNextUnit,
                "A corrupted anchor must never lock the player out; it clamps to one interval.");

            _now += Interval;
            Assert.AreEqual(1, service.Current,
                "The clamped anchor must produce exactly one unit one interval later — not zero, not two.");
        }

        [Test]
        public void ClampedAnchor_IsPersisted_SoShortSessionsStillProgress()
        {
            // Without persisting the clamp, every launch would re-clamp from scratch and a player
            // whose sessions are shorter than the interval would never regenerate at all.
            _save.Save("energy", new EnergyState { count = 0, nextUnitAtUtcTicks = _now.AddYears(5).Ticks });

            var first = new EnergyService(_save, 5, Interval, "energy", () => _now);
            _ = first.TimeUntilNextUnit;              // triggers the clamp

            _now += TimeSpan.FromMinutes(20);         // a short session, less than one interval
            var second = new EnergyService(_save, 5, Interval, "energy", () => _now);

            Assert.AreEqual(TimeSpan.FromMinutes(10), second.TimeUntilNextUnit,
                "The clamped anchor must survive the reload — otherwise the wait restarts forever.");
        }

        [Test]
        public void TimeUntilFull_CoversEveryMissingUnit()
        {
            var service = NewService();
            service.TryConsume(3); // 2 of 5, three units missing

            Assert.AreEqual(TimeSpan.FromMinutes(90), service.TimeUntilFull);

            _now += TimeSpan.FromMinutes(10);
            Assert.AreEqual(TimeSpan.FromMinutes(80), service.TimeUntilFull);

            // First accessor after a boundary: TimeUntilFull must itself bring the meter up to date.
            _now += TimeSpan.FromMinutes(35);
            Assert.AreEqual(TimeSpan.FromMinutes(45), service.TimeUntilFull);
        }

        [Test]
        public void TimeUntilFull_IsZeroWhenFull()
        {
            Assert.AreEqual(TimeSpan.Zero, NewService().TimeUntilFull);
        }

        [Test]
        public void Refresh_RaisesChangedWhenTimePassed()
        {
            var service = NewService();
            service.TryConsume();
            _changes.Clear();

            _now += Interval;
            service.Refresh();

            Assert.AreEqual(1, _changes.Count, "Refresh exists so UI can repaint on resume.");
            Assert.AreEqual(EnergyChangeReason.Regenerated, _changes[0].Reason);
        }

        [Test]
        public void Refresh_WhenNothingMoved_IsSilent()
        {
            var service = NewService();
            service.TryConsume();
            _changes.Clear();

            service.Refresh();

            Assert.IsEmpty(_changes);
        }
    }
}
