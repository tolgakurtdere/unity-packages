using System;
using UnityEngine;

namespace TK.Core.UI
{
    /// <summary>
    /// Keeps a rect on the screen's safe area, clear of a notch and a home bar. It goes on the
    /// stretched rect that holds a layout's content, with the background outside it, and the rect's
    /// parent has to fill the screen: the anchors written here are the parent's. An edge can stay at
    /// the screen's edge instead, and padding adds space on the edges that follow the area. While the
    /// area and the settings stay the same nothing is written, so an anchor moved by hand stays put.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        // Screen.safeArea can come back with rounding of its own, and an exact compare would write on every frame.
        private const float Tolerance = 0.0005f;

        private static readonly Rect FullScreen = new(0f, 0f, 1f, 1f);

        [Header("Edges that follow the safe area (a closed edge stays at the screen's edge)")]
        [SerializeField] private bool top = true;
        [SerializeField] private bool bottom = true;
        [SerializeField] private bool left = true;
        [SerializeField] private bool right = true;

        [Tooltip("Extra space on the edges that follow the safe area, in canvas units.")]
        [SerializeField] private RectOffset padding = new();

        private Func<Rect> _read;
        private bool _hasFitted;
        private Rect _area;
        private (bool, bool, bool, bool, int, int, int, int) _settings;

        /// <summary>
        /// Reads the area, and fits the rect to it if it or a setting changed since the last fit.
        /// OnEnable and LateUpdate call this; a read that cannot be used counts as the full screen.
        /// </summary>
        public void Refresh()
        {
            var area = _read != null ? _read() : ReadScreen();
            if (!IsUsable(area))
            {
                area = FullScreen;
            }

            var settings = (top, bottom, left, right, padding.top, padding.bottom, padding.left, padding.right);
            if (_hasFitted && settings == _settings && Matches(area, _area))
            {
                return;
            }

            _hasFitted = true;
            _area = area;
            _settings = settings;

            var rect = (RectTransform)transform;
            rect.anchorMin = new Vector2(left ? area.xMin : 0f, bottom ? area.yMin : 0f);
            rect.anchorMax = new Vector2(right ? area.xMax : 1f, top ? area.yMax : 1f);
            rect.offsetMin = new Vector2(left ? padding.left : 0f, bottom ? padding.bottom : 0f);
            rect.offsetMax = new Vector2(right ? -padding.right : 0f, top ? -padding.top : 0f);
        }

        /// <summary>
        /// Reads the area from <paramref name="read"/> in place of the screen, for tests and a fake
        /// notch. Its rect is normalized: 0 to 1 from the left and the bottom. Null gives the screen's
        /// read back. It takes effect on the next LateUpdate with no other call.
        /// </summary>
        public void ReadFrom(Func<Rect> read) => _read = read;

        private void OnEnable() => Refresh();

        private void LateUpdate() => Refresh();

        private static Rect ReadScreen() => Normalize(Screen.safeArea, Screen.width, Screen.height);

        // A screen of no size divides to NaN or infinity here, which IsUsable turns down.
        private static Rect Normalize(Rect pixels, float screenWidth, float screenHeight) =>
            new(pixels.x / screenWidth, pixels.y / screenHeight, pixels.width / screenWidth, pixels.height / screenHeight);

        private static bool IsUsable(Rect area) =>
            area.width > 0f && area.height > 0f
            && IsFinite(area.x) && IsFinite(area.y) && IsFinite(area.width) && IsFinite(area.height);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // The last fit's area, not the last read's: an area creeping below the tolerance still arrives.
        private static bool Matches(Rect a, Rect b) =>
            Mathf.Abs(a.xMin - b.xMin) <= Tolerance
            && Mathf.Abs(a.yMin - b.yMin) <= Tolerance
            && Mathf.Abs(a.xMax - b.xMax) <= Tolerance
            && Mathf.Abs(a.yMax - b.yMax) <= Tolerance;
    }
}
