namespace TK.Energy
{
    /// <summary>What moved the meter, reported on <c>EnergyService.Changed</c>.</summary>
    public enum EnergyChangeReason
    {
        /// <summary>Units were spent.</summary>
        Consumed,

        /// <summary>Time passed and units refilled on their own.</summary>
        Regenerated,

        /// <summary>Units were granted (ad, purchase, coins, ...).</summary>
        Refilled,

        /// <summary>An unlimited window started or was extended.</summary>
        UnlimitedGranted,

        /// <summary>An unlimited window ran out.</summary>
        UnlimitedExpired
    }
}
