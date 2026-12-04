using System.Collections;
using Fungus;
using UnityEngine;

[CommandInfo("Narrative", "Open Eyes in Ending", "Opens the player's eyes before continuing the ending dialogue.")]
[AddComponentMenu("")]
public sealed class EndingOpenEyes : Command
{
    [SerializeField] private EndingSequence sequence;

    public override void OnEnter() { StartCoroutine(Open()); }
    private IEnumerator Open() { yield return sequence.OpenEyes(); Continue(); }
}
