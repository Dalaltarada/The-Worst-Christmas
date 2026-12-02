using System.Collections;
using Fungus;

public sealed class EndingOpenEyes : Command
{
    public EndingSequence sequence;
    public override void OnEnter() { StartCoroutine(Open()); }
    private IEnumerator Open() { yield return sequence.OpenEyes(); Continue(); }
}
