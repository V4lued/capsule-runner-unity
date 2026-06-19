using UnityEngine;

public class EndlessRoadSegmentTrigger : MonoBehaviour
{
    [SerializeField] private Collider triggerCollider;

    private EndlessRoadSpawner roadSpawner;
    private GameObject segmentRoot;
    private bool hasTriggered;

    private void Awake()
    {
        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<Collider>();
        }
    }

    public void Initialize(EndlessRoadSpawner spawner, GameObject root)
    {
        roadSpawner = spawner;
        segmentRoot = root;
        hasTriggered = false;
    }

    private void Reset()
    {
        triggerCollider = GetComponent<Collider>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasTriggered || roadSpawner == null || segmentRoot == null)
        {
            return;
        }

        if (!IsPlayerCollider(other))
        {
            return;
        }

        hasTriggered = true;
        roadSpawner.HandleSegmentTrigger(segmentRoot);
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other.GetComponentInParent<PlayerMovement>() != null)
        {
            return true;
        }

        CrowdUnit crowdUnit = other.GetComponentInParent<CrowdUnit>();
        if (crowdUnit != null && crowdUnit.OwnerPlayerValue != null)
        {
            return true;
        }

        if (other.attachedRigidbody != null)
        {
            if (other.attachedRigidbody.GetComponent<PlayerMovement>() != null)
            {
                return true;
            }

            CrowdUnit rigidbodyCrowdUnit = other.attachedRigidbody.GetComponent<CrowdUnit>();
            if (rigidbodyCrowdUnit != null && rigidbodyCrowdUnit.OwnerPlayerValue != null)
            {
                return true;
            }
        }

        return false;
    }
}
