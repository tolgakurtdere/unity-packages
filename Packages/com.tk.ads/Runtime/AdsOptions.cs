using System;

namespace TK.Ads
{
    /// <summary>
    /// Code-side composition for AdsService. All members optional.
    /// Policy delegates: null means "always allowed". Rewarded is deliberately NEVER
    /// policy-gated (remove-ads must not remove rewarded ads).
    /// </summary>
    public sealed class AdsOptions
    {
        /// <summary>Gateway override. Null = MaxAdsGateway (the real SDK). Tests/demos inject fakes.</summary>
        public IAdsGateway Gateway;
        public IAdRevenueReporter RevenueReporter;
        public IAdsPacingResolver PacingResolver;

        /// <summary>
        /// Read live. Checked at init, by ShowBanner() when there is no banner (never created, or
        /// destroyed), and before the retry of a failed first load: a banner the gate kept from init,
        /// or whose retry it dropped, is created by the first ShowBanner() after it opens. Closing it
        /// does not remove a banner that exists; use HideBanner() or DestroyBanner().
        /// </summary>
        public Func<bool> ShouldLoadBanner;
        /// <summary>
        /// Read live. Checked by ShowBanner() and when the banner loads: a banner that loads while the
        /// gate is closed stays hidden, and the first ShowBanner() after it opens shows it.
        /// </summary>
        public Func<bool> ShouldShowBanner;
        /// <summary>
        /// Read live. Checked at init, on every ShowInterstitialAsync() and before a failed load's retry.
        /// A load the gate kept back is started by the first show request after it opens. With MAX that
        /// request returns false while the ad loads, and a later one can show it; a gateway that fills
        /// at once, such as FakeAdsGateway in auto mode, shows it in the same call.
        /// </summary>
        public Func<bool> ShouldLoadInterstitial;
        public Func<bool> ShouldShowInterstitial;

        /// <summary>Mute/unmute game audio around fullscreen ads (true = mute). Always balanced.</summary>
        public Action<bool> AudioMuteSetter;

        /// <summary>Test seam: monotonic seconds. Null = Time.realtimeSinceStartup.</summary>
        public Func<float> Clock;

        /// <summary>Test seam: scales load-retry delays (0 = immediate retries in tests). Default 1.</summary>
        public float RetryDelayScale = 1f;
    }
}
