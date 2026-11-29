using UnityEngine;

public sealed class DollHeadLookAtPlayer : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField, Min(0f)] private float turnSpeed = 120f;
    [Tooltip("Correction around Z if the imported face points the opposite way.")]
    [SerializeField] private float zAngleOffset;

    private Vector3 fixedEuler;
    private float currentZ;
    private Quaternion fixedXY;

    private void Start()
    {
        fixedEuler = transform.localEulerAngles;
        currentZ = fixedEuler.z;
        fixedXY = Quaternion.Euler(fixedEuler.x, fixedEuler.y, 0f);
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            var camera = Camera.main;
            if (camera == null) return;
            player = camera.transform;
        }

        // Work in the Z rotation plane after the authored X/Y tilt.
        // The visible face points along -Y, not +Y (the back of the skull).
        // Rotating -Y about Z gives (sin(z), -cos(z)), hence atan2(x, -y).
        Vector3 direction = player.position - transform.position;
        if (transform.parent != null)
            direction = Quaternion.Inverse(transform.parent.rotation) * direction;
        direction = Quaternion.Inverse(fixedXY) * direction;
        if (direction.x * direction.x + direction.y * direction.y < .0001f) return;
        float targetZ = Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg + zAngleOffset;
        currentZ = Mathf.MoveTowardsAngle(currentZ, targetZ, turnSpeed * Time.deltaTime);
        transform.localRotation = Quaternion.Euler(fixedEuler.x, fixedEuler.y, currentZ);
    }
}
