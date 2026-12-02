using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CenterDollHeadPivots
{
    private const string Request = "Temp/CenterDollHeadPivots.request";
    private const string Report = "Temp/CenterDollHeadPivots.result";
    private const string ScenePath = "Assets/Scenes/LogicScene main.unity";

    static CenterDollHeadPivots() { EditorApplication.update += ProcessRequest; }

    private static void ProcessRequest()
    {
        if (!File.Exists(Request) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        File.Delete(Request);
        try { Repair(); }
        catch (Exception e) { File.WriteAllText(Report, e.ToString()); Debug.LogException(e); }
    }

    [MenuItem("Tools/Christmas/Center Doll Head Pivots")]
    public static void Repair()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        var messages = new System.Collections.Generic.List<string>();
        foreach (string name in new[] { "Creepy_Doll_Head", "Creepy_Doll_Head 2" })
        {
            var head = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .Single(t => t.name == name);
            var renderers = head.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException(name + " has no renderer.");
            Bounds before = renderers[0].bounds;
            foreach (var renderer in renderers) before.Encapsulate(renderer.bounds);
            if (head.Find("Head Mesh") != null && Vector3.Distance(head.position, before.center) < .001f)
            { messages.Add(name + ": already centered."); continue; }

            var parent = head.parent;
            int sibling = head.GetSiblingIndex();
            var pivot = new GameObject(name).transform;
            Undo.RegisterCreatedObjectUndo(pivot.gameObject, "Center doll head pivot");
            SceneManager.MoveGameObjectToScene(pivot.gameObject, scene);
            pivot.SetParent(parent, true);
            pivot.SetPositionAndRotation(before.center, head.rotation);
            pivot.SetSiblingIndex(sibling);
            var oldLook = head.GetComponent<DollHeadLookAtPlayer>();
            var look = Undo.AddComponent<DollHeadLookAtPlayer>(pivot.gameObject);
            if (oldLook != null)
            {
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(oldLook), look);
                Undo.DestroyObjectImmediate(oldLook);
            }
            Undo.RecordObject(head.gameObject, "Rename doll mesh");
            head.name = "Head Mesh";
            Undo.SetTransformParent(head, pivot, "Keep doll mesh in place");
            Bounds after = renderers[0].bounds;
            foreach (var renderer in renderers) after.Encapsulate(renderer.bounds);
            float shift = Vector3.Distance(before.center, after.center);
            if (shift > .001f || Vector3.Distance(before.size, after.size) > .001f)
                throw new InvalidOperationException(name + " geometry changed during pivot repair.");
            messages.Add(name + ": pivot centered; visible position shift = " + shift + " metres.");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save doll pivot repairs.");
        Tools.pivotMode = PivotMode.Pivot;
        Selection.activeGameObject = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Single(t => t.name == "Creepy_Doll_Head").gameObject;
        SceneView.RepaintAll();
        File.WriteAllText(Report, string.Join("\n", messages));
        if (opened) EditorSceneManager.CloseScene(scene, true);
    }
}
