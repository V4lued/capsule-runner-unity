using TMPro;
using UnityEngine;

public class DistanceTracker : MonoBehaviour
{
    [SerializeField] private Transform playerTransform;
    [SerializeField] private TMP_Text distanceText;
    [SerializeField] private string suffix = "m";

    private float _startZ;
    private bool _tracking;

    public int CurrentDistance => _tracking && playerTransform != null
        ? Mathf.FloorToInt(Mathf.Max(0f, playerTransform.position.z - _startZ))
        : 0;

    private void Start()
    {
        if (playerTransform == null)
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) playerTransform = pm.transform;
        }

        if (distanceText != null)
            distanceText.enabled = false;
    }

    public void StartTracking()
    {
        if (playerTransform == null) return;
        _startZ = playerTransform.position.z;
        _tracking = true;

        if (distanceText != null)
            distanceText.enabled = true;

        UpdateText(0);
    }

    private void Update()
    {
        if (!_tracking || playerTransform == null) return;
        float distance = Mathf.Max(0f, playerTransform.position.z - _startZ);
        UpdateText(Mathf.FloorToInt(distance));
    }

    private void UpdateText(int distance)
    {
        if (distanceText != null)
            distanceText.text = $"{distance}{suffix}";
    }
}
