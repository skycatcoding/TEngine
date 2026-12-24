using TEngine;
using UnityEngine.UIElements;

namespace GameLogic
{
    public abstract class UIWindow : UIBase
    {
        public override UIType Type => UIType.Window;
        public string WindowName { get; private set; }
        public int WindowLayer { get; private set; }
        public virtual bool FullScreen { get; private set; }
        public bool FromResources { get; private set; }
        public int HideTimeToClose { get; set; }
        public int HideTimerId { get; set; }
        public bool IsHide { get; internal set; }
        public int Depth { get; internal set; }
        public bool IsLoadDone => IsPrepare || IsDestroyed;
        public object[] UserDatas { get; internal set; }
        public object UserData => UserDatas?.Length > 0 ? UserDatas[0] : null;
        protected virtual bool? UseSafeArea => null;

        public void Init(string name, int layer, bool fullScreen, string assetName, bool fromResources, int hideTimeToClose)
        {
            WindowName = name;
            WindowLayer = layer;
            FullScreen = fullScreen;
            AssetName = assetName;
            FromResources = fromResources;
            HideTimeToClose = hideTimeToClose;
        }

        internal void Mount(VisualTreeAsset tree, System.Action release)
        {
            var host = ToolkitHost.Ensure();
            var root = tree.Instantiate();
            root.name = WindowName;
            root.pickingMode = PickingMode.Ignore;
            root.StretchToParentSize();
            if (UseSafeArea.HasValue) root.AddToClassList(UseSafeArea.Value ? "force-safe-area" : "ignore-safe-area");
            host.Layer(WindowLayer).Add(root);
            Initialize(root, null, true, true, release);
            if (!IsDestroyed) host.Fit(root);
        }

        protected virtual void Hide() => UIModule.Instance.HideUI(GetType());
        protected virtual void Close() => UIModule.Instance.CloseUI(GetType());

        internal void CancelHideToCloseTimer()
        {
            IsHide = false;
            if (HideTimerId <= 0) return;
            ModuleSystem.GetModule<ITimerModule>()?.RemoveTimer(HideTimerId);
            HideTimerId = 0;
        }
    }
}
