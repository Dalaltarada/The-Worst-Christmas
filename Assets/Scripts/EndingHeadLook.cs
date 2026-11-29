using System.Linq;
using UnityEngine;

[DefaultExecutionOrder(100)]
public sealed class EndingHeadLook : MonoBehaviour
{
    public Transform target;
    private Transform head;
    private Quaternion animatedLocalRotation;
    private Vector2 angles;
    private bool applied;

    private void Start()
    {
        var animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman) head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null) head = GetComponentsInChildren<Transform>().FirstOrDefault(t =>
            t.name.ToLowerInvariant().EndsWith("head"));
    }

    private void Update()
    {
        if (applied && head != null) head.localRotation = animatedLocalRotation;
        applied = false;
    }

    private void LateUpdate()
    {
        if (head == null || target == null) return;
        Vector3 direction = transform.InverseTransformDirection(target.position - head.position);
        float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
        var desired = Mathf.Abs(yaw) > 110 ? Vector2.zero : new Vector2(Mathf.Clamp(pitch, -25, 25), Mathf.Clamp(yaw, -60, 60));
        angles = Vector2.Lerp(angles, desired, 1 - Mathf.Exp(-4 * Time.deltaTime));
        animatedLocalRotation = head.localRotation;
        head.rotation = Quaternion.AngleAxis(angles.y, transform.up) * Quaternion.AngleAxis(angles.x, transform.right) * head.rotation;
        applied = true;
    }
    private void OnDisable() { if (applied && head != null) head.localRotation = animatedLocalRotation; applied = false; }
}
