using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace TEngine.Editor.UI
{
    public static class ToolkitAssets
    {
        private const string Path = "Assets/Resources/UI/";
        private static T Get<T>(string file) where T : ScriptableObject
        {
            var value = AssetDatabase.LoadAssetAtPath<T>(Path + file);
            if (value) return value;
            value = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(value, Path + file);
            return value;
        }

        private static FontAsset FontFile(string name)
        {
            var file = Path + "Fonts/" + name;
            var result = AssetDatabase.LoadAssetAtPath<FontAsset>(file + ".asset");
            if (result) return result;
            var font = AssetDatabase.LoadAssetAtPath<Font>(file + ".ttf");
            if (!font) throw new FileNotFoundException(file);
            result = FontAsset.CreateFontAsset(font);
            result.name = name;
            AssetDatabase.CreateAsset(result, file + ".asset");
            AssetDatabase.AddObjectToAsset(result.atlasTexture, result);
            AssetDatabase.AddObjectToAsset(result.material, result);
            EditorUtility.SetDirty(result);
            return result;
        }

        [MenuItem("Tools/UI Toolkit/初始化内置资源")]
        public static void Initialize()
        {
            var fallback = FontFile("Fallback");
            var primary = FontFile("Default");
            var text = Get<PanelTextSettings>("Fonts/PanelTextSettings.asset");
            text.defaultFontAsset = primary;
            text.fallbackFontAssets = new System.Collections.Generic.List<FontAsset> { fallback };
            EditorUtility.SetDirty(text);
            var panel = Get<PanelSettings>("PanelSettings.asset");
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Path + "TEngineTheme.tss");
            panel.textSettings = text;
            Get<ToolkitSettings>("ToolkitSettings.asset").Configure(panel, 750, 1334);
            EditorUtility.SetDirty(panel);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Path + "Styles/Font_Style.uss", ImportAssetOptions.ForceUpdate);
        }
    }
}
