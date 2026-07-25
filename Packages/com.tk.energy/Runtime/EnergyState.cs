using System;

namespace TK.Energy
{
    /// <summary>
    /// The persisted shape, written through <c>ISaveSystem</c>. Public class with public fields and
    /// a parameterless constructor so every JSON-based save system round-trips it unambiguously
    /// (the core ships a Newtonsoft-backed one; tests use JsonUtility). Times are UTC ticks, where
    /// 0 means "none".
    /// </summary>
    [Serializable]
    public sealed class EnergyState
    {
        /// <summary>Units banked as of <see cref="nextUnitAtUtcTicks"/>.</summary>
        public int count;

        /// <summary>When the next unit regenerates. 0 = nothing pending (meter full).</summary>
        public long nextUnitAtUtcTicks;

        /// <summary>When the unlimited window ends. 0 = no window active.</summary>
        public long unlimitedUntilUtcTicks;
    }
}
