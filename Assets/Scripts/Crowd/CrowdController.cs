using System.Collections.Generic;
using UnityEngine;

public class CrowdController : MonoBehaviour
{
    private const float HardcodedUnitSpacing = 0.2f;
    private const float HardcodedUnitMoveSharpness = 18f;
    private const float HardcodedUnitRotationSpeed = 14f;
    private const float HardcodedUnitScaleLerpSpeed = 18f;
    private const float HardcodedSeparationRadius = 0.1f;
    private const float HardcodedSeparationStrength = 0.1f;
    private const float HardcodedPopHeight = 0.8f;
    private const float HardcodedPopDuration = 0.18f;
    private const float HardcodedEncounterStandoffDistance = 0.15f;
    private const float HardcodedEncounterSurroundRadius = 0.0f;
    private const float HardcodedReformDuration = 0.35f;
    private const float HardcodedDefeatDuration = 0.2f;

    [SerializeField] private PlayerValue playerValue;
    [SerializeField] private GameObject capsulePrefab;

    [Header("Formation")]
    [SerializeField] private float unitSpacing = 0.2f;

    [Header("Unit Movement")]
    [SerializeField] private float unitMoveSharpness = 18f;
    [SerializeField] private float unitRotationSpeed = 14f;
    [SerializeField] private float unitScaleLerpSpeed = 18f;

    [Header("Separation")]
    [SerializeField] private float separationRadius = 0.1f;
    [SerializeField] private float separationStrength = 0.2f;

    [Header("Spawn FX")]
    [SerializeField] private float popHeight = 0.8f;
    [SerializeField] private float popDuration = 0.18f;

    [Header("Encounter")]
    [SerializeField] private float encounterStandoffDistance = 0.2f;
    [SerializeField] private float encounterSurroundRadius = 0.35f;
    [SerializeField] private float reformDuration = 0.35f;
    [SerializeField] private float defeatDuration = 0.2f;

    [Header("Sounds")]
    [SerializeField] private AudioClip addSound;
    [SerializeField] private AudioClip removeSound;
    [SerializeField] private AudioSource audioSource;

    [Header("Setup")]
    [SerializeField] private bool clearExistingClonesOnStart = true;

    private readonly List<GameObject> clones = new List<GameObject>();
    private readonly List<GameObject> inactiveClones = new List<GameObject>();
    private readonly List<Vector3> reformOffsets = new List<Vector3>();
    private readonly Dictionary<GameObject, float> spawnTimes = new Dictionary<GameObject, float>();
    private readonly Dictionary<GameObject, CrowdUnit> unitCache = new Dictionary<GameObject, CrowdUnit>();
    private readonly List<Vector3> encounterOpponentPositions = new List<Vector3>();
    private Transform runtimeCloneParent;
    private GameObject mainUnit;
    private bool _gameStarted;
    private bool _soundsEnabled;
    private bool _pendingAddSound;
    private bool _pendingRemoveSound;
    private readonly List<(int index, float distSqr)> _closestCandidates = new List<(int, float)>();
    private readonly List<(int index, float distSqr)> _toRemove = new List<(int, float)>();
    private Vector3 unitBaseScale = Vector3.one;
    private Vector3 encounterFallbackPosition;
    private float encounterIntensity;
    private bool encounterActive;
    private bool encounterPaused;
    private float reformStartTime = -1f;

    public int CloneCount => clones.Count;
    // Authoritative crowd size lives in PlayerValue. Reading it here (instead of clones.Count)
    // keeps battles, the balance director, and defeat checks from drifting out of sync with gates.
    public int CombatantCount => playerValue != null ? playerValue.VisibleCrowdCount : clones.Count;
    public PlayerValue PlayerValue => playerValue;

    public void GetHorizontalReach(out float leftReach, out float rightReach)
    {
        int count = Mathf.Max(clones.Count, mainUnit != null ? 1 : 0);
        if (count <= 0)
        {
            float fallbackRadius = GetUnitHorizontalRadius();
            leftReach = fallbackRadius;
            rightReach = fallbackRadius;
            return;
        }

        float minX = float.MaxValue;
        float maxX = float.MinValue;

        for (int i = 0; i < count; i++)
        {
            float x = GetClusterOffset(i).x;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
        }

        float radius = GetUnitHorizontalRadius();
        leftReach = Mathf.Abs(minX) + radius;
        rightReach = Mathf.Abs(maxX) + radius;
    }

