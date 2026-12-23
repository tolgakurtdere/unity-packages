using System.Threading.Tasks;

namespace TK.Analytics
{
    /// <summary>
    /// Analytics backend adapter seam. The package ships no vendor backend (Firebase/Adjust are Samples)
    /// beyond the built-in ConsoleAnalyticsBackend. Implementations MUST NOT throw — the service wraps
    /// every call in try/catch, logs, and continues, so one bad backend never blocks the others.
    /// A backend with no native revenue API maps LogPurchase/LogAdRevenue onto a LogEvent internally;
    /// a backend that does not care about a call simply no-ops.
    /// </summary>
    public interface IAnalyticsBackend
    {
        string Name { get; }

        /// <summary>
        /// Starts the SDK. Called once, and only after the player's consent: an SDK that is started
        /// somewhere else as well does not wait for it.
        /// </summary>
        Task InitializeAsync();

        /// <summary>
        /// Turns on or off what the SDK gathers and sends on its own (sessions, screens, first opens).
        /// Called right after <see cref="InitializeAsync"/> with the state in force, "off" included, and
        /// then at every change. On while the consent is granted and <see cref="IAnalytics.IsEnabled"/>
        /// is true. An SDK that gathers nothing by itself leaves this empty.
        /// </summary>
        void SetCollectionEnabled(bool enabled);

        void LogEvent(AnalyticsEvent evt);
        void LogPurchase(AnalyticsPurchase purchase);
        void LogAdRevenue(AnalyticsAdRevenue adRevenue);
        void SetUserProperty(string key, string value);
        void SetUserId(string userId);
        void Flush();
    }
}
