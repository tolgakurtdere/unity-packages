using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using TK.Analytics;

namespace TK.Analytics.Tests
{
    [TestFixture]
    public sealed class ConsoleAnalyticsBackendTests
    {
        // 1
        [Test]
        public void InitializeAsync_Completes()
        {
            var t = new ConsoleAnalyticsBackend().InitializeAsync();

            Assert.IsTrue(t.IsCompleted);
        }

        // 2
        [Test]
        public void LogEvent_WritesToConsole()
        {
            // The backend writes name and params on one console line, e.g. "[Analytics] event 'e' {n=3}".
            // A single regex asserts both fragments; two separate Expect calls would each demand their own
            // matching log entry (there is only one), so match name and the "n=3" param fragment together.
            LogAssert.Expect(LogType.Log, new Regex("event 'e'.*n=3"));

            new ConsoleAnalyticsBackend().LogEvent(
                new AnalyticsEvent("e", new[] { AnalyticsParam.Long("n", 3) }));
        }

        // 3
        [Test]
        public void Flush_WritesToConsole()
        {
            LogAssert.Expect(LogType.Log, new Regex("flush"));

            new ConsoleAnalyticsBackend().Flush();
        }

        // 4
        [Test]
        public void SetCollectionEnabled_WritesToConsole()
        {
            var backend = new ConsoleAnalyticsBackend();

            LogAssert.Expect(LogType.Log, new Regex("collection on"));
            backend.SetCollectionEnabled(true);

            LogAssert.Expect(LogType.Log, new Regex("collection off"));
            backend.SetCollectionEnabled(false);
        }

        // 5
        [Test]
        public void Revenue_IsWrittenTheSameInEveryCulture()
        {
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                var backend = new ConsoleAnalyticsBackend();

                LogAssert.Expect(LogType.Log, new Regex(@"purchase 'p' 1\.99 USD"));
                backend.LogPurchase(new AnalyticsPurchase("p", 1.99, "USD", "tx1"));

                LogAssert.Expect(LogType.Log, new Regex(@"unit1 0\.25 USD"));
                backend.LogAdRevenue(new AnalyticsAdRevenue("banner", "admob", "unit1", 0.25, "USD", "main"));
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }
    }
}
