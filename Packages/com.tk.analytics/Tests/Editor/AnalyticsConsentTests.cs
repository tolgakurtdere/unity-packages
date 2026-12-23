using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using TK.Analytics;
using UnityEngine;
using UnityEngine.TestTools;

namespace TK.Analytics.Tests
{
    /// <summary>
    /// What the player's consent and the kill-switch do to the backends themselves: when they start, and
    /// what they are told about the data they gather on their own.
    /// </summary>
    [TestFixture]
    public sealed class AnalyticsConsentTests
    {
        private static AnalyticsService NewService(params FakeAnalyticsBackend[] backends)
            => new(backends);

        private static FakeAnalyticsBackend Pending(string name = "pending")
            => new(name) { PendingInit = new TaskCompletionSource<bool>() };

        // ── The start waits for the consent ──

        // 1
        [Test]
        public void Start_WithoutConsent_StartsNothing_AndDoesNotWait()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            var start = service.StartAsync();

            Assert.IsTrue(start.IsCompleted, "a bootstrap that awaits the start goes on");
            Assert.AreEqual(0, backend.InitializeCalls);
            Assert.IsFalse(service.IsStarted);
        }

        // 2
        [Test]
        public void Start_AfterDenied_StartsNothing()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.SetConsent(false);
            var start = service.StartAsync();

