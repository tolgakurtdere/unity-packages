namespace TK.Energy
{
    /// <summary>
    /// Payload of <c>EnergyService.Changed</c>. <see cref="Source"/> is the caller's own tag
    /// (e.g. "ad", "iap", "coins") — the package never reports anywhere itself, so a game can
    /// forward it straight to its analytics. Null for regeneration and expiry.
    /// </summary>
    public readonly struct EnergyChange
    {
        public int Previous { get; }
        public int Current { get; }
        public EnergyChangeReason Reason { get; }
        public string Source { get; }

        public EnergyChange(int previous, int current, EnergyChangeReason reason, string source)
        {
            Previous = previous;
            Current = current;
            Reason = reason;
            Source = source;
        }
    }
}
