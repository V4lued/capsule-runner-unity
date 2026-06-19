using UnityEngine;

public class GateSideTrigger : MonoBehaviour
{
    [SerializeField] private GateTrigger gateTrigger;
    [SerializeField] private bool isLeftSide;

    private void Reset()
    {
        gateTrigger = GetComponentInParent<GateTrigger>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (gateTrigger == null)
        {
            Debug.LogError($"[GateSideTrigger] gateTrigger not assigned on {gameObject.name}", this);
            return;
        }

        PlayerValue playerValue = other.GetComponentInParent<PlayerValue>();

        if (playerValue == null)
        {
            CrowdUnit crowdUnit = other.GetComponentInParent<CrowdUnit>();
            if (crowdUnit != null)
            {
                playerValue = crowdUnit.OwnerPlayerValue;
            }
        }

        if (playerValue == null && other.attachedRigidbody != null)
        {
            playerValue = other.attachedRigidbody.GetComponent<PlayerValue>();
        }

        if (playerValue == null)
        {
            playerValue = FindAnyObjectByType<PlayerValue>();
        }

        if (playerValue == null)
        {
            return;
        }

        // Pick the gate side from where the player steered their crowd (the root), not from
        // whichever stray edge capsule happened to enter a collider first. This makes the
        // applied operation match the side the player actually aimed for.
        Vector3 sideReference = playerValue.transform.position;
        gateTrigger.TriggerGate(playerValue, isLeftSide, sideReference);
    }
}
