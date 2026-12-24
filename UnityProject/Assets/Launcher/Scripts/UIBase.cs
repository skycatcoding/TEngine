using UnityEngine.UIElements;

namespace Launcher
{
    public class UIBase
    {
        public VisualElement Root { get; internal set; }
        protected virtual bool FullScreen => false;
        protected object m_param;
        protected virtual void ScriptGenerator() { }
        protected virtual void Unbind() { }
        public void CallScriptGenerator() => ScriptGenerator();
        public virtual void OnInit(object param) => m_param = param;
        public void Show() => Root.style.display = DisplayStyle.Flex;
        public void Hide() => Root.style.display = DisplayStyle.None;
        public void Close() => LauncherMgr.CloseUI(this);
        internal void Release()
        {
            Unbind();
            Root.RemoveFromHierarchy();
            m_param = null;
        }
    }
}
