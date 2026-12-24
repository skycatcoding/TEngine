using System;
using UnityEngine.UIElements;

namespace Launcher
{
    public class LoadTipsUI : UIBase
    {
        private Button _confirm, _cancel, _update;
        public Action OnConfirmClick { get; set; }
        public Action OnUpdateClick { get; set; }
        public Action OnCancelClick { get; set; }
        protected override void ScriptGenerator()
        {
            _confirm = Root.Q<Button>("m_btnConfirm");
            _update = Root.Q<Button>("m_btnUpdate");
            _cancel = Root.Q<Button>("m_btnCancel");
            _confirm.clicked += Confirm;
            _update.clicked += UpdateClick;
            _cancel.clicked += Cancel;
        }

        protected override void Unbind()
        {
            _confirm.clicked -= Confirm;
            _update.clicked -= UpdateClick;
            _cancel.clicked -= Cancel;
            OnConfirmClick = OnCancelClick = OnUpdateClick = null;
        }

        public override void OnInit(object data)
        {
            base.OnInit(data);
            Root.Q<Label>("m_textDesc").text = data?.ToString();
            SetAllCallback(null, null, null);
        }

        public void SetAllCallback(Action onConfirm, Action onUpdate, Action onCancel)
        {
            OnConfirmClick = onConfirm;
            OnUpdateClick = onUpdate;
            OnCancelClick = onCancel;
            _confirm.style.display = onConfirm == null ? DisplayStyle.None : DisplayStyle.Flex;
            _update.style.display = onUpdate == null ? DisplayStyle.None : DisplayStyle.Flex;
            _cancel.style.display = onCancel == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void Confirm() => Invoke(OnConfirmClick);
        private void Cancel() => Invoke(OnCancelClick);
        private void UpdateClick() => Invoke(OnUpdateClick);
        private void Invoke(Action callback)
        {
            Close();
            callback?.Invoke();
        }
    }
}
