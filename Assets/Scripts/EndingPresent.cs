using UnityEngine;

public sealed class EndingPresent : MonoBehaviour, IInteractable
{
    public EndingSequence sequence;
    public void Interact() { if (enabled && sequence != null) sequence.PickUpPresent(); }
}
