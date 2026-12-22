using System;
using System.Diagnostics;
using UnityEngine;

namespace TK.Ads
{
    /// <summary>
    /// Play mode only: calls the service's watchdog once per frame with the real seconds since the
    /// previous frame. A Stopwatch runs on while the player is paused, so the first frame after an ad
    /// that paused the player reports the whole pause, which is how the watchdog sees it.
    /// </summary>
    internal sealed class AdsFrameTicker : MonoBehaviour
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private double _last;
        private bool _returnedToApp;
        private Action<float, bool> _tick;

        internal static AdsFrameTicker Create(Action<float, bool> tick)
        {
            // Not HideAndDontSave: DontSave objects outlive play mode in the editor.
            var host = new GameObject("TK.Ads.FrameTicker") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(host);
            var ticker = host.AddComponent<AdsFrameTicker>();
            ticker.Begin(tick, ticker._stopwatch.Elapsed.TotalSeconds);
            return ticker;
        }

        internal void Begin(Action<float, bool> tick, double now)
        {
            _tick = tick;
            Restart(now);
        }

        /// <summary>A show starts now: the time before it, however long this frame took, is not the ad's.</summary>
        internal void Restart() => Restart(_stopwatch.Elapsed.TotalSeconds);

        internal void Restart(double now)
        {
            _last = now;
            _returnedToApp = false;
        }

        internal void NoteReturnToApp() => _returnedToApp = true;

        // iOS resumes the player when the app becomes active, sometimes with the ad still up. On Android
        // the ad's own close gives Unity's activity the focus back, so there it says nothing.
        private void OnApplicationFocus(bool focused)
        {
            if (focused && Application.platform != RuntimePlatform.Android) NoteReturnToApp();
        }

        internal void Frame(double now)
        {
            var delta = (float)(now - _last);
            _last = now;
            var returned = _returnedToApp;
            _returnedToApp = false;
            _tick?.Invoke(delta, returned);
        }

        private void Update() => Frame(_stopwatch.Elapsed.TotalSeconds);
    }
}
