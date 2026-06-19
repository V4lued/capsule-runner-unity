using UnityEngine;

public class GateTrigger : MonoBehaviour
{
    [SerializeField] private GateSideController gateSideController;

    private bool hasTriggered;

    private void Reset()
    {
        gateSideController = GetComponentInParent<GateSideController>(true);
    }

    public void TriggerGate(PlayerValue playerValue, bool fallbackIsLeftSide, Vector3 triggerWorldPos)
    {
        if (hasTriggered || gateSideController == null || playerValue == null)
            return;

        bool isLeftSide = fallbackIsLeftSide;
        if (gateSideController.TryGetChosenSide(triggerWorldPos, out bool chosenSide))
            isLeftSide = chosenSide;

        GateOperation operation = gateSideController.GetOperationForSide(isLeftSide);
        playerValue.ApplyGateOperation(operation);
        hasTriggered = true;
    }
}
