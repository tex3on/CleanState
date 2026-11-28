using System.IO;
using System.Linq;
using GS.Core;
using GS.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GS.EditorTools
{
    /// <summary>Menu "Clean State" in the Unity menu bar.</summary>
    public static class GameMenu
    {
        static string DataRoot { get { return Path.Combine(Application.streamingAssetsPath, "Data"); } }

        [MenuItem("Clean State/Create Main Scene")]
        static void CreateMainScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("GameRoot").AddComponent<GameRoot>();
            Directory.CreateDirectory("Assets/_Project/Scenes");
            const string path = "Assets/_Project/Scenes/Main.unity";
            EditorSceneManager.SaveScene(scene, path);
            var list = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("Main scene created: " + path + " (added to Build Settings). Press Play.");
        }

        [MenuItem("Clean State/Validate Data")]
        static void Validate()
        {
            var db = DataLoader.LoadDatabase(DataRoot);
            foreach (var id in new[] { "zemlya", "placeholder" })
            {
                MapData map;
                var sc = DataLoader.LoadScenario(DataRoot, id, out map);
                var errors = DataValidator.Validate(db, sc);
                if (errors.Count == 0) Debug.Log("[Data] " + id + ": OK");
                foreach (var e in errors) Debug.LogError("[Data] " + id + ": " + e);
            }
        }

        [MenuItem("Clean State/Simulate 1 Year (headless)")]
        static void SimulateYear()
        {
            var db = DataLoader.LoadDatabase(DataRoot);
            MapData map;
            var sc = DataLoader.LoadScenario(DataRoot, "zemlya", out map);
            var state = ScenarioBuilder.Build(db, sc, map);
            var sim = ScenarioBuilder.StartGame(db, state, sc);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int wars = 0;
            for (int i = 0; i < 365; i++) { sim.Tick(); foreach (var e in sim.Events) if (e.Type == SimEventType.WarDeclared) wars++; }
            Debug.Log("[Sim] 365 days in " + sw.ElapsedMilliseconds + " ms, units " + state.Units.Count + ", wars declared " + wars + ", checksum " + SaveSystem.Checksum(state));
        }

        [MenuItem("Clean State/Open Data Folder")]
        static void OpenData() { EditorUtility.RevealInFinder(Path.Combine(DataRoot, "defs", "rules.json")); }

        [MenuItem("Clean State/Open Saves Folder")]
        static void OpenSaves()
        {
            string dir = Path.Combine(Application.persistentDataPath, "saves");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }
}
