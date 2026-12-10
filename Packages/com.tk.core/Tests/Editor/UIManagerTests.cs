using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using TK.Core.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using TestLayout = TK.Core.Tests.TestUi.TestLayout;
using TestOverlay = TK.Core.Tests.TestUi.TestOverlay;
using TestPopup = TK.Core.Tests.TestUi.TestPopup;
using ControlledPopup = TK.Core.Tests.TestUi.ControlledPopup;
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

        private ControlledPopup CreateControlledPopup(string name)
        {
            var popup = CreateUiObject(name).AddComponent<ControlledPopup>();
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

        // ── A show and a hide that overlap (0.11.0) ──

        [Test]
        public async Task AShow_DuringAHide_LeavesThePopupShown()
        {
            var popup = CreateControlledPopup("Offer");
            await popup.SetActivationStateAsync(true);
            var hide = new AwaitableCompletionSource();
            popup.NextHide = hide;
            var hiding = popup.SetActivationStateAsync(false); // waits on its animation

            await popup.SetActivationStateAsync(true);
            hide.SetResult();
            await hiding;

            Assert.IsTrue(popup.IsShown);
            Assert.IsTrue(popup.gameObject.activeSelf, "the late hide must not deactivate the popup shown after it");
            Assert.IsTrue(_manager.IsFocused(popup), "it stays on the back stack");
            Assert.IsFalse(popup.InputBlocked, "and takes clicks");
        }

        [Test]
        public async Task AHide_AfterAShowThatInterruptedAHide_HidesThePopup()
        {
            var popup = CreateControlledPopup("Offer");
            await popup.SetActivationStateAsync(true);
            var hide = new AwaitableCompletionSource();
            popup.NextHide = hide;
            var hiding = popup.SetActivationStateAsync(false);
            await popup.SetActivationStateAsync(true);
            hide.SetResult();
            await hiding;

            await popup.SetActivationStateAsync(false);

            Assert.IsFalse(popup.IsShown);
            Assert.IsFalse(popup.gameObject.activeSelf, "later hides still work");
            Assert.IsFalse(_manager.IsFocused(popup));
        }

        [Test]
        public async Task AHide_DuringAShow_LeavesThePopupHidden()
        {
            var popup = CreateControlledPopup("Offer");
            var display = new AwaitableCompletionSource();
            popup.NextDisplay = display;
            var showing = popup.SetActivationStateAsync(true); // waits on its animation

            await popup.SetActivationStateAsync(false);
            display.SetResult();
            await showing;

            Assert.IsFalse(popup.IsShown);
            Assert.IsFalse(popup.gameObject.activeSelf, "the late show must not bring it back");
            Assert.IsFalse(_manager.IsFocused(popup));
            Assert.IsFalse(popup.InputBlocked);
        }

        [Test]
        public async Task AShowThatEnds_DuringALaterHide_KeepsClicksBlocked()
        {
            var popup = CreateControlledPopup("Offer");
            var display = new AwaitableCompletionSource();
            var hide = new AwaitableCompletionSource();
            popup.NextDisplay = display;
            var showing = popup.SetActivationStateAsync(true);
            popup.NextHide = hide;
            var hiding = popup.SetActivationStateAsync(false);

            display.SetResult(); // the show's animation ends while the hide's still runs
            await showing;

            Assert.IsTrue(popup.InputBlocked, "a closing popup must not take clicks");

            hide.SetResult();
            await hiding;
            Assert.IsFalse(popup.gameObject.activeSelf);
        }

        // ── The popup queue moves on however a queued popup closes (0.11.0) ──

        [Test]
        public async Task AQueuedPopup_HiddenDirectly_LetsTheNextOneShow()
        {
            var first = CreatePopup("First");
            var second = CreatePopup("Second");
            await _manager.ShowPopup(first, PopupShowMode.Queue);
            await _manager.ShowPopup(second, PopupShowMode.Queue);
            Assert.IsFalse(second.IsShown, "sanity: the second waits in the queue");

            await first.SetActivationStateAsync(false); // not through ClosePopup

            Assert.IsTrue(second.IsShown, "the queue must not stall");
        }

        [Test]
        public async Task APopupQueuedTwice_IsShownAgainAfterItCloses()
        {
            // A double tap on a button that shows the same cached popup queues the one instance twice.
            var shop = CreatePopup("Shop");
            await _manager.ShowPopup(shop, PopupShowMode.Queue);
            await _manager.ShowPopup(shop, PopupShowMode.Queue);

            await _manager.ClosePopup(shop);

            Assert.IsTrue(shop.IsShown, "its second turn shows it again");
            Assert.IsTrue(shop.gameObject.activeSelf, "and it is really on screen");
            Assert.IsTrue(_manager.IsFocused(shop));

            await _manager.ClosePopup(shop);

            Assert.IsFalse(shop.IsShown);
            Assert.IsFalse(shop.gameObject.activeSelf, "the second close takes it down for good");
        }

        [Test]
        public async Task TheNextQueuedPopup_EntersAfterTheClosingOneHasClosed()
        {
            var first = CreateControlledPopup("First");
            var second = CreateControlledPopup("Second");
            await _manager.ShowPopup(first, PopupShowMode.Queue);
            await _manager.ShowPopup(second, PopupShowMode.Queue);
            var firstActiveWhenSecondEntered = true;
            second.Entered = () => firstActiveWhenSecondEntered = first.gameObject.activeSelf;

            await _manager.ClosePopup(first);

            Assert.IsTrue(second.IsShown);
            Assert.IsFalse(firstActiveWhenSecondEntered, "the next popup must not enter while the last one is still closing");
        }

        [Test]
        public async Task ClosePopup_OfAPopupShownAgainDuringItsHide_DoesNotMoveTheQueue()
        {
            var first = CreateControlledPopup("First");
            var second = CreatePopup("Second");
            await _manager.ShowPopup(first, PopupShowMode.Queue);
            await _manager.ShowPopup(second, PopupShowMode.Queue);
            var hide = new AwaitableCompletionSource();
            first.NextHide = hide;
            var closing = _manager.ClosePopup(first);

            await first.SetActivationStateAsync(true); // back before its hide ended
            hide.SetResult();
            await closing;

            Assert.IsTrue(first.IsShown);
            Assert.IsFalse(second.IsShown, "the queued popup still waits its turn");
        }

        [Test]
        public async Task APopupShownAgainFromItsOwnExit_StaysShown()
        {
            var popup = CreateControlledPopup("Offer");
            await popup.SetActivationStateAsync(true);
            var reshown = false;
            popup.Exited = () =>
            {
                if (reshown) return;
                reshown = true;
                _ = popup.SetActivationStateAsync(true);
            };

            await popup.SetActivationStateAsync(false);

            Assert.IsTrue(popup.IsShown);
            Assert.IsTrue(popup.gameObject.activeSelf, "the hide must not deactivate what its own exit showed again");
        }

        [Test]
        public async Task ClosingAnotherPopup_DoesNotMoveTheQueue()
        {
            var first = CreatePopup("First");
            var second = CreatePopup("Second");
            var other = CreatePopup("Other");
            await _manager.ShowPopup(first, PopupShowMode.Queue);
            await _manager.ShowPopup(second, PopupShowMode.Queue);
            await _manager.ShowPopup(other, PopupShowMode.Immediate);

            await _manager.ClosePopup(other);

            Assert.IsTrue(first.IsShown);
            Assert.IsFalse(second.IsShown, "only the queued popup's own close moves the queue");
        }

        [Test]
        public async Task ClosePopup_OnAQueuedPopup_ShowsOnlyTheNextOne()
        {
            var first = CreatePopup("First");
            var second = CreatePopup("Second");
            var third = CreatePopup("Third");
            await _manager.ShowPopup(first, PopupShowMode.Queue);
            await _manager.ShowPopup(second, PopupShowMode.Queue);
            await _manager.ShowPopup(third, PopupShowMode.Queue);

            await _manager.ClosePopup(first);

            Assert.IsTrue(second.IsShown);
            Assert.IsFalse(third.IsShown, "one close moves the queue on by one");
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
