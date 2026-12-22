using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;

[assembly: InternalsVisibleTo("TK.Ads.Tests")]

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

        // ── Full-screen watchdog (see Tick) ──
        // A real ad pauses the player (iOS: MAX calls UnityPause between Displayed and Hidden; Android:
        // the ad's activity pauses Unity's), so running frames after a seen pause mean nothing covers the
        // game, unless the player came back because the user returned to the app. The bounds are generous:
        // ending a show whose ad is still up costs the player the reward, waiting costs a few seconds.
        internal const float FrameStepCap = 0.1f;           // the most one frame adds to running time
        internal const float PauseGapSeconds = 2f;          // a frame this long means the player was paused, not a hitch
        internal const float AdPauseWindowSeconds = 2f;     // the ad's own pause starts within this long of Displayed
        internal const float DisplayTimeoutSeconds = 15f;   // no Displayed, no pause: the ad never started
        internal const float HiddenTimeoutSeconds = 15f;    // a pause was seen, then this long with no Hidden
        internal const float BackstopSeconds = 120f;        // displayed, the player never paused
        internal const float LateRewardGraceSeconds = 1f;   // a reward that arrives after Hidden
        internal const float StaleEndSeconds = 30f;         // how long a timed-out show's own end may still come

        private enum Fullscreen { None, Interstitial, Rewarded }

        private bool _framesDriven;          // something calls Tick each frame (the play-mode ticker, or tests)
        private AdsFrameTicker _ticker;
        private Fullscreen _active;
        private bool _activeDisplayed;
        private bool _pauseSeen;
        private float _runningSinceShow;
        private float _runningSinceDisplayed;
        private float _runningSincePause;
        private bool _awaitingLateReward;
        private float _lateRewardElapsed;
        // The watchdog ended a show of this format: until then (on _clock) its own end may still come.
        private float _staleInterstitialUntil = float.NegativeInfinity;
        private float _staleRewardedUntil = float.NegativeInfinity;
        // This show took an end for the timed-out one's; it may have been its own.
        private bool _ignoredAnEnd;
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
            _gateway.InterstitialDisplayed += OnInterstitialDisplayed;
            _gateway.InterstitialDisplayFailed += OnInterstitialDisplayFailed;
            _gateway.InterstitialHidden += OnInterstitialHidden;
            _gateway.RewardedLoaded += OnRewardedLoaded;
            _gateway.RewardedLoadFailed += OnRewardedLoadFailed;
            _gateway.RewardedDisplayed += OnRewardedDisplayed;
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
            if (_fullscreenAdInProgress)
            {
                EnsureTicker(); // a game may have destroyed it; without it a lost end would block every show
                return Task.FromResult(false);
            }
            if (!Allowed(_options.ShouldLoadInterstitial) || !Allowed(_options.ShouldShowInterstitial)) return Task.FromResult(false);

            // The load gate may have opened since init, or closed on a failed load's retry: with nothing
            // ready and nothing on its way, start the load now, for this request or the next.
            if (!_gateway.IsInterstitialReady && !_interstitialLoading) ReloadInterstitial();

            if (!_pacer.CanShow()) return Task.FromResult(false);
            if (!_gateway.IsInterstitialReady) return Task.FromResult(false);

            BeginFullscreen(Fullscreen.Interstitial);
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

        private void OnInterstitialDisplayed()
        {
            if (_active == Fullscreen.Interstitial) _activeDisplayed = true;
        }

        private void OnInterstitialHidden()
        {
            if (IsStaleEnd(Fullscreen.Interstitial)) return;
            EndInterstitialClosed();
        }

        private void EndInterstitialClosed()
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
            if (IsStaleEnd(Fullscreen.Interstitial)) return;
            Debug.LogWarning($"[AdsService] Interstitial display failed: {message}");
            EndInterstitialFailed();
        }

        private void EndInterstitialFailed()
        {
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
            if (_fullscreenAdInProgress)
            {
                EnsureTicker();
                return Task.FromResult(RewardedResult.NotReady);
            }
            if (!_gateway.IsRewardedReady) return Task.FromResult(RewardedResult.NotReady);

            BeginFullscreen(Fullscreen.Rewarded);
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

        private void OnRewardedDisplayed()
        {
            if (_active == Fullscreen.Rewarded) _activeDisplayed = true;
        }

        private void OnRewardReceived()
        {
            // With no rewarded show in progress, or before Displayed after a timed-out show, it is an old show's.
            var old = _active != Fullscreen.Rewarded ||
                      (!_activeDisplayed && (_ignoredAnEnd || _clock() < _staleRewardedUntil));
            if (old)
            {
                Debug.LogWarning("[AdsService] A reward arrived after its show had ended; it is not paid.");
                return;
            }

            _rewardLatched = true;
            if (_awaitingLateReward) EndRewardedClosed();
        }

        private void OnRewardedHidden()
        {
            if (IsStaleEnd(Fullscreen.Rewarded)) return;
            if (_awaitingLateReward) return;

            if (_rewardLatched || !_framesDriven || _destroyed)
            {
                EndRewardedClosed();
                return;
            }

            // The reward may still be on its way (MAX sends it and Hidden from different threads): the
            // game is back, so unmute and reload now, and wait a moment before answering Cancelled.
            _awaitingLateReward = true;
            _lateRewardElapsed = 0f;
            SetMuted(false);
            ReloadRewarded();
            RewardedReadyChanged?.Invoke();
        }

        private void EndRewardedClosed()
        {
            var rewarded = _rewardLatched;
            _rewardLatched = false;
            if (rewarded) _pacer.NotifyRewardedCompleted();

            var afterGrace = _awaitingLateReward;
            FinishFullscreen(unmute: !afterGrace);
            if (!afterGrace)
            {
                ReloadRewarded();
                RewardedReadyChanged?.Invoke();
            }
            // Complete last, after clearing the field (see OnInterstitialHidden): a synchronous
            // continuation re-entering ShowRewardedAsync would otherwise have its fresh TCS clobbered.
            var tcs = _rewardedTcs;
            _rewardedTcs = null;
            tcs?.TrySetResult(rewarded ? RewardedResult.Rewarded : RewardedResult.Cancelled);
        }

        private void OnRewardedDisplayFailed(string message)
        {
            if (IsStaleEnd(Fullscreen.Rewarded)) return;
            if (_awaitingLateReward) return; // already closed
            Debug.LogWarning($"[AdsService] Rewarded display failed: {message}");
            EndRewardedFailed();
        }

        private void EndRewardedFailed()
        {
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

        /// <summary>Tests: Tick is called by the test, not by the play-mode ticker.</summary>
        internal void UseExternalFrames() => _framesDriven = true;

        /// <summary>
        /// One frame, with the real seconds since the last one. Bounds a full-screen show whose
        /// gateway never reports its end, and times the wait for a reward that comes after Hidden.
        /// <paramref name="returnedToApp"/>: the user came back to the app since the last frame, so the
        /// player may be running with the ad still up.
        /// </summary>
        internal void Tick(float realDeltaSeconds, bool returnedToApp = false)
        {
            if (_active == Fullscreen.None || _destroyed) return;

            var step = Math.Min(Math.Max(0f, realDeltaSeconds), FrameStepCap);

            if (_awaitingLateReward)
            {
                _lateRewardElapsed += step;
                if (_lateRewardElapsed >= LateRewardGraceSeconds) EndRewardedClosed();
                return;
            }

            // A player that ran on after Displayed is under an ad that does not pause it: a later pause is
            // the user leaving the app, and the ad is still there when they come back.
            var adMayPause = !_activeDisplayed || _runningSinceDisplayed <= AdPauseWindowSeconds;

            _runningSinceShow += step;
            if (_activeDisplayed) _runningSinceDisplayed += step;
            if (returnedToApp)
            {
                // Says nothing about the ad, whether it comes with the long frame or a frame later.
                _pauseSeen = false;
            }
            else if (realDeltaSeconds > PauseGapSeconds && (_pauseSeen || adMayPause))
            {
                _pauseSeen = true;
                _runningSincePause = 0f;
            }
            else if (_pauseSeen)
            {
                _runningSincePause += step;
            }

            var timedOut = _pauseSeen
                ? _runningSincePause >= HiddenTimeoutSeconds
                : _runningSinceShow >= (_activeDisplayed ? BackstopSeconds : DisplayTimeoutSeconds);
            if (timedOut) TimeOut();
        }

        private void TimeOut()
        {
            var displayed = _activeDisplayed;
            // Not again for a show that ignored an end and was never displayed: that end was likely its own,
            // and waiting for another would make every failing show run to the bound.
            var staleUntil = _ignoredAnEnd && !displayed ? float.NegativeInfinity : _clock() + StaleEndSeconds;
            if (_active == Fullscreen.Interstitial)
            {
                Debug.LogWarning($"[AdsService] Interstitial show timed out (displayed: {displayed}); ending it as " +
                                 (displayed ? "closed." : "failed to show."));
                _staleInterstitialUntil = staleUntil;
                if (displayed) EndInterstitialClosed();
                else EndInterstitialFailed();
                return;
            }

            Debug.LogWarning($"[AdsService] Rewarded show timed out (displayed: {displayed}, rewarded: {_rewardLatched}).");
            _staleRewardedUntil = staleUntil;
            if (displayed || _rewardLatched) EndRewardedClosed();
            else EndRewardedFailed();
        }

        private void BeginFullscreen(Fullscreen kind)
        {
            _fullscreenAdInProgress = true;
            _active = kind;
            _activeDisplayed = false;
            _pauseSeen = false;
            _runningSinceShow = 0f;
            _runningSinceDisplayed = 0f;
            _runningSincePause = 0f;
            _awaitingLateReward = false;
            _ignoredAnEnd = false;
            EnsureTicker();
            if (_ticker != null) _ticker.Restart();
        }

        // A Hidden / DisplayFailed that is not this show's: none of this format is in progress, or the
        // watchdog ended the last one and the current one has not been displayed yet.
        private bool IsStaleEnd(Fullscreen kind)
        {
            ref var staleUntil = ref kind == Fullscreen.Interstitial ? ref _staleInterstitialUntil : ref _staleRewardedUntil;
            var stale = _clock() < staleUntil;
            staleUntil = float.NegativeInfinity; // one end per timed-out show

            if (_active != kind) return true;
            if (!stale || _activeDisplayed) return false;

            _ignoredAnEnd = true;
            Debug.Log($"[AdsService] Ignored an end taken for a {kind} show that had timed out.");
            return true;
        }

        private void EnsureTicker()
        {
            // Outside play mode nothing ticks (tests call Tick themselves after UseExternalFrames).
            if (_ticker != null || !Application.isPlaying || _destroyed) return;
            _ticker = AdsFrameTicker.Create(Tick);
            _framesDriven = true;
        }

        /// <summary>Detach from gateway timing loops (tests / teardown). Not required in normal app lifetime.</summary>
        public void Teardown()
        {
            _destroyed = true;
            if (_ticker != null) UnityEngine.Object.Destroy(_ticker.gameObject);
            _ticker = null;
            if (_awaitingLateReward) EndRewardedClosed(); // nothing times the wait any more
        }

        private void OnRevenuePaid(AdRevenueInfo info)
        {
            if (_options.RevenueReporter == null) return;
            try { _options.RevenueReporter.OnAdRevenue(info); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void FinishFullscreen(bool unmute = true)
        {
            _fullscreenAdInProgress = false;
            _active = Fullscreen.None;
            _awaitingLateReward = false;
            if (unmute) SetMuted(false);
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
