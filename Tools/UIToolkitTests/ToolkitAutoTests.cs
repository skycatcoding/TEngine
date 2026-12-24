using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TEngine.Editor.UI
{
    public static class ToolkitAutoTests
    {
        const string View = "Assets/AssetRaw/UI/TestUI/TestUI.uxml";
        const string Code = "Assets/GameScripts/HotFix/GameLogic/UI/TestUI/TestUI.Generated.cs";
        public static void Run()
        {
            ToolkitBuildTests.Guard();
            var cfg = ScriptGenerator.Settings;
            byte[] source = File.ReadAllBytes(View), generated = File.ReadAllBytes(Code);
            bool old = cfg.autoGenerate;
            int state = 0;
            double waitUntil = 0;
            string changed = File.ReadAllText(View).Replace("m_goTest", "m_goTrigger");
            DateTime stamp = DateTime.MinValue;
            EditorApplication.LockReloadAssemblies();
            void Import(string xml)
            {
                File.WriteAllText(View, xml);
                AssetDatabase.ImportAsset(View, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                waitUntil = EditorApplication.timeSinceStartup + 1.0;
            }
            void End(int status)
            {
                EditorApplication.update -= Tick;
                cfg.autoGenerate = old;
                EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets();
                File.WriteAllBytes(View, source);
                File.WriteAllBytes(Code, generated);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                EditorApplication.UnlockReloadAssemblies();
                EditorApplication.delayCall += () => EditorApplication.Exit(status);
            }
            void Tick()
            {
                try
                {
                    if (EditorApplication.timeSinceStartup < waitUntil) return;
                    if (state == 0)
                    {
                        if (File.ReadAllText(Code).Contains("m_goTrigger")) throw new Exception("manual mode wrote code");
                        Debug.Log("PASS G02 manual import");
                        state = 1;
                        cfg.autoGenerate = true;
                        EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets();
                        Import(changed.Replace("test-ui","test-ui changed"));
                    }
                    else if (state == 1)
                    {
                        if (!File.ReadAllText(Code).Contains("m_goTrigger")) throw new Exception("auto import missed change");
                        Debug.Log("PASS G02 automatic import");
                        state = 2;
                        stamp = File.GetLastWriteTimeUtc(Code);
                        Import(changed.Replace("test-ui","restyled"));
                    }
                    else
                    {
                        if (stamp != File.GetLastWriteTimeUtc(Code)) throw new Exception("wrote code on style change");
                        Debug.Log("PASS G02 no write for style");
                        End(0);
                    }
                }
                catch (Exception e) { Debug.LogError("FAIL "+e); End(1); }
            }
            cfg.autoGenerate = false;
            EditorApplication.update += Tick;
            Import(changed);
        }
    }
}
