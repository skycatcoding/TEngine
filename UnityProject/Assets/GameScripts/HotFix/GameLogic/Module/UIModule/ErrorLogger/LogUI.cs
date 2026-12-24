using System.Collections.Generic;
using UnityEngine.UIElements;

namespace GameLogic
{
    [Window(UILayer.System, fromResources: true)]
    class LogUI : UIWindow
    {
        private readonly Stack<string> _errorTextString = new Stack<string>();

        #region 脚本工具生成的代码

        private Label m_textError;
        private Button m_btnClose;

        protected override void ScriptGenerator()
        {
            m_textError = Root.Q<Label>("m_textError");
            m_btnClose = Root.Q<Button>("m_btnClose");
            m_btnClose.clicked += OnClickCloseBtn;
        }

        #endregion

        protected override void UnbindGeneratedEvents()
        {
            if (m_btnClose != null) m_btnClose.clicked -= OnClickCloseBtn;
        }

        private void OnClickCloseBtn()
        {
            if (_errorTextString.Count > 0) _errorTextString.Pop();
            if (_errorTextString.Count == 0) Close();
            else m_textError.text = _errorTextString.Peek();
        }

        protected override void OnRefresh()
        {
            var message = UserData?.ToString() ?? string.Empty;
            _errorTextString.Push(message);
            m_textError.text = message;
        }
    }
}
