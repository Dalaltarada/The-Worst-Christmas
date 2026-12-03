
using UnityEngine;

[CheckpointState("collected")]
public class GhostMushroomCollectible : MonoBehaviour, IInteractable, ICheckpointParticipant
{
    [Header("Collectible Settings")]
    public AudioClip collectSFX;

    [Range(0f, 1f)]
    public float volume = 1f;

    private bool collected = false;
    public bool IsCollected => collected;

    public void Interact()
    {
        if (collected)
            return;

        collected = true;
        CollectionCounterUI.ShowMushrooms();

        // Play collection sound.
        if (collectSFX != null)
        {
            AudioSource.PlayClipAtPoint(
                collectSFX,
                transform.position,
                volume
            );
        }

        // Hide the mushroom.
        gameObject.SetActive(false);
    }

    public bool CanSaveCheckpoint => true;
    public void OnCheckpointRestored() { if (collected) gameObject.SetActive(false); }
}
