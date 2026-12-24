using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using System.Reflection;

namespace TEngine.Editor.UI
{
    public static class ToolkitAssetTests
    {
        static void CheckTree(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)
                    throw new Exception("Missing script in "+root.name+" / "+t.name);
        }
        public static void Run()
        {
            ToolkitBuildTests.Guard();
            ScriptGenerator.ValidateAll();
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/main.unity");
            foreach (var go in scene.GetRootGameObjects()) CheckTree(go);
            var prefabs=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p=>p.EndsWith(".prefab")).ToArray();
            foreach (var file in prefabs) CheckTree(AssetDatabase.LoadAssetAtPath<GameObject>(file));
            Debug.Log("PASS R05 scene and "+prefabs.Length+" prefabs");
            foreach (var file in Directory.GetFiles("Assets","*.uxml",SearchOption.AllDirectories))
            {
                var tree=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(file.Replace('\\','/'));
                var root=tree.Instantiate();
                if(root.childCount==0) throw new Exception("Empty UXML "+file);
                Debug.Log("PASS R01 instantiate "+file);
            }
            var panel=Resources.Load<PanelSettings>("UI/PanelSettings");
            if (panel.themeStyleSheet.name!="TEngineTheme") throw new Exception("Wrong theme");
            var paths=AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(panel),true);
            if (!paths.Any(p=>p.EndsWith("Fallback.ttf")) || !paths.Any(p=>p.EndsWith("Default.ttf")) ||
                !paths.Any(p=>p.EndsWith("Variables_Style.uss"))) throw new Exception("Missing panel dependency");
            Debug.Log("PASS R01 panel dependencies");
            var asm=Assembly.Load("UnityEditor.UIBuilderModule");
            var type=asm.GetType("Unity.UI.Builder.BuilderDocumentOpenUXML",true);
            const BindingFlags methods=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            string battle="Assets/AssetRaw/UI/BattleMainUI/BattleMainUI.uxml";
            string copy=Path.ChangeExtension(battle,"Roundtrip.uxml");
            if (File.Exists(copy)) throw new Exception("Test path occupied");
            try
            {
                var doc=Activator.CreateInstance(type,true);
                var canvas=new VisualElement();
                var container=new VisualElement();
                container.Add(canvas);
                var selector=asm.GetType("Unity.UI.Builder.BuilderConstants").GetField("StyleSelectorElementContainerName",
                    BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
                container.Add(new VisualElement { name=(string)selector.GetValue(null) });
                var view=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(battle);
                type.GetMethod("LoadDocument",methods).Invoke(doc,new object[]{view,canvas});
                canvas.styleSheets.Add(panel.themeStyleSheet);
                if (canvas.Q("m_itemRoleInfo")==null || !canvas.styleSheets.Contains(panel.themeStyleSheet))
                    throw new Exception("Builder document or theme missing");
                Debug.Log("PASS R01 Builder document + theme");
                var save=type.GetMethod("WriteUXMLToFile",methods,null,new[]{typeof(string)},null);
                save.Invoke(doc,new object[]{copy});
                AssetDatabase.ImportAsset(copy,ImportAssetOptions.ForceSynchronousImport);
                var root=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(copy).Instantiate();
                if (!root.Q<TemplateContainer>("m_itemRoleInfo").templateSource || !root.Q<TemplateContainer>("m_itemMonsterInfo").templateSource)
                    throw new Exception("UI Builder lost templates");
                Debug.Log("PASS R01 Builder round trip");
            }
            finally
            {
                if (File.Exists(copy)) AssetDatabase.DeleteAsset(copy);
            }
        }
    }
}
