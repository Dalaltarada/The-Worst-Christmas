using UnityEngine;

// Imported models can have an empty collider on the root while their visible
// mesh lives on a child. Repair only those empty, solid decoration colliders.
public sealed class MazeDecorCollisions : MonoBehaviour
{
    [SerializeField, HideInInspector] private bool preparedInEditor;

    private void Awake()
    {
        if (!preparedInEditor) PrepareColliders();
    }

    // Also retained as a fallback for other scenes that have not been prepared.
    public int PrepareColliders()
    {
        int repaired = 0;
        foreach (var collider in GetComponentsInChildren<MeshCollider>(true))
        {
            if (collider.sharedMesh != null || collider.isTrigger || !collider.enabled) continue;
            foreach (var filter in collider.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var target = filter.GetComponent<MeshCollider>();
                if (target == null) target = filter.gameObject.AddComponent<MeshCollider>();
                if (target.sharedMesh != null || target.isTrigger || !target.enabled) continue;
                if (target.attachedRigidbody != null && !target.attachedRigidbody.isKinematic)
                    target.convex = true;
                target.sharedMesh = filter.sharedMesh;
                repaired++;
            }
        }
        return repaired;
    }

#if UNITY_EDITOR
    public void MarkPreparedInEditor() => preparedInEditor = true;
#endif
}
