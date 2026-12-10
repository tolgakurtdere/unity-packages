using System;
using System.Collections.Generic;
using TK.Core.Utilities;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TK.Core.UI
{
    public class UIManager : MonoBehaviour
    {
        private static UIManager s_instance;

        /// <summary>Scene singleton, resolved lazily by type. Null when no UIManager exists in the loaded scenes.</summary>
        public static UIManager Instance
        {
            get
            {
                if (!s_instance) s_instance = FindAnyObjectByType<UIManager>();
                return s_instance;
            }
        }

        // With Enter Play Mode's domain reload disabled, statics survive between play sessions —
        // drop the previous session's (destroyed) instance instead of carrying its stale shell.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_instance = null;

        [Header("Containers")]
        [SerializeField] private RectTransform layoutContainer;
        [SerializeField] private RectTransform popupContainer;
        [SerializeField] private RectTransform taskOverlayContainer;

        [Header("Catalog")]
        [SerializeField] private UICatalog catalog;

        /// <summary>
        /// The currently shown full-screen layout; null when none. Well-defined because layouts
        /// are exclusive (showing one hides the previous) — popups have no equivalent property
        /// since several can be open at once (nested stack + queue); ask per-popup via
        /// <see cref="IsFocused"/> instead. Kept in sync by the navigation stack.
        /// </summary>
        public LayoutBase ActiveLayout { get; private set; }

        /// <summary>
        /// Master switch for the polled back input (Escape / gamepad East / Android back).
        /// Game-facing and durable: nothing in the package writes it, so a game that disables
        /// back handling entirely stays disabled. Temporary flow suppressions stack on top via
        /// <see cref="PushBackInputSuppression"/>/<see cref="PopBackInputSuppression"/>.
        /// </summary>
        public bool BackInputEnabled { get; set; } = true;

        // Temporary suppressions from flows that must not be interrupted (e.g. a tab slide —
        // the raycast lock cannot cover key input). Ref-counted so overlapping flows compose.
        private readonly RefCountLock _backInputSuppressions = new();

        /// <summary>True when a back press would be handled right now: the master switch is on AND no flow is suppressing.</summary>
        public bool IsBackInputActive => BackInputEnabled && !_backInputSuppressions.IsLocked;

        /// <summary>
        /// Temporarily suppresses back input without touching <see cref="BackInputEnabled"/>.
        /// Ref-counted — every push must be paired with one <see cref="PopBackInputSuppression"/>.
        /// <see cref="LayoutSlideNavigator.SetLayoutsInteractable"/> uses this around tab navigation.
        /// </summary>
        public void PushBackInputSuppression() => _backInputSuppressions.Lock();

        /// <summary>Releases one suppression acquired by <see cref="PushBackInputSuppression"/>. Throws when unbalanced.</summary>
        public void PopBackInputSuppression() => _backInputSuppressions.Unlock();

        /// <summary>The catalog string-key APIs resolve against. Assign in inspector or set at bootstrap.</summary>
        public UICatalog Catalog { get => catalog; set => catalog = value; }

        // Navigation Stack for nested popups (Back button handling)
        private readonly List<IBackButtonSignalReceiver> _navigationStack = new();

        // Queue for sequential popups (e.g. offers shown one after another)
        private readonly Queue<PopupBase> _popupQueue = new();

        // Track the currently showing popup from the queue
        private PopupBase _activeQueuePopup;

        // Addressable instance cache
        private readonly Dictionary<AssetReferenceGameObject, UIBase> _loadedInstances = new();

        // One load per reference: a request while its load is in flight waits for that load
        // instead of instantiating a second copy (B-28). Each waiter has its own completion
        // source, since an Awaitable is single-consumer.
        private readonly Dictionary<AssetReferenceGameObject, List<AwaitableCompletionSource<UIBase>>> _pendingLoads = new();

        private void Awake()
        {
            if (s_instance && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
        }

        private void Update()
        {
            // Global Back Button Handler
            var backPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame ||
                              Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
            if (backPressed && IsBackInputActive)
            {
                HandleBackInput();
            }
        }

        /// <summary>
        /// Shows a full-screen layout. Hides the previous one.
        /// </summary>
        /// <param name="layout">The layout to show.</param>
        /// <param name="recordHistory">If true, sets layout.PreviousLayout to current ActiveLayout for Back navigation.</param>
        public async Awaitable ShowLayout(LayoutBase layout, bool recordHistory = true)
        {
            if (ActiveLayout == layout) return;

            // Close all popups first (the busy overlay stays: it is its ShowTask holders' to hide)
            await CloseAllPopups();

            // Record history for Back button navigation
            if (recordHistory && layout && ActiveLayout)
            {
                layout.PreviousLayout = ActiveLayout;
            }

            if (ActiveLayout)
            {
                await ActiveLayout.SetActivationStateAsync(false);
            }

            // ActiveLayout is updated via AddToStack called by layout.OnUIEnter
            if (layout)
            {
                await layout.SetActivationStateAsync(true);
            }
        }

        /// <summary>
        /// Shows a popup based on the specified mode.
        /// </summary>
        /// <param name="popup">The popup to show.</param>
        /// <param name="mode">The display mode (Queue, Immediate, Optional).</param>
        public async Awaitable ShowPopup(PopupBase popup, PopupShowMode mode = PopupShowMode.Queue)
        {
            switch (mode)
            {
                case PopupShowMode.Queue:
                    _popupQueue.Enqueue(popup);
                    await TryShowNextQueuePopup();
                    break;

                case PopupShowMode.Optional:
                    // Discard if any popup is active or queue is busy
                    if (IsAnyPopupActive() || _activeQueuePopup || _popupQueue.Count > 0)
                    {
                        Debug.Log($"[UIManager] Optional popup '{popup.name}' discarded because UI is busy.");

                        // Only release if NOT in use elsewhere (Queue, Active, Stack)
                        // Because GetOrLoadAsync returns cached instances, we might be holding a shared instance that is already queued.
                        var isUsed = _activeQueuePopup == popup || _popupQueue.Contains(popup) || _navigationStack.Contains(popup);
                        if (!isUsed) ReleaseUIInstance(popup.gameObject);

                        return;
                    }

                    // Otherwise treat as Immediate
                    await popup.SetActivationStateAsync(true);
                    break;

                case PopupShowMode.Immediate:
                default:
                    await popup.SetActivationStateAsync(true);
                    break;
            }
        }

        private bool IsAnyPopupActive()
        {
            // Check if any active item in stack is a popup
            for (var i = _navigationStack.Count - 1; i >= 0; i--)
            {
                if (_navigationStack[i] is PopupBase) return true;
            }

            return false;
        }

        /// <summary>
        /// Loads a popup via Addressables (cached), parents it under PopupContainer, and shows it.
        /// </summary>
        public async Awaitable<T> ShowPopupAsync<T>(AssetReferenceGameObject reference, PopupShowMode mode = PopupShowMode.Queue)
            where T : PopupBase
        {
            var popup = await GetOrLoadAsync<T>(reference, popupContainer);
            if (!popup) return null;
            await ShowPopup(popup, mode);
            return popup;
        }

        /// <summary>
        /// Loads a layout via Addressables (cached), parents it under LayoutContainer, and shows it.
        /// </summary>
        public async Awaitable<T> ShowLayoutAsync<T>(AssetReferenceGameObject reference, bool recordHistory = true)
            where T : LayoutBase
        {
            var layout = await GetOrLoadAsync<T>(reference, layoutContainer);
            if (!layout) return null;
            await ShowLayout(layout, recordHistory);
            return layout;
        }

        /// <summary>
        /// Returns a previously loaded UI instance from cache, or null if not loaded.
        /// </summary>
        public T GetLoadedInstance<T>(AssetReferenceGameObject reference) where T : UIBase
        {
            if (reference != null && _loadedInstances.TryGetValue(reference, out var cached) && cached)
                return cached as T;
            return null;
        }

        /// <summary>
        /// Loads a popup via Addressables (cached) without showing it.
        /// Use this when you need to initialize/setup the popup before display.
        /// </summary>
        public async Awaitable<T> LoadPopupAsync<T>(AssetReferenceGameObject reference)
            where T : PopupBase
        {
            return await GetOrLoadAsync<T>(reference, popupContainer);
        }

        /// <summary>
        /// Loads a layout via Addressables (cached) without showing it — the layout twin of
        /// <c>LoadPopupAsync</c>. Load, initialize, then show with <see cref="ShowLayout"/>, so a
        /// screen is never set up during its own show animation.
        /// </summary>
        public async Awaitable<T> LoadLayoutAsync<T>(AssetReferenceGameObject reference)
            where T : LayoutBase
        {
            return await GetOrLoadAsync<T>(reference, layoutContainer);
        }

        /// <summary>
        /// Resolves a layout by catalog key, then loads and shows it.
        /// </summary>
        public async Awaitable<T> ShowLayoutAsync<T>(string key, bool recordHistory = true) where T : LayoutBase
            => catalog && catalog.TryGet(key, out var reference) ? await ShowLayoutAsync<T>(reference, recordHistory) : LogMissing<T>(key);

        /// <summary>
        /// Resolves a popup by catalog key, then loads and shows it.
        /// </summary>
        public async Awaitable<T> ShowPopupAsync<T>(string key, PopupShowMode mode = PopupShowMode.Queue) where T : PopupBase
            => catalog && catalog.TryGet(key, out var reference) ? await ShowPopupAsync<T>(reference, mode) : LogMissing<T>(key);

        /// <summary>
        /// Resolves a popup by catalog key and loads it without showing it.
        /// </summary>
        public async Awaitable<T> LoadPopupAsync<T>(string key) where T : PopupBase
            => catalog && catalog.TryGet(key, out var reference) ? await LoadPopupAsync<T>(reference) : LogMissing<T>(key);

        /// <summary>
        /// Resolves a layout by catalog key and loads it without showing it.
        /// </summary>
        public async Awaitable<T> LoadLayoutAsync<T>(string key) where T : LayoutBase
            => catalog && catalog.TryGet(key, out var reference) ? await LoadLayoutAsync<T>(reference) : LogMissing<T>(key);

        private T LogMissing<T>(string key) where T : UIBase
        {
            Debug.LogError($"[UIManager] Cannot resolve UI key '{key}' (catalog: {(catalog ? catalog.name : "none assigned")}).");
            return null;
        }

        /// <summary>
        /// Returns a cached instance or loads it from Addressables. A request while the
        /// reference's load is in flight shares that load: its instance, or its exception.
        /// </summary>
        private async Awaitable<T> GetOrLoadAsync<T>(AssetReferenceGameObject reference, Transform parent)
            where T : UIBase
        {
            if (reference == null || !reference.RuntimeKeyIsValid())
            {
                Debug.LogError($"[UIManager] Asset reference for {typeof(T).Name} is invalid!");
                return null;
            }

            if (_loadedInstances.TryGetValue(reference, out var cached) && cached)
                return (T)cached;

            if (_pendingLoads.TryGetValue(reference, out var waiters))
            {
                var waiter = new AwaitableCompletionSource<UIBase>();
                waiters.Add(waiter);
                return (T)await waiter.Awaitable;
            }

            waiters = new List<AwaitableCompletionSource<UIBase>>();
            _pendingLoads[reference] = waiters;
            T loaded;
            try
            {
                loaded = await LoadInstanceAsync<T>(reference, parent);
            }
            catch (Exception exception)
            {
                _pendingLoads.Remove(reference);
                foreach (var failed in waiters) failed.SetException(exception);
                throw;
            }

            _pendingLoads.Remove(reference);
            foreach (var waiting in waiters) waiting.SetResult(loaded);
            return loaded;
        }

        private async Awaitable<T> LoadInstanceAsync<T>(AssetReferenceGameObject reference, Transform parent)
            where T : UIBase
        {
            var go = await InstantiateUIAsync(reference, parent);
            if (!go)
            {
                // Addressables reports a failed instantiation as a null result, not as an exception.
                Debug.LogError($"[UIManager] Failed to load {typeof(T).Name}: the instantiation returned nothing.");
                return null;
            }

            var instance = go.GetComponent<T>();

            if (!instance)
            {
                Debug.LogError($"[UIManager] Prefab '{go.name}' does not have component {typeof(T).Name}! Releasing instance.");
                ReleaseUIInstance(go);
                return null;
            }

            _loadedInstances[reference] = instance;

            // Start hidden
            go.SetActive(false);
            return instance;
        }

        /// <summary>
        /// Instantiates a UI prefab under its container — Addressables by default. Every layout
        /// and popup load goes through it (the transition curtain keeps its own path): a seam for
        /// EditMode tests, and for a game with another asset pipeline.
        /// </summary>
        protected virtual async Awaitable<GameObject> InstantiateUIAsync(AssetReferenceGameObject reference, Transform parent)
            => await Addressables.InstantiateAsync(reference, parent).Task;

        /// <summary>Releases a UI instance <see cref="InstantiateUIAsync"/> made — Addressables by default.</summary>
        protected virtual void ReleaseUIInstance(GameObject instance) => Addressables.ReleaseInstance(instance);

        /// <summary>
        /// Releases an Addressable UI instance and removes it from cache.
        /// </summary>
        public void ReleaseUI(AssetReferenceGameObject reference)
        {
            if (!_loadedInstances.TryGetValue(reference, out var instance)) return;
            if (instance) ReleaseUIInstance(instance.gameObject);
            _loadedInstances.Remove(reference);
        }

        /// <summary>
        /// Central method to close a popup. The back stack and the popup queue follow from the
        /// popup's own hide (see <see cref="OnPopupHidden"/>), so closing one any other way works too.
        /// </summary>
        public async Awaitable ClosePopup(PopupBase popup)
        {
            await popup.SetActivationStateAsync(false);
        }

        /// <summary>
        /// A popup finished hiding: if it was the queue's, the next queued popup shows now, once it
        /// is fully closed. A hide that a later show overtook never reaches here, so a popup shown
        /// again keeps its turn.
        /// </summary>
        internal void OnPopupHidden(PopupBase popup)
        {
            if (_activeQueuePopup != popup) return;

            _activeQueuePopup = null;
            _ = TryShowNextQueuePopup();
        }

        /// <summary>
        /// Closes all currently open popups (navigation stack + queue) but the busy overlay, which
        /// only <see cref="HideTask"/> takes down.
        /// Use before showing a result screen to prevent visual conflicts.
        /// </summary>
        public async Awaitable CloseActivePopupsAsync()
        {
            await CloseAllPopups();
        }

        #region Task Overlay API

        /// <summary>Catalog key the busy/task overlay prefab is resolved from.</summary>
        public const string TaskOverlayKey = "TaskOverlay";

        private TaskOverlayPopup _taskOverlayInstance;

        /// <summary>
        /// Shows the busy/task overlay and returns this caller's id (pass it to <see cref="HideTask"/>).
        /// Holds are ref-counted per caller: the overlay stays up until every caller has released.
        /// Returns Guid.Empty when the overlay can't be resolved from the catalog.
        /// </summary>
        public async Awaitable<Guid> ShowTask(bool isTransparent = false, bool forceShowBackgroundIfItIsNotTransparent = false)
        {
            if (!_taskOverlayInstance)
            {
                if (!catalog || !catalog.TryGet(TaskOverlayKey, out var reference))
                {
                    Debug.LogWarning($"[UIManager] Cannot show task overlay: no '{TaskOverlayKey}' entry (catalog: {(catalog ? catalog.name : "none assigned")}).");
                    return Guid.Empty;
                }

                _taskOverlayInstance = await GetOrLoadAsync<TaskOverlayPopup>(reference, taskOverlayContainer);
            }

            if (_taskOverlayInstance)
            {
                _taskOverlayInstance.Show(out var callerId, isTransparent, forceShowBackgroundIfItIsNotTransparent);
                return callerId;
            }

            return Guid.Empty;
        }

        /// <summary>Releases one <see cref="ShowTask"/> hold; the overlay hides once the last caller releases.</summary>
        public void HideTask(Guid taskId)
        {
            if (_taskOverlayInstance)
            {
                _taskOverlayInstance.Hide(taskId);
            }
        }

        /// <summary>Drives the overlay's progress bar (0–1); zero or less hides the bar (indeterminate busy).</summary>
        public void UpdateTaskProgress(float progress)
        {
            if (_taskOverlayInstance)
            {
                _taskOverlayInstance.UpdateProgress(progress);
            }
        }

        #endregion

        #region Transition Curtain API

        /// <summary>
        /// Catalog key the transition curtain prefab is resolved from. Optional — unlike
        /// <see cref="TaskOverlayKey"/>, a missing entry is a legitimate default: a plain black
        /// fade curtain is generated in code instead (no warning).
        /// </summary>
        public const string TransitionCurtainKey = "TransitionCurtain";

        private TransitionCurtainController _curtain;

        private TransitionCurtainController Curtain => _curtain ??= new TransitionCurtainController(
            ResolveCurtainViewAsync,
            onCoverBegin: PushBackInputSuppression,
            onOpenEnd: PopBackInputSuppression);

        /// <summary>
        /// Closes the transition curtain, runs the work, reopens — the visual mask for scene/state
        /// swaps. Fully covers before the work starts (no swap frame can leak) and ALWAYS reopens,
        /// even when the work throws (the exception still propagates). minCoverSeconds keeps the
        /// curtain closed at least that long (unscaled time) when the work finishes early.
        /// </summary>
        public Awaitable RunUnderCurtainAsync(Func<Awaitable> work, float minCoverSeconds = 0f)
            => Curtain.RunAsync(work, minCoverSeconds);

        /// <summary>
        /// Manual curtain control, ref-counted: returns once fully covered; every successful call
        /// must pair with one <see cref="HideCurtainAsync"/>. Prefer
        /// <see cref="RunUnderCurtainAsync"/>, which guarantees the pairing.
        /// </summary>
        public Awaitable ShowCurtainAsync() => Curtain.ShowAsync();

        /// <summary>Releases one curtain hold; reopens when the last holder releases.</summary>
        public Awaitable HideCurtainAsync() => Curtain.HideAsync();

        /// <summary>
        /// Covers the curtain WITHOUT animation and takes one hold — call at boot while the
        /// splash still covers the screen, release with <see cref="HideCurtainAsync"/>. On the
        /// no-catalog fallback path this completes synchronously in the same frame; a catalog
        /// prefab loads first (typically 1–2 frames, inside the splash window). The open side
        /// is always animated — there is deliberately no instant-open door.
        /// </summary>
        public Awaitable CoverCurtainInstantlyAsync() => Curtain.CoverInstantlyAsync();

        private async Awaitable<ITransitionCurtainView> ResolveCurtainViewAsync()
        {
            var parent = taskOverlayContainer ? taskOverlayContainer : (RectTransform)transform;

            if (catalog && catalog.TryGet(TransitionCurtainKey, out var reference) && reference != null && reference.RuntimeKeyIsValid())
            {
                var go = await Addressables.InstantiateAsync(reference, parent).Task;
                var view = go.GetComponent<TransitionCurtainView>();
                if (view)
                {
                    // Below the TaskOverlay: its delayed busy spinner stays visible above the curtain.
                    go.transform.SetSiblingIndex(0);
                    return view;
                }

                Debug.LogError($"[UIManager] '{TransitionCurtainKey}' prefab has no TransitionCurtainView component — using the built-in fade curtain instead.");
                Addressables.ReleaseInstance(go);
            }

            return CreateFallbackCurtain(parent);
        }

        /// <summary>
        /// Builds the zero-setup default curtain: a full-stretch black image with a
        /// <see cref="FadeCurtainView"/>, starting open. Exposed for tests and for games that
        /// want the stock curtain outside the catalog flow.
        /// </summary>
        public static FadeCurtainView CreateFallbackCurtain(Transform parent)
        {
            var go = new GameObject("TransitionCurtain (Default)",
                typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(FadeCurtainView));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetSiblingIndex(0);

            go.GetComponent<Image>().color = Color.black;

            // EditMode (and pre-Awake) safety: the factory itself produces the open state.
            var group = go.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            return go.GetComponent<FadeCurtainView>();
        }

        #endregion

        /// <summary>
        /// Registers an opened UI on the back-button stack: moves it to the top, syncs sibling
        /// render order, and makes it <see cref="ActiveLayout"/> when it's a layout. A shown busy
        /// overlay (<see cref="TaskOverlayPopup"/>) stays on top: other UI goes just below it, so
        /// a back press stays swallowed until its last holder releases it. Called by
        /// <c>UIBase.OnUIEnter</c> — game code rarely needs this directly.
        /// </summary>
        public void AddToStack(IBackButtonSignalReceiver item)
        {
            _navigationStack.Remove(item);

            var index = _navigationStack.Count;
            if (!IsTaskOverlay(item))
            {
                while (index > 0 && IsTaskOverlay(_navigationStack[index - 1])) index--;
            }

            _navigationStack.Insert(index, item);

            // Keep render order in sync with stack order.
            if (item is UIBase ui && ui) ui.transform.SetAsLastSibling();

            if (item is LayoutBase layout) ActiveLayout = layout;
        }

        /// <summary>
        /// Removes a closed UI from the back-button stack and re-derives
        /// <see cref="ActiveLayout"/> from the top-most remaining layout. Called by
        /// <c>UIBase.OnUIExit</c> — game code rarely needs this directly.
        /// </summary>
        public void RemoveFromStack(IBackButtonSignalReceiver item)
        {
            if (!_navigationStack.Contains(item)) return;

            _navigationStack.Remove(item);

            // Re-evaluate ActiveLayout/Popup if needed
            if (_navigationStack.Count == 0)
            {
                ActiveLayout = null;
                return;
            }

            // Find valid ActiveLayout from top down
            LayoutBase foundLayout = null;
            for (var i = _navigationStack.Count - 1; i >= 0; i--)
            {
                if (_navigationStack[i] is LayoutBase layout)
                {
                    foundLayout = layout;
                    break;
                }
            }
            ActiveLayout = foundLayout;
        }

        /// <summary>True when this UI is at the top of the back-button stack — the one a back press would route to.</summary>
        public bool IsFocused(UIBase ui)
        {
            return _navigationStack.Count != 0 && ReferenceEquals(_navigationStack[^1], ui);
        }

        private void HandleBackInput()
        {
            if (_navigationStack.Count == 0) return;

            var top = _navigationStack[^1];
            top.OnBackButtonSignalReceived();
        }

        private async Awaitable TryShowNextQueuePopup()
        {
            // If already showing a queue popup, wait.
            if (_activeQueuePopup) return;

            // If nothing in queue, stop.
            if (_popupQueue.Count == 0) return;

            _activeQueuePopup = _popupQueue.Dequeue();

            try
            {
                // Show it directly. The Queue logic is managed here, not recursively via ShowPopup.
                await _activeQueuePopup.SetActivationStateAsync(true);
            }
            catch (Exception e)
            {
                Debug.LogError($"[UIManager] Failed to show queued popup '{_activeQueuePopup.name}': {e.Message}");

                _activeQueuePopup = null; // If showing failed, clear the active flag so queue isn't blocked forever
                _ = TryShowNextQueuePopup(); // Try next one immediately
            }
        }

        private async Awaitable CloseAllPopups()
        {
            // Clear the queue BEFORE closing: ClosePopup on the active queue popup
            // fire-and-forgets TryShowNextQueuePopup, which must find an empty queue
            // or it would start showing a popup mid-close and orphan it.
            _popupQueue.Clear();

            // Create a copy to iterate safely
            var stackCopy = new List<IBackButtonSignalReceiver>(_navigationStack);

            // Reverse order to close top-first
            stackCopy.Reverse();

            foreach (var receiver in stackCopy)
            {
                // The busy overlay is its ShowTask holders' to hide (B-21): closing it here dropped the
                // input block while they still thought it was up.
                if (receiver is PopupBase popup && !IsTaskOverlay(popup))
                {
                    // Use ClosePopup to ensure queue logic is respected if mixed (unlikely but safe)
                    await ClosePopup(popup);
                }
            }

            _navigationStack.RemoveAll(item => item is PopupBase && !IsTaskOverlay(item));
            _activeQueuePopup = null;
        }

        // By type, so a game's subclass of the overlay (kept for its prefab's script GUID) is one too;
        // and only while alive, so one destroyed while shown is cleared like any popup.
        private static bool IsTaskOverlay(IBackButtonSignalReceiver item) => item is TaskOverlayPopup overlay && overlay;
    }
}
