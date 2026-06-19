using UnityEngine;

public class SpikePlatform : MonoBehaviour
{
    [SerializeField] private CrowdController _crowdController;

    private void Start()
    {
        if (_crowdController == null)
            _crowdController = FindAnyObjectByType<CrowdController>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_crowdController == null) return;

        CrowdUnit unit = other.GetComponentInParent<CrowdUnit>();
        if (unit == null || unit.OwnerPlayerValue == null) return;

        _crowdController.RemoveClonesClosestTo(1, other.transform.position);
    }
}
