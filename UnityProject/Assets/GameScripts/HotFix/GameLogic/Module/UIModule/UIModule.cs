using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using TEngine;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameLogic
{
    public sealed partial class UIModule : Singleton<UIModule>, IUpdate
    {
        public const int LAYER_DEEP = 2000;
        public const int WINDOW_DEEP = 100;
        private readonly List<UIWindow> _stack = new();
        private ErrorLogger _logger;
        public static IUIResourceLoader Resource;
        public static VisualElement UIRoot => ToolkitHost.Ensure().Root;

        protected override void OnInit()
        {
            ToolkitHost.Ensure();
            Resource = new UIResourceLoader();
            if (TEngine.Debugger.Instance == null) return;
            var mode = TEngine.Debugger.Instance.ActiveWindowType;
            if (mode == DebuggerActiveWindowType.AlwaysOpen ||
                mode == DebuggerActiveWindowType.OnlyOpenWhenDevelopment && Debug.isDebugBuild ||
                mode == DebuggerActiveWindowType.OnlyOpenInEditor && Application.isEditor)
                _logger = new ErrorLogger(this);
        }

        protected override void OnRelease()
        {
            _logger?.Dispose();
            CloseAll(true);
            Resource = null;
        }

        public static void ApplyScreenSafeRect(Rect safeRect) => ToolkitHost.Ensure().ApplyInsets(safeRect);
        public static void SimulateIPhoneXNotchScreen()
        {
            var w = Screen.width;
            var h = Screen.height;
            ApplyScreenSafeRect(h > w ? new Rect(0, h * 102f / 2436, w, h * 2202f / 2436) :
                new Rect(w * 132f / 2436, h * 63f / 1125, w * 2172f / 2436, h * 1062f / 1125));
        }

        public string GetTopWindow() => _stack.Count == 0 ? string.Empty : _stack[^1].WindowName;
        public string GetTopWindow(int layer) => _stack.FindLast(w => w.WindowLayer == layer)?.WindowName ?? string.Empty;
        public bool IsAnyLoading() => _stack.Exists(w => !w.IsLoadDone);
        public bool HasWindow<T>() => HasWindow(typeof(T));
        public bool HasWindow(Type type) => Find(type) != null;
        private UIWindow Find(Type type) => _stack.Find(w => w.GetType() == type);
        public void ShowUIAsync<T>(params object[] userDatas) where T : UIWindow, new() =>
            Open(typeof(T), true, userDatas, () => new T());
        public void ShowUIAsync(Type type, params object[] userDatas) => Open(type, true, userDatas);
        public void ShowUI<T>(params object[] userDatas) where T : UIWindow, new() =>
            Open(typeof(T), false, userDatas, () => new T());
        public void ShowUI(Type type, params object[] userDatas) => Open(type, false, userDatas);

        public async UniTask<T> ShowUIAsyncAwait<T>(params object[] userDatas) where T : UIWindow, new()
        {
            var window = (T)Open(typeof(T), true, userDatas, () => new T());
            return await Wait(window, default);
        }

        private UIWindow Open(Type type, bool asyncLoad, object[] data, Func<UIWindow> create = null)
        {
            var window = Find(type);
            bool fresh = window == null;
            if (fresh)
            {
                window = create?.Invoke() ?? (UIWindow)Activator.CreateInstance(type);
                var a = Attribute.GetCustomAttribute(type, typeof(WindowAttribute)) as WindowAttribute;
                window.Init(type.FullName, a?.WindowLayer ?? (int)UILayer.UI, a?.FullScreen ?? window.FullScreen,
                    string.IsNullOrEmpty(a?.Location) ? type.Name : a.Location, a?.FromResources ?? false,
                    a?.HideTimeToClose ?? 10);
            }
            else
            {
                window.CancelHideToCloseTimer();
                _stack.Remove(window);
            }
            window.UserDatas = data;
            int pos = _stack.FindLastIndex(w => w.WindowLayer <= window.WindowLayer);
            _stack.Insert(pos + 1, window);
            if (fresh) Load(window, asyncLoad).Forget();
            else if (window.IsPrepare)
            {
                window.Refresh();
                Reconcile();
            }
            return window;
        }

        private async UniTask Load(UIWindow window, bool asyncLoad)
        {
            var loader = Resource;
            var address = window.AssetName;
            VisualTreeAsset tree = null;
            bool owned = !window.FromResources;
            try
            {
                if (!owned) tree = Resources.Load<VisualTreeAsset>(address);
                else if (asyncLoad) tree = await loader.LoadAsync<VisualTreeAsset>(address, window.Lifetime);
                else tree = loader.Load<VisualTreeAsset>(address);
                if (window.IsDestroyed)
                {
                    if (owned && tree) loader.Release(tree);
                    return;
                }
                if (!tree) throw new InvalidOperationException("VisualTreeAsset missing");
                window.Mount(tree, owned ? () => loader.Release(tree) : null);
                Reconcile();
            }
            catch (Exception error)
            {
                if (window.IsDestroyed) return;
                // Before Initialize hands the tree off, the loader still owns the asset.
                if (window.Root == null && owned && tree) loader.Release(tree);
                Remove(window);
                Reconcile();
                var msg = $"[UI] {window.WindowName} ({address}): {error.Message}";
#if UNITY_EDITOR
                throw new InvalidOperationException(msg, error);
#else
                Debug.LogError(msg);
#endif
            }
        }

        private void Remove(UIWindow window)
        {
            if (window == null || !_stack.Remove(window)) return;
            window.CancelHideToCloseTimer();
            window.DisposeTree();
            window.UserDatas = null;
        }

        public void CloseUI<T>() where T : UIWindow => CloseUI(typeof(T));
        public void CloseUI(Type type)
        {
            Remove(Find(type));
            Reconcile();
        }
        public void HideUI<T>() where T : UIWindow => HideUI(typeof(T));
        public void HideUI(Type type)
        {
            var window = Find(type);
            if (window == null) return;
            if (window.HideTimeToClose <= 0) { CloseUI(type); return; }
            window.CancelHideToCloseTimer();
            window.IsHide = true;
            window.HideTimerId = GameModule.Timer.AddTimer(_ =>
            {
                window.HideTimerId = 0;
                if (window.IsHide && !window.IsDestroyed) CloseUI(type);
            }, window.HideTimeToClose);
            Reconcile();
        }

        public void CloseAll(bool isShutDown = false) => CloseAllWithOut(null);
        public void CloseAllWithOut(UIWindow withOut)
        {
            foreach (var w in _stack.ToArray()) if (w != withOut) Remove(w);
            Reconcile();
        }
        public void CloseAllWithOut<T>() where T : UIWindow => CloseAllWithOut(Find(typeof(T)));

        // The logical stack determines both drawing order and fullscreen occlusion.
        private void Reconcile()
        {
            int last = 0, rank = 0;
            var snapshot = _stack.ToArray();
            foreach (var w in snapshot)
            {
                if (w.WindowLayer != last) { last = w.WindowLayer; rank = 0; }
                int depth = last * LAYER_DEEP + rank++ * WINDOW_DEEP;
                if (!w.IsPrepare) continue;
                w.Root.BringToFront();
                if (w.Depth != depth) { w.Depth = depth; w.SortChanged(); }
            }
            bool covered = false;
            for (int i = snapshot.Length - 1; i >= 0; i--)
            {
                var w = snapshot[i];
                if (!w.IsPrepare) continue;
                w.Visible = !covered && !w.IsHide;
                covered |= w.Visible && w.FullScreen;
            }
        }

        private static async UniTask<T> Wait<T>(T window, CancellationToken token) where T : UIWindow
        {
            if (window == null) return null;
            float deadline = Time.realtimeSinceStartup + 60;
            while (!window.IsLoadDone && Time.realtimeSinceStartup < deadline)
                await UniTask.Yield(cancellationToken: token);
            return window.IsPrepare && !window.IsDestroyed ? window : null;
        }
        public UniTask<T> GetUIAsyncAwait<T>(CancellationToken cancellationToken = default) where T : UIWindow =>
            Wait(Find(typeof(T)) as T, cancellationToken);
        public void GetUIAsync<T>(Action<T> callback) where T : UIWindow
        {
            if (Find(typeof(T)) is T window) Deliver(window).Forget();
            async UniTask Deliver(T target) => callback?.Invoke(await Wait(target, default));
        }

        public void OnUpdate()
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
                if (i < _stack.Count) _stack[i].Tick();
        }
    }
}