    public float GetHorizontalExtent()
    {
        GetHorizontalReach(out float leftReach, out float rightReach);
        return Mathf.Max(leftReach, rightReach);
    }

    private float GetUnitHorizontalRadius()
    {
        if (capsulePrefab == null)
            return 0f;

        Vector3 currentScale = transform.lossyScale;
        Collider col = capsulePrefab.GetComponentInChildren<Collider>();
        if (col is CapsuleCollider capsule)
            return capsule.radius * Mathf.Max(currentScale.x, currentScale.z);

        if (col is SphereCollider sphere)
            return sphere.radius * Mathf.Max(currentScale.x, currentScale.z);

        if (col != null)
            return col.bounds.extents.x;

        return 0f;
    }

    public bool TryGetGroupCenter(out Vector3 groupCenter)
    {
        groupCenter = Vector3.zero;
        int count = 0;

        for (int i = 0; i < clones.Count; i++)
        {
            if (clones[i] == null) continue;
            groupCenter += clones[i].transform.position;
            count++;
        }

        if (count == 0)
        {
            groupCenter = transform.position;
            return false;
        }

        groupCenter /= count;
        return true;
    }

    private void Reset()
    {
        playerValue = GetComponent<PlayerValue>();
        ApplyHardcodedSettings();
    }

    private void OnEnable()
    {
        if (playerValue != null) playerValue.VisibleCrowdChanged += SyncClones;
    }

    private void Start()
    {
        ApplyHardcodedSettings();
        unitBaseScale = transform.lossyScale;
        mainUnit = FindSceneMainUnit();
        PrepareCloneParent();

        if (mainUnit != null) RegisterMainUnit(mainUnit);
        if (clearExistingClonesOnStart) ClearExistingSceneClones();
        if (playerValue != null)
        {
            // Re-subscribe here in case OnEnable ran before playerValue was ready.
            playerValue.VisibleCrowdChanged -= SyncClones;
            playerValue.VisibleCrowdChanged += SyncClones;
        }
        _soundsEnabled = true;
    }

    private void OnDisable()
    {
        if (playerValue != null) playerValue.VisibleCrowdChanged -= SyncClones;
    }

    public void OnGameStart()
    {
        _gameStarted = true;
        if (playerValue != null)
            SyncClones(playerValue.VisibleCrowdCount);
    }

    private void LateUpdate()
    {
        if (!_gameStarted) return;
        RemoveMissingUnits();

        // Failsafe: if crowd count drifted from playerValue (e.g. broken event subscription),
        // force a sync so gates always take effect within one frame.
        if (playerValue != null && clones.Count != playerValue.VisibleCrowdCount)
        {
            SyncClones(playerValue.VisibleCrowdCount);
            return; // SyncClones already called UpdateClonePositions
        }

        if (clones.Count > 0) UpdateClonePositions();

        if (_pendingAddSound) { PlaySound(addSound); _pendingAddSound = false; }
        if (_pendingRemoveSound) { PlaySound(removeSound); _pendingRemoveSound = false; }
    }

    private void SyncClones(int targetVisibleCrowdCount)
    {
        if (!_gameStarted || capsulePrefab == null) return;

        RemoveMissingUnits();
        int desiredUnits = Mathf.Max(0, targetVisibleCrowdCount);

        while (clones.Count < desiredUnits)
        {
            GameObject clone = GetOrCreateClone();
            CrowdUnit unit = RegisterUnit(clone);
            unit.SnapTo(transform.position, transform.rotation, Vector3.zero);
            clones.Add(clone);
            reformOffsets.Add(GetClusterOffset(clones.Count - 1));
            spawnTimes[clone] = Time.time;
            if (_soundsEnabled) _pendingAddSound = true;
        }

        while (clones.Count > desiredUnits)
        {
            bool removed = false;
            for (int i = clones.Count - 1; i >= 0; i--)
            {
                if (DefeatAndDetachClone(i, transform.position))
                {
                    removed = true;
                    break;
                }
            }
            if (!removed) break;
        }

        UpdateClonePositions();
    }

