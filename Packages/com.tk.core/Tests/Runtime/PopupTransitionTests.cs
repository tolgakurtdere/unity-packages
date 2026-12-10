using System.Collections;
using NUnit.Framework;
using TK.Core.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace TK.Core.Tests
{
    /// <summary>
    /// The default popup transition runs on real frames (0.11.0): a pause screen that sets
    /// Time.timeScale to 0 must still see its popup appear. EditMode never advances a frame.
    /// </summary>
    public class PopupTransitionTests
    {
        private GameObject _popup;
        private float _timeScale;

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale;
            _popup = new GameObject("Popup", typeof(RectTransform), typeof(CanvasGroup));
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _timeScale;
            Object.Destroy(_popup);
        }

        private UITransitionContext Context() =>
            new(_popup.GetComponent<CanvasGroup>(), (RectTransform)_popup.transform, null, 0.2f);

        private static IEnumerator WaitFor(Awaitable animation, float realSeconds)
        {
            var deadline = Time.realtimeSinceStartup + realSeconds;
            while (!animation.GetAwaiter().IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
        }

        [UnityTest]
        public IEnumerator AShow_AtTimeScaleZero_Completes()
        {
            Time.timeScale = 0f;

            var show = new DefaultPopupTransition().PlayShowAsync(Context());
            yield return WaitFor(show, 2f);

            Assert.IsTrue(show.GetAwaiter().IsCompleted, "a paused game's popup must still finish appearing");
            Assert.AreEqual(1f, _popup.GetComponent<CanvasGroup>().alpha, 1e-4f);
        }

        [UnityTest]
        public IEnumerator AHide_AtTimeScaleZero_Completes()
        {
            _popup.GetComponent<CanvasGroup>().alpha = 1f;
            Time.timeScale = 0f;

            var hide = new DefaultPopupTransition().PlayHideAsync(Context());
            yield return WaitFor(hide, 2f);

            Assert.IsTrue(hide.GetAwaiter().IsCompleted, "a paused game's popup must still finish closing");
            Assert.AreEqual(0f, _popup.GetComponent<CanvasGroup>().alpha, 1e-4f);
        }
    }
}
