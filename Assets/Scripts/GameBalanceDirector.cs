using UnityEngine;

public class GameBalanceDirector : MonoBehaviour
{
    private static GameBalanceDirector instance;

    public static GameBalanceDirector Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<GameBalanceDirector>();
                if (instance == null && Application.isPlaying)
                {
                    GameObject directorObject = new GameObject("GameBalanceDirector");
                    instance = directorObject.AddComponent<GameBalanceDirector>();
                }
            }

            return instance;
        }
    }

    [Header("References")]
    [SerializeField] private PlayerValue playerValue;
    [SerializeField] private CrowdController playerCrowd;
    [SerializeField] private Transform playerTransform;

    [Header("Progression Target")]
    [SerializeField] private int baseTargetCrowd = 7;
    [Tooltip("Target crowd growth per unit travelled. 0.025 adds one unit every 40 world units.")]
    [SerializeField] private float targetGrowthPerUnit = 0.025f;
    [SerializeField] private int minTargetCrowd = 5;
    [SerializeField] private int maxTargetCrowd = 70;
    [Tooltip("How quickly difficulty catches up after the crowd changes.")]
    [SerializeField] private float adaptationSpeed = 0.9f;

    [Header("Recovery Memory")]
    [Tooltip("How strongly losing capsules temporarily makes future content kinder.")]
    [SerializeField] private float lossRecoveryGain = 1f;
    [Tooltip("How quickly the temporary recovery help fades per second.")]
    [SerializeField] private float recoveryDecay = 0.02f;
    [SerializeField] private int criticalCrowdSize = 4;

    [Header("Enemy Scaling")]
    [SerializeField] private int minEnemyCount = 1;
    [SerializeField] private int maxEnemyCount = 50;
    [SerializeField] [Range(0f, 1.5f)] private float behindEnemyFactor = 0.2f;
    [SerializeField] [Range(0f, 1.5f)] private float balancedEnemyFactor = 0.32f;
    [SerializeField] [Range(0f, 1.5f)] private float aheadEnemyFactor = 0.45f;
    [SerializeField] [Range(0f, 0.5f)] private float enemyCountJitter = 0.08f;
    [SerializeField] private int minimumExpectedSurvivors = 3;

    [Header("Road Mix")]
    [SerializeField] [Range(0f, 1f)] private float behindGateChance = 0.9f;
    [SerializeField] [Range(0f, 1f)] private float balancedGateChance = 0.68f;
    [SerializeField] [Range(0f, 1f)] private float aheadGateChance = 0.45f;
    [SerializeField] private int maxConsecutiveGates = 3;
    [SerializeField] private int maxConsecutiveEnemies = 1;

    [Header("Runtime State")]
    [SerializeField] private bool balancingActive;
    [SerializeField] private int startingCrowdBaseline;
    [SerializeField] private int currentCrowd;
    [SerializeField] private int targetCrowd;
    [SerializeField] private float smoothedCrowdRatio = 1f;
    [SerializeField] [Range(0f, 1f)] private float recoveryPressure;

    private float startZ;
    private bool hasStartZ;
    private bool hasObservedCrowd;
    private bool hasSeenLiveCrowd;
    private bool _referencesResolved;
    private int previousCrowd;
    private int consecutiveGates;
    private int consecutiveEnemies;
    private int lastRefreshFrame = -1;

    public int CurrentCrowd => currentCrowd;
    public int TargetCrowd => targetCrowd;
    public float CrowdRatio => smoothedCrowdRatio;
    public float RecoveryPressure => recoveryPressure;
    public bool IsBalancingActive => balancingActive;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        AutoAssign();
    }

    private void Update()
    {
        AutoAssign();
        if (balancingActive)
            RefreshBalanceState(false);
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void AutoAssign()
    {
        if (_referencesResolved) return;
        if (playerValue == null)
            playerValue = FindAnyObjectByType<PlayerValue>();
        if (playerCrowd == null)
            playerCrowd = FindAnyObjectByType<CrowdController>();
        if (playerTransform == null && playerValue != null)
            playerTransform = playerValue.transform;
        if (playerValue != null && playerCrowd != null && playerTransform != null)
            _referencesResolved = true;
    }

    private void RefreshBalanceState(bool snap)
    {
        if (!snap && lastRefreshFrame == Time.frameCount)
            return;
        lastRefreshFrame = Time.frameCount;

        int observedCrowd = GetObservedCrowd();
        float distance = GetTravelDistance();

        targetCrowd = Mathf.Clamp(
            Mathf.RoundToInt(GetStartingTarget() + distance * targetGrowthPerUnit),
            minTargetCrowd,
            maxTargetCrowd);

        if (hasObservedCrowd && observedCrowd < previousCrowd)
        {
            float lossFraction = (previousCrowd - observedCrowd) / Mathf.Max(1f, previousCrowd);
            recoveryPressure = Mathf.Clamp01(
                recoveryPressure + lossFraction * lossRecoveryGain);
        }

        currentCrowd = observedCrowd;
        previousCrowd = observedCrowd;
        hasObservedCrowd = true;

        float rawRatio = currentCrowd / Mathf.Max(1f, targetCrowd);
        if (snap)
        {
            smoothedCrowdRatio = rawRatio;
        }
        else
        {
            float blend = 1f - Mathf.Exp(-adaptationSpeed * Time.deltaTime);
            smoothedCrowdRatio = Mathf.Lerp(smoothedCrowdRatio, rawRatio, blend);
            recoveryPressure = Mathf.MoveTowards(
                recoveryPressure,
                0f,
                recoveryDecay * Time.deltaTime);
        }
    }

    public void BeginAfterFirstSegment()
    {
        if (balancingActive)
            return;

        AutoAssign();
        balancingActive = true;
        hasStartZ = playerTransform != null;
        if (hasStartZ)
            startZ = playerTransform.position.z;

        hasObservedCrowd = false;
        previousCrowd = 0;
        recoveryPressure = 0f;
        startingCrowdBaseline = Mathf.Clamp(
            GetObservedCrowd(),
            minTargetCrowd,
            maxTargetCrowd);
        lastRefreshFrame = -1;
        RefreshBalanceState(true);
    }

    private int GetStartingTarget()
    {
        return startingCrowdBaseline > 0
            ? startingCrowdBaseline
            : baseTargetCrowd;
    }

    public int RefreshAndGetCurrentCrowd()
    {
        if (balancingActive)
            RefreshBalanceState(false);
        else
            currentCrowd = GetObservedCrowd();

        return currentCrowd;
    }

    private int GetObservedCrowd()
    {
        if (playerCrowd != null && playerCrowd.CombatantCount > 0)
        {
            hasSeenLiveCrowd = true;
            return playerCrowd.CombatantCount;
        }

        if (hasSeenLiveCrowd && playerCrowd != null)
            return 0;

        return playerValue != null ? playerValue.VisibleCrowdCount : 1;
    }

    private float GetTravelDistance()
    {
        if (playerTransform == null)
            return 0f;

        if (!hasStartZ)
        {
            startZ = playerTransform.position.z;
            hasStartZ = true;
        }

        return Mathf.Max(0f, playerTransform.position.z - startZ);
    }

    public int GetEnemyCount()
    {
        RefreshBalanceState(false);
        float ratio = EffectiveCrowdRatio();
        float factor = ratio < 1f
            ? Mathf.Lerp(behindEnemyFactor, balancedEnemyFactor, Mathf.InverseLerp(0.45f, 1f, ratio))
            : Mathf.Lerp(balancedEnemyFactor, aheadEnemyFactor, Mathf.InverseLerp(1f, 1.45f, ratio));

        factor *= Mathf.Lerp(1f, 0.7f, recoveryPressure);
        factor *= Random.Range(1f - enemyCountJitter, 1f + enemyCountJitter);

        int count = Mathf.RoundToInt(currentCrowd * factor);
        int survivableMaximum = Mathf.Max(minEnemyCount, currentCrowd - minimumExpectedSurvivors);
        return Mathf.Clamp(count, minEnemyCount, Mathf.Min(maxEnemyCount, survivableMaximum));
    }

    public bool ShouldSpawnGateSegment()
    {
        RefreshBalanceState(false);

        if (currentCrowd <= criticalCrowdSize)
            return true;
        if (consecutiveEnemies >= maxConsecutiveEnemies)
            return true;
        if (consecutiveGates >= maxConsecutiveGates)
            return false;

        return Random.value < GetGateChance();
    }

    public void RecordRoadSegment(bool isGateSegment)
    {
        if (isGateSegment)
        {
            consecutiveGates++;
            consecutiveEnemies = 0;
        }
        else
        {
            consecutiveEnemies++;
            consecutiveGates = 0;
        }
    }

    public void ReportBattleResult(int crowdBefore, int enemyCount, int crowdAfter)
    {
        if (crowdBefore <= 0)
            return;

        float lossFraction = Mathf.Clamp01((crowdBefore - crowdAfter) / (float)crowdBefore);
        float dangerBonus = enemyCount >= crowdBefore ? 0.25f : 0f;
        recoveryPressure = Mathf.Clamp01(
            recoveryPressure + lossFraction * lossRecoveryGain + dangerBonus);
    }

    public float GetGateChance()
    {
        float ratio = EffectiveCrowdRatio();
        float chance = ratio < 1f
            ? Mathf.Lerp(behindGateChance, balancedGateChance, Mathf.InverseLerp(0.45f, 1f, ratio))
            : Mathf.Lerp(balancedGateChance, aheadGateChance, Mathf.InverseLerp(1f, 1.45f, ratio));

        return Mathf.Lerp(chance, behindGateChance, recoveryPressure);
    }

    private float EffectiveCrowdRatio()
    {
        return Mathf.Max(0f, smoothedCrowdRatio - recoveryPressure * 0.35f);
    }

    private void OnValidate()
    {
        minTargetCrowd = Mathf.Max(1, minTargetCrowd);
        maxTargetCrowd = Mathf.Max(minTargetCrowd, maxTargetCrowd);
        baseTargetCrowd = Mathf.Clamp(baseTargetCrowd, minTargetCrowd, maxTargetCrowd);
        targetGrowthPerUnit = Mathf.Max(0f, targetGrowthPerUnit);
        adaptationSpeed = Mathf.Max(0.01f, adaptationSpeed);
        recoveryDecay = Mathf.Max(0f, recoveryDecay);
        criticalCrowdSize = Mathf.Max(1, criticalCrowdSize);
        minEnemyCount = Mathf.Max(1, minEnemyCount);
        maxEnemyCount = Mathf.Max(minEnemyCount, maxEnemyCount);
        minimumExpectedSurvivors = Mathf.Max(0, minimumExpectedSurvivors);
        maxConsecutiveGates = Mathf.Max(1, maxConsecutiveGates);
        maxConsecutiveEnemies = Mathf.Max(1, maxConsecutiveEnemies);
    }
}