    private void UpdateClonePositions()
    {
        EnsureReformCapacity();

        for (int i = 0; i < clones.Count; i++)
        {
            GameObject clone = clones[i];
            if (clone == null) continue;

            if (!unitCache.TryGetValue(clone, out CrowdUnit crowdUnit) || crowdUnit == null)
                crowdUnit = RegisterUnit(clone);

            if (encounterPaused)
            {
                crowdUnit.SetTarget(clone.transform.position, clone.transform.rotation, unitBaseScale);
                continue;
            }

            Vector3 localOffset = GetClusterOffset(i);
            Vector3 target = GetFormationTargetPosition(localOffset, i, clone.transform.position);
            target += ComputeSlotSeparation(localOffset, i);
            target += ComputeEncounterSeparation(i, clone.transform.position);
            target += Vector3.up * GetPopOffset(clone);

            crowdUnit.SetTarget(
                target,
                GetUnitRotation(clone.transform.position, target),
                unitBaseScale * GetPopScale(clone));
        }
    }

    private Vector3 GetFormationTargetPosition(Vector3 localOffset, int unitIndex, Vector3 currentPosition)
    {
        Vector3 slotPosition =
            transform.position
            + transform.right * localOffset.x
            + transform.forward * localOffset.z;

        float reformBlend = GetReformBlend();
        if (unitIndex < reformOffsets.Count && reformBlend < 1f)
        {
            Vector3 reformPosition =
                transform.position
                + transform.right * reformOffsets[unitIndex].x
                + transform.forward * reformOffsets[unitIndex].z;
            slotPosition = Vector3.Lerp(reformPosition, slotPosition, reformBlend);
        }

        if (!encounterActive || encounterIntensity <= 0f || encounterOpponentPositions.Count == 0)
            return slotPosition;

        Vector3 combatTarget = CrowdSteeringUtility.GetDynamicCombatTarget(
            currentPosition,
            unitIndex,
            encounterOpponentPositions,
            encounterFallbackPosition,
            encounterStandoffDistance,
            encounterSurroundRadius);

        return Vector3.Lerp(slotPosition, combatTarget, encounterIntensity);
    }

    private Vector3 ComputeSlotSeparation(Vector3 localOffset, int unitIndex)
    {
        if (separationRadius <= 0f || separationStrength <= 0f)
            return Vector3.zero;

        float sepScale = encounterActive ? (1f - encounterIntensity) : GetReformBlend();
        if (sepScale <= 0f)
            return Vector3.zero;

        Vector3 push = Vector3.zero;
        float radiusSqr = separationRadius * separationRadius;

        for (int i = 0; i < clones.Count; i++)
        {
            if (i == unitIndex || clones[i] == null) continue;

            Vector3 otherOffset = GetClusterOffset(i);
            Vector3 delta = localOffset - otherOffset;
            delta.y = 0f;
            float distSqr = delta.sqrMagnitude;

            if (distSqr <= 0.0001f || distSqr >= radiusSqr) continue;

            float distance = Mathf.Sqrt(distSqr);
            float weight = (separationRadius - distance) / separationRadius;
            push += (delta / distance) * weight * separationStrength;
        }

        return (transform.right * push.x + transform.forward * push.z) * sepScale;
    }

    private Vector3 ComputeEncounterSeparation(int unitIndex, Vector3 worldPos)
    {
        if (!encounterActive || encounterIntensity < 0.01f || clones.Count <= 1)
            return Vector3.zero;

        const float radius = 0.3f;
        const float strength = 0.5f;
        float radiusSqr = radius * radius;
        Vector3 push = Vector3.zero;

        for (int i = 0; i < clones.Count; i++)
        {
            if (i == unitIndex || clones[i] == null) continue;
            Vector3 delta = worldPos - clones[i].transform.position;
            delta.y = 0f;
            float distSqr = delta.sqrMagnitude;
            if (distSqr <= 0.0001f || distSqr >= radiusSqr) continue;
            float dist = Mathf.Sqrt(distSqr);
            push += (delta / dist) * ((radius - dist) / radius) * strength;
        }

        return push * encounterIntensity;
    }

    private Quaternion GetUnitRotation(Vector3 currentPosition, Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - currentPosition;
        dir.y = 0f;

        return dir.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(dir.normalized)
            : transform.rotation;
    }

    private Vector3 GetClusterOffset(int index)
    {
        return CrowdSteeringUtility.GetClusterOffset(index, unitSpacing);
    }

