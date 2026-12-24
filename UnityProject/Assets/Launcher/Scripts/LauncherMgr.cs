using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using TEngine;

namespace Launcher
{
    /// <summary>
    /// 热更界面加载管理器。
    /// </summary>
    public static class LauncherMgr
    {
        private static readonly Dictionary<string, UIBase> m_uiMapDict = new(4);

        public static void Initialize()
        {
            HideAllUI();
            ToolkitHost.Ensure();
        }

        public static void ShowUI<T>(object param = null) where T : UIBase, new()
        {
            string uiName = typeof(T).Name;
            if (!m_uiMapDict.TryGetValue(uiName, out var uiBase))
            {
                string path = "UIWindow/" + uiName;
                var tree = Resources.Load<VisualTreeAsset>(path);
                if (!tree) throw new InvalidOperationException("Missing launcher UXML: " + path);
                var view = tree.Instantiate();
                view.StretchToParentSize();
                view.pickingMode = PickingMode.Ignore;
                uiBase = new T { Root = view };
                uiBase.CallScriptGenerator();
                var host = ToolkitHost.Ensure();
                host.Layer(4).Add(view);
                host.Fit(view);
                m_uiMapDict[uiName] = uiBase;
            }
            uiBase.Show();
            uiBase.OnInit(param);
        }

        public static void CloseUI(UIBase uiWindow)
        {
            CloseUI(uiWindow.GetType().Name);
        }

        public static void CloseUI<T>() where T : UIBase
        {
            CloseUI(typeof(T).Name);
        }

        public static void CloseUI(string uiName)
        {
            if (string.IsNullOrEmpty(uiName))
            {
                Debug.LogWarning($"======== LauncherMgr.HideUI UIName 为空 ========");
                return;
            }

            if (!m_uiMapDict.TryGetValue(uiName, out var uiWindow))
            {
                return;
            }

            uiWindow?.Release();
            m_uiMapDict.Remove(uiName);
        }

        public static T GetActiveUI<T>() where T : UIBase
        {
            return GetActiveUI(typeof(T).Name) as T;
        }

        public static UIBase GetActiveUI(string uiName)
        {
            return m_uiMapDict.GetValueOrDefault(uiName);
        }

        public static void HideAllUI()
        {
            foreach (var ui in m_uiMapDict.Values)
            {
                ui?.Release();
            }
            m_uiMapDict.Clear();
        }

        #region UI调用

        public static void ShowMessageBox(string desc, Action onConfirm = null,
            Action onCancel = null, Action onUpdate = null)
        {
            ShowUI<LoadTipsUI>(desc);
            var ui = GetActiveUI<LoadTipsUI>();
            ui?.SetAllCallback(onConfirm, onUpdate, onCancel);
        }

        public static void RefreshProgress(float progress)
        {
            ShowUI<LoadUpdateUI>();
            var ui = GetActiveUI<LoadUpdateUI>();
            ui?.RefreshProgress(progress);
        }

        #endregion
    }
}