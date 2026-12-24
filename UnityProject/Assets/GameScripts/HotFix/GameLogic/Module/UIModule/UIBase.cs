using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using TEngine;
using UnityEngine;
using UnityEngine.UIElements;
using Languages = TEngine.Localization.LocalizationManager;
#if ENABLE_OBFUZ
using Obfuz;
#endif

namespace GameLogic
{
#if ENABLE_OBFUZ
    [ObfuzIgnore(ObfuzScope.TypeName, ApplyToChildTypes = true)]
#endif
    public partial class UIBase
    {
        public enum UIType { None, Window, Widget }
        public static Action<UIBase> Injector;
        public virtual UIType Type => UIType.None;
        public VisualElement Root { get; private set; }
        public UIBase Parent { get; private set; }
        public bool IsPrepare { get; private set; }
        public bool IsDestroyed { get; private set; }
        public bool IsVisibleInHierarchy => _effective;
        public string AssetName { get; internal set; }
        public bool Visible
        {
            get => _visible;
            set
            {
                if (IsDestroyed || value == _visible) return;
                _visible = value;
                if (Root != null)
                {
                    if (!value) _display = Root.style.display;
                    Root.style.display = value ? _display : DisplayStyle.None;
                }
                VisibilityChanged();
            }
        }

        private StyleEnum<DisplayStyle> _display;
        private bool _visible, _effective, _ownsRoot, _created, _hasUpdate;
        private Action _release;
        private readonly CancellationTokenSource _lifetime = new();
        internal CancellationToken Lifetime => _lifetime.Token;
        private readonly List<UIWidget> _children = new();
        private readonly List<Action> _cleanup = new();
        private readonly Dictionary<TextElement, string> _localized = new();
        internal const string Boundary = "te-widget-scope";
        private void VisibilityChanged()
        {
            var next = IsPrepare && Visible && (Parent == null || Parent._effective);
            if (_effective == next) return;
            _effective = next;
            OnSetVisible(next);
            foreach (UIBase child in _children.ToArray()) child.VisibilityChanged();
        }

        protected void Inject() => Injector?.Invoke(this);
        protected virtual void ScriptGenerator() { }
        protected virtual void UnbindGeneratedEvents() { }
        protected virtual void BindMemberProperty() { }
        protected virtual void RegisterEvent() { }
        protected virtual void OnCreate() { }
        protected virtual void OnRefresh() { }
        protected virtual void OnUpdate() { }
        protected virtual void OnDestroy() { }
        protected virtual void OnSortDepth() { }
        protected virtual void OnSetVisible(bool visible) { }
        protected virtual bool HasData => true;

        internal void Initialize(VisualElement root, UIBase parent, bool owns, bool visible, Action release = null)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            _ownsRoot = owns;
            _release = release;
            Parent = parent;
            if (parent != null)
            {
                parent._children.Add((UIWidget)this);
                Root.AddToClassList(Boundary);
            }
            _visible = visible;
            _display = Root.style.display;
            if (!visible) Root.style.display = DisplayStyle.None;
            _hasUpdate = ((Action)OnUpdate).Method.DeclaringType != typeof(UIBase);
            Inject();
            if (IsDestroyed) return;
            ScriptGenerator();
            if (IsDestroyed) return;
            CollectLanguage(Root);
            if (_localized.Count > 0)
            {
                Languages.OnLocalizeEvent += Localize;
                Localize();
            }
            BindMemberProperty();
            if (IsDestroyed) return;
            RegisterEvent();
            if (IsDestroyed) return;
            _created = true;
            OnCreate();
            if (IsDestroyed) return;
            IsPrepare = true;
            Refresh();
            if (!IsDestroyed) VisibilityChanged();
        }

        private void CollectLanguage(VisualElement node)
        {
            if (node != Root && node.ClassListContains(Boundary)) return;
            if (node is TextElement text && node.ClassListContains("localize") && !string.IsNullOrEmpty(text.text))
                _localized[text] = text.text;
            foreach (var child in node.Children()) CollectLanguage(child);
        }

        private void Localize()
        {
            foreach (var pair in _localized)
                pair.Key.text = Languages.GetTranslation(pair.Value) ?? pair.Value;
        }

