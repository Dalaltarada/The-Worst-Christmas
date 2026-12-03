using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class SettingsBuildCheckEditorTemp
{
    static SettingsBuildCheckEditorTemp()
    {
        EditorApplication.update += () =>
        {
            string request = Application.dataPath + "/../Temp/SettingsBuildCheck.run";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(request)) return;
            File.Delete(request);
            Run();
        };
    }
    static void Run()
    {
        string report = Application.dataPath + "/../Temp/SettingsBuildCheck.txt";
        var original = SceneManager.GetActiveScene();
        Scene fixture = default;
        const string scenePath = "Assets/SettingsBuildCheckTemp.unity";
        try
        {
            var source = original.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SettingsPanel>(true)).First();
            fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var canvasObject = new GameObject("Settings check canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            var copy = UnityEngine.Object.Instantiate(source.gameObject, canvasObject.transform);
            copy.SetActive(false);
            var rect = copy.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(800, 560);
            var camera = new GameObject("Check Camera", typeof(Camera)); camera.GetComponent<Camera>().backgroundColor = Color.black;
            camera.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            var runner = new GameObject("Settings check", typeof(SettingsBuildCheckTemp)); runner.GetComponent<SettingsBuildCheckTemp>().settings = copy;
            EditorSceneManager.SaveScene(fixture, scenePath);
            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = "Temp/SettingsBuildCheck/SettingsCheck.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            File.WriteAllText(report, "Build: " + build.summary.result + "; errors=" + build.summary.totalErrors);
        }
        catch (Exception e) { File.WriteAllText(report, e.ToString()); }
        finally
        {
            if (fixture.IsValid()) EditorSceneManager.CloseScene(fixture, true);
            SceneManager.SetActiveScene(original);
            AssetDatabase.DeleteAsset(scenePath);
        }
    }
}
