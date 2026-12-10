using System;
using System.Threading.Tasks;
using UnityEngine;

namespace TK.Ads
{
    /// <summary>
    /// Main ads facade. Owns policy (pacing, intent-based banner, reward latching, retry)
    /// behind IAdsGateway; MAX specifics live in MaxAdsGateway. Main-thread only.
    /// One service per gateway instance; to retry a Failed init construct both fresh.
    /// Rewarded is never gated by policy delegates (remove-ads keeps rewarded).
    /// </summary>
    public sealed class AdsService
    {
        public static AdsService Instance { get; private set; }

        public const string InterstitialIntervalKey = AdsPacingKeys.InterstitialInterval;
        public const string CooldownAfterRewardedKey = AdsPacingKeys.CooldownAfterRewarded;

        public AdsInitState State { get; private set; } = AdsInitState.NotInitialized;
        public event Action Initialized;
        public event Action InitFailed;

        public bool IsBannerVisible => _bannerIntent.IsVisible;
        public event Action BannerClicked;

        public bool IsInterstitialReady => State == AdsInitState.Initialized && _gateway.IsInterstitialReady;
        public event Action InterstitialClosed;

        public bool IsRewardedReady => State == AdsInitState.Initialized && _gateway.IsRewardedReady;
        public event Action RewardedReadyChanged;

        private readonly AdsSettings _settings;
        private readonly AdsOptions _options;
        private readonly IAdsGateway _gateway;
        private readonly Func<float> _clock;
        private readonly InterstitialPacer _pacer;
        private readonly BannerIntent _bannerIntent = new();
        private readonly LoadRetryPolicy _bannerRetry = new();
        private readonly LoadRetryPolicy _interstitialRetry = new();
        private readonly LoadRetryPolicy _rewardedRetry = new();

        private Task _initTask;
        private bool _fullscreenAdInProgress;
        private bool _rewardLatched;
        private TaskCompletionSource<bool> _interstitialTcs;
        private TaskCompletionSource<RewardedResult> _rewardedTcs;
        private bool _destroyed;
        private bool _bannerDestroyed;
        private bool _bannerCreated;
        // The banner loaded while ShouldShowBanner was closed; the next ShowBanner() shows it.
        private bool _bannerLoadedWhileGated;
        // The banner has loaded an ad since it was created (shown, hidden or held by the show gate).
        private bool _bannerHasAd;
        // An interstitial load is requested and has not yet loaded, or failed and waits to retry.
        private bool _interstitialLoading;

        public AdsService(AdsSettings settings, AdsOptions options = null)
        {
            _settings = settings ? settings : throw new ArgumentNullException(nameof(settings));
            _options = options ?? new AdsOptions();
            _gateway = _options.Gateway ?? new MaxAdsGateway();
            _clock = _options.Clock ?? (() => Time.realtimeSinceStartup);
            _pacer = new InterstitialPacer(_clock, _options.PacingResolver,
                _settings.interstitialMinIntervalSeconds, _settings.cooldownAfterRewardedSeconds);

            Instance = this;
        }

        public async Task InitializeAsync()
        {
            if (_initTask != null)
            {
                await _initTask;
                return;
            }

            _initTask = InitializeInternalAsync();
            await _initTask;
        }

        private async Task InitializeInternalAsync()
        {
            State = AdsInitState.Initializing;

            _gateway.Initialized += OnGatewayInitialized;
            _gateway.InitializeFailed += OnGatewayInitializeFailed;
            _gateway.BannerLoaded += OnBannerLoaded;
            _gateway.BannerLoadFailed += OnBannerLoadFailed;
            _gateway.BannerClicked += () => BannerClicked?.Invoke();
            _gateway.InterstitialLoaded += OnInterstitialLoaded;
            _gateway.InterstitialLoadFailed += OnInterstitialLoadFailed;
            _gateway.InterstitialDisplayFailed += OnInterstitialDisplayFailed;
            _gateway.InterstitialHidden += OnInterstitialHidden;
            _gateway.RewardedLoaded += OnRewardedLoaded;
            _gateway.RewardedLoadFailed += OnRewardedLoadFailed;
            _gateway.RewardedDisplayFailed += OnRewardedDisplayFailed;
            _gateway.RewardedHidden += OnRewardedHidden;
            _gateway.RewardReceived += OnRewardReceived;
            _gateway.RevenuePaid += OnRevenuePaid;

            try
            {
                await _gateway.InitializeAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                FailInit("gateway init threw");
            }
        }

