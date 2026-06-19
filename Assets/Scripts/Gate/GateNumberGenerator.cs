using UnityEngine;

public enum GateOperationType { Add, Subtract, DivideBy2, DivideBy3 }

public struct GateOperation
{
    public GateOperationType type;
    public int amount;
    public bool isVisuallyPositive;

    public string GetDisplayText()
    {
        return type switch
        {
            GateOperationType.Add => $"+{amount}",
            GateOperationType.Subtract => $"-{amount}",
            GateOperationType.DivideBy2 => "÷2",
            GateOperationType.DivideBy3 => "÷3",
            _ => "?"
        };
    }

    public int Apply(int currentValue)
    {
        return type switch
        {
            GateOperationType.Add => currentValue + amount,
            GateOperationType.Subtract => currentValue - amount,
            GateOperationType.DivideBy2 => currentValue / 2,
            GateOperationType.DivideBy3 => currentValue / 3,
            _ => currentValue
        };
    }
}

public class GateNumberGenerator : MonoBehaviour
{
    [Header("Number Range")]
    [SerializeField] private int minAmount = 2;
    [SerializeField] private int maxAmount = 25;

    [Header("Rarity")]
    [Tooltip("Chance to roll above the common number range")]
    [SerializeField] [Range(0f, 1f)] private float uncommonChance = 0.3f;
    [Tooltip("Chance to roll above the uncommon number range")]
    [SerializeField] [Range(0f, 1f)] private float rareChance = 0.12f;
    [Tooltip("Chance to roll in the highest number range")]
    [SerializeField] [Range(0f, 1f)] private float epicChance = 0.04f;
    [SerializeField] [Range(0.1f, 0.9f)] private float commonRangeEnd = 0.25f;
    [SerializeField] [Range(0.2f, 0.95f)] private float uncommonRangeEnd = 0.5f;
    [SerializeField] [Range(0.3f, 0.99f)] private float rareRangeEnd = 0.75f;

    [Header("Risk And Reward")]
    [Tooltip("Subtract amount as a fraction of its paired Add amount")]
    [SerializeField] private Vector2 subtractToAddRatio = new Vector2(0.65f, 0.9f);
    [SerializeField] [Range(0f, 1f)] private float divisionGateChance = 0.2f;

    public int GenerateAmount()
    {
        float rarityPosition = RollRarityPosition();
        return Mathf.RoundToInt(Mathf.Lerp(minAmount, maxAmount, rarityPosition));
    }

    public GateOperation GenerateOperation(bool isPositiveSide, bool isVisuallyPositive)
    {
        return new GateOperation
        {
            type = isPositiveSide ? GateOperationType.Add : GateOperationType.Subtract,
            amount = GenerateAmount(),
            isVisuallyPositive = isVisuallyPositive
        };
    }

    public void GeneratePairedOperations(
        bool positiveIsVisuallyPositive,
        out GateOperation positiveOperation,
        out GateOperation negativeOperation)
    {
        int addAmount = GenerateAmount();
        float ratio = Random.Range(subtractToAddRatio.x, subtractToAddRatio.y);
        int subtractAmount = Mathf.Clamp(
            Mathf.RoundToInt(addAmount * ratio),
            minAmount,
            maxAmount);

        positiveOperation = new GateOperation
        {
            type = GateOperationType.Add,
            amount = addAmount,
            isVisuallyPositive = positiveIsVisuallyPositive
        };

        negativeOperation = new GateOperation
        {
            type = GateOperationType.Subtract,
            amount = subtractAmount,
            isVisuallyPositive = !positiveIsVisuallyPositive
        };
    }

    private float RollRarityPosition()
    {
        float roll = Random.value;

        if (roll < epicChance)
            return Random.Range(rareRangeEnd, 1f);
        if (roll < epicChance + rareChance)
            return Random.Range(uncommonRangeEnd, rareRangeEnd);
        if (roll < epicChance + rareChance + uncommonChance)
            return Random.Range(commonRangeEnd, uncommonRangeEnd);

        return Random.Range(0f, commonRangeEnd);
    }

    public GateOperation GenerateDivisionOperation(bool isDivideByTwo, bool isVisuallyPositive)
    {
        return new GateOperation
        {
            type = isDivideByTwo ? GateOperationType.DivideBy2 : GateOperationType.DivideBy3,
            amount = 0,
            isVisuallyPositive = isVisuallyPositive
        };
    }

    public bool ShouldSpawnDivisionGate(bool allowDivision)
    {
        if (!allowDivision)
            return false;

        return Random.value < divisionGateChance;
    }

    private void OnValidate()
    {
        if (minAmount < 1) minAmount = 1;
        if (maxAmount < minAmount) maxAmount = minAmount;
        commonRangeEnd = Mathf.Clamp(commonRangeEnd, 0.1f, 0.9f);
        uncommonRangeEnd = Mathf.Clamp(uncommonRangeEnd, commonRangeEnd, 0.95f);
        rareRangeEnd = Mathf.Clamp(rareRangeEnd, uncommonRangeEnd, 0.99f);
        subtractToAddRatio.x = Mathf.Clamp(subtractToAddRatio.x, 0.1f, 1f);
        subtractToAddRatio.y = Mathf.Clamp(subtractToAddRatio.y, subtractToAddRatio.x, 1f);
    }
}
