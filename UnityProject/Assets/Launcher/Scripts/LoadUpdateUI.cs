using UnityEngine;
using UnityEngine.UIElements;

namespace Launcher
{
    public class LoadUpdateUI : UIBase
    {
        private ProgressBar _progress;
        private Label _description, _version, _appId;
        protected override bool FullScreen => true;
        protected override void ScriptGenerator()
        {
            _progress = Root.Q<ProgressBar>("m_scrollBarProgress");
            _description = Root.Q<Label>("m_textUpdateDesc");
            _version = Root.Q<Label>("m_textVersion");
            _appId = Root.Q<Label>("m_textLabelAppid");
        }
        public override void OnInit(object param)
        {
            base.OnInit(param);
            if (param != null) _description.text = param.ToString();
            RefreshProgress(0);
        }
        internal void RefreshProgress(float progress) => _progress.value = Mathf.Clamp01(progress);
        internal void RefreshVersion(string version) => _version.text = version;
        internal void RefreshAppid(string appid) => _appId.text = appid;
    }
}
