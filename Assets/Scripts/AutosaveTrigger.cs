using System.Collections.Generic;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

[DisallowMultipleComponent]
public sealed class AutosaveTrigger : MonoBehaviour
{
    private readonly HashSet<Collider> occupants = new HashSet<Collider>();
    private bool suppress;
    private float nextSave;
    private void Awake() { foreach (var box in GetComponents<BoxCollider>()) box.isTrigger = true; }
    private void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<FirstPersonController>();
        if (player == null) return;
        bool first = occupants.Count == 0;
        occupants.Add(other);
        if (!first || suppress || GameSave.IsRestoring || Time.unscaledTime < nextSave) return;
        if (GameSave.SaveCheckpoint()) nextSave = Time.unscaledTime + 3f;
    }
    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<FirstPersonController>() == null) return;
        occupants.Remove(other);
        if (occupants.Count == 0) suppress = false;
    }
    public void SuppressUntilPlayerExits(FirstPersonController player)
    {
        occupants.Clear();
        var body = player.GetComponent<CharacterController>();
        suppress = false;
        foreach (var box in GetComponents<BoxCollider>())
            if (box.enabled && box.gameObject.activeInHierarchy && box.bounds.Intersects(body.bounds)) suppress = true;
        if (suppress) occupants.Add(body);
    }
    private void OnDisable() { occupants.Clear(); suppress = false; }
}
