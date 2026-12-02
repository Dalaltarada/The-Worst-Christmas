using UnityEngine;

// Serialized sources keep the editor bake reversible. Geometry and collider
// preparation happen in the editor, never when the maze is activated.
public sealed class MazeBakedGeometry : MonoBehaviour
{
    [HideInInspector] public MeshRenderer[] sources;
    [HideInInspector] public MeshRenderer[] instancedSources;
    [HideInInspector] public Material[] originalMaterials;
    [HideInInspector] public int[] originalFlags;
    private Camera view;
    private bool previousCulling;
    private void OnEnable()
    {
        view = Camera.main;
        if (view == null) return;
        previousCulling = view.useOcclusionCulling;
        view.useOcclusionCulling = true;
    }
    private void OnDisable()
    {
        if (view != null) view.useOcclusionCulling = previousCulling;
    }
}
