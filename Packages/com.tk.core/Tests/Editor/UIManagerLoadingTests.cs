using System;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using TK.Core.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using TestLayout = TK.Core.Tests.TestUi.TestLayout;
using TestPopup = TK.Core.Tests.TestUi.TestPopup;
using TestUIManager = TK.Core.Tests.TestUi.TestUIManager;

namespace TK.Core.Tests
{
    /// <summary>
    /// UIManager's loads (0.8.0): LoadLayoutAsync (load, initialize, then show) and one load per
    /// reference while it is in flight. The test completes each load by hand (TestUIManager).
    /// </summary>
    [TestFixture]
    public class UIManagerLoadingTests
    {
        // Any well-formed GUID: the manager only checks that the key is valid, and the test manager loads nothing.
        private const string AnyGuid = "0123456789abcdef0123456789abcdef";

        private GameObject _managerGo;
        private TestUIManager _manager;
        private RectTransform _layoutContainer;
        private RectTransform _popupContainer;
        private AssetReferenceGameObject _reference;

        [SetUp]
        public void SetUp()
        {
            _managerGo = new GameObject("UIManager", typeof(RectTransform));
            _manager = _managerGo.AddComponent<TestUIManager>();
            _layoutContainer = CreateContainer("Layouts");
            _popupContainer = CreateContainer("Popups");
            SetContainer("layoutContainer", _layoutContainer);
            SetContainer("popupContainer", _popupContainer);
            _reference = new AssetReferenceGameObject(AnyGuid);
        }

        [TearDown]
        public void TearDown()
        {
            if (_managerGo) Object.DestroyImmediate(_managerGo);
            _managerGo = null;
        }

        private RectTransform CreateContainer(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_managerGo.transform, false);
            return (RectTransform)go.transform;
        }

        private void SetContainer(string field, RectTransform container) =>
            typeof(UIManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_manager, container);

