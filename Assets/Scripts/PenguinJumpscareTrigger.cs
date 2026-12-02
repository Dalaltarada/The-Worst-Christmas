using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityStandardAssets.Characters.FirstPerson;

[RequireComponent(typeof(BoxCollider))]
[CheckpointState("triggered")]
public sealed class PenguinJumpscareTrigger : MonoBehaviour, ICheckpointParticipant
{
    [SerializeField] private GameObject penguin;
    [SerializeField] private AnimationClip runAnimation;
    [Tooltip("The visible model root. Its rotation may differ from the toy's container.")]
    [SerializeField] private Transform facingReference;
    [Tooltip("The model's facing direction in the facing reference's local space (or the penguin root if unassigned).")]
    [SerializeField] private Vector3 localForward = Vector3.forward;
    [SerializeField] private AudioClip jumpscareSound;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField, Min(.1f)] private float runSpeed = 4f;
    [SerializeField, Min(.1f)] private float stopDistance = .65f;
    [SerializeField, Min(.1f)] private float maximumRunTime = 3f;
    [SerializeField, Min(0f)] private float arrivalHold = .15f;
    private bool triggered;
    private PlayableGraph graph;
    private Transform motionRoot;

    private void Awake() => GetComponent<BoxCollider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        if (triggered || penguin == null) return;
        var player = other.GetComponentInParent<FirstPersonController>();
        if (player == null) return;
        triggered = true;
        GetComponent<BoxCollider>().enabled = false;
        StartCoroutine(Rush(player.transform));
    }

    private IEnumerator Rush(Transform player)
    {
        penguin.SetActive(true);
        if (jumpscareSound != null)
        {
            // Keep sound on the trigger so hiding the toy won't cut it off.
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.PlayOneShot(jumpscareSound, volume);
        }
        var renderers = penguin.GetComponentsInChildren<Renderer>();
        Bounds bounds = new Bounds(penguin.transform.position, Vector3.zero);
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        }
        motionRoot = new GameObject("Penguin rush motion").transform;
        motionRoot.SetParent(penguin.transform.parent, true);
        motionRoot.position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        penguin.transform.SetParent(motionRoot, true);
        foreach (var collider in penguin.GetComponentsInChildren<Collider>()) collider.enabled = false;
        foreach (var body in penguin.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
        Transform facing = facingReference != null ? facingReference : penguin.transform;
        Vector3 initialForward = Vector3.ProjectOnPlane(facing.TransformDirection(localForward), Vector3.up).normalized;
        Quaternion initialHeading = initialForward.sqrMagnitude > .001f ? Quaternion.LookRotation(initialForward) : Quaternion.identity;

        if (runAnimation != null)
        {
            var animator = penguin.GetComponentInChildren<Animator>();
            if (animator == null) animator = penguin.AddComponent<Animator>();
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create("Penguin jumpscare animation");
            var output = AnimationPlayableOutput.Create(graph, "Run", animator);
            output.SetSourcePlayable(AnimationClipPlayable.Create(graph, runAnimation));
            graph.Play();
        }
        float floor = motionRoot.position.y;
        float elapsed = 0;
        while (player != null && elapsed < maximumRunTime)
        {
            Vector3 direction = Vector3.ProjectOnPlane(player.position - motionRoot.position, Vector3.up);
            if (direction.sqrMagnitude < .000001f) break;
            Quaternion heading = Quaternion.LookRotation(direction) * Quaternion.Inverse(initialHeading);
            motionRoot.rotation = heading;
            if (direction.magnitude <= stopDistance) break;
            float step = Mathf.Min(runSpeed * Time.deltaTime, direction.magnitude - stopDistance);
            motionRoot.position += direction.normalized * step;
            // Optional fallback for a toy without an assigned animation.
            float bob = runAnimation == null ? Mathf.Abs(Mathf.Sin(elapsed * 19f)) * .055f : 0;
            float lean = runAnimation == null ? Mathf.Sin(elapsed * 19f) * 10f : 0;
            motionRoot.position = new Vector3(motionRoot.position.x, floor + bob, motionRoot.position.z);
            motionRoot.rotation = heading * Quaternion.AngleAxis(lean, initialForward);
            if (graph.IsValid() && runAnimation.length > 0)
            {
                var clip = graph.GetRootPlayable(0);
                if (clip.GetTime() >= runAnimation.length) clip.SetTime(0);
            }
            elapsed += Time.deltaTime;
            yield return null;
        }
        yield return new WaitForSeconds(arrivalHold);
        penguin.SetActive(false);
        if (graph.IsValid()) graph.Destroy();
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (graph.IsValid()) graph.Destroy();
        if (triggered && penguin != null) penguin.SetActive(false);
    }

    public bool CanSaveCheckpoint => !triggered || penguin == null || !penguin.activeSelf;
    public void OnCheckpointRestored() { if (triggered && penguin != null) penguin.SetActive(false); }
}
