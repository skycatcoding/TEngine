using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static TEngine.Editor.UI.ScriptGenerator;

namespace TEngine.Editor.UI
{
    public static class ToolkitGeneratorTests
    {
        const string Root = "Assets/AssetRaw/UI/";
        const string Code = "Assets/GameScripts/HotFix/GameLogic/UI/";
        const string FolderName = "TestOnlyPanel";
        const string FileName = Root + FolderName + "/" + FolderName + ".uxml";
        const string Script = Code + FolderName + "/" + FolderName;
        const string Header = "<ui:UXML xmlns:ui=\"UnityEngine.UIElements\">";
        const string End = "</ui:UXML>";

        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidDataException("FAIL "+name);
            Debug.Log("PASS "+name);
        }
        static void Bad(Action action, string text)
        {
            try { action(); }
            catch (Exception e)
            {
                if (!e.Message.Contains(text)) throw;
                Debug.Log("PASS expected "+text);
                return;
            }
            throw new Exception("FAIL expected "+text);
        }
        static void Block(string path, string replacement, string reason)
        {
            byte[] old=File.Exists(path) ? File.ReadAllBytes(path) : null;
            try
            {
                if (replacement==null) File.Delete(path);
                else File.WriteAllText(path,replacement);
                var result=ToolkitBuildTests.Build();
                Check(!result.Success && result.FailedTask=="BeforeBuild" && result.ErrorInfo.Contains(reason),
                    "G09 "+reason+" / "+result.ErrorInfo);
            }
            finally
            {
                if (old==null) File.Delete(path);
                else File.WriteAllBytes(path,old);
            }
        }
        public static void Run()
        {
            ToolkitBuildTests.Guard();
            Validate();
            if (Directory.Exists(Root+FolderName) || Directory.Exists(Code+FolderName) ||
                Directory.Exists(ConfigRoot+"/"+FolderName)) throw new Exception("Test directory occupied");
            var cfg=ScriptGenerator.Settings;
            var original=EditorJsonUtility.ToJson(cfg);
            try
            {
                Check(!cfg.autoGenerate,"G02 default manual");
                CreatePanel(Root+FolderName+".uxml",false);
                Check(File.Exists(FileName) && File.Exists(Script+".cs"), "G01 new window");
                cfg.rules.Add(new ScriptGenerateRuler{prefix="btn_",elementType="Button",generateEvent=true,callbackPattern="Click{Name}"});
                cfg.rules.Add(new ScriptGenerateRuler{prefix="m_txt",elementType="Label"});
                cfg.rules.Add(new ScriptGenerateRuler{prefix="part_",isUIWidget=true,widgetPattern="SharedTestWidget"});
                cfg.useMPrefix=true;
                cfg.generatedSuffix=".Bindings.cs";
                const string generated=Script+".Bindings.cs";
                var bind=Binding(FileName,false);
                bind.nodes.Add(new NodeRule{node="btn_A",events=EventBinding.Async,callback="ConfirmAsync"});
                bind.nodes.Add(new NodeRule{node="btn_B",events=EventBinding.Disabled});
                var a="<ui:Button name=\"btn_A\"/><ui:Button name=\"btn_B\"/><ui:Label name=\"m_txtName\"/>";
                var child="<ui:Label name=\"m_txtName\"/>";
                var part1="<ui:VisualElement name=\"part_One\">"+child+"</ui:VisualElement>";
                var part2=part1.Replace("part_One","part_Two");
                var item="<ui:VisualElement name=\"m_itemProbe\" class=\"tall\"><ui:Button name=\"m_btnOk\"/></ui:VisualElement>";
                void Gen() => Generate(new[]{ FileName });
                void Put(string xml) => File.WriteAllText(FileName,Header+xml+End);
                Put(a+item+part1+part2);
                Gen();
                var text=File.ReadAllText(generated);
                Check(text.Contains("m_btn_A") && text.Contains("ConfirmAsync().Forget()") && !text.Contains("m_btn_B.clicked")
                    && text.Contains("Label m_txtName") && text.Contains("SharedTestWidget m_part_One"),"G01 G03 custom rules");
                var transformed=File.ReadAllText(FileName);
                var extracted=Root+FolderName+"/Widget/ProbeWidget.uxml";
                var css=Path.ChangeExtension(extracted,null)+"_Style.uss";
                var tree=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(FileName).Instantiate();
                var instance=tree.Q<TemplateContainer>("m_itemProbe");
                Check(instance!=null && instance.templateSource && instance.Q<Button>("m_btnOk")!=null &&
                    File.Exists(css) && transformed.Contains("Instance"),"G06 extraction");
                var modified=File.ReadAllText(extracted).Replace("tall","short");
                File.WriteAllText(extracted,modified);
                var business=File.ReadAllText(Script+".cs").Replace("=> Cysharp.Threading.Tasks.UniTask.CompletedTask;","{ /* } */ return Cysharp.Threading.Tasks.UniTask.CompletedTask; }");
                File.WriteAllText(Script+".cs",business);
                Gen();
                Check(File.ReadAllText(extracted)==modified && File.ReadAllText(Script+".cs")==business &&
                    File.ReadAllText(generated)==text,"G04 G06 idempotence");
                var changed=transformed.Replace("name=\"part_Two\"","name=\"part_Two\" style=\"width: 60%;\"");
                File.WriteAllText(FileName,changed);
                Gen();
                Check(File.ReadAllText(generated)==text,"G02 G07 styles");
                File.WriteAllText(FileName,transformed.Replace(End,"<ui:Button name=\"btn_More\"/>"+End));
                Gen();
                Check(File.ReadAllText(Script+".cs").Contains("ClickMore()"),"G04 append");
                File.WriteAllText(FileName,transformed);
                Gen();
                Check(File.ReadAllText(Script+".cs").Contains("ClickMore()") && !File.ReadAllText(generated).Contains("ClickMore()"),"G04 stale callback retained");
                Put(a.Replace("ui:Button","ui:Label"));
                Bad(Gen,"btn_A");
                Put(a+"<ui:VisualElement name=\"X\">"+child+"</ui:VisualElement>");
                Bad(Gen,"X/m_txtName");
                Put(a+part1+part2.Replace("m_txtName","m_txtOther"));
                Bad(Gen,"SharedTestWidget");
                Put(a+part2+part1);
                Gen();
                Check(File.ReadAllText(generated).Contains("m_part_Two"),"G05 G07 shared roots reordered");
                bind.nodes.Add(new NodeRule{node="part_One",widgetType="DeletedWidget"});
                Bad(Gen,"DeletedWidget");
                bind.nodes.RemoveAt(bind.nodes.Count-1);
                bind.nodes.Add(new NodeRule{node="m_goGone"});
                Check(Inspect(false).Contains("m_goGone") && bind.nodes.Count==3,"G08 read-only detection");
                Inspect(false,true);
                Check(bind.nodes.Count==2,"G08 orphan node cleanup");
                var moved=FileName.Replace("Panel.uxml","Moved.uxml");
                Check(AssetDatabase.MoveAsset(FileName,moved)=="" && Binding(moved,false)==bind,"G08 GUID move");
                Bad(()=>Generate(new[]{moved},true),"TestOnlyMoved");
                var config=AssetDatabase.GetAssetPath(bind);
                AssetDatabase.DeleteAsset(moved);
                Inspect(false,true);
                Check(!File.Exists(config) && File.Exists(extracted) && File.Exists(Script+".cs"),"G08 orphan asset cleanup");
            }
            finally
            {
                EditorJsonUtility.FromJsonOverwrite(original,cfg);
                foreach (var path in new[]{Root+FolderName, Code+FolderName, ConfigRoot+"/"+FolderName})
                    if (Directory.Exists(path)) AssetDatabase.DeleteAsset(path);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            Validate();
            var file=Root+"TestUI/TestUI.uxml";
            var src=File.ReadAllText(file);
            Block(file,src.Replace(End,"<ui:Label name=\"m_textLate\"/>"+End),"过期");
            Block(file,src.Replace(End,"<ui:Label name=\"m_goTest\"/>"+End),"重名");
            Block(file,src.Replace(End,"<ui:Template name=\"Missing\" src=\"Missing.uxml\"/>"+End),"模板缺失");
            Block(Code+"TestUI/TestUI.cs",null,"找不到业务脚本");
            Block(Code+"TestUI/TestUI.Generated.cs",null,"过期");
            var conflict=Root+"TestUI/TestUI.uss";
            if (File.Exists(conflict)) throw new Exception("conflict fixture occupied");
            try
            {
                File.WriteAllText(conflict,".test { width: 100%; }");
                AssetDatabase.ImportAsset(conflict,ImportAssetOptions.ForceSynchronousImport);
                var result=ToolkitBuildTests.Build();
                Check(!result.Success && result.FailedTask=="BeforeBuild" && result.ErrorInfo.Contains("TestUI"),"G09 address collision "+result.ErrorInfo);
            }
            finally { AssetDatabase.DeleteAsset(conflict); }
            Validate();
            Debug.Log("PASS GENERATOR ALL");
        }
    }
}
