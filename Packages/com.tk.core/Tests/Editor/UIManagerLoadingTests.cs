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

            _manager.Loads[0].SetResult(CreateLayout("Results", _manager.Parents[0]));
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
    }
}