        private void OnGatewayInitialized()
        {
            if (State != AdsInitState.Initializing) return;

            State = AdsInitState.Initialized;
            Initialized?.Invoke();

            if (Allowed(_options.ShouldLoadBanner) && !string.IsNullOrEmpty(_settings.BannerAdUnitId))
                CreateBanner();

            if (Allowed(_options.ShouldLoadInterstitial))
                ReloadInterstitial();

            if (!string.IsNullOrEmpty(_settings.RewardedAdUnitId))
                _gateway.LoadRewarded(_settings.RewardedAdUnitId); // never policy-gated
        }

        private void OnGatewayInitializeFailed(string message)
        {
            if (State != AdsInitState.Initializing) return;
            FailInit(message);
        }

        private void FailInit(string message)
        {
            Debug.LogError($"[AdsService] Initialization failed: {message}");
            State = AdsInitState.Failed;
            InitFailed?.Invoke();
        }

        // ── Banner ──

        public void ShowBanner()
        {
            if (State != AdsInitState.Initialized) return;
            if (!Allowed(_options.ShouldShowBanner)) return;

            // No banner to show: a prior DestroyBanner() freed it, or ShouldLoadBanner was false at init
            // and has opened since. Create it, if the load gate allows, and let OnBannerLoaded auto-show
            // it (intent-based, same as first-time show). Never on an ordinary repeat ShowBanner (guards
            // the double-create-without-destroy hazard).
            if ((_bannerDestroyed || !_bannerCreated) && !string.IsNullOrEmpty(_settings.BannerAdUnitId)
                && Allowed(_options.ShouldLoadBanner))
            {
                _bannerIntent.RequestShow();
                CreateBanner();
                return; // nothing is loaded yet; the auto-show happens in OnBannerLoaded
            }

            // A banner that loaded while the show gate was closed is recorded as loaded only now: MAX
            // stops refreshing a banner that is not shown, so no later load would bring it in.
            var showNow = false;
            if (_bannerLoadedWhileGated)
            {
                _bannerLoadedWhileGated = false;
                showNow = _bannerIntent.OnLoaded(); // true when a show was requested before the gate closed
            }

            if (_bannerIntent.RequestShow() || showNow)
                _gateway.ShowBanner();
        }

        public void HideBanner()
        {
            _bannerIntent.RequestHide();
            if (State == AdsInitState.Initialized) _gateway.HideBanner();
        }

        public void DestroyBanner()
        {
            _bannerIntent.Reset();
            _bannerLoadedWhileGated = false;
            _bannerRetry.OnSucceeded(); // counter bookkeeping; actual retry cancelation is the _bannerDestroyed check below
            _bannerDestroyed = true;    // pending OnBannerLoadFailed retry loops check this and bail
            if (State == AdsInitState.Initialized) _gateway.DestroyBanner();
        }

        private void CreateBanner()
        {
            _bannerCreated = true;
            _bannerDestroyed = false;
            _bannerHasAd = false;
            _bannerRetry.OnSucceeded();
            _gateway.CreateBanner(_settings.BannerAdUnitId, _settings.bannerPosition, _settings.bannerBackgroundColor);
        }

        private void OnBannerLoaded()
        {
            if (_bannerDestroyed) return; // a late load of a destroyed banner: there is nothing to show
            _bannerHasAd = true;
            _bannerCreated = true; // it exists, even if a dropped retry marked it not created
            _bannerRetry.OnSucceeded();
            if (!Allowed(_options.ShouldShowBanner))
            {
                if (!_bannerIntent.IsLoaded) _bannerLoadedWhileGated = true;
                return;
            }
            _bannerLoadedWhileGated = false;

            if (_bannerIntent.OnLoaded())
                _gateway.ShowBanner();
        }

