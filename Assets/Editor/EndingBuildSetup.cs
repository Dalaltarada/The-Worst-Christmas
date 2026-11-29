using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

// Include the imported sitting clip in builds as well as editor play mode.
public sealed class EndingBuildSetup : IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var ending in root.GetComponentsInChildren<EndingSequence>(true))
                ending.ConfigureSittingAnimation();
    }
}
