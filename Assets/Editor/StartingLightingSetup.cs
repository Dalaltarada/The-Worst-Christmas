#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class StartingLightingSetup
{
    static StartingLightingSetup() { EditorApplication.update += CheckRequest; }
    private static void CheckRequest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            !File.Exists("Temp/StartingLighting.request")) return;
        File.Delete("Temp/StartingLighting.request");
        try { Apply(); }
        catch (Exception e) { File.WriteAllText("Temp/StartingLighting.txt", e.ToString()); Debug.LogException(e); }
    }

    [MenuItem("Tools/Lighting/Apply Dark Starting Lighting")]
    public static void Apply()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != GameSave.FirstScene) throw new InvalidOperationException("Open LogicScene main first.");
        var roots = scene.GetRootGameObjects();
        var santa = roots.SelectMany(r => r.GetComponentsInChildren<SantaArrival>(true)).Single();
        var settings = new SerializedObject(santa);
        var applied = settings.FindProperty("startsWithDarkLighting");
        if (applied.boolValue) { File.WriteAllText("Temp/StartingLighting.txt", "Dark baseline already applied."); return; }
        float brightness = settings.FindProperty("nightBrightness").floatValue;
        float lightBrightness = settings.FindProperty("remainingLightBrightness").floatValue;
        var maze = (GameObject)settings.FindProperty("pillowFortMaze").objectReferenceValue;
        var fireplace = (AudioSource)settings.FindProperty("fireplaceAudio").objectReferenceValue;

        // Use explicit ambient colors instead of the old ENVScene sky bake. This
        // gives the editor and the first rendered frame the same dark starting look.
        Color sky = RenderSettings.ambientSkyColor;
        Color equator = RenderSettings.ambientEquatorColor;
        Color ground = RenderSettings.ambientGroundColor;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        // Match the former night stage, which multiplied the sky/ambient alias twice.
        RenderSettings.ambientSkyColor = new Color(sky.r * brightness * brightness, sky.g * brightness * brightness, sky.b * brightness * brightness, 1);
        RenderSettings.ambientEquatorColor = new Color(equator.r * brightness, equator.g * brightness, equator.b * brightness, 1);
        RenderSettings.ambientGroundColor = new Color(ground.r * brightness, ground.g * brightness, ground.b * brightness, 1);
        RenderSettings.ambientIntensity *= brightness;
        RenderSettings.reflectionIntensity *= brightness;
        int changedLights = 0;
        foreach (var light in roots.SelectMany(r => r.GetComponentsInChildren<Light>(true)))
        {
            if (light.type == LightType.Spot || light.GetComponent<PreserveMazeLight>() != null) continue;
            if (maze != null && light.transform.IsChildOf(maze.transform)) continue;
            if (fireplace != null && light.type == LightType.Point &&
                Vector3.ProjectOnPlane(light.transform.position - fireplace.transform.position, Vector3.up).magnitude < .45f) continue;
            light.intensity *= lightBrightness;
            EditorUtility.SetDirty(light);
            changedLights++;
        }
        applied.boolValue = true;
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        File.WriteAllText("Temp/StartingLighting.txt", "Applied dark baseline. Ambient=" + RenderSettings.ambientSkyColor +
            "; reflections=" + RenderSettings.reflectionIntensity + "; house lights changed=" + changedLights +
            "; maze multiplier=" + settings.FindProperty("fortDarknessMultiplier").floatValue + ". Spotlights unchanged.");
    }
}
#endif