        // What an instantiation under the parent the manager asked for would produce.
        private static GameObject CreateLayout(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);
            go.AddComponent<TestLayout>().InvokeAwake();
            return go;
        }

        private static GameObject CreatePopup(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(parent, false);
            go.AddComponent<TestPopup>().InvokeAwake();
            return go;
        }

        [Test]
        public async Task LoadLayoutAsync_LoadsUnderTheLayoutContainer_WithoutShowing()
        {
            var load = _manager.LoadLayoutAsync<TestLayout>(_reference);

            Assert.AreEqual(1, _manager.Loads.Count);
            Assert.AreSame(_layoutContainer, _manager.Parents[0], "A layout loads under the layout container.");

            var go = CreateLayout("Results", _manager.Parents[0]);
            go.SetActive(true); // Whatever the prefab's own Awake did, the manager is the one that starts it hidden.
            _manager.Loads[0].SetResult(go);
            var layout = await load;

            Assert.IsNotNull(layout);
            Assert.IsFalse(layout.gameObject.activeSelf, "A loaded layout waits hidden for its initialization.");
            Assert.IsFalse(layout.IsShown);
            Assert.IsNull(_manager.ActiveLayout, "Loading shows nothing.");
            Assert.AreSame(layout, _manager.GetLoadedInstance<TestLayout>(_reference));
        }

        [Test]
        public async Task LoadLayoutAsync_ThenShowLayoutAsync_ShowsTheLoadedInstance()
        {
            var load = _manager.LoadLayoutAsync<TestLayout>(_reference);
            _manager.Loads[0].SetResult(CreateLayout("Results", _manager.Parents[0]));
            var layout = await load;

            var shown = await _manager.ShowLayoutAsync<TestLayout>(_reference);

            Assert.AreSame(layout, shown);
            Assert.AreEqual(1, _manager.Loads.Count, "The cached instance is shown; nothing loads again.");
            Assert.IsTrue(shown.IsShown);
            Assert.AreSame(shown, _manager.ActiveLayout);
        }

        [Test]
        public async Task LoadLayoutAsync_UnknownKey_LogsAnErrorAndLoadsNothing()
        {
            LogAssert.Expect(LogType.Error, "[UIManager] Cannot resolve UI key 'Missing' (catalog: none assigned).");

            var layout = await _manager.LoadLayoutAsync<TestLayout>("Missing");

            Assert.IsNull(layout);
            Assert.AreEqual(0, _manager.Loads.Count);
        }

        [Test]
        public async Task APrefabWithoutTheComponent_IsReleasedAndLoadsAsNull()
        {
            var load = _manager.LoadPopupAsync<TestPopup>(_reference);
            var go = new GameObject("NotAPopup", typeof(RectTransform));
            go.transform.SetParent(_manager.Parents[0], false);
            LogAssert.Expect(LogType.Error, "[UIManager] Prefab 'NotAPopup' does not have component TestPopup! Releasing instance.");

            _manager.Loads[0].SetResult(go);

            Assert.IsNull(await load);
            CollectionAssert.AreEqual(new[] { go }, _manager.Released, "The instance goes back through the release seam.");
        }

        [Test]
        public async Task RequestsWhileALoadIsInFlight_ShareIt()
        {
            // B-28: two back presses before the pause popup's first load made two instances, the first never released.
            var first = _manager.ShowPopupAsync<TestPopup>(_reference, PopupShowMode.Immediate);
            var second = _manager.ShowPopupAsync<TestPopup>(_reference, PopupShowMode.Immediate);

            Assert.AreEqual(1, _manager.Loads.Count, "A request while the load is in flight waits for it.");

            _manager.Loads[0].SetResult(CreatePopup("Pause", _manager.Parents[0]));
            var shownFirst = await first;
            var shownSecond = await second;

            Assert.AreSame(shownFirst, shownSecond);
            Assert.IsTrue(shownFirst.IsShown);
            Assert.AreEqual(1, _popupContainer.childCount, "One instance.");
            Assert.AreSame(shownFirst, _manager.GetLoadedInstance<TestPopup>(_reference));
        }

        [Test]
        public async Task AFailedLoad_FailsEveryRequestWaitingForIt_AndIsTriedAgain()
        {
            var first = _manager.LoadPopupAsync<TestPopup>(_reference);
            var second = _manager.LoadPopupAsync<TestPopup>(_reference);
            Assert.AreEqual(1, _manager.Loads.Count, "A request while the load is in flight waits for it.");

            var failure = new InvalidOperationException("The prefab failed to load.");
            _manager.Loads[0].SetException(failure);

            Assert.AreSame(failure, await CaughtAsync(first));
            Assert.AreSame(failure, await CaughtAsync(second), "The waiting request gets the load's own exception.");

            var third = _manager.LoadPopupAsync<TestPopup>(_reference);
            Assert.AreEqual(2, _manager.Loads.Count, "A failed load does not stay pending.");
            _manager.Loads[1].SetResult(CreatePopup("Pause", _manager.Parents[1]));
            Assert.IsNotNull(await third);
        }

        [Test]
        public async Task ALoadThatReturnsNothing_LogsAnError_AndEveryRequestGetsNull()
        {
            // Addressables reports a failed instantiation as a null result, not as an exception.
            var first = _manager.LoadPopupAsync<TestPopup>(_reference);
            var second = _manager.LoadPopupAsync<TestPopup>(_reference);
            LogAssert.Expect(LogType.Error, "[UIManager] Failed to load TestPopup: the instantiation returned nothing.");

            _manager.Loads[0].SetResult(null);

            Assert.IsNull(await first);
            Assert.IsNull(await second, "A waiting request gets what the load got.");

            var third = _manager.LoadPopupAsync<TestPopup>(_reference);
            Assert.AreEqual(2, _manager.Loads.Count, "A load that returned nothing is tried again.");
            _manager.Loads[1].SetResult(CreatePopup("Pause", _manager.Parents[1]));
            Assert.IsNotNull(await third);
        }

        [Test]
        public async Task AFinishedLoad_LeavesNothingPending()
        {
            var first = _manager.LoadPopupAsync<TestPopup>(_reference);
            _manager.Loads[0].SetResult(CreatePopup("Pause", _manager.Parents[0]));
            var popup = await first;
            _manager.ReleaseUI(_reference);

            var second = _manager.LoadPopupAsync<TestPopup>(_reference);

            Assert.AreEqual(2, _manager.Loads.Count, "A load that ended leaves nothing pending: a released UI loads again.");
            _manager.Loads[1].SetResult(CreatePopup("Pause", _manager.Parents[1]));
            Assert.AreNotSame(popup, await second);
            CollectionAssert.AreEqual(new[] { popup.gameObject }, _manager.Released);
        }

        private static async Task<Exception> CaughtAsync<T>(Awaitable<T> awaitable)
        {
            try
            {
                await awaitable;
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }
    }
}
