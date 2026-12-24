using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace TEngine.Editor.UI
{
    public static partial class ScriptGenerator
    {
        private static string Signature(Unit u) => string.Join(", ", u.Fields.Select(m =>
            $"{m.Path}:{m.Type}:{m.Widget}:{m.Template}:{m.Handler}:{m.Async}").OrderBy(x => x));

        private static void Extract(Plan plan, string file, XElement tree, XElement original, Member m)
        {
            if (plan.Check) throw new InvalidDataException($"{file} 需要提取模板 {m.Name}");
            var directory = Folder(file);
            if (!directory.EndsWith("/Widget")) directory += "/Widget";
            string target = directory + "/" + m.Widget + ".uxml";
            string css = m.Widget + "_Style.uss";
            if (File.Exists(target) || plan.Writes.ContainsKey(target))
                throw new InvalidDataException("模板已存在，请直接引用或更改组件名 " + target);

            var ns = tree.Name.Namespace;
            var copy = new XElement(original);
            copy.Attribute("name")?.Remove();
            var document = new XElement(tree.Name, tree.Attributes().Where(x => x.IsNamespaceDeclaration));
            foreach (var def in tree.Elements().Where(x => x.Name.LocalName == "Template" &&
                copy.Descendants().Any(e => (string)e.Attribute("template") == Node(x)))) document.Add(new XElement(def));
            document.Add(copy);
            string Relocate(string src)
            {
                if (src.Contains("://") || src.StartsWith("/") || src.StartsWith("data:")) return src;
                return Slash(Path.GetRelativePath(directory, Path.Combine(Folder(file), src)));
            }
            foreach (var attribute in document.Descendants().Attributes().Where(x => !x.IsNamespaceDeclaration))
            {
                if (attribute.Name.LocalName == "src") attribute.Value = Relocate(attribute.Value);
                if (attribute.Name.LocalName == "style")
                    attribute.Value = Regex.Replace(attribute.Value, @"url\(['""]?([^)'""]+)['""]?\)", match => "url('" + Relocate(match.Groups[1].Value) + "')");
            }

            document.AddFirst(new XElement("Style", new XAttribute("src", css)));
            if (!File.Exists(directory + "/" + css)) plan.Put(directory + "/" + css, "/* " + m.Widget + " */\n");
            Scan(plan, target, document);
            if (tree.Elements().Any(x => x.Name.LocalName == "Template" && Node(x) == m.Widget))
                throw new InvalidDataException("重复的模板别名 " + m.Widget);
            tree.AddFirst(new XElement(ns + "Template", new XAttribute("name", m.Widget),
                new XAttribute("src", Slash(Path.GetRelativePath(Folder(file), target)))));
            original.ReplaceWith(new XElement(ns + "Instance", new XAttribute("name", m.Name),
                new XAttribute("template", m.Widget), new XAttribute("picking-mode", "Ignore")));
        }

        private static void Emit(Plan plan, Unit u)
        {
            string path = u.Directory + "/" + u.Class;
            var cfg = Settings;
            var declarations = new StringBuilder();
            var bindings = new StringBuilder();
            var unbind = new StringBuilder();
            var handlers = new StringBuilder();
            var methods = new Dictionary<string, string>();
            string ns = cfg.namespaceName;
            string logic = path + ".cs";
            var cls = u.Widget ? "UIWidget" : "UIWindow";
            var attr = u.Widget ? "" : string.IsNullOrEmpty(u.Location) ? "    [Window(UILayer.UI)]\n" :
                "    [Window(UILayer.UI, location: \"" + Identifier(u.Location) + "\")]\n";
            string business = File.Exists(logic) ? File.ReadAllText(logic) :
                $"using GameLogic;\n\nnamespace {ns}\n{{\n{attr}    partial class {u.Class} : {cls}\n    {{\n    }}\n}}\n";
            var masked = Mask(business);
            // A second file for the same class would silently duplicate its callbacks.
            if (Directory.Exists(cfg.scriptRoot))
                foreach (string existing in Directory.EnumerateFiles(cfg.scriptRoot, u.Class + ".cs", SearchOption.AllDirectories))
                    if (!string.Equals(Slash(existing), logic, StringComparison.OrdinalIgnoreCase) &&
                        Regex.IsMatch(Mask(File.ReadAllText(existing)), @"\bnamespace\s+" + Regex.Escape(ns) + @"\s*[;{]"))
                        throw new InvalidDataException($"同名脚本已在 {existing}，请复用对应 Widget 模板或更改类名 {u.Class}");
            if (!Regex.IsMatch(masked, @"\bnamespace\s+" + Regex.Escape(ns) + @"\s*[;{]") ||
                !Regex.IsMatch(masked, @"\bpartial\s+class\s+" + u.Class + @"\s*:\s*(?:\w+\.)*" + cls + @"\b"))
                throw new InvalidDataException($"{logic}: 需要 {ns}.{u.Class} : {cls}，请检查路径和分部类");
            if (!u.Widget && (string.IsNullOrEmpty(u.Location) &&
                Regex.IsMatch(masked, @"\blocation\s*:") || !Regex.IsMatch(masked, @"\bWindow(?:Attribute)?\s*\(")))
                throw new InvalidDataException(logic + " 窗口特性或 location 与绑定配置不一致");
            if (!u.Widget && !string.IsNullOrEmpty(u.Location) &&
                !Regex.IsMatch(business, "location\\s*:\\s*\"" + Regex.Escape(u.Location) + "\""))
                throw new InvalidDataException(logic + " 缺少对应 Window location: " + u.Location);

            string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n");
            string Lookup(Member m) => "Require(Root.Q<" + m.Type + ">(\"" + m.Name + "\"), \"" +
                m.Name + "\", \"" + Escape(m.Path) + "\")";

            foreach (var m in u.Fields.Where(f => f.Widget != null))
            {
                bindings.AppendLine($"            var node{m.Field} = {Lookup(m)};");
                bindings.AppendLine($"            MarkWidget(node{m.Field});");
            }

            foreach (var m in u.Fields)
            {
                string fieldType = m.Template ? "WidgetTemplate" : m.Widget ?? m.Type;
                declarations.AppendLine($"        private {fieldType} {m.Field};");
                string value = m.Template ? $"new WidgetTemplate((TemplateContainer)node{m.Field})" :
                    m.Widget != null ? $"CreateWidget<{m.Widget}>(node{m.Field})" : Lookup(m);
                bindings.AppendLine($"            {m.Field} = {value};");
                if (m.Handler == null) continue;
                string arg = m.Arg == "" ? "" : m.Arg + " value";
                string param = m.Arg == "" ? "" : "evt.newValue";
                string ret = m.Async ? "UniTask" : "void";
                methods[m.Handler] = $"{ret} {m.Handler}({arg})";
                string action = m.Handler + "(" + param + ")" + (m.Async ? ".Forget()" : "");
                var adapter = "Dispatch" + m.Field;
                if (m.Type == "Button")
                {
                    handlers.AppendLine($"        private void {adapter}() => {action};");
                    bindings.AppendLine($"            {m.Field}.clicked += {adapter};");
                    unbind.AppendLine($"            if ({m.Field} != null) {m.Field}.clicked -= {adapter};");
                }
                else
                {
                    handlers.AppendLine($"        private void {adapter}(ChangeEvent<{m.Arg}> evt) => {action};");
                    bindings.AppendLine($"            {m.Field}.RegisterValueChangedCallback({adapter});");
                    unbind.AppendLine($"            {m.Field}?.UnregisterValueChangedCallback({adapter});");
                }
            }
            var text = new StringBuilder();
            text.AppendLine("// <auto-generated />").AppendLine("using UnityEngine.UIElements;")
                .AppendLine("using Cysharp.Threading.Tasks;").AppendLine("using GameLogic;")
                .AppendLine().AppendLine("namespace " + ns).AppendLine("{")
                .AppendLine("    partial class " + u.Class).AppendLine("    {").Append(declarations)
                .AppendLine("        protected override void ScriptGenerator()").AppendLine("        {")
                .Append(bindings).AppendLine("        }");
            if (unbind.Length != 0)
                text.AppendLine().AppendLine("        protected override void UnbindGeneratedEvents()").AppendLine("        {")
                    .Append(unbind).AppendLine("        }").AppendLine().Append(handlers);
            text.AppendLine("    }").AppendLine("}");
            string generated = path + cfg.generatedSuffix;
            if (File.Exists(generated))
            {
                var old = File.ReadAllText(generated);
                if (!old.StartsWith("// <auto-generated />")) throw new InvalidDataException("拒绝覆盖手写文件 " + generated);
                foreach (Match match in Regex.Matches(old, @"\bDispatch\w+\(.*?\) => (\w+)\("))
                    if (!methods.ContainsKey(match.Groups[1].Value))
                        Debug.LogWarning($"{logic}: 旧事件已失去绑定，保留方法 {match.Groups[1].Value}");
            }
            plan.Put(generated, text.ToString());
            var missing = new StringBuilder();
            foreach (var kv in methods)
            {
                var signature = kv.Value;
                var args = signature.Split('(')[1].TrimEnd(')');
                string pattern = @"\b" + signature.Split(' ')[0] + @"\s+" + kv.Key + @"\s*\(\s*" +
                    (args == "" ? "" : args.Split(' ')[0] + @"\s+\w+\s*") + @"\)";
                if (Regex.IsMatch(masked, pattern)) continue;
                if (Regex.IsMatch(masked, @"\b" + kv.Key + @"\s*\(")) throw new InvalidDataException($"{logic} 事件签名冲突 {signature}");
                string stub = signature.StartsWith("UniTask ") ?
                    "Cysharp.Threading.Tasks." + signature + " => Cysharp.Threading.Tasks.UniTask.CompletedTask;" :
                    signature + "\n        {\n        }";
                missing.AppendLine("        private " + stub).AppendLine();
            }
            if (missing.Length > 0)
            {
                int end = ClassEnd(masked, u.Class);
                int line = business.LastIndexOf('\n', end) + 1;
                bool ownLine = string.IsNullOrWhiteSpace(business.Substring(line, end - line));
                string eol = business.Contains("\r\n") ? "\r\n" : "\n";
                business = business.Insert(ownLine ? line : end, eol + missing.ToString().Replace("\r\n", "\n").Replace("\n", eol));
            }
            plan.Put(logic, business);
        }

        // Preserve every original character position while ignoring strings and comments.
        private static string Mask(string text) => Regex.Replace(text,
            @"//[^\r\n]*|/\*[\s\S]*?\*/|@""(?:""""|[^""])*""|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'",
            m => new string(' ', m.Length));

        private static int ClassEnd(string text, string type)
        {
            var matches = Regex.Matches(text, @"\bpartial\s+class\s+" + type + @"\b");
            if (matches.Count != 1 || text.Contains("#if")) throw new InvalidDataException(type + " 请手写回调，无法可靠定位插入点");
            int depth = 0;
            for (int i = text.IndexOf('{', matches[0].Index); i >= 0 && i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                if (text[i] == '}' && --depth == 0) return i;
            }
            throw new InvalidDataException(type + " 无法定位类结束位置");
        }
    }
}
