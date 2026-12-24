using UnityEditor;
using UnityEngine;
using TEngine;
using TEngine.Editor.UI;

public static class TEngineUISettingsProvider
{
    [MenuItem("Tools/UI Toolkit/生成器设置")]
    public static void OpenSettings() => SettingsService.OpenProjectSettings("Project/TEngine/UISettings");

    [SettingsProvider]
    public static SettingsProvider CreateUIGeneratorSettingsProvider()
    {
        Editor generator = null, screen = null;
        return new SettingsProvider("Project/TEngine/UISettings", SettingsScope.Project)
        {
            guiHandler = _ =>
            {
                Editor.CreateCachedEditor(ScriptGeneratorSetting.Instance, null, ref generator);
                Editor.CreateCachedEditor(Resources.Load<ToolkitSettings>("UI/ToolkitSettings"), null, ref screen);
                EditorGUILayout.LabelField("UI Toolkit · 代码生成", EditorStyles.boldLabel);
                generator?.OnInspectorGUI();
                EditorGUILayout.LabelField("分辨率 / 安全区域", EditorStyles.boldLabel);
                screen?.OnInspectorGUI();
            }
        };
    }
}
