using Fungus;
using UnityEngine;

[CheckpointState("played")]
public sealed class DeadParentsInteraction : MonoBehaviour, IInteractable, ICheckpointParticipant
{
    [Tooltip("Assign the dialogue block to play when this box is interacted with.")]
    [SerializeField] private Block dialogueBlock;
    [SerializeField] private bool playOnce = true;
    private bool played, speaking;

    public void Interact()
    {
        if (Time.timeScale <= 0 || speaking || (playOnce && played) ||
            SayDialog.IsConsumingPlayerInput || dialogueBlock == null || dialogueBlock.IsExecuting()) return;
        var flowchart = dialogueBlock.GetComponent<Flowchart>();
        if (flowchart == null) return;
        speaking = true;
        if (flowchart.ExecuteBlock(dialogueBlock, onComplete: () => speaking = false)) played = true;
        else speaking = false;
    }

    public bool CanSaveCheckpoint => !speaking;
    public void OnCheckpointRestored() { speaking = false; }
}
