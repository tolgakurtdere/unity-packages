using System.Collections.Generic;
using TK.Core.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace TK.Core.Tests
{
    /// <summary>
    /// Holder for the shared test UI. The MonoBehaviours are deliberately NESTED: a top-level
    /// class in an Editor folder gets a MonoScript, and Unity refuses AddComponent on editor
    /// scripts ("Can't add script behaviour 'TestLayout' because it is an editor script") —
    /// AddComponent then returns null. Nested classes have no MonoScript, so the check is
    /// skipped (same mechanism the fixture-nested test MonoBehaviours rely on).
    /// Consumers alias them: <c>using TestLayout = TK.Core.Tests.TestUi.TestLayout;</c>
    /// </summary>
    internal static class TestUi
    {
        /// <summary>Concrete LayoutBase (instant animations); Awake is invoked manually in EditMode.</summary>
        internal sealed class TestLayout : LayoutBase
        {
            public void InvokeAwake() => Awake();
            public CanvasGroup ExposedCanvasGroup => CanvasGroup;
        }

        /// <summary>Concrete PopupBase with instant animations (the default transition awaits real frames); Awake is invoked manually.</summary>
        internal sealed class TestPopup : PopupBase
        {
            public void InvokeAwake() => Awake();
            protected override Awaitable PlayDisplayAnimationAsync() => TestAwaitables.Completed();
            protected override Awaitable PlayHideAnimationAsync() => TestAwaitables.Completed();
        }

        /// <summary>
        /// A popup whose next show or hide animation waits until the test completes it (the source
        /// is set beforehand); with none set, the animation is instant. Awake is invoked manually.
        /// </summary>
        internal sealed class ControlledPopup : PopupBase
        {
            public AwaitableCompletionSource NextDisplay;
            public AwaitableCompletionSource NextHide;
            public System.Action Entered;
            public System.Action Exited;

            public void InvokeAwake() => Awake();

            /// <summary>Whether the built-in disabler is blocking clicks on the popup.</summary>
            public bool InputBlocked => ForegroundDisabler && ForegroundDisabler.enabled;

            protected override void OnUIEnter()
            {
                base.OnUIEnter();
                Entered?.Invoke();
            }

            protected override void OnUIExit()
            {
                base.OnUIExit();
                Exited?.Invoke();
            }

            protected override Awaitable PlayDisplayAnimationAsync() => Take(ref NextDisplay);
            protected override Awaitable PlayHideAnimationAsync() => Take(ref NextHide);

            private static Awaitable Take(ref AwaitableCompletionSource next)
            {
                if (next == null) return TestAwaitables.Completed();
                var source = next;
                next = null;
                return source.Awaitable;
            }
        }

        /// <summary>The busy overlay (instant animations already); Awake is invoked manually.</summary>
        internal sealed class TestOverlay : TaskOverlayPopup
        {
            public void InvokeAwake() => Awake();
        }

        /// <summary>
        /// A UIManager whose UI loads the test completes by hand: EditMode has no Addressables
        /// content, so <c>Loads[i].SetResult(go)</c> stands in for the i-th instantiation, under
        /// <c>Parents[i]</c>; releases are recorded, not performed.
        /// </summary>
        internal sealed class TestUIManager : UIManager
        {
            public readonly List<AwaitableCompletionSource<GameObject>> Loads = new();
            public readonly List<Transform> Parents = new();
            public readonly List<GameObject> Released = new();

            protected override Awaitable<GameObject> InstantiateUIAsync(AssetReferenceGameObject reference, Transform parent)
            {
                var load = new AwaitableCompletionSource<GameObject>();
                Loads.Add(load);
                Parents.Add(parent);
                return load.Awaitable;
            }

            protected override void ReleaseUIInstance(GameObject instance) => Released.Add(instance);
        }
    }
}