        protected void RegisterLayoutChanged(VisualElement element, EventCallback<GeometryChangedEvent> callback)
        {
            element.RegisterCallback(callback);
            _cleanup.Add(() => element.UnregisterCallback(callback));
        }

        public void Refresh()
        {
            if (!IsDestroyed && HasData) OnRefresh();
        }

        private int _lastFrame = -1;
        internal void Tick()
        {
            if (!_effective || IsDestroyed || _lastFrame == Time.frameCount) return;
            _lastFrame = Time.frameCount;
            if (_hasUpdate) OnUpdate();
            // Iterate from the end because a widget can destroy itself during Update.
            for (int i = _children.Count - 1; i >= 0 && _effective; i--)
                if (i < _children.Count) _children[i].Tick();
        }

        internal void SortChanged()
        {
            foreach (var child in _children.ToArray()) child.SortChanged();
            OnSortDepth();
        }

        // Generated lookups start at Root. A nested widget owns its subtree even when
        // the nested element precedes a same-named field on the parent.
        protected T Require<T>(T candidate, string name, string path) where T : VisualElement
        {
            bool Owned(VisualElement item)
            {
                for (var p = item.parent; p != null && p != Root; p = p.parent)
                    if (p.ClassListContains(Boundary)) return false;
                return true;
            }
            if (candidate != null && candidate != Root && Owned(candidate)) return candidate;
            T match = null;
            Root.Query<T>(name).ForEach(e => { if (e != Root && Owned(e)) match = e; });
            if (match != null) return match;
            var actual = Root.Q(name);
            throw new InvalidOperationException($"[UI绑定失败] {GetType().Name} ({AssetName}) {path}: expected {typeof(T).Name}, actual {actual?.GetType().Name ?? "missing"}");
        }

        protected void MarkWidget(VisualElement root) => root.AddToClassList(Boundary);

        private static void Attempt(Action action)
        {
            try { action?.Invoke(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        internal void DisposeTree()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            IsPrepare = _effective = false;
            Attempt(_lifetime.Cancel);
            foreach (var child in _children.ToArray()) child.DisposeTree();
            _children.Clear();
            _spares.Clear();
            if (Root != null)
            {
                Attempt(UnbindGeneratedEvents);
                Languages.OnLocalizeEvent -= Localize;
                _localized.Clear();
                foreach (var cleanup in _cleanup) Attempt(cleanup);
                _cleanup.Clear();
                Attempt(RemoveAllUIEvent);
                if (_created) Attempt(OnDestroy);
                ToolkitImages.ReleaseTree(Root);
                if (_ownsRoot) Root.RemoveFromHierarchy();
                else Root.RemoveFromClassList(Boundary);
            }
            Attempt(_release);
            _release = null;
            Parent?._children.Remove((UIWidget)this);
            Parent = null;
            Root = null;
            _lifetime.Dispose();
        }

        private GameEventMgr _eventMgr;

        protected GameEventMgr EventMgr
        {
            get
            {
                if (_eventMgr == null)
                {
                    _eventMgr = MemoryPool.Acquire<GameEventMgr>();
                }

                return _eventMgr;
            }
        }

        public void AddUIEvent(int eventType, Action handler)
        {
            EventMgr.AddEvent(eventType, handler);
        }

        protected void AddUIEvent<T>(int eventType, Action<T> handler)
        {
            EventMgr.AddEvent(eventType, handler);
        }

        protected void AddUIEvent<T, U>(int eventType, Action<T, U> handler)
        {
            EventMgr.AddEvent(eventType, handler);
        }

        protected void AddUIEvent<T, U, V>(int eventType, Action<T, U, V> handler)
        {
            EventMgr.AddEvent(eventType, handler);
        }

        protected void AddUIEvent<T, U, V, W>(int eventType, Action<T, U, V, W> handler)
        {
            EventMgr.AddEvent(eventType, handler);
        }

        protected void RemoveAllUIEvent()
        {
            if (_eventMgr != null)
            {
                MemoryPool.Release(_eventMgr);
                _eventMgr = null;
            }
        }
    }
}
