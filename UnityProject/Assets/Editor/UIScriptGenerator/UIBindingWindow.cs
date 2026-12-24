using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using GameLogic;

namespace TEngine.Editor.UI
{
    public sealed class UIBindingWindow : EditorWindow
    {
        private UIBinding _binding;
        private string[] _elements, _scripts;
        private Vector2 _scroll;

        [MenuItem("Assets/TEngine/UI Toolkit/绑定配置")]
        private static void Open()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!path.EndsWith(".uxml", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请先选择 UXML");
            var window = GetWindow<UIBindingWindow>("UI Toolkit 绑定");
            window._binding = ScriptGenerator.Binding(path, true);
            window.Reload();
        }

        private void Reload()
        {
            string path = ScriptGenerator.Source(_binding);
            if (!File.Exists(path)) return;
            _elements = XElement.Load(path).Descendants().Where(ScriptGenerator.IsElement).Select(ScriptGenerator.Node)
                .Where(n => !string.IsNullOrEmpty(n)).Distinct().ToArray();
            _scripts = new[] { "自动推导" }.Concat(TypeCache.GetTypesDerivedFrom<UIWidget>()
                .Where(t => !t.IsAbstract && !t.ContainsGenericParameters).Select(t => t.Name).OrderBy(s => s)).ToArray();
        }

        private void OnGUI()
        {
            if (!_binding || _elements == null) { EditorGUILayout.HelpBox("在 Project 中右键 UXML 打开绑定配置", MessageType.Info); return; }
            string path = ScriptGenerator.Source(_binding);
            EditorGUILayout.LabelField(path);
            var so = new SerializedObject(_binding);
            EditorGUILayout.PropertyField(so.FindProperty("className"));
            EditorGUILayout.PropertyField(so.FindProperty("location"));
            EditorGUILayout.PropertyField(so.FindProperty("isWidget"));
            EditorGUILayout.HelpBox("Inherit 使用前缀规则。Widget 绑定当前节点，Template 隐藏占位并按需实例化。", MessageType.Info);
            var nodes = so.FindProperty("nodes");
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (string name in _elements)
            {
                int index = _binding.nodes.FindIndex(n => n.node == name);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(name, EditorStyles.boldLabel);
                if (GUILayout.Button(index < 0 ? "覆盖规则" : "恢复默认", GUILayout.Width(90)))
                {
                    Undo.RecordObject(_binding, "UI binding");
                    if (index < 0) _binding.nodes.Add(new NodeRule { node = name });
                    else _binding.nodes.RemoveAt(index);
                    EditorUtility.SetDirty(_binding);
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.EndHorizontal();
                if (index >= 0)
                {
                    var row = nodes.GetArrayElementAtIndex(index);
                    EditorGUILayout.PropertyField(row.FindPropertyRelative("mode"));
                    var type = row.FindPropertyRelative("widgetType");
                    int selected = string.IsNullOrEmpty(type.stringValue) ? 0 : Array.IndexOf(_scripts, type.stringValue);
                    if (selected < 0) EditorGUILayout.HelpBox("缺少脚本 " + type.stringValue, MessageType.Warning);
                    EditorGUI.BeginChangeCheck();
                    int next = EditorGUILayout.Popup("Widget 类型", selected, _scripts);
                    if (EditorGUI.EndChangeCheck()) type.stringValue = next <= 0 ? "" : _scripts[next];
                    EditorGUILayout.PropertyField(row.FindPropertyRelative("events"));
                    EditorGUILayout.PropertyField(row.FindPropertyRelative("callback"));
                }
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();
            so.ApplyModifiedProperties();
            if (GUILayout.Button("刷新节点")) Reload();
            if (GUILayout.Button("保存并生成"))
            {
                AssetDatabase.SaveAssets();
                ScriptGenerator.Run(() => ScriptGenerator.Generate(new[] { path }));
            }
        }
    }
}
