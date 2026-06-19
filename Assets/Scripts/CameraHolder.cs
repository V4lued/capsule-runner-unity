using UnityEngine;

public class CameraHolder : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private CrowdController crowdController;
    [SerializeField] private float followSmoothTime = 0.18f;

    private float zOffset;
    private float zVelocity;
    private bool _isPaused;

    private void Start()
    {
        if (crowdController == null)
        {
            crowdController = FindAnyObjectByType<CrowdController>();
        }

        if (player != null)
        {
            zOffset = transform.position.z - player.position.z;
        }
    }

    public void Pause() => _isPaused = true;
    public void Resume() => _isPaused = false;

    private void LateUpdate()
    {
        if (player == null && crowdController == null)
            return;

        float deltaTime = _isPaused ? Time.unscaledDeltaTime : Time.deltaTime;

        float targetZ;
        if (_isPaused)
        {
            // Mirror the all-capsules-gone behaviour: target own position so SmoothDamp decelerates naturally.
            targetZ = transform.position.z - zOffset;
        }
        else
        {
            targetZ = player != null ? player.position.z : transform.position.z - zOffset;
            if (crowdController != null && crowdController.TryGetGroupCenter(out Vector3 groupCenter))
                targetZ = groupCenter.z;
        }

        Vector3 position = transform.position;
        position.z = Mathf.SmoothDamp(
            position.z,
            targetZ + zOffset,
            ref zVelocity,
            followSmoothTime,
            Mathf.Infinity,
            deltaTime
        );
        transform.position = position;
    }

    private void OnValidate()
    {
        if (followSmoothTime < 0.01f)
        {
            followSmoothTime = 0.01f;
        }
    }
}
