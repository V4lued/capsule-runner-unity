using UnityEngine;
using System;

public class PlayerValue : MonoBehaviour
{
    [SerializeField] private int currentValue = 0;

    public int CurrentValue => currentValue;
    public int VisibleCrowdCount => Mathf.Max(0, currentValue + 1);
    public event Action<int> ValueChanged;
    public event Action<int> VisibleCrowdChanged;
    public event Action PlayerDefeated;

    private void Start()
    {
        NotifyValueChanged();
    }

    public void ApplyGateOperation(GateOperation op)
    {
        int visibleCrowdCount = VisibleCrowdCount;
        int nextVisibleCrowdCount = Mathf.Max(0, op.Apply(visibleCrowdCount));
        SetVisibleCrowdCount(nextVisibleCrowdCount);
    }

    public void ApplyGateValue(int gateValue)
    {
        SetVisibleCrowdCount(Mathf.Max(0, VisibleCrowdCount + gateValue));
    }

    public void SetVisibleCrowdCount(int visibleCrowdCount)
    {
        int normalizedVisibleCrowdCount = Mathf.Max(0, visibleCrowdCount);
        currentValue = normalizedVisibleCrowdCount - 1;
        NotifyValueChanged();
    }

    private void NotifyValueChanged()
    {
        ValueChanged?.Invoke(currentValue);
        VisibleCrowdChanged?.Invoke(VisibleCrowdCount);
        if (VisibleCrowdCount == 0)
            PlayerDefeated?.Invoke();
    }
}
