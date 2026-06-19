using TMPro;
using UnityEngine;

public class GateSideController : MonoBehaviour
{
    [System.Serializable]
    private class GateSide
    {
        public Transform root;
        public TMP_Text[] tmpLabels;
        public TextMesh[] textMeshLabels;
        public MeshRenderer panelRenderer;
    }

    [SerializeField] private GateNumberGenerator numberGenerator;
    [SerializeField] private Material gateGreen;
    [SerializeField] private Material gateRed;
    [SerializeField] private GateSide leftSide;
    [SerializeField] private GateSide rightSide;
    [SerializeField] private PlayerMovement player;
    [Header("Progressive Complexity")]
    [Tooltip("Speed at which gate colors can become misleading")]
    [SerializeField] private float colorMixSpeedThreshold = 12f;
    [Tooltip("Speed at which division gates (/2 vs /3) start appearing")]
    [SerializeField] private float divisionSpeedThreshold = 16f;

    public GateOperation LeftOperation { get; private set; }
    public GateOperation RightOperation { get; private set; }

    private bool generatedWithLiveBalance;
    private int generatedForCrowd = int.MinValue;

    public GateOperation GetOperationForSide(bool isLeftSide)
    {
        return isLeftSide ? LeftOperation : RightOperation;
    }

    public void PrepareForCurrentCrowd(bool force = false)
    {
        GameBalanceDirector director = GameBalanceDirector.Instance;
        if (director == null || !director.IsBalancingActive)
            return;

        if (numberGenerator == null)
            return;

        int currentCrowd = director.RefreshAndGetCurrentCrowd();
        if (!force && generatedWithLiveBalance && generatedForCrowd == currentCrowd)
            return;

        GenerateGateSides();
        generatedWithLiveBalance = true;
        generatedForCrowd = currentCrowd;
    }

    // Decide which side the player actually passed under, based on which panel
    // they are horizontally closest to. This keys off the same transforms that
    // display the text/color, so the applied operation always matches what the
    // player saw on the side they walked through.
    public bool TryGetChosenSide(Vector3 playerWorldPos, out bool isLeftSide)
    {
        isLeftSide = true;

        Transform leftRoot = leftSide != null ? leftSide.root : null;
        Transform rightRoot = rightSide != null ? rightSide.root : null;
        if (leftRoot == null || rightRoot == null)
            return false;

        Vector3 p = playerWorldPos; p.y = 0f;
        Vector3 leftPos = leftRoot.position; leftPos.y = 0f;
        Vector3 rightPos = rightRoot.position; rightPos.y = 0f;

        isLeftSide = (p - leftPos).sqrMagnitude <= (p - rightPos).sqrMagnitude;
        return true;
    }

    private void Awake()
    {
        if (numberGenerator == null)
            numberGenerator = GetComponent<GateNumberGenerator>();
        if (player == null)
            player = FindAnyObjectByType<PlayerMovement>();
        GenerateGateSides();
    }

    private void OnDisable()
    {
        generatedWithLiveBalance = false;
        generatedForCrowd = int.MinValue;
    }

    private void OnValidate()
    {
        colorMixSpeedThreshold = Mathf.Max(0f, colorMixSpeedThreshold);
        divisionSpeedThreshold = Mathf.Max(colorMixSpeedThreshold, divisionSpeedThreshold);
        RefreshSideVisuals();
    }

    [ContextMenu("Generate Gate Sides")]
    public void GenerateGateSides()
    {
        if (numberGenerator == null)
            return;

        float currentSpeed = player != null ? player.ForwardSpeed : 0f;
        bool allowColorMismatch = currentSpeed >= colorMixSpeedThreshold;
        bool allowDivision = currentSpeed >= divisionSpeedThreshold;

        if (numberGenerator.ShouldSpawnDivisionGate(allowDivision))
        {
            // One side divides, the other adds — never two division ops on the same gate
            bool divisionOnLeft = Random.value < 0.5f;
            bool isDivideByTwo = Random.value < 0.5f;

            // Without mixing: division=red (negative), Add=green (positive).
            // With mixing: randomly assign which gets green, ensuring one of each.
            bool divIsVisuallyPositive = allowColorMismatch && Random.value < 0.5f;
            GateOperation divOp = numberGenerator.GenerateDivisionOperation(isDivideByTwo, divIsVisuallyPositive);
            GateOperation addOp = numberGenerator.GenerateOperation(true, !divIsVisuallyPositive);

            LeftOperation = divisionOnLeft ? divOp : addOp;
            RightOperation = divisionOnLeft ? addOp : divOp;
        }
        else
        {
            // Always one green and one red — randomize which side gets which when mixing is allowed
            bool leftIsPositive = Random.value < 0.5f;
            bool leftIsVisuallyPositive = allowColorMismatch ? Random.value < 0.5f : leftIsPositive;

            numberGenerator.GeneratePairedOperations(
                leftIsPositive ? leftIsVisuallyPositive : !leftIsVisuallyPositive,
                out GateOperation positiveOperation,
                out GateOperation negativeOperation);

            LeftOperation = leftIsPositive ? positiveOperation : negativeOperation;
            RightOperation = leftIsPositive ? negativeOperation : positiveOperation;
        }

        RefreshSideVisuals();
    }

    private void ApplySide(GateSide side, GateOperation operation)
    {
        if (side == null)
            return;

        string gateText = operation.GetDisplayText();

        foreach (TMP_Text label in side.tmpLabels)
            if (label != null) label.text = gateText;

        foreach (TextMesh label in side.textMeshLabels)
            if (label != null) label.text = gateText;

        Material targetMaterial = operation.isVisuallyPositive ? gateGreen : gateRed;
        if (targetMaterial == null)
            return;

        if (side.panelRenderer != null)
        {
            Material[] materials = side.panelRenderer.sharedMaterials;
            if (materials.Length > 0)
            {
                materials[0] = targetMaterial;
                side.panelRenderer.sharedMaterials = materials;
            }
        }
    }

    private void RefreshSideVisuals()
    {
        ApplySide(leftSide, LeftOperation);
        ApplySide(rightSide, RightOperation);
    }

    private void Reset()
    {
        numberGenerator = GetComponent<GateNumberGenerator>();
        leftSide = CreateSide("Gate_L");
        rightSide = CreateSide("Gate_R");
    }

    private GateSide CreateSide(string childName)
    {
        Transform child = transform.Find(childName);
        if (child == null)
            return new GateSide();

        return new GateSide
        {
            root = child,
            tmpLabels = child.GetComponentsInChildren<TMP_Text>(true),
            textMeshLabels = child.GetComponentsInChildren<TextMesh>(true),
            panelRenderer = child.GetComponent<MeshRenderer>()
        };
    }
}