    private float GetPopOffset(GameObject clone)
    {
        if (!spawnTimes.TryGetValue(clone, out float spawnTime)) return 0f;
        float t = Mathf.Clamp01((Time.time - spawnTime) / popDuration);
        return Mathf.Sin(t * Mathf.PI) * popHeight;
    }

    private float GetPopScale(GameObject clone)
    {
        if (!spawnTimes.TryGetValue(clone, out float spawnTime)) return 1f;
        float t = Mathf.Clamp01((Time.time - spawnTime) / popDuration);
        return 1f + Mathf.Sin(t * Mathf.PI) * 0.25f;
    }

    private CrowdUnit RegisterUnit(GameObject go)
    {
        CrowdUnit unit = go.GetComponent<CrowdUnit>() ?? go.AddComponent<CrowdUnit>();
        unit.Configure(unitMoveSharpness, unitRotationSpeed, unitScaleLerpSpeed, playerValue);
        unitCache[go] = unit;
        return unit;
    }

    private GameObject GetOrCreateClone()
    {
        while (inactiveClones.Count > 0)
        {
            int last = inactiveClones.Count - 1;
            GameObject clone = inactiveClones[last];
            inactiveClones.RemoveAt(last);
            if (clone == null) continue;

            clone.transform.SetParent(runtimeCloneParent, false);
            clone.SetActive(true);
            return clone;
        }

        return Instantiate(capsulePrefab, transform.position, transform.rotation, runtimeCloneParent);
    }

    private void ReleaseClone(GameObject clone)
    {
        if (clone == null || clone == mainUnit)
            return;

        clone.SetActive(false);
        clone.transform.SetParent(runtimeCloneParent, false);
        inactiveClones.Add(clone);
    }

    private void ReconfigureAllUnits()
    {
        foreach (var pair in unitCache)
            if (pair.Key != null && pair.Value != null)
                pair.Value.Configure(unitMoveSharpness, unitRotationSpeed, unitScaleLerpSpeed, playerValue);
    }

    private void PrepareCloneParent()
    {
        GameObject container = new GameObject("PlayerRuntimeUnits");
        runtimeCloneParent = container.transform;
    }

