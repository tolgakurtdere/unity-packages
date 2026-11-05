using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using TK.Core.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using TestLayout = TK.Core.Tests.TestUi.TestLayout;
using TestOverlay = TK.Core.Tests.TestUi.TestOverlay;
using TestPopup = TK.Core.Tests.TestUi.TestPopup;
using TestUIManager = TK.Core.Tests.TestUi.TestUIManager;

namespace TK.Core.Tests
{
    [TestFixture]
    public class UIManagerTests
    {
        private GameObject _go;
        private TestUIManager _manager;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("UIManager", typeof(TestUIManager));
            _manager = _go.GetComponent<TestUIManager>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var ui in _ui)
            {
                if (ui) Object.DestroyImmediate(ui);
            }

            _ui.Clear();
            if (_go) Object.DestroyImmediate(_go);
            _go = null;
        }

        private readonly List<GameObject> _ui = new();

        // The UI below routes OnUIEnter/OnUIExit through UIManager.Instance, found by type: _manager.
        private GameObject CreateUiObject(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            _ui.Add(go);
            return go;
        }

        private TestOverlay CreateOverlay()
        {
            var overlay = CreateUiObject("TaskOverlay").AddComponent<TestOverlay>();
            overlay.InvokeAwake();
            return overlay;
        }

        private TestPopup CreatePopup(string name)
        {
            var popup = CreateUiObject(name).AddComponent<TestPopup>();
            popup.InvokeAwake();
            return popup;
        }

        private TestLayout CreateLayout(string name)
        {
            var layout = CreateUiObject(name).AddComponent<TestLayout>();
            layout.InvokeAwake();
            return layout;
        }

        [Test]
        public void BackInput_IsActiveByDefault()
        {
            Assert.IsTrue(_manager.BackInputEnabled);
            Assert.IsTrue(_manager.IsBackInputActive);
        }

        [Test]
        public void BackInputSuppressions_AreRefCounted_SoOverlappingFlowsCompose()
        {
            _manager.PushBackInputSuppression();
            _manager.PushBackInputSuppression(); // a second, overlapping flow

            _manager.PopBackInputSuppression();
            Assert.IsFalse(_manager.IsBackInputActive, "The other flow's suppression must still hold.");

            _manager.PopBackInputSuppression();
            Assert.IsTrue(_manager.IsBackInputActive);
        }

        [Test]
        public void MasterSwitch_AndSuppressions_AreIndependent()
        {
            _manager.BackInputEnabled = false;
            _manager.PushBackInputSuppression();
            _manager.PopBackInputSuppression();

            Assert.IsFalse(_manager.BackInputEnabled, "Suppression cycles must not write the master switch.");
            Assert.IsFalse(_manager.IsBackInputActive);

            _manager.BackInputEnabled = true;
            Assert.IsTrue(_manager.IsBackInputActive);
        }

        [Test]
        public void UnbalancedPop_ThrowsLoudly()
        {
            Assert.That(() => _manager.PopBackInputSuppression(),
                Throws.InvalidOperationException, "Unbalanced pops are a caller bug and must not pass silently.");
        }

        [Test]
        public async Task CloseActivePopups_LeavesTheTaskOverlayUp()
        {
            // B-21: closing every popup closed the busy overlay too, while its ShowTask holders still thought it was up.
            var overlay = CreateOverlay();
            overlay.Show(out _);
            var popup = CreatePopup("Popup");
            await _manager.ShowPopup(popup, PopupShowMode.Immediate);

            await _manager.CloseActivePopupsAsync();

            Assert.IsFalse(popup.IsShown, "Every other popup closes.");
            Assert.IsTrue(overlay.IsShown, "The busy overlay is its holders' to hide.");
            Assert.IsTrue(_manager.IsFocused(overlay));
        }

        [Test]
        public async Task ShowLayout_LeavesTheTaskOverlayUpAndOnTopOfTheBackStack()
        {
            var overlay = CreateOverlay();
            overlay.Show(out var holder);
            var layout = CreateLayout("Gameplay");

            await _manager.ShowLayout(layout);

            Assert.IsTrue(overlay.IsShown, "A layout change during a load must not drop the input block.");
            Assert.AreSame(layout, _manager.ActiveLayout);
            Assert.IsTrue(_manager.IsFocused(overlay), "A layout shown while busy goes below the overlay: back stays swallowed.");
            Assert.IsFalse(_manager.IsFocused(layout));

            overlay.Hide(holder);

            Assert.IsTrue(_manager.IsFocused(layout), "Once the overlay goes, the layout has the back button.");
        }

        [Test]
        public async Task APopupShownWhileBusy_GoesBelowTheTaskOverlay()
        {
            var overlay = CreateOverlay();
            overlay.Show(out var holder);
            var popup = CreatePopup("Popup");

            await _manager.ShowPopup(popup, PopupShowMode.Immediate);

            Assert.IsTrue(_manager.IsFocused(overlay));

            overlay.Hide(holder);

            Assert.IsTrue(_manager.IsFocused(popup));
        }

        [Test]
        public async Task TwoOverlays_BothStayAboveALayoutShownWhileBusy()
        {
            var first = CreateOverlay();
            first.Show(out var firstHolder);
            var second = CreateOverlay();
            second.Show(out var secondHolder);
            var layout = CreateLayout("Gameplay");

            await _manager.ShowLayout(layout);
            second.Hide(secondHolder);

            Assert.IsTrue(_manager.IsFocused(first), "The layout goes below every shown overlay, not only the top one.");

            first.Hide(firstHolder);

            Assert.IsTrue(_manager.IsFocused(layout));
        }

        [Test]
        public async Task ADestroyedOverlay_DoesNotHoldTheBackStack()
        {
            // An overlay destroyed while shown (a scene unload, a ReleaseUI) never exits; it must not keep the top for good.
            var overlay = CreateOverlay();
            overlay.Show(out _);
            Object.DestroyImmediate(overlay.gameObject);
            var layout = CreateLayout("Menu");

            await _manager.ShowLayout(layout);

            Assert.IsTrue(_manager.IsFocused(layout));

            var popup = CreatePopup("Offer");
            await _manager.ShowPopup(popup, PopupShowMode.Optional);

            Assert.IsTrue(popup.IsShown, "The destroyed overlay left the stack, so it no longer counts as an open popup.");
        }

        [Test]
        public async Task AnOptionalPopup_IsDiscardedWhileTheTaskOverlayIsUp_ALayoutChangeInBetween()
        {
            var overlay = CreateOverlay();
            overlay.Show(out var holder);
            await _manager.ShowLayout(CreateLayout("Gameplay"));
            var popup = CreatePopup("Offer");

            await _manager.ShowPopup(popup, PopupShowMode.Optional);

            Assert.IsFalse(popup.IsShown, "Busy is busy.");
            CollectionAssert.AreEqual(new[] { popup.gameObject }, _manager.Released, "A discarded popup goes back through the release seam.");

            overlay.Hide(holder);
        }
    }
}
