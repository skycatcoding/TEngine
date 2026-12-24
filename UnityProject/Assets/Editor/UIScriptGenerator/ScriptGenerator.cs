using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TEngine.Editor.UI
{
    public static partial class ScriptGenerator
    {
        internal const string ConfigRoot = "Assets/Editor/UIBindings";
        internal static ScriptGeneratorSetting Settings => ScriptGeneratorSetting.Instance;
        internal static string Slash(string path) => path.Replace('\\', '/');
        internal static string Stem(string path) => Path.GetFileNameWithoutExtension(path);
        internal static string Folder(string path) => Slash(Path.GetDirectoryName(path));
        internal static string Source(UIBinding binding) => AssetDatabase.GUIDToAssetPath(binding.sourceGuid);
        internal static IEnumerable<UIBinding> Bindings() => AssetDatabase.FindAssets("t:UIBinding")
            .Select(id => AssetDatabase.LoadAssetAtPath<UIBinding>(AssetDatabase.GUIDToAssetPath(id))).Where(b => b);
        internal static UIBinding Binding(string file, bool create)
        {
            var old = Bindings().FirstOrDefault(b => Source(b) == file);
            if (old || !create) return old;
            CheckRoot(file);
            var path = ConfigRoot + "/" + Relative(file) + "_Binding.asset";
            if (File.Exists(path)) throw new InvalidDataException($"配置路径已被占用，请检查无效绑定 {path}");
            var config = ScriptableObject.CreateInstance<UIBinding>();
            config.sourceGuid = AssetDatabase.AssetPathToGUID(file);
            if (string.IsNullOrEmpty(config.sourceGuid)) throw new FileNotFoundException(file);
            config.className = Stem(file);
            config.isWidget = file.Contains("/Widget/");
            Directory.CreateDirectory(Folder(path));
            AssetDatabase.CreateAsset(config, path);
            return config;
        }

        private static void CheckRoot(string path)
        {
            var cfg = Settings;
            foreach (var dir in new[] { cfg.resourceRoot, cfg.scriptRoot })
                if (!dir.StartsWith("Assets/", StringComparison.Ordinal) || dir.Contains("..") || dir.Contains('\\') || dir.EndsWith("/"))
                    throw new InvalidDataException($"无效的 Assets 相对目录 {dir}");
            if (cfg.rules.Where(r => !string.IsNullOrEmpty(r.prefix)).GroupBy(r => r.prefix).Any(g => g.Count() > 1))
                throw new InvalidDataException("生成器前缀重复，请检查规则");
            if (!path.StartsWith(cfg.resourceRoot + "/", StringComparison.Ordinal) || path.Contains("..") || !path.EndsWith(".uxml"))
                throw new InvalidDataException("请选择 UI 资源根目录下的 UXML: " + path);
            if (!Regex.IsMatch(cfg.generatedSuffix, @"^\.[\w.]+\.cs$")) throw new InvalidDataException("生成后缀应为 .Generated.cs 等独立文件后缀");
            foreach (var part in cfg.namespaceName.Split('.')) Identifier(part);
        }

        private static string Relative(string file) => file.Substring(Settings.resourceRoot.Length + 1,
            file.Length - Settings.resourceRoot.Length - 6);

        private static string Identifier(string value)
        {
            if (string.IsNullOrEmpty(value) || !Regex.IsMatch(value, @"^[\p{L}_][\p{L}_\d]*$"))
                throw new InvalidDataException("无效 C# 标识符: " + value);
            return value;
        }

        internal static string Node(XElement e) => (string)e.Attribute("name") ?? "";
        internal static bool IsElement(XElement e) => e.Name.LocalName != "Style" && e.Name.LocalName != "Template";
        internal static string NodePath(XElement node) => string.Join("/", node.AncestorsAndSelf().Reverse()
            .Select(e => string.IsNullOrEmpty(Node(e)) ? e.Name.LocalName : Node(e)));
        private static string SourcePath(string file, string src)
        {
            if (string.IsNullOrEmpty(src)) throw new InvalidDataException(file + ": 缺少 src");
            var clean = Uri.UnescapeDataString(src.Split('?', '#')[0].Replace("project://database/", "").TrimStart('/'));
            if (clean.StartsWith("Assets/") || clean.StartsWith("Packages/")) return clean;
            return Slash(Path.GetRelativePath(".", Path.Combine(Folder(file), clean)));
        }

        internal sealed class Member
        {
            internal XElement Element;
            internal string Name, Type, Field, Handler, Arg, Widget, Path;
            internal bool Template, Async;
        }

        private sealed class Unit
        {
            internal string File, Class, Directory, Location;
            internal bool Widget;
            internal List<Member> Fields = new();
        }

        private static readonly Dictionary<string, string> Events = new()
        {
            ["Button"] = "", ["TextField"] = "string", ["Toggle"] = "bool", ["Slider"] = "float",
            ["SliderInt"] = "int", ["DropdownField"] = "string"
        };

        private static Member Describe(XElement e, UIBinding cfg, IReadOnlyDictionary<string,string> templates)
        {
            var name = Node(e);
            if (name.Length == 0) return null;
            var rule = Settings.Match(name);
            var node = cfg.nodes.SingleOrDefault(x => x.node == name);
            if (rule == null && node == null) return null;
            Identifier(name);
            var key = name.Substring(rule?.prefix.Length ?? 0).TrimStart('_');
            var field = name.StartsWith("m_") ? name.Substring(2) : name;
            var result = new Member { Element = e, Name = name, Field = Identifier((Settings.useMPrefix ? "m_" : "_") + field),
                Type = e.Name.LocalName == "Instance" ? "TemplateContainer" : e.Name.LocalName, Path = NodePath(e) };
            var mode = node?.mode ?? NodeBinding.Inherit;
            bool widget = mode == NodeBinding.Widget || mode == NodeBinding.Template ||
                (mode == NodeBinding.Inherit && (rule?.isUIWidget == true || !string.IsNullOrEmpty(node?.widgetType)));
            if (widget)
            {
                result.Template = mode == NodeBinding.Template || (mode == NodeBinding.Inherit && rule?.isTemplate == true);
                string alias = (string)e.Attribute("template");
                string inferred = alias != null && templates.TryGetValue(alias, out var src) ? Stem(src) :
                    (rule?.widgetPattern ?? "{Name}Widget").Replace("{Name}", key);
                result.Widget = Identifier(string.IsNullOrEmpty(node?.widgetType) ? inferred : node.widgetType);
                result.Type = "VisualElement";
                return result;
            }
            Identifier(result.Type);
            if (mode != NodeBinding.Element && !string.IsNullOrEmpty(rule?.elementType) &&
                rule.elementType != result.Type && rule.elementType != "VisualElement")
                throw new InvalidDataException($"{result.Path}: 预期 {rule.elementType}，实际 {result.Type}");
            var events = node?.events ?? EventBinding.Inherit;
            if (events == EventBinding.Disabled || events == EventBinding.Inherit && rule?.generateEvent != true) return result;
            if (!Events.TryGetValue(result.Type, out result.Arg)) throw new InvalidDataException(result.Path + ": 不支持该事件类型");
            result.Async = events == EventBinding.Async || events == EventBinding.Inherit && rule?.asyncCallback == true;
            var format = !string.IsNullOrEmpty(node?.callback) ? node.callback : rule?.callbackPattern ?? "On{Name}Changed";
            result.Handler = Identifier(format.Replace("{Name}", key));
            return result;
        }

        private sealed class Plan
        {
            internal readonly Dictionary<string, Unit> Units = new();
            internal readonly Dictionary<string, string> Writes = new();
            internal readonly HashSet<string> NewBindings = new();
            internal readonly HashSet<string> Visiting = new();
            internal readonly HashSet<string> Done = new();
            internal bool Check;
            internal void Put(string path, string text)
            {
                if (File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == text.Replace("\r\n", "\n")) return;
                if (Check) throw new InvalidDataException("缺失或过期，请重新生成 " + path);
                if (Writes.TryGetValue(path, out var prior) && prior != text) throw new InvalidDataException("多个生成结果冲突: " + path);
                Writes[path] = text;
            }
        }

        private static void Scan(Plan plan, string file, XElement source = null)
        {
            CheckRoot(file);
            if (plan.Done.Contains(file)) return;
            if (!plan.Visiting.Add(file)) throw new InvalidDataException("循环模板引用 " + file);
            var cfg = Binding(file, false);
            if (!cfg)
            {
                if (plan.Check) throw new InvalidDataException("缺少绑定配置 " + file);
                cfg = ScriptableObject.CreateInstance<UIBinding>();
                cfg.className = Stem(file);
                cfg.isWidget = file.Contains("/Widget/");
                plan.NewBindings.Add(file);
            }
            if (cfg.nodes.Any(n => string.IsNullOrWhiteSpace(n.node)) || cfg.nodes.GroupBy(n => n.node).Any(g => g.Count() > 1))
                throw new InvalidDataException(file + " 节点绑定缺少名称或存在重复");
            if ((string.IsNullOrEmpty(cfg.location) ? cfg.className : cfg.location) != Stem(file))
                throw new InvalidDataException($"{file}: 资源名不匹配 {cfg.className} / {cfg.location}");
            foreach (var selection in cfg.nodes.Where(x => !string.IsNullOrEmpty(x.widgetType)))
            {
                Identifier(selection.widgetType);
                if (!Directory.EnumerateFiles(Settings.scriptRoot, selection.widgetType + ".cs", SearchOption.AllDirectories).Any())
                    throw new InvalidDataException($"{file} {selection.node}: 选定的 Widget 脚本不存在 {selection.widgetType}");
            }
            var dir = Folder(Settings.scriptRoot + "/" + Relative(file));
            var tree = source ?? XElement.Load(file, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
            var templates = tree.Elements().Where(x => x.Name.LocalName == "Template")
                .ToDictionary(Node, x => SourcePath(file, (string)x.Attribute("src")));
            foreach (var src in templates.Values)
            {
                if (!File.Exists(src)) throw new FileNotFoundException(file + " 模板缺失 " + src);
                Scan(plan, src);
            }
            foreach (var style in tree.Descendants().Where(x => x.Name.LocalName == "Style" && x.Attribute("src") != null))
            {
                var css = SourcePath(file, (string)style.Attribute("src"));
                if (!File.Exists(css) && !plan.Writes.ContainsKey(css)) throw new FileNotFoundException(file + " USS 缺失 " + css);
            }
            foreach (var node in cfg.nodes)
                if (!tree.Descendants().Any(x => IsElement(x) && Node(x) == node.node))
                    throw new InvalidDataException(file + " 失效绑定 " + node.node);
            bool changed = false;
            Visit(tree, Identifier(cfg.className), dir, cfg.isWidget, cfg.location);
            if (changed || source != null) plan.Put(file, tree + "\n");
            plan.Visiting.Remove(file);
            plan.Done.Add(file);
            if (string.IsNullOrEmpty(cfg.sourceGuid)) UnityEngine.Object.DestroyImmediate(cfg);

            void Visit(XElement scope, string type, string folder, bool widget, string location)
            {
                var unit = new Unit { File = file, Class = type, Directory = folder, Widget = widget, Location = location };
                Walk(scope);
                unit.Fields.Sort((a,b) => string.CompareOrdinal(a.Field,b.Field));
                var duplicates = unit.Fields.GroupBy(x => x.Field).Where(g => g.Count() > 1)
                    .Select(g => g.Key + " " + string.Join(" / ", g.Select(x => x.Path + " (line " +
                        ((System.Xml.IXmlLineInfo)x.Element).LineNumber + ")"))).ToList();
                if (duplicates.Count != 0)
                    throw new InvalidDataException($"{file}: 绑定重名 " + string.Join(", ", duplicates));
                if (unit.Fields.Where(x => x.Handler != null).GroupBy(x => x.Handler).Any(g => g.Count() > 1))
                    throw new InvalidDataException($"{file}: 事件方法重名");
                if (plan.Units.TryGetValue(type, out var other))
                {
                    if (!widget || !other.Widget || Signature(unit) != Signature(other))
                        throw new InvalidDataException($"组件绑定不一致 {type}: {file} [{Signature(unit)}] / {other.File} [{Signature(other)}]");
                }
                else plan.Units.Add(type, unit);

                void Walk(XElement parent)
                {
                    foreach (var element in parent.Elements().Where(IsElement).ToList())
                    {
                        if (element.Name.LocalName == "Instance" && !templates.ContainsKey((string)element.Attribute("template") ?? ""))
                            throw new InvalidDataException(file + " 未声明的模板 " + NodePath(element));
                        var member = Describe(element, cfg, templates);
                        if (member == null) { Walk(element); continue; }
                        if (scope != tree) member.Path = member.Path.Substring(NodePath(scope).Length + 1);
                        unit.Fields.Add(member);
                        if (member.Widget == null) { Walk(element); continue; }
                        if (element.Name.LocalName == "Instance")
                        {
                            var target = templates[(string)element.Attribute("template")];
                            var original = plan.Units.Values.FirstOrDefault(x => x.File == target && x.Widget && x.Directory == Folder(Settings.scriptRoot + "/" + Relative(target)));
                            if (original == null) throw new InvalidDataException(target + " 需要 Widget 绑定");
                            if (original.Class != member.Widget)
                            {
                                if (!plan.Units.TryGetValue(member.Widget, out var selected) || Signature(selected) != Signature(original))
                                    throw new InvalidDataException($"{file} {member.Name}: {member.Widget} 结构与 {original.Class} 不匹配");
                            }
                        }
                        else if (member.Template)
                        {
                            Extract(plan, file, tree, element, member);
                            changed = true;
                        }
                        else Visit(element, member.Widget, widget ? folder : folder + "/Widget", true, null);
                    }
                }
            }
        }
    }
}
