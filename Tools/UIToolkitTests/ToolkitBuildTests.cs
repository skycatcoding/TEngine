using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace TEngine.Editor.UI
{
    public static class ToolkitBuildTests
    {
        internal static void Guard()
        {
            if (!Application.isBatchMode || !File.Exists("UITestSandbox.flag"))
                throw new InvalidOperationException("Use a disposable project copy.");
        }
        public static void Prepare()
        {
            Guard();
            var installer = new HybridCLR.Editor.Installer.InstallerController();
            if (!installer.HasInstalledHybridCLR()) installer.InstallDefaultHybridCLR();
            if (!installer.HasInstalledHybridCLR()) throw new Exception("HybridCLR not installed");
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            AssetDatabase.SaveAssets();
            Debug.Log("PASS HybridCLR installed");
            HybridCLR.Editor.Commands.PrebuildCommand.GenerateAll();
            Debug.Log("PASS HybridCLR prebuild");
        }
        internal static YooAsset.Editor.BuildResult Build()
        {
            var args = new BuiltinBuildParameters
            {
                BuildOutputRoot = Path.GetFullPath("../Bundles").Replace('\\','/'),
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                PackageName = "DefaultPackage",
                PackageVersion = DateTime.Now.ToString("yyyyMMddHHmmss"),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                VerifyBuildingResult = true,
                EnableSharePackRule = true,
                BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll
            };
            return new BuiltinBuildPipeline().Run(args, true);
        }
        public static void Bundles()
        {
            Guard();
            ScriptGenerator.ValidateAll();
#if ENABLE_HYBRIDCLR
            BuildDLLCommand.BuildAndCopyDlls();
            HybridCLR.Editor.Commands.LinkGeneratorCommand.GenerateLinkXml(EditorUserBuildSettings.activeBuildTarget);
            AssetDatabase.Refresh();
#endif
            var result = Build();
            if (!result.Success) throw new Exception(result.FailedTask+" "+result.ErrorInfo);
            Debug.Log("PASS R06 bundles " + result.OutputPackageDirectory);
        }
        public static void PackageAndPlayer() { Bundles(); Player(); }
        public static void Player()
        {
            Guard();
            var report = UnityEditor.BuildPipeline.BuildPlayer(new[]{"Assets/Scenes/main.unity"},
                Path.GetFullPath("../Player/TEngine.exe"), BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("Player build failed");
            Debug.Log("PASS Windows player");
        }
    }
}
