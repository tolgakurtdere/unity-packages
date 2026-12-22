using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TK.Ads.Tests
{
    /// <summary>
    /// The full-screen watchdog and the late-reward grace (0.2.3). The service is driven by the
    /// internal frame hook, as the play-mode ticker drives it: each Tick is one frame with its real
    /// delta. A real ad pauses the player, which shows up as one frame with a large delta.
    /// </summary>
    [TestFixture]
    public sealed class AdsServiceWatchdogTests
    {
        private const float Frame = 1f / 60f;

        private readonly List<bool> _mutes = new();
        private FakeClock _clock;

        private static AdsSettings MakeSettings()
        {
            var settings = ScriptableObject.CreateInstance<AdsSettings>();
            settings.androidBannerAdUnitId = "";
            settings.androidInterstitialAdUnitId = "i_unit";
            settings.androidRewardedAdUnitId = "r_unit";
            settings.interstitialMinIntervalSeconds = 0;
            settings.cooldownAfterRewardedSeconds = 0;
            return settings;
        }

        private AdsService NewService(RecordingAdsGateway gateway, bool frames = true)
        {
            _mutes.Clear();
            _clock = new FakeClock();
            var svc = new AdsService(MakeSettings(), new AdsOptions
            {
                Gateway = gateway,
                Clock = _clock.Read,
                RetryDelayScale = 0f,
                AudioMuteSetter = muted => _mutes.Add(muted)
            });
            if (frames) svc.UseExternalFrames();
            svc.InitializeAsync().Wait();
            return svc;
        }

        private static void Run(AdsService svc, float seconds)
        {
            for (var t = 0f; t < seconds; t += Frame) svc.Tick(Frame);
        }

        // Never read .Result of an unfinished show: it would block the main thread for ever.
        private static T Done<T>(Task<T> task)
        {
            Assert.IsTrue(task.IsCompleted, "the show must have completed");
            return task.Result;
        }

        private static RecordingAdsGateway ReadyGateway() => new() { InterstitialReady = true, RewardedReady = true };

        // ── Never displayed ──

        [Test]
        public void AnInterstitialNeverDisplayed_EndsAfterTheBound()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowInterstitialAsync();

            Run(svc, 14.5f);
            Assert.IsFalse(show.IsCompleted, "not before the bound");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 1f);

            Assert.IsTrue(show.IsCompleted);
            Assert.IsFalse(Done(show));
            CollectionAssert.AreEqual(new[] { true, false }, _mutes);
            Assert.IsFalse(svc.ShowInterstitialAsync().IsCompleted, "the next show is accepted (in progress, not refused)");
        }

        [Test]
        public void ARewardedShowNeverDisplayed_EndsAsFailedToShow()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 15.5f);

            Assert.AreEqual(RewardedResult.FailedToShow, Done(show));
            CollectionAssert.AreEqual(new[] { true, false }, _mutes);
            Assert.IsFalse(svc.ShowRewardedAsync().IsCompleted, "the next show is accepted");
        }

        // ── Displayed, then the player paused and came back ──

        [Test]
        public void AfterAPause_RunningFramesWithNoHidden_EndTheInterstitialAsClosed()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var closed = 0;
            svc.InterstitialClosed += () => closed++;
            var show = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialDisplayed();

            svc.Tick(30f); // the ad paused the player for 30 s
            Run(svc, 14.5f);
            Assert.IsFalse(show.IsCompleted, "not before the bound after the pause");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 1f);

            Assert.IsTrue(Done(show));
            Assert.AreEqual(1, closed);
            CollectionAssert.AreEqual(new[] { true, false }, _mutes);
        }

        [Test]
        public void AfterAPause_RunningFramesWithNoHidden_EndTheRewardedShow_WithItsLatch()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardReceived();

            svc.Tick(30f);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 15.5f);

            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
        }

        [Test]
        public void AfterAPause_ARewardedShowWithNoReward_EndsCancelled()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();

            svc.Tick(30f);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 15.5f);

            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
        }

        [Test]
        public void ALongPausedAd_IsNotCut()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();

            svc.Tick(60f); // a minute-long ad, player paused throughout
            gateway.DeliverRewardReceived();
            gateway.DeliverRewardedHidden();

            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
        }

        [Test]
        public void TheFrameAfterAPause_CountsAsOneCappedFrame()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowInterstitialAsync();

            // A long pause with nothing displayed: the gap frame itself adds little running time,
            // and the bound then starts again from the pause.
            Run(svc, 14f);
            svc.Tick(20f);
            Run(svc, 14f);

            Assert.IsFalse(show.IsCompleted);
        }

        // ── Displayed, player never paused (a network drawing over Unity's activity) ──

        [Test]
        public void DisplayedWithoutAPause_IsNotCutBeforeTheBackstop_ButIsAfter()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();

            Run(svc, 100f);
            Assert.IsFalse(show.IsCompleted, "an ad that does not pause the player keeps running");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 25f);
            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
        }

        [Test]
        public void SlowFrames_CountAsCappedFrames()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowInterstitialAsync();

            for (var i = 0; i < 20; i++) svc.Tick(0.9f); // 18 s on the clock, 2 s of running time

            Assert.IsFalse(show.IsCompleted, "a slow game must not use up the bound");
        }

        [Test]
        public void AHitchAsTheAdAppears_IsNotAPause()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();

            svc.Tick(1.5f);
            Run(svc, 20f);

            Assert.IsFalse(show.IsCompleted, "an ad that does not pause the player is held to the backstop only");
        }

        [Test]
        public void APauseLongAfterDisplayed_IsNotTheAds_AndDoesNotCutIt()
        {
            // An ad drawn over Unity's activity: the player runs under it, then the user leaves the app
            // and comes back to the same ad.
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            Run(svc, 5f);

            svc.Tick(20f);
            Run(svc, 20f);
            Assert.IsFalse(show.IsCompleted, "the ad is still on screen");

            gateway.DeliverRewardReceived();
            gateway.DeliverRewardedHidden();
            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
        }

        [Test]
        public void ASecondPause_StartsTheBoundAgain()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialDisplayed();

            svc.Tick(30f);
            Run(svc, 10f);
            svc.Tick(30f);
            Run(svc, 10f);

            Assert.IsFalse(show.IsCompleted);
        }

        // ── Coming back to the app with the ad still up (iOS: MAX or Unity may resume the player under it) ──

        [TestCase(true, TestName = "ReturningToTheAppUnderAnAd_DoesNotCutIt_FocusWithTheLongFrame")]
        [TestCase(false, TestName = "ReturningToTheAppUnderAnAd_DoesNotCutIt_FocusAFrameLater")]
        public void ReturningToTheAppUnderAnAd_DoesNotCutIt(bool focusWithTheLongFrame)
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();

            // The player was paused by the ad, the user went to the store and came back: frames run again,
            // Displayed is handled only now, and the video is still playing.
            svc.Tick(40f, focusWithTheLongFrame);
            gateway.DeliverRewardedDisplayed();
            if (!focusWithTheLongFrame) svc.Tick(Frame, true);
            Run(svc, 40f);
            Assert.IsFalse(show.IsCompleted, "the ad is still on screen");

            gateway.DeliverRewardReceived();
            gateway.DeliverRewardedHidden();
            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
        }

        [Test]
        public void DisplayedHandledAfterThePause_StillEndsAsClosed()
        {
            // MAX queues Displayed while the player is paused, so on a device it is handled on resume.
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowInterstitialAsync();
            svc.Tick(30f);
            gateway.DeliverInterstitialDisplayed();

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 15.5f);

            Assert.IsTrue(Done(show));
        }

        // ── Late reward ──

        [Test]
        public void ARewardAfterHidden_WithinTheGrace_AnswersRewarded()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();

            Assert.IsFalse(show.IsCompleted, "a hidden with no reward waits for a late one");
            CollectionAssert.AreEqual(new[] { true, false }, _mutes, "the mute is popped at hidden");

            Run(svc, 0.5f);
            gateway.DeliverRewardReceived();

            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
        }

        [Test]
        public void NoRewardWithinTheGrace_AnswersCancelled()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();

            Run(svc, 1.2f);

            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
            Assert.IsFalse(svc.ShowRewardedAsync().IsCompleted, "the next show is accepted after the grace");
        }

        [Test]
        public void DuringTheGrace_ANewRewardedShowIsRefused()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();

            Assert.AreEqual(RewardedResult.NotReady, Done(svc.ShowRewardedAsync()), "a late reward must not land on a new show");
        }

        [Test]
        public void WithoutFrames_AHiddenWithNoReward_AnswersCancelledAtOnce()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway, frames: false);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();

            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
        }

        [Test]
        public void TheGrace_PopsTheMuteOnce_AndReloadsOnce()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var readyChanged = 0;
            svc.RewardedReadyChanged += () => readyChanged++;
            var loads = gateway.LoadRewardedCalls.Count;
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();
            gateway.DeliverRewardedDisplayFailed("after hidden"); // must not pop the mute again
            gateway.DeliverRewardReceived();

            Assert.AreEqual(RewardedResult.Rewarded, Done(show));
            CollectionAssert.AreEqual(new[] { true, false }, _mutes);
            Assert.AreEqual(loads + 1, gateway.LoadRewardedCalls.Count);
            Assert.AreEqual(1, readyChanged);
        }

        [Test]
        public void Teardown_DuringTheGrace_EndsTheShow()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();

            svc.Teardown();

            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
        }

        [Test]
        public void AfterTeardown_AHiddenWithNoReward_AnswersAtOnce()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var show = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            svc.Teardown();

            gateway.DeliverRewardedHidden();

            Assert.AreEqual(RewardedResult.Cancelled, Done(show));
        }

        // ── Stale callbacks ──

        [Test]
        public void AfterATimeOut_TheNextShowsOwnReward_IsPaid()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            svc.ShowRewardedAsync();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 15.5f);

            var second = svc.ShowRewardedAsync();
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardReceived();
            gateway.DeliverRewardedHidden();

            Assert.AreEqual(RewardedResult.Rewarded, Done(second));
        }

        [Test]
        public void ShowsThatKeepFailing_AfterATimeOut_StallAtMostOnce()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            svc.ShowInterstitialAsync();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 15.5f);

            // Its own failure cannot be told from the first show's late one, so it runs to the bound...
            var second = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialDisplayFailed("second");
            Assert.IsFalse(second.IsCompleted);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 15.5f);

            // ...but that must not repeat for every later show.
            var third = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialDisplayFailed("third");
            Assert.IsFalse(Done(third));
        }

        [Test]
        public void AShowThatIgnoredAnEnd_DoesNotUnguardTheShowsAfterIt()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var timedOut = new System.Text.RegularExpressions.Regex("Interstitial show timed out");
            for (var i = 0; i < 3; i++) LogAssert.Expect(LogType.Warning, timedOut);

            svc.ShowInterstitialAsync();
            Run(svc, 15.5f);
            svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialHidden(); // ignored; this show then reaches the bound itself
            Run(svc, 15.5f);
            svc.ShowInterstitialAsync();
            Run(svc, 15.5f);

            var last = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialHidden(); // the third show's, late

            Assert.IsFalse(last.IsCompleted);
        }

        [Test]
        public void LongAfterATimeOut_AFailureIsTheNewShowsOwn()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            svc.ShowInterstitialAsync();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 15.5f);
            _clock.Advance(60f);

            var second = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialDisplayFailed("second");

            Assert.IsFalse(Done(second));
        }

        // ── The ticker ──

        [Test]
        public void TheTicker_MeasuresFromTheShow_NotFromTheFrameBefore()
        {
            var host = new GameObject("ticker");
            try
            {
                var ticks = new List<(float delta, bool returned)>();
                var ticker = host.AddComponent<AdsFrameTicker>();
                ticker.Begin((delta, returned) => ticks.Add((delta, returned)), 100d);
                ticker.Frame(100.5d);
                ticker.Restart(130d); // a show starts late in a frame that took 30 s (a load, or time in the background)
                ticker.Frame(130.1d);
                ticker.NoteReturnToApp();
                ticker.Frame(130.2d);
                ticker.Frame(130.3d);

                Assert.AreEqual(4, ticks.Count);
                Assert.AreEqual(0.5f, ticks[0].delta, 1e-3f);
                Assert.AreEqual(0.1f, ticks[1].delta, 1e-3f);
                Assert.IsFalse(ticks[1].returned);
                Assert.IsTrue(ticks[2].returned);
                Assert.IsFalse(ticks[3].returned, "reported once");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ALateHiddenOfATimedOutShow_DoesNotEndTheNextShow()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            var first = svc.ShowInterstitialAsync();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Interstitial show timed out"));
            Run(svc, 15.5f);
            Assert.IsFalse(Done(first));

            var second = svc.ShowInterstitialAsync();
            gateway.DeliverInterstitialHidden(); // the first show's, arriving late
            Assert.IsFalse(second.IsCompleted, "a late hidden of the timed-out show must not end this one");

            gateway.DeliverInterstitialDisplayed();
            gateway.DeliverInterstitialHidden();
            Assert.IsTrue(Done(second));
        }

        [Test]
        public void ALateRewardOfATimedOutShow_DoesNotPayTheNextShow()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);
            svc.ShowRewardedAsync();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Rewarded show timed out"));
            Run(svc, 15.5f);

            var second = svc.ShowRewardedAsync();
            gateway.DeliverRewardReceived(); // the first show's
            gateway.DeliverRewardedHidden(); // the first show's
            gateway.DeliverRewardedDisplayed();
            gateway.DeliverRewardedHidden();
            Run(svc, 1.2f);

            Assert.AreEqual(RewardedResult.Cancelled, Done(second));
        }

        [Test]
        public void AHiddenWithNoShowInProgress_PopsNoMute()
        {
            var gateway = ReadyGateway();
            var svc = NewService(gateway);

            gateway.DeliverInterstitialHidden();
            gateway.DeliverRewardedHidden();

            CollectionAssert.IsEmpty(_mutes);
        }
    }
}
