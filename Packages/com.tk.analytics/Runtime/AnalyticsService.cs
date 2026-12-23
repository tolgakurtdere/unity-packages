using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace TK.Analytics
{
    /// <summary>
    /// Multi-backend analytics service. Fans every operation out to all backends, gates dispatch on
    /// enabled/consent/started, and buffers (in order, params preserved) whatever cannot dispatch yet.
    /// No backend starts before the consent is granted, and every started backend is told whether it may
    /// gather data on its own (<see cref="IAnalyticsBackend.SetCollectionEnabled"/>).
    /// Each backend call is isolated in try/catch so one throwing backend never blocks the others.
    /// Main-thread-affine: no locking; background-thread callers marshal to the main thread first.
    /// </summary>
    public sealed class AnalyticsService : IAnalytics
    {
        private readonly List<IAnalyticsBackend> _backends;
        private readonly Queue<Action<IAnalyticsBackend>> _queue = new();
        private Task _startTask = Task.CompletedTask;
        private bool _startRequested;
        private bool _starting;
        private int _startedCount;       // the backends before this index have started
        private bool _enabled = true;
        private bool _collecting;        // what the started backends were last told

        public AnalyticsService(IEnumerable<IAnalyticsBackend> backends)
        {
            if (backends == null) throw new ArgumentNullException(nameof(backends));
            _backends = new List<IAnalyticsBackend>(backends);
        }

        public AnalyticsConsent Consent { get; private set; } = AnalyticsConsent.Unknown;

        /// <summary>True once every backend has started, which takes both StartAsync and a granted consent.</summary>
        public bool IsStarted { get; private set; }

        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                _enabled = value;
                TellCollection();  // before the flush: a backend that is off may drop what it gets
                TryFlushQueue();   // re-enabling resumes a paused flush
            }
        }

        private bool IsCollectionAllowed => _enabled && Consent == AnalyticsConsent.Granted;
        private bool IsDispatchAllowed => IsStarted && IsCollectionAllowed;

        // ── Ingestion ──

        public void LogEvent(string name) => Ingest(b => b.LogEvent(new AnalyticsEvent(name)));

        public void LogEvent(string name, params AnalyticsParam[] parameters)
            => Ingest(b => b.LogEvent(new AnalyticsEvent(name, parameters)));

        public void LogPurchase(AnalyticsPurchase purchase) => Ingest(b => b.LogPurchase(purchase));

        public void LogAdRevenue(AnalyticsAdRevenue adRevenue) => Ingest(b => b.LogAdRevenue(adRevenue));

        public void SetUserProperty(string key, string value) => Ingest(b => b.SetUserProperty(key, value));

        public void SetUserId(string userId) => Ingest(b => b.SetUserId(userId));

        private void Ingest(Action<IAnalyticsBackend> op)
        {
            if (!_enabled) return;                            // kill-switch: drop
            if (Consent == AnalyticsConsent.Denied) return;   // GDPR: never send
            if (IsDispatchAllowed) Dispatch(op);              // live
            else _queue.Enqueue(op);                          // buffer (consent Unknown or not started)
        }

        private void Dispatch(Action<IAnalyticsBackend> op)
        {
            for (var i = 0; i < _backends.Count; i++) Call(_backends[i], op);
        }

        private static void Call(IAnalyticsBackend backend, Action<IAnalyticsBackend> op)
        {
            try { op(backend); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void TryFlushQueue()
        {
            while (IsDispatchAllowed && _queue.Count > 0)
                Dispatch(_queue.Dequeue());
        }

        // ── Consent ──

        public void SetConsent(bool granted)
        {
            Consent = granted ? AnalyticsConsent.Granted : AnalyticsConsent.Denied;
            if (!granted) _queue.Clear();   // denied: discard buffered ops, never send
            TellCollection();
            _ = StartBackends();            // a start that waited for the consent; it flushes the buffer
        }

        /// <summary>Passes a change of the collection state on to the backends that have started.</summary>
        private void TellCollection()
        {
            if (_collecting == IsCollectionAllowed) return;
            _collecting = IsCollectionAllowed;
            for (var i = 0; i < _startedCount; i++) TellCollection(_backends[i]);
        }

        // Reads the field, so that a change made from inside one of these calls is the last word for all.
        private void TellCollection(IAnalyticsBackend backend) => Call(backend, b => b.SetCollectionEnabled(_collecting));

        // ── Lifecycle ──

        public Task StartAsync()
        {
            _startRequested = true;
            return StartBackends();
        }

        private Task StartBackends()
        {
            // Nothing to wait for without a consent: the start comes with SetConsent(true).
            if (!_startRequested || Consent != AnalyticsConsent.Granted) return Task.CompletedTask;
            if (!_starting) _startTask = StartBackendsAsync();   // single-flight; goes on where the last one ended
            return _startTask;
        }

        private async Task StartBackendsAsync()
        {
            _starting = true;

            // A consent taken back on the way keeps the rest from starting; the next one goes on from there.
            while (_startedCount < _backends.Count && Consent == AnalyticsConsent.Granted)
            {
                var backend = _backends[_startedCount];
                try { await backend.InitializeAsync(); }
                catch (Exception exception) { Debug.LogException(exception); }

                _startedCount++;
                TellCollection(backend);   // "off" too: a backend may have kept an "on" from an earlier launch
            }

            _starting = false;
            IsStarted = _startedCount == _backends.Count;
            TryFlushQueue();
        }

        public void Flush()
        {
            if (!IsDispatchAllowed) return;
            Dispatch(b => b.Flush());
        }
    }
}