            Assert.IsTrue(start.IsCompleted);
            Assert.AreEqual(0, backend.InitializeCalls);
            Assert.AreEqual(0, backend.Collection.Count, "a backend that has not started is told nothing");
            Assert.IsFalse(service.IsStarted);
        }

        // 3
        [Test]
        public void ConsentAfterStart_StartsTheBackends_ThenSendsTheBuffer()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            _ = service.StartAsync();
            service.LogEvent("e");
            service.SetConsent(true);

            CollectionAssert.AreEqual(new[] { "init", "collection:on", "event:e" }, backend.Trace);
            Assert.IsTrue(service.IsStarted);
        }

        // 4
        [Test]
        public void ConsentAfterDenied_StartsTheBackends()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            _ = service.StartAsync();
            service.SetConsent(false);
            service.SetConsent(true);

            CollectionAssert.AreEqual(new[] { "init", "collection:on" }, backend.Trace);
        }

        // 5
        [Test]
        public void Consent_WithoutStartAsync_StartsNothing()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.SetConsent(true);

            Assert.AreEqual(0, backend.InitializeCalls);
            Assert.IsFalse(service.IsStarted);
        }

        // 6
        [Test]
        public async Task StartAsync_DuringAStart_WaitsForThatOne()
        {
            var backend = Pending();
            var service = NewService(backend);

            _ = service.StartAsync();
            service.SetConsent(true);
            var start = service.StartAsync();

            Assert.IsFalse(start.IsCompleted, "the backend is still starting");
            Assert.AreEqual(1, backend.InitializeCalls);

            backend.PendingInit.SetResult(true);
            await start;

            Assert.IsTrue(service.IsStarted);
            Assert.AreEqual(1, backend.InitializeCalls);
        }

        // 7
        [Test]
        public async Task ConsentTakenBackAndGivenAgain_InitializesOnce()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.SetConsent(true);
            await service.StartAsync();
            service.SetConsent(false);
            service.SetConsent(true);
            await service.StartAsync();
            service.LogEvent("e");

            CollectionAssert.AreEqual(
                new[] { "init", "collection:on", "collection:off", "collection:on", "event:e" }, backend.Trace);
        }

        // 8
        [Test]
        public async Task ConsentTakenBackDuringAStart_StopsTheRest_AndTheNextConsentGoesOn()
        {
            var first = Pending("first");
            var second = new FakeAnalyticsBackend("second");
            var service = NewService(first, second);

            service.SetConsent(true);
            var start = service.StartAsync();
            service.SetConsent(false);
            first.PendingInit.SetResult(true);
            await start;

            CollectionAssert.AreEqual(new[] { "init", "collection:off" }, first.Trace);
            Assert.AreEqual(0, second.Trace.Count, "no consent any more: the second never starts");
            Assert.IsFalse(service.IsStarted);

            service.SetConsent(true);

            CollectionAssert.AreEqual(new[] { "init", "collection:off", "collection:on" }, first.Trace);
            CollectionAssert.AreEqual(new[] { "init", "collection:on" }, second.Trace);
            Assert.IsTrue(service.IsStarted);
        }

        // 9
        [Test]
        public async Task ConsentTakenBackAndGivenAgainDuringAStart_StartsEachOnce()
        {
            var first = Pending("first");
            var second = new FakeAnalyticsBackend("second");
            var service = NewService(first, second);

            service.SetConsent(true);
            var start = service.StartAsync();
            service.SetConsent(false);
            service.SetConsent(true);
            service.LogEvent("e");
            first.PendingInit.SetResult(true);
            await start;

            CollectionAssert.AreEqual(new[] { "init", "collection:on", "event:e" }, first.Trace);
            CollectionAssert.AreEqual(new[] { "init", "collection:on", "event:e" }, second.Trace);
        }

        // 10
        [Test]
        public void AskingAgainFromInsideAStart_StartsEachOnce()
        {
            AnalyticsService service = null;
            var backend = new CallbackBackend(() =>
            {
                service.SetConsent(true);
                _ = service.StartAsync();
            });
            service = new AnalyticsService(new IAnalyticsBackend[] { backend });

            service.SetConsent(true);
            _ = service.StartAsync();

            Assert.AreEqual(1, backend.InitializeCalls);
            Assert.IsTrue(service.IsStarted);
        }

        // 11
        [Test]
        public async Task EventsWaitUntilEveryBackendHasStarted()
        {
            var first = new FakeAnalyticsBackend("first");
            var second = Pending("second");
            var service = NewService(first, second);

            service.SetConsent(true);
            var start = service.StartAsync();
            service.LogEvent("e");
            Assert.AreEqual(0, first.Events.Count, "the second is still starting");
            Assert.AreEqual(0, second.Events.Count);

            second.PendingInit.SetResult(true);
            await start;

            Assert.AreEqual(1, first.Events.Count);
            Assert.AreEqual(1, second.Events.Count);
        }

        // 12
        [Test]
        public async Task ConsentTakenBackWhileTheLastOneStarts_SendsNothingUntilTheNextConsent()
        {
            var backend = Pending();
            var service = NewService(backend);

            service.SetConsent(true);
            var start = service.StartAsync();
            service.LogEvent("a");
            service.SetConsent(false);
            backend.PendingInit.SetResult(true);
            await start;
            service.LogEvent("b");
            service.SetConsent(true);
            service.LogEvent("c");

            CollectionAssert.AreEqual(new[] { "init", "collection:off", "collection:on", "event:c" }, backend.Trace);
        }

        // 13
        [Test]
        public async Task AStartThatFailsLate_DoesNotKeepTheOthersFromStarting()
        {
            var first = Pending("first");
            var second = new FakeAnalyticsBackend("second");
            var service = NewService(first, second);

            service.SetConsent(true);
            var start = service.StartAsync();
            LogAssert.Expect(LogType.Exception, new Regex("late"));
            first.PendingInit.SetException(new System.InvalidOperationException("late"));
            await start;

            Assert.IsTrue(service.IsStarted);
            CollectionAssert.AreEqual(new[] { "init", "collection:on" }, second.Trace);
        }

        // 14
        [Test]
        public async Task WithoutBackends_StartsWithTheConsent()
        {
            var service = NewService();

            await service.StartAsync();
            Assert.IsFalse(service.IsStarted);

            service.SetConsent(true);
            Assert.IsTrue(service.IsStarted);
        }

        // ── What the backends are told ──

        // 15
        [Test]
        public async Task Consent_IsToldToEveryStartedBackend()
        {
            var a = new FakeAnalyticsBackend("a");
            var b = new FakeAnalyticsBackend("b");
            var service = NewService(a, b);

            service.SetConsent(true);
            await service.StartAsync();
            service.SetConsent(false);
            service.SetConsent(true);

            CollectionAssert.AreEqual(new[] { true, false, true }, a.Collection);
            CollectionAssert.AreEqual(new[] { true, false, true }, b.Collection);
        }

        // 16
        [Test]
        public async Task IsEnabled_IsToldToEveryStartedBackend()
        {
            var a = new FakeAnalyticsBackend("a");
            var b = new FakeAnalyticsBackend("b");
            var service = NewService(a, b);

            service.SetConsent(true);
            await service.StartAsync();
            service.IsEnabled = false;
            service.IsEnabled = true;

            CollectionAssert.AreEqual(new[] { true, false, true }, a.Collection);
            CollectionAssert.AreEqual(new[] { true, false, true }, b.Collection);
        }

        // 17
        [Test]
        public async Task Disabled_AtTheStart_IsToldOff()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.IsEnabled = false;
            service.SetConsent(true);
            await service.StartAsync();

            // Firebase keeps the switch between launches: an earlier "on" has to be turned off by a call.
            CollectionAssert.AreEqual(new[] { "init", "collection:off" }, backend.Trace);
        }

        // 18
        [Test]
        public async Task BothHaveToBeOn()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.SetConsent(true);
            await service.StartAsync();
            service.IsEnabled = false;
            service.SetConsent(false);
            service.IsEnabled = true;
            CollectionAssert.AreEqual(new[] { true, false }, backend.Collection, "enabled, but no consent");

            service.SetConsent(true);
            CollectionAssert.AreEqual(new[] { true, false, true }, backend.Collection);
        }

        // 19
        [Test]
        public async Task TheSameStateIsToldOnce()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            service.SetConsent(true);
            await service.StartAsync();
            service.SetConsent(true);
            service.IsEnabled = true;
            service.SetConsent(false);
            service.SetConsent(false);

            CollectionAssert.AreEqual(new[] { true, false }, backend.Collection);
        }

        // 20
        [Test]
        public async Task On_IsToldBeforeTheBufferGoesOut()
        {
            var backend = new FakeAnalyticsBackend();
            var service = NewService(backend);

            // Buffered during the start, kept by the kill-switch, sent when it is back on.
            backend.PendingInit = new TaskCompletionSource<bool>();
            service.SetConsent(true);
            var start = service.StartAsync();
            service.LogEvent("e");
            service.IsEnabled = false;
            backend.PendingInit.SetResult(true);
            await start;
            service.IsEnabled = true;

            CollectionAssert.AreEqual(
                new[] { "init", "collection:off", "collection:on", "event:e" }, backend.Trace);
        }

        // 21
        [Test]
        public async Task ABackendThatThrows_DoesNotKeepTheOthersFromHearing()
        {
            var a = new FakeAnalyticsBackend("fake") { ThrowOnSetCollection = true };
            var b = new FakeAnalyticsBackend("b");
            var service = NewService(a, b);

            LogAssert.Expect(LogType.Exception, new Regex("fake: setcollection threw"));
            service.SetConsent(true);
            await service.StartAsync();
            Assert.IsTrue(service.IsStarted);

            LogAssert.Expect(LogType.Exception, new Regex("fake: setcollection threw"));
            service.SetConsent(false);

            CollectionAssert.AreEqual(new[] { true, false }, b.Collection);
        }

        // 22
        [Test]
        public async Task ABackendWhoseStartFailed_IsToldToo()
        {
            var backend = new FakeAnalyticsBackend("fake") { ThrowOnInit = true };
            var service = NewService(backend);

            LogAssert.Expect(LogType.Exception, new Regex("fake: init threw"));
            service.SetConsent(true);
            await service.StartAsync();
            service.SetConsent(false);

            // It may have come up in part, and it is sent the events as well.
            CollectionAssert.AreEqual(new[] { true, false }, backend.Collection);
        }

        // 23
        [Test]
        public async Task AChangeWhileTheyAreBeingTold_LeavesAllOnTheLastState()
        {
            AnalyticsService service = null;
            var first = new CallbackBackend(null, enabled => { if (enabled) service.SetConsent(false); });
            var second = new FakeAnalyticsBackend("second");
            service = new AnalyticsService(new IAnalyticsBackend[] { first, second });

            // Started with the kill-switch on, so that the consent is not taken back during the start.
            service.IsEnabled = false;
            service.SetConsent(true);
            await service.StartAsync();
            service.IsEnabled = true;

            Assert.AreEqual(AnalyticsConsent.Denied, service.Consent);
            Assert.IsFalse(second.Collection[second.Collection.Count - 1], "the last word is off");
        }

        // 24
        [Test]
        public async Task DisabledFromInsideAFlush_KeepsTheRestOfTheBuffer()
        {
            AnalyticsService service = null;
            var first = new CallbackBackend(null, null, name => { if (name == "e1") service.IsEnabled = false; });
            var second = new FakeAnalyticsBackend("second");
            service = new AnalyticsService(new IAnalyticsBackend[] { first, second });

            service.LogEvent("e1");
            service.LogEvent("e2");
            service.SetConsent(true);
            await service.StartAsync();
            CollectionAssert.AreEqual(new[] { "init", "collection:on", "collection:off", "event:e1" }, second.Trace);

            service.IsEnabled = true;
            Assert.AreEqual("event:e2", second.Trace[second.Trace.Count - 1]);
        }

        /// <summary>Calls back into the game from inside the service's own calls.</summary>
        private sealed class CallbackBackend : IAnalyticsBackend
        {
            private readonly System.Action _onInit;
            private readonly System.Action<bool> _onCollection;
            private readonly System.Action<string> _onEvent;
            public int InitializeCalls;

            public CallbackBackend(System.Action onInit, System.Action<bool> onCollection = null,
                System.Action<string> onEvent = null)
            {
                _onEvent = onEvent;
                _onInit = onInit;
                _onCollection = onCollection;
            }

            public string Name => "callback";

            public Task InitializeAsync()
            {
                InitializeCalls++;
                if (InitializeCalls == 1) _onInit?.Invoke();
                return Task.CompletedTask;
            }

            public void SetCollectionEnabled(bool enabled) => _onCollection?.Invoke(enabled);
            public void LogEvent(AnalyticsEvent evt) => _onEvent?.Invoke(evt.Name);
            public void LogPurchase(AnalyticsPurchase purchase) { }
            public void LogAdRevenue(AnalyticsAdRevenue adRevenue) { }
            public void SetUserProperty(string key, string value) { }
            public void SetUserId(string userId) { }
            public void Flush() { }
        }
    }
}