        // Only a banner with no ad yet is created again. A banner that holds an ad keeps it: MAX keeps
        // refreshing it on its own, and both MAX bridges hide an ad view that is created a second time,
        // so a re-create after a failed refresh took a live banner off the screen for good.
        private async void OnBannerLoadFailed(string message)
        {
            if (_bannerDestroyed) return;
            if (_bannerHasAd)
            {
                Debug.LogWarning($"[AdsService] Banner load failed ({message}); it keeps its ad, and MAX refreshes it on its own while it is shown");
                return;
            }

            var delay = _bannerRetry.OnFailed();
            Debug.LogWarning($"[AdsService] Banner load failed ({message}); retrying in {delay}s");
            await DelayScaled(delay);
            if (_bannerDestroyed || _destroyed || State != AdsInitState.Initialized) return;
            if (_bannerHasAd) return; // loaded during the wait (e.g. by the SDK's own retry)
            if (!Allowed(_options.ShouldLoadBanner))
            {
                _bannerCreated = false; // dropped: the next ShowBanner() after the gate opens loads it again
                return;
            }
            _gateway.CreateBanner(_settings.BannerAdUnitId, _settings.bannerPosition, _settings.bannerBackgroundColor);
        }

        // ── Interstitial ──

        public Task<bool> ShowInterstitialAsync(string placement = null)
        {
            if (State != AdsInitState.Initialized) return Task.FromResult(false);
            if (_fullscreenAdInProgress) return Task.FromResult(false);
            if (!Allowed(_options.ShouldLoadInterstitial) || !Allowed(_options.ShouldShowInterstitial)) return Task.FromResult(false);

            // The load gate may have opened since init, or closed on a failed load's retry: with nothing
            // ready and nothing on its way, start the load now, for this request or the next.
            if (!_gateway.IsInterstitialReady && !_interstitialLoading) ReloadInterstitial();

            if (!_pacer.CanShow()) return Task.FromResult(false);
            if (!_gateway.IsInterstitialReady) return Task.FromResult(false);

            _fullscreenAdInProgress = true;
            // Capture in a local and return that, not the field: a gateway that resolves the show
            // synchronously (e.g. FakeAdsGateway in auto mode) runs OnInterstitialHidden — which nulls
            // the field (see the complete-after-clear idiom below) — before ShowInterstitial() returns,
            // so re-reading the field here would NRE.
            var tcs = new TaskCompletionSource<bool>();
            _interstitialTcs = tcs;
            SetMuted(true);
            _gateway.ShowInterstitial(placement);
            return tcs.Task;
        }

        private void OnInterstitialHidden()
        {
            _pacer.NotifyInterstitialClosed();
            FinishFullscreen();
            ReloadInterstitial(); // before the event, so a show request from a handler finds it on its way
            InterstitialClosed?.Invoke();
            // Complete last, after clearing the field: TCS continuations run synchronously, and a
            // continuation that re-enters ShowInterstitialAsync installs a fresh TCS — nulling after
            // the completion would clobber that fresh TCS and hang its task.
            var tcs = _interstitialTcs;
            _interstitialTcs = null;
            tcs?.TrySetResult(true);
        }

        private void OnInterstitialDisplayFailed(string message)
        {
            Debug.LogWarning($"[AdsService] Interstitial display failed: {message}");
            FinishFullscreen();
            ReloadInterstitial();
            var tcs = _interstitialTcs;
            _interstitialTcs = null;
            tcs?.TrySetResult(false);
        }

        private void OnInterstitialLoaded()
        {
            _interstitialLoading = false;
            _interstitialRetry.OnSucceeded();
        }

        // The load stays "on its way" through the retry's back-off, so a show request does not skip it,
        // including a failed load the service did not start (e.g. the SDK's own reload of an expired ad).
        private async void OnInterstitialLoadFailed(string message)
        {
            _interstitialLoading = true;
            var delay = _interstitialRetry.OnFailed();
            await DelayScaled(delay);
            if (_destroyed || State != AdsInitState.Initialized) return;
            if (Allowed(_options.ShouldLoadInterstitial)) ReloadInterstitial();
            else _interstitialLoading = false; // dropped: the next show request starts it again
        }

