using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TEngine.Editor.UI
{
    public class ScriptGeneratorSetting : ScriptableObject
    {
        public const string Config = "Assets/Editor/UIScriptGenerator/ScriptGeneratorSetting.asset";
        public static ScriptGeneratorSetting Instance => AssetDatabase.LoadAssetAtPath<ScriptGeneratorSetting>(Config);
        public bool autoGenerate;
        public string resourceRoot = "Assets/AssetRaw/UI";
        public string scriptRoot = "Assets/GameScripts/HotFix/GameLogic/UI";
        public string namespaceName = "GameLogic";
        public string generatedSuffix = ".Generated.cs";
        public bool useMPrefix;
        public List<ScriptGenerateRuler> rules = new();

        public ScriptGenerateRuler Match(string name) =>
            rules.Where(r => !string.IsNullOrEmpty(r.prefix) && name.StartsWith(r.prefix, System.StringComparison.Ordinal))
                 .OrderByDescending(r => r.prefix.Length).FirstOrDefault();
    }
}