    private GameObject FindSceneMainUnit()
    {
        if (capsulePrefab == null) return null;
        string prefabName = capsulePrefab.name;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name.Replace("(Clone)", "").Trim() == prefabName)
                return child.gameObject;
        }

        return null;
    }

    private void RegisterMainUnit(GameObject unit)
    {
        unit.transform.SetParent(runtimeCloneParent, true);
        CrowdUnit crowdUnit = RegisterUnit(unit);
        crowdUnit.SnapTo(unit.transform.position, unit.transform.rotation, unitBaseScale);
        clones.Add(unit);
        reformOffsets.Add(Vector3.zero);
    }

    private void ClearExistingSceneClones()
    {
        for (int i = clones.Count - 1; i >= 0; i--)
        {
            GameObject clone = clones[i];
            if (clone != null && clone != mainUnit)
            {
                spawnTimes.Remove(clone);
                ReleaseClone(clone);
                clones.RemoveAt(i);
                if (i < reformOffsets.Count)
                    reformOffsets.RemoveAt(i);
            }
        }

        spawnTimes.Clear();
        if (capsulePrefab == null) return;

        string prefabName = capsulePrefab.name;
        ClearMatchingChildren(transform, prefabName);
        if (runtimeCloneParent != null && runtimeCloneParent != transform)
            ClearMatchingChildren(runtimeCloneParent, prefabName);
    }

    private void ClearMatchingChildren(Transform parent, string prefabName)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child == runtimeCloneParent || child.gameObject == mainUnit) continue;

            if (child.name.Replace("(Clone)", "").Trim() == prefabName)
            {
                child.gameObject.SetActive(false);
                if (child.gameObject != mainUnit)
                    inactiveClones.Add(child.gameObject);
            }
        }
    }

    private void RemoveMissingUnits()
    {
        for (int i = clones.Count - 1; i >= 0; i--)
        {
            if (clones[i] != null) continue;
            clones.RemoveAt(i);
            if (i < reformOffsets.Count)
                reformOffsets.RemoveAt(i);
        }
    }

    private void EnsureReformCapacity()
    {
        while (reformOffsets.Count < clones.Count)
            reformOffsets.Add(Vector3.zero);

        while (reformOffsets.Count > clones.Count)
            reformOffsets.RemoveAt(reformOffsets.Count - 1);
    }

    private void CaptureReformOffsets()
    {
        EnsureReformCapacity();
        reformStartTime = Time.time;

        for (int i = 0; i < clones.Count; i++)
        {
            if (clones[i] == null)
            {
                reformOffsets[i] = GetClusterOffset(i);
                continue;
            }

            Vector3 delta = clones[i].transform.position - transform.position;
            reformOffsets[i] = new Vector3(
                Vector3.Dot(delta, transform.right),
                0f,
                Vector3.Dot(delta, transform.forward));
        }
    }

    private float GetReformBlend()
    {
        if (reformStartTime < 0f || reformDuration <= 0f)
            return 1f;

        float t = Mathf.Clamp01((Time.time - reformStartTime) / reformDuration);
        if (t >= 1f)
        {
            reformStartTime = -1f;
            return 1f;
        }

        return t * t * (3f - 2f * t);
    }

    public bool TryRemoveOneClone()
    {
        if (playerValue == null || playerValue.VisibleCrowdCount <= 0) return false;

        RemoveMissingUnits();
        for (int i = clones.Count - 1; i >= 0; i--)
        {
            if (clones[i] != mainUnit)
            {
                DefeatAndDetachClone(i, transform.position);
                break;
            }
        }

        playerValue.ApplyGateValue(-1);
        return true;
    }

    private bool DefeatAndDetachClone(int index, Vector3 impactPosition)
    {
        if (index < 0 || index >= clones.Count) return false;
        if (clones[index] == mainUnit && clones.Count > 1) return false;

        int last = clones.Count - 1;
        if (index != last)
            (clones[index], clones[last]) = (clones[last], clones[index]);

        GameObject defeated = clones[last];
        clones.RemoveAt(last);
        if (last < reformOffsets.Count)
            reformOffsets.RemoveAt(last);
        unitCache.Remove(defeated);
        spawnTimes.Remove(defeated);

        if (defeated != null)
        {
            CrowdUnit unit = defeated.GetComponent<CrowdUnit>();
            unit?.BeginDefeat(impactPosition, defeatDuration);
        }

        _pendingRemoveSound = true;
        return true;
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip == null) return;
        if (audioSource != null)
            audioSource.PlayOneShot(clip);
        else
            AudioSource.PlayClipAtPoint(clip, transform.position);
    }

    public bool TryGetLeadingClone(
        Vector3 direction,
        out int cloneIndex,
        out Vector3 clonePosition)
    {
        RemoveMissingUnits();
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f)
            direction = transform.forward;
        direction.Normalize();

        cloneIndex = -1;
        clonePosition = transform.position;
        float bestProgress = float.MinValue;

        for (int i = 0; i < clones.Count; i++)
        {
            GameObject clone = clones[i];
            if (clone == null || clone == mainUnit) continue;

            float progress = Vector3.Dot(clone.transform.position, direction);
            if (progress <= bestProgress) continue;

            bestProgress = progress;
            cloneIndex = i;
            clonePosition = clone.transform.position;
        }

        if (cloneIndex < 0 && mainUnit != null)
        {
            cloneIndex = clones.IndexOf(mainUnit);
            clonePosition = mainUnit.transform.position;
        }

        return cloneIndex >= 0;
    }

    public bool TryRemoveCloneAt(int cloneIndex, Vector3 impactPosition)
    {
        if (cloneIndex < 0 || cloneIndex >= clones.Count) return false;
        if (clones[cloneIndex] == mainUnit && clones.Count > 1) return false;
        if (playerValue == null || playerValue.VisibleCrowdCount <= 0) return false;

        if (!DefeatAndDetachClone(cloneIndex, impactPosition)) return false;

        // Authoritative count drops by one; the resulting event re-syncs the visual list.
        playerValue.ApplyGateValue(-1);
        return true;
    }

    public int RemoveClones(int count)
    {
        if (playerValue == null || count <= 0) return 0;
        int removable = Mathf.Min(count, playerValue.VisibleCrowdCount);
        if (removable <= 0) return 0;

        RemoveMissingUnits();
        int defeated = 0;
        for (int i = clones.Count - 1; i >= 0 && defeated < removable; i--)
        {
            if (DefeatAndDetachClone(i, transform.position))
                defeated++;
        }

        playerValue.ApplyGateValue(-removable);
        return removable;
    }

    // Removes 'count' clones nearest to referencePoint (front-to-back order).
    public void RemoveClonesClosestTo(int count, Vector3 referencePoint)
    {
        RemoveMissingUnits();
        if (count <= 0 || clones.Count == 0) return;

        _closestCandidates.Clear();
        for (int i = 0; i < clones.Count; i++)
        {
            if (clones[i] == null || clones[i] == mainUnit) continue;
            float d = (clones[i].transform.position - referencePoint).sqrMagnitude;
            _closestCandidates.Add((i, d));
        }

        _closestCandidates.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));

        int removeCount = Mathf.Min(count, _closestCandidates.Count);
        _toRemove.Clear();
        for (int i = 0; i < removeCount; i++)
            _toRemove.Add(_closestCandidates[i]);

        // Process largest index first so swap-with-last doesn't disturb smaller indices
        _toRemove.Sort((a, b) => b.index.CompareTo(a.index));

        int actuallyRemoved = 0;
        foreach (var (idx, _) in _toRemove)
        {
            if (idx >= clones.Count) continue;

            int last = clones.Count - 1;
            if (idx != last)
                (clones[idx], clones[last]) = (clones[last], clones[idx]);

            GameObject defeated = clones[last];
            clones.RemoveAt(last);
            if (last < reformOffsets.Count)
                reformOffsets.RemoveAt(last);

            if (defeated != null)
            {
                unitCache.Remove(defeated);
                spawnTimes.Remove(defeated);
                CrowdUnit unit = defeated.GetComponent<CrowdUnit>();
                unit?.BeginDefeat(referencePoint, defeatDuration);
            }

            actuallyRemoved++;
        }

        if (actuallyRemoved > 0 && playerValue != null)
        {
            _pendingRemoveSound = true;
            playerValue.ApplyGateValue(-actuallyRemoved);
        }
    }

    public void SetEnemyEncounterTargets(List<Vector3> targetPositions, Vector3 fallback, float intensity)
    {
        encounterActive = true;
        encounterPaused = false;
        encounterFallbackPosition = fallback;
        encounterIntensity = Mathf.Clamp01(intensity);
        reformStartTime = -1f;
        encounterOpponentPositions.Clear();
        encounterOpponentPositions.AddRange(targetPositions);
    }

    public void SetEnemyEncounterPaused(bool paused)
    {
        encounterPaused = paused;
    }

    public void ClearEnemyEncounterTarget()
    {
        CaptureReformOffsets();
        encounterActive = false;
        encounterPaused = false;
        encounterIntensity = 0f;
        encounterOpponentPositions.Clear();
    }

    public Vector3 GetClosestClonePosition(Vector3 targetPosition)
    {
        Vector3 closest = transform.position;
        float closestSqr = float.MaxValue;

        for (int i = 0; i < clones.Count; i++)
        {
            if (clones[i] == null) continue;
            float distSqr = (clones[i].transform.position - targetPosition).sqrMagnitude;
            if (distSqr < closestSqr)
            {
                closestSqr = distSqr;
                closest = clones[i].transform.position;
            }
        }

        return closest;
    }

    public void FillClonePositions(List<Vector3> positions)
    {
        positions.Clear();
        for (int i = 0; i < clones.Count; i++)
            if (clones[i] != null) positions.Add(clones[i].transform.position);
    }

    private void OnDestroy()
    {
        if (runtimeCloneParent != null)
            Destroy(runtimeCloneParent.gameObject);
    }

    private void OnValidate()
    {
        ApplyHardcodedSettings();

        if (Application.isPlaying) ReconfigureAllUnits();
    }

    private void ApplyHardcodedSettings()
    {
        unitSpacing = HardcodedUnitSpacing;
        unitMoveSharpness = HardcodedUnitMoveSharpness;
        unitRotationSpeed = HardcodedUnitRotationSpeed;
        unitScaleLerpSpeed = HardcodedUnitScaleLerpSpeed;
        separationRadius = HardcodedSeparationRadius;
        separationStrength = HardcodedSeparationStrength;
        popHeight = HardcodedPopHeight;
        popDuration = HardcodedPopDuration;
        encounterStandoffDistance = HardcodedEncounterStandoffDistance;
        encounterSurroundRadius = HardcodedEncounterSurroundRadius;
        reformDuration = HardcodedReformDuration;
        defeatDuration = HardcodedDefeatDuration;
        clearExistingClonesOnStart = true;
    }
}
