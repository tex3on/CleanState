using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GS.EditorTools
{
    /// <summary>
    /// Entry point for Tools/autotest/run.ps1:
    ///   Unity.exe -batchmode -projectPath . -executeMethod GS.EditorTools.AutoTest.Run -autotest scripts/smoke.json -autotest-out &lt;dir&gt; -logFile &lt;file&gt;
    /// Opens the Main scene (or an empty scene when Main does not exist yet), enters play mode and lets
    /// GS.Game.AutoTestRunner (activated by the same "-autotest" argument) play the script. The runner ends the process with exit code 0 / 1.
    /// Do NOT pass -quit: it would close the editor before play mode has run.
    /// </summary>
    public static class AutoTest
    {
        const string MainScene = "Assets/_Project/Scenes/Main.unity";

        public static void Run()
        {
            string script = Arg("-autotest");
            if (string.IsNullOrEmpty(script))
            {
                Debug.LogError("AutoTest.Run: the argument -autotest <script.json> is missing.");
                EditorApplication.Exit(2);
                return;
            }
            try
            {
                if (File.Exists(MainScene)) EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // GameRoot.AutoStart creates the game in an empty scene
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public const string PlayerExe = "Build/AutoTest/CleanState.exe";

        /// <summary>
        /// Builds the Windows player used by run.ps1 (the batch-mode editor does not render the Game view, so it cannot take screenshots).
        /// Unity.exe -batchmode -quit -projectPath . -executeMethod GS.EditorTools.AutoTest.BuildPlayer
        /// Uses Assets/_Project/Scenes/Main.unity when it exists, otherwise a throw-away scene with a GameRoot.
        /// </summary>
        public static void BuildPlayer()
        {
            const string temp = "Assets/_Project/Scenes/_AutoTestTemp.unity";
            bool madeTemp = false;
            int exit = 1;
            try
            {
                string scenePath = MainScene;
                if (!File.Exists(MainScene))
                {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    new GameObject("GameRoot").AddComponent<GS.Game.GameRoot>();
                    Directory.CreateDirectory(Path.GetDirectoryName(temp));
                    EditorSceneManager.SaveScene(scene, temp);
                    scenePath = temp; madeTemp = true;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(PlayerExe));
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scenePath },
                    locationPathName = PlayerExe,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                });
                Debug.Log("AutoTest.BuildPlayer: " + report.summary.result + ", " + report.summary.totalErrors + " error(s), " + report.summary.totalTime);
                exit = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception e) { Debug.LogException(e); }
            finally
            {
                if (madeTemp) { AssetDatabase.DeleteAsset(temp); }
            }
            EditorApplication.Exit(exit);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
