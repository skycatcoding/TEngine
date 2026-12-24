using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using BuildReport = UnityEditor.Build.Reporting.BuildReport;
using UnityEngine;
using UnityEngine.UIElements;
using YooAsset.Editor;

namespace TEngine.Editor.UI
{
    public static partial class ScriptGenerator
    {
        internal static IEnumerable<string> Files() => Directory.GetFiles(Settings.resourceRoot, "*.uxml", SearchOption.AllDirectories)
            .Select(Slash).OrderBy(x => x, StringComparer.Ordinal);

        internal static void Generate(IEnumerable<string> files, bool check = false)
        {
            var plan = new Plan { Check = check };
            foreach (var file in files)
            {
                try { Scan(plan, file); }
                catch (Exception ex) { throw new InvalidDataException(file + ": " + ex.Message, ex); }
            }
            foreach (var unit in plan.Units.Values) Emit(plan, unit);
            if (check) return;
            foreach (var file in plan.NewBindings)
            {
                string config = ConfigRoot + "/" + Relative(file) + "_Binding.asset";
                if (File.Exists(config)) throw new InvalidDataException("已存在绑定配置 " + config);
            }
            // Validate the complete plan before touching source files. Write the
            // extracted documents before replacing their parents with instances.
            foreach (var item in plan.Writes)
            {
                Directory.CreateDirectory(Folder(item.Key));
                var bom = File.Exists(item.Key) && File.ReadAllBytes(item.Key).Take(3).SequenceEqual(Encoding.UTF8.GetPreamble());
                File.WriteAllText(item.Key, item.Value, new UTF8Encoding(bom));
            }
            if (plan.Writes.Count > 0) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var file in plan.Writes.Keys.Where(path => path.EndsWith(".uxml")))
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            foreach (var file in plan.NewBindings) Binding(file, true);
            if (plan.NewBindings.Count > 0) AssetDatabase.SaveAssets();
        }

        private static string Selected => AssetDatabase.GetAssetPath(Selection.activeObject);
        [MenuItem("Assets/TEngine/UI Toolkit/生成绑定代码")]
        public static void GenerateSelected() => Run(() => Generate(new[] { Selected }));
        [MenuItem("Assets/TEngine/UI Toolkit/检查当前界面")]
        public static void CheckSelected() => Run(() => Generate(new[] { Selected }, true));
        [MenuItem("Tools/UI Toolkit/重新生成全部绑定")]
        public static void GenerateAll()
        {
            try { Generate(Files()); }
            catch (InvalidDataException ex) when (ex.Message.Contains("重名"))
            {
                Debug.LogWarning(ex.Message);
                throw;
            }
        }
        [MenuItem("Tools/UI Toolkit/检查全部 UI")]
        public static void ValidateAll()
        {
            Validate();
            Debug.Log("[UI Toolkit] 检查通过");
        }

