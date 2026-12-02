using System.Collections;
using Fungus;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

[RequireComponent(typeof(BoxCollider))]
[CheckpointState("triggered")]
public sealed class StopTorchTrigger : MonoBehaviour, ICheckpointParticipant
{
    [SerializeField] private PickupItem torch;
    [SerializeField] private Flowchart dialogue;
    [SerializeField] private Block dialogueBlock;
    private bool triggered;
    private bool dialoguePending;
    public bool CanSaveCheckpoint => !dialoguePending;
    public void OnCheckpointRestored() { }

    private void Awake() => GetComponent<BoxCollider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        if (triggered || other.GetComponentInParent<FirstPersonController>() == null) return;
        triggered = true;
        dialoguePending = true;
        // Use the scene reference even if the player dropped the torch earlier.
        if (torch != null) torch.DisableTorch();
        else Debug.LogError("Stop torch: the torch reference is missing.", this);
        GetComponent<BoxCollider>().enabled = false;
        StartCoroutine(PlayDialogue());
    }

    private IEnumerator PlayDialogue()
    {
        if (dialogue == null || dialogueBlock == null)
        {
            Debug.LogError("Stop torch: the Fungus dialogue is missing.", this);
            dialoguePending = false;
            yield break;
        }
        // Don't overwrite a line already being displayed when the player enters.
        yield return new WaitUntil(() => !SayDialog.IsConsumingPlayerInput);
        if (!dialogue.ExecuteBlock(dialogueBlock))
            Debug.LogError("Stop torch: could not play the darkness dialogue.", this);
        dialoguePending = false;
    }
}