        private void ReloadInterstitial()
        {
            if (string.IsNullOrEmpty(_settings.InterstitialAdUnitId)) return;
            _interstitialLoading = true;
            _gateway.LoadInterstitial(_settings.InterstitialAdUnitId);
        }

        // ── Rewarded (never policy-gated) ──

        public Task<RewardedResult> ShowRewardedAsync(string placement = null)
        {
            if (State != AdsInitState.Initialized) return Task.FromResult(RewardedResult.NotInitialized);
            if (_fullscreenAdInProgress) return Task.FromResult(RewardedResult.NotReady);
            if (!_gateway.IsRewardedReady) return Task.FromResult(RewardedResult.NotReady);

            _fullscreenAdInProgress = true;
            _rewardLatched = false;
            // Capture in a local and return that, not the field: see ShowInterstitialAsync — a
            // synchronously-resolving gateway nulls the field via OnRewardedHidden before
            // ShowRewarded() returns, so re-reading the field here would NRE.
            var tcs = new TaskCompletionSource<RewardedResult>();
            _rewardedTcs = tcs;
            SetMuted(true);
            _gateway.ShowRewarded(placement);
            return tcs.Task;
        }

        private void OnRewardReceived() => _rewardLatched = true;

        private void OnRewardedHidden()
        {
            var rewarded = _rewardLatched;
            _rewardLatched = false;
            if (rewarded) _pacer.NotifyRewardedCompleted();

            FinishFullscreen();
            ReloadRewarded();
            RewardedReadyChanged?.Invoke();
            // Complete last, after clearing the field (see OnInterstitialHidden): a synchronous
            // continuation re-entering ShowRewardedAsync would otherwise have its fresh TCS clobbered.
            var tcs = _rewardedTcs;
            _rewardedTcs = null;
            tcs?.TrySetResult(rewarded ? RewardedResult.Rewarded : RewardedResult.Cancelled);
        }

        private void OnRewardedDisplayFailed(string message)
        {
            Debug.LogWarning($"[AdsService] Rewarded display failed: {message}");
            _rewardLatched = false;
            FinishFullscreen();
            ReloadRewarded();
            var tcs = _rewardedTcs;
            _rewardedTcs = null;
            tcs?.TrySetResult(RewardedResult.FailedToShow);
        }

        private void OnRewardedLoaded()
        {
            _rewardedRetry.OnSucceeded();
            RewardedReadyChanged?.Invoke();
        }

        private async void OnRewardedLoadFailed(string message)
        {
            var delay = _rewardedRetry.OnFailed();
            await DelayScaled(delay);
            if (_destroyed || State != AdsInitState.Initialized) return;
            ReloadRewarded();
        }

        private void ReloadRewarded()
        {
            if (!string.IsNullOrEmpty(_settings.RewardedAdUnitId))
                _gateway.LoadRewarded(_settings.RewardedAdUnitId);
        }

        // ── Cross-cutting ──

        public Task<bool> ShowConsentDialogAsync() => _gateway.ShowConsentDialogAsync();

        /// <summary>Detach from gateway timing loops (tests / teardown). Not required in normal app lifetime.</summary>
        public void Teardown() => _destroyed = true;

        private void OnRevenuePaid(AdRevenueInfo info)
        {
            if (_options.RevenueReporter == null) return;
            try { _options.RevenueReporter.OnAdRevenue(info); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void FinishFullscreen()
        {
            _fullscreenAdInProgress = false;
            SetMuted(false);
        }

        private void SetMuted(bool muted)
        {
            try { _options.AudioMuteSetter?.Invoke(muted); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private static bool Allowed(Func<bool> policy) => policy == null || policy();

        private async Task DelayScaled(float seconds)
        {
            var scaled = seconds * Math.Max(0f, _options.RetryDelayScale);
            if (scaled <= 0f) { await Task.Yield(); return; }
            await Task.Delay(TimeSpan.FromSeconds(scaled));
        }
    }
}
