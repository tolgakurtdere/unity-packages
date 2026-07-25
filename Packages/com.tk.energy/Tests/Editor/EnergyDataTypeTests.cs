using NUnit.Framework;
using TK.Energy;

namespace TK.Energy.Tests
{
    [TestFixture]
    public class EnergyDataTypeTests
    {
        // EnergyState crosses a JSON boundary in every real ISaveSystem, so its shape must
        // survive a round-trip: public class, public fields, parameterless constructor.
        [Test]
        public void EnergyState_SurvivesAJsonRoundTrip()
        {
            var saveSystem = new FakeSaveSystem();
            var state = new EnergyState { count = 3, nextUnitAtUtcTicks = 123456789L, unlimitedUntilUtcTicks = 987654321L };

            saveSystem.Save("k", state);
            var loaded = saveSystem.Load<EnergyState>("k");

            Assert.AreNotSame(state, loaded, "The fake must serialize, not hand back the same instance.");
            Assert.AreEqual(3, loaded.count);
            Assert.AreEqual(123456789L, loaded.nextUnitAtUtcTicks);
            Assert.AreEqual(987654321L, loaded.unlimitedUntilUtcTicks);
        }

        [Test]
        public void EnergyChange_CarriesPreviousCurrentReasonAndSource()
        {
            var change = new EnergyChange(5, 4, EnergyChangeReason.Consumed, "level_fail");

            Assert.AreEqual(5, change.Previous);
            Assert.AreEqual(4, change.Current);
            Assert.AreEqual(EnergyChangeReason.Consumed, change.Reason);
            Assert.AreEqual("level_fail", change.Source);
        }
    }
}
