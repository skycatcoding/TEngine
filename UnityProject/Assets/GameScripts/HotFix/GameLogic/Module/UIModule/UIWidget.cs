using System;
using UnityEngine.UIElements;

namespace GameLogic
{
    public abstract class UIWidget : UIBase
    {
        public override UIType Type => UIType.Widget;
        public string name => Root?.name;
        public UIWindow OwnerWindow => Parent is UIWindow w ? w : (Parent as UIWidget)?.OwnerWindow;
        public void Destroy() => DisposeTree();
    }

    public abstract class UIWidget<TData> : UIWidget
    {
        public TData Data { get; private set; }
        private bool _hasData;
        protected override bool HasData => _hasData;
        public virtual void SetData(TData data)
        {
            if (IsDestroyed) throw new ObjectDisposedException(GetType().Name);
            Data = data;
            _hasData = true;
            Refresh();
        }
    }

    public sealed class WidgetTemplate
    {
        public VisualTreeAsset Source { get; }
        public VisualElement Container { get; }
        public WidgetTemplate(TemplateContainer placeholder)
        {
            Source = placeholder.templateSource;
            if (!Source) throw new InvalidOperationException($"Missing Widget template: {placeholder.name}");
            Container = placeholder.parent;
            placeholder.AddToClassList(UIBase.Boundary);
            placeholder.style.display = DisplayStyle.None;
        }
    }
}
