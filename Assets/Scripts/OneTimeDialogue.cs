using UnityEngine;
using Fungus;

public class OneTimeDialogue : MonoBehaviour
{
    public Flowchart flowchart;
    public string blockName;

    private bool hasPlayed = false;

    public void Interact()
    {
        if (hasPlayed) return;

        hasPlayed = true;
        flowchart.ExecuteBlock(blockName);
    }
}