        internal static void Validate(string package = "DefaultPackage")
        {
            VerifyPanel();
            var files = Files().ToArray();
            var bindings = Bindings().ToArray();
            foreach (var b in bindings)
            {
                if (string.IsNullOrEmpty(Source(b)) || !files.Contains(Source(b)) ||
                    bindings.Count(other => other.sourceGuid == b.sourceGuid) > 1)
                    throw new BuildFailedException("重复或失效的 UI 绑定: " + AssetDatabase.GetAssetPath(b));
                if (b.nodes.GroupBy(n => n.node).Any(g => g.Count() != 1))
                    throw new BuildFailedException("重复绑定 " + Source(b));
                if (!File.Exists(Settings.scriptRoot + "/" + Folder(Relative(Source(b))).Trim('/') + "/" + b.className + ".cs"))
                    throw new BuildFailedException($"找不到业务脚本 {b.className} / {Source(b)}");
            }
            Generate(files, true);
            foreach (var file in files)
                if (!AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(file))
                    throw new BuildFailedException("UXML 导入失败 " + file);
            var assets = AssetBundleCollectorSettingData.Setting.BeginCollect(package, true, false).CollectAssets;
            var addresses = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var asset in assets.Where(x => !string.IsNullOrEmpty(x.Address)))
            {
                if (addresses.TryGetValue(asset.Address, out var earlier))
                    throw new BuildFailedException($"地址重复 {asset.Address}: {earlier} / {asset.AssetInfo.AssetPath}");
                addresses.Add(asset.Address, asset.AssetInfo.AssetPath);
            }
            if (package == "DefaultPackage")
                foreach (string file in files)
                    if (!addresses.TryGetValue(Stem(file), out var actual) || actual != file)
                        throw new BuildFailedException("资源地址缺失或不匹配 " + file);
        }

        private static void VerifyPanel()
        {
            var panel = Resources.Load<PanelSettings>("UI/PanelSettings");
            if (!Resources.Load<ToolkitSettings>("UI/ToolkitSettings") || !panel || !panel.themeStyleSheet ||
                !panel.textSettings || !panel.textSettings.defaultFontAsset ||
                panel.textSettings.fallbackFontAssets == null || !panel.textSettings.fallbackFontAssets.Any(f => f))
                throw new BuildFailedException("Resources/UI 需要 PanelSettings、主题、默认字体和回退字体");
            foreach (var name in new[] { "UIWindow/LoadUpdateUI", "UIWindow/LoadTipsUI", "LogUI" })
                if (!Resources.Load<VisualTreeAsset>(name))
                    throw new BuildFailedException("缺少内置界面 Resources/" + name);
        }

        internal static void Run(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (e.Message.Contains("重名")) Debug.LogWarning(e.Message);
                else Debug.LogError(e.Message);
            }
        }

        [MenuItem("Assets/TEngine/UI Toolkit/创建 UIWindow")]
        private static void NewWindow() => NewPanel(false);
        [MenuItem("Assets/TEngine/UI Toolkit/创建 UIWidget")]
        private static void NewWidget() => NewPanel(true);
        private static void NewPanel(bool widget)
        {
            var path = EditorUtility.SaveFilePanelInProject("新建 " + (widget ? "Widget" : "窗口"),
                widget ? "ItemWidget" : "NewUI", "uxml", "请选择 UI 资源目录", Settings.resourceRoot);
            if (!string.IsNullOrEmpty(path)) CreatePanel(path, widget);
        }

        internal static void CreatePanel(string path, bool widget)
        {
            CheckRoot(path);
            var name = Identifier(Stem(path));
            var dir = Folder(path);
            if (widget && !dir.EndsWith("/Widget")) dir += "/Widget";
            else if (!widget && Stem(dir) != name) dir += "/" + name;
            var file = dir + "/" + name + ".uxml";
            var style = dir + "/" + name + "_Style.uss";
            if (File.Exists(file) || File.Exists(style)) throw new InvalidOperationException("目标资源已经存在 " + file);
            Directory.CreateDirectory(dir);
            File.WriteAllText(style, "." + name + " { flex-grow: 1; }\n");
            File.WriteAllText(file, $"<ui:UXML xmlns:ui=\"UnityEngine.UIElements\">\n    <Style src=\"{name}_Style.uss\" />\n    <ui:VisualElement class=\"{name}\" />\n</ui:UXML>\n");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Generate(new[] { file });
        }

        [MenuItem("Tools/UI Toolkit/检测无效绑定")]
        private static void Report() => Inspect(false);
        [MenuItem("Tools/UI Toolkit/清理无效配置")]
        private static void Clean() => Inspect(true);
        internal static string Inspect(bool prompt, bool testApproved = false)
        {
            var notes = new List<string>();
            var changes = new List<Action>();
            var all = Bindings().ToArray();
            foreach (var b in all)
            {
                var file = Source(b);
                string configPath = AssetDatabase.GetAssetPath(b);
                if (!configPath.StartsWith(ConfigRoot + "/", StringComparison.Ordinal)) continue;
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    notes.Add($"移除失效绑定资产 {configPath}，保留业务类 {b.className} 及其共享引用");
                    changes.Add(() => AssetDatabase.DeleteAsset(configPath));
                    continue;
                }
                if (all.Count(c => c.sourceGuid == b.sourceGuid) > 1)
                    notes.Add("重复绑定资产，请手动核对 " + configPath);
                var names = XElement.Load(file).Descendants().Where(IsElement).Select(Node).ToHashSet();
                foreach (var group in b.nodes.GroupBy(r => r.node))
                {
                    var entries = group.ToList();
                    if (!names.Contains(group.Key))
                    {
                        notes.Add("移除失效节点 " + file + "/" + group.Key);
                        changes.Add(() => { b.nodes.RemoveAll(entries.Contains); EditorUtility.SetDirty(b); });
                    }
                    else if (entries.Count > 1)
                    {
                        bool identical = entries.Select(x => JsonUtility.ToJson(x)).Distinct().Count() == 1;
                        notes.Add((identical ? "移除重复记录 " : "配置冲突，请手动修复 ") + file + "/" + group.Key);
                        if (identical) changes.Add(() => { foreach (var e in entries.Skip(1)) b.nodes.Remove(e); EditorUtility.SetDirty(b); });
                    }
                }
                foreach (var type in b.nodes.Select(n => n.widgetType).Append(b.className).Where(t => !string.IsNullOrEmpty(t)))
                    if (!Directory.Exists(Settings.scriptRoot) || !Directory.EnumerateFiles(Settings.scriptRoot, type + ".cs", SearchOption.AllDirectories).Any())
                        notes.Add($"缺少脚本，请重新绑定 {file}: {type}");
            }
            var message = notes.Count == 0 ? "未发现无效配置" : string.Join("\n", notes);
            Debug.Log(message);
            if (changes.Count > 0 && (testApproved || prompt && EditorUtility.DisplayDialog("只清理编辑器绑定", message, "确认清理", "取消")))
            {
                foreach (var change in changes) change();
                AssetDatabase.SaveAssets();
            }
            return message;
        }
    }

    [InitializeOnLoad]
    internal sealed class ToolkitBuildCheck : IPreprocessBuildWithReport
    {
        static ToolkitBuildCheck()
        {
            AssetBundleBuilder.BeforeBuild += p => ScriptGenerator.Validate(p.PackageName);
        }
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report) => ScriptGenerator.Validate();
    }

    internal sealed class UxmlChanges : AssetPostprocessor
    {
        private static bool _pending;
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] old)
        {
            if (_pending || !imported.Any(p => p.EndsWith(".uxml") || p.EndsWith("_Binding.asset") ||
                    p == ScriptGeneratorSetting.Config)) return;
            _pending = true;
            EditorApplication.delayCall += () =>
            {
                _pending = false;
                var cfg = ScriptGenerator.Settings;
                if (cfg && cfg.autoGenerate && !Application.isPlaying)
                    ScriptGenerator.Run(() => ScriptGenerator.Generate(ScriptGenerator.Files()));
            };
        }
    }
}
