using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// 팀에 나눠 줄 빌드를 만든다(메뉴 BlurryMemory/빌드, 또는 명령줄 -executeMethod BlurryMemory.EditorTools.DuskBuild.Mac).
    /// 맥 빌드는 "Mac Build Support (Mono)" 모듈이 깔려 있어야 한다. 윈도우에서는 맥 앱에 서명을 못 하는데,
    /// 애플 실리콘용(arm64) 코드는 서명이 없으면 아예 열리지 않아서 인텔(x64)로 만든다: 서명 없이도 Rosetta 로 M1~ 맥에서 돌고 인텔 맥에서도 돈다.
    /// </summary>
    public static class DuskBuild
    {
        const string Scene = "Assets/Scenes/BukchonDuskAlley.unity";

        [MenuItem("BlurryMemory/빌드/Windows")]
        public static void Windows() => Run(BuildTarget.StandaloneWindows64, "Builds/team-windows/BlurryMemory.exe");

        [MenuItem("BlurryMemory/빌드/Mac (인텔 · Rosetta)")]
        public static void Mac()
        {
            // 마이크 안내 문구가 비어 있으면 맥에서는 마이크를 켜는 순간 앱이 꺼진다
            if (string.IsNullOrEmpty(PlayerSettings.iOS.microphoneUsageDescription))
                PlayerSettings.iOS.microphoneUsageDescription = "회의에서 T 키를 누르고 말할 때 마이크를 씁니다.";
            System.Type osx = null;
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                osx = a.GetType("UnityEditor.OSXStandalone.UserBuildSettings");
                if (osx != null) break;
            }
            if (osx == null) { Fail("Mac Build Support (Mono) 모듈이 깔려 있지 않습니다. Unity Hub > 설치 > 모듈 추가."); return; }
            var arch = osx.GetProperty("architecture", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            arch.SetValue(null, System.Enum.Parse(arch.PropertyType, "x64"));
            Run(BuildTarget.StandaloneOSX, "Builds/team-mac/BlurryMemory.app");
        }

        static void Run(BuildTarget target, string path)
        {
            if (!Application.isBatchMode) EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, locationPathName = path, target = target, options = BuildOptions.None });
            string line = "[DuskBuild] " + target + " " + report.summary.result + " 오류 " + report.summary.totalErrors + " · " + (report.summary.totalSize / 1048576) + "MB → " + path;
            if (report.summary.result == BuildResult.Succeeded) Debug.Log(line); else Fail(line);
        }

        static void Fail(string text)
        {
            Debug.LogError(text);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
