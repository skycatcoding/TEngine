using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TEngine
{
    // Shared by Launcher and hotfix code. Never store hotfix types on the scene object.
    [DisallowMultipleComponent]
    public sealed class ToolkitHost : MonoBehaviour
    {
        public static ToolkitHost Active { get; private set; }
        public ToolkitSettings Settings { get; private set; }
        public VisualElement Root => _root;
        public UIDocument Document { get; private set; }
        private readonly SortedDictionary<int, VisualElement> _layers = new();
        private PanelSettings _panel;
        private VisualElement _root;
        private Vector2Int _size;
        private Rect _safe;
        private VisualElement _blocker;
        private static readonly string[] Names = { "Bottom", "UI", "Top", "Tips", "System" };

        public static ToolkitHost Ensure()
        {
            if (Active) return Active;
            var go = GameObject.Find("UIRoot") ?? new GameObject("UIRoot");
            var host = go.GetComponent<ToolkitHost>() ?? go.AddComponent<ToolkitHost>();
            if (!host._panel) host.Initialize();
            return host;
        }

        private void Awake()
        {
            if (Active && Active != this) { Destroy(gameObject); return; }
            Initialize();
        }

        private void Initialize()
        {
            Settings = Resources.Load<ToolkitSettings>("UI/ToolkitSettings");
            var source = Resources.Load<PanelSettings>("UI/PanelSettings");
            if (!Settings || !source) throw new InvalidOperationException("Missing Resources/UI panel or settings.");
            _panel = Instantiate(source);
            _size = new Vector2Int(Screen.width, Screen.height);
            Settings.Configure(_panel, _size.x, _size.y);
            Document = GetComponent<UIDocument>() ?? gameObject.AddComponent<UIDocument>();
            Document.panelSettings = _panel;
            Active = this;
            DontDestroyOnLoad(gameObject);
            _safe = Screen.safeArea;
            Reconnect();
            for (int i = 0; i < Names.Length; i++) Layer(i);
        }

        private void Reconnect()
        {
            var current = Document.rootVisualElement;
            if (current == null || current == _root) return;
            _root?.UnregisterCallback<GeometryChangedEvent>(OnLayout);
            _root = current;
            _root.pickingMode = PickingMode.Ignore;
            _root.RegisterCallback<GeometryChangedEvent>(OnLayout);
            foreach (var pair in _layers) _root.Add(pair.Value);
            if (_blocker != null) _root.Add(_blocker);
        }

        public VisualElement Layer(int order)
        {
            Reconnect();
            if (_layers.TryGetValue(order, out var layer)) return layer;
            int index = 0;
            foreach (var key in _layers.Keys) if (key < order) index++;
            layer = new VisualElement
            {
                name = order >= 0 && order < Names.Length ? Names[order] + "Layer" : "Layer" + order,
                pickingMode = PickingMode.Ignore
            };
            layer.StretchToParentSize();
            _layers.Add(order, layer);
            _root.Insert(index, layer);
            return layer;
        }

        public void BlockInput(bool block)
        {
            if (!block) { _blocker?.RemoveFromHierarchy(); _blocker = null; return; }
            if (_blocker != null) return;
            _blocker = new VisualElement { name = "DebuggerInputBlock" };
            _blocker.StretchToParentSize();
            _root.Add(_blocker);
        }

        private void Update()
        {
            if (!Document || !Document.isActiveAndEnabled) return;
            Reconnect();
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size == _size && _safe == Screen.safeArea) return;
            _size = size;
            Settings.Configure(_panel, size.x, size.y);
            _safe = Screen.safeArea;
            ApplyInsets(_safe);
        }

        private void OnLayout(GeometryChangedEvent evt) => ApplyInsets(_safe);

        public static Vector4 Margins(Rect safe, Vector2 pixels, Vector2 panel)
        {
            if (pixels.x <= 0 || pixels.y <= 0 || !float.IsFinite(panel.x) || !float.IsFinite(panel.y))
                return Vector4.zero;
            return new Vector4(safe.xMin / pixels.x * panel.x, (pixels.y - safe.yMax) / pixels.y * panel.y,
                (pixels.x - safe.xMax) / pixels.x * panel.x, safe.yMin / pixels.y * panel.y);
        }

        public void ApplyInsets(Rect safe)
        {
            var margins = Margins(safe, _size, _root.layout.size);
            foreach (var layer in _layers.Values)
                foreach (var view in layer.Children()) Fit(view, margins);
        }

        public void Fit(VisualElement view) => Fit(view, Margins(_safe, _size, _root.layout.size));

        private void Fit(VisualElement view, Vector4 margins)
        {
            bool enabled = !view.ClassListContains("ignore-safe-area") &&
                (Settings.safeArea || view.ClassListContains("force-safe-area"));
            Apply(view, enabled ? margins : Vector4.zero, 0);
        }

        // Cache original inline padding once. Subtract directions already handled higher in the tree.
        private sealed class Original
        {
            public StyleLength Left, Top, Right, Bottom;
        }
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement, Original> _original = new();
        private static readonly string[] Sides = { "left", "top", "right", "bottom" };

        private static StyleLength Pad(StyleLength initial, float delta) =>
            delta <= 0 ? initial : new StyleLength(initial.value.value + delta);

        private void Apply(VisualElement node, Vector4 m, int used)
        {
            int mask = node.ClassListContains("safe-area") ? 15 : 0;
            for (int i = 0; i < 4; i++)
                if (node.ClassListContains("safe-area-" + Sides[i])) mask |= 1 << i;
            if (mask != 0)
            {
                var style = node.style;
                if (!_original.TryGetValue(node, out var p))
                {
                    p = new Original { Left = style.paddingLeft, Top = style.paddingTop,
                        Right = style.paddingRight, Bottom = style.paddingBottom };
                    _original.Add(node, p);
                }
                int add = mask & ~used;
                style.paddingLeft = Pad(p.Left, (add & 1) != 0 ? m.x : 0);
                style.paddingTop = Pad(p.Top, (add & 2) != 0 ? m.y : 0);
                style.paddingRight = Pad(p.Right, (add & 4) != 0 ? m.z : 0);
                style.paddingBottom = Pad(p.Bottom, (add & 8) != 0 ? m.w : 0);
            }
            foreach (var child in node.Children()) Apply(child, m, used | mask);
        }

        private void OnDestroy()
        {
            _root?.UnregisterCallback<GeometryChangedEvent>(OnLayout);
            if (Active == this) Active = null;
            if (_panel) Destroy(_panel);
        }
    }
}
