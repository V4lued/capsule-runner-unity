using System.Collections.Generic;
using UnityEngine;

public class EnemyCrowdController : MonoBehaviour
{
    [SerializeField] private GameObject capsulePrefab;

    [Header("Formation")]
    [SerializeField] private float unitSpacing = 0.2f;

    [Header("Unit Movement")]
    [SerializeField] private float unitMoveSharpness = 16f;
    [SerializeField] private float unitRotationSpeed = 14f;
    [SerializeField] private float unitScaleLerpSpeed = 18f;

    [Header("Separation")]
    [SerializeField] private float separationRadius = 0.1f;
    [SerializeField] private float separationStrength = 0.2f;

    [Header("Spawn FX")]
    [SerializeField] private float popHeight = 0.6f;
    [SerializeField] private float popDuration = 0.15f;

    [Header("Encounter")]
    [SerializeField] private float encounterStandoffDistance = 0.15f;
    [SerializeField] private float reformDuration = 0.35f;
    [SerializeField] private float defeatDuration = 0.2f;

    [Header("Setup")]
    [SerializeField] private bool clearExistingClonesOnStart = true;

    private readonly List<GameObject> clones = new List<GameObject>();
    private readonly List<GameObject> inactiveClones = new List<GameObject>();
    private readonly List<Vector3> reformOffsets = new List<Vector3>();
    private readonly Dictionary<GameObject, float> spawnTimes = new Dictionary<GameObject, float>();
    private readonly Dictionary<GameObject, CrowdUnit> unitCache = new Dictionary<GameObject, CrowdUnit>();
    private readonly List<Vector3> encounterOpponentPositions = new List<Vector3>();
    private Transform runtimeCloneParent;
    private int targetCount;
    private Vector3 cloneBaseScale = Vector3.one;
    private Vector3 encounterFallbackPosition;
    private float encounterIntensity;
    private bool encounterActive;
    private bool encounterPaused;
    private float reformStartTime = -1f;

    public int CloneCount => clones.Count;

    private void Awake()
    {
        PrepareCloneParent();
    }

    private void Start()
    {
        if (clearExistingClonesOnStart) ClearExistingSceneClones();
        SyncClones();
    }

    private void LateUpdate()
    {
        RemoveMissingUnits();
        if (clones.Count > 0) UpdateClonePositions();
    }

    public void SetCloneCount(int count)
    {
        targetCount = Mathf.Max(0, count);
        SyncClones();
    }

    public void SetCloneBaseScale(Vector3 scale)
    {
        cloneBaseScale = scale;
    }

    public bool TryRemoveOneClone()
    {
        if (targetCount <= 0) return false;

        RemoveMissingUnits();
        for (int i = clones.Count - 1; i >= 0; i--)
        {
            if (DefeatAndDetachClone(i, transform.position))
                break;
        }

        targetCount--;
        SyncClones();
        return true;
    }

    private bool DefeatAndDetachClone(int index, Vector3 impactPosition)
    {
        if (index < 0 || index >= clones.Count) return false;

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

        return true;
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
            if (clone == null) continue;

            float progress = Vector3.Dot(clone.transform.position, direction);
            if (progress <= bestProgress) continue;

            bestProgress = progress;
            cloneIndex = i;
            clonePosition = clone.transform.position;
        }

        return cloneIndex >= 0;
    }

    public bool TryRemoveCloneAt(int cloneIndex, Vector3 impactPosition)
    {
        if (targetCount <= 0 || cloneIndex < 0 || cloneIndex >= clones.Count) return false;

        int last = clones.Count - 1;
        if (cloneIndex != last)
            (clones[cloneIndex], clones[last]) = (clones[last], clones[cloneIndex]);

        GameObject defeated = clones[last];
        clones.RemoveAt(last);
        if (last < reformOffsets.Count)
            reformOffsets.RemoveAt(last);
        unitCache.Remove(defeated);
        spawnTimes.Remove(defeated);
        targetCount--;

        if (defeated != null)
        {
            CrowdUnit unit = defeated.GetComponent<CrowdUnit>();
            unit?.BeginDefeat(impactPosition, defeatDuration);
        }

        UpdateClonePositions();
        return true;
    }

    public int RemoveClones(int count)
    {
        if (count <= 0 || targetCount <= 0) return 0;
        int removable = Mathf.Min(count, targetCount);

        RemoveMissingUnits();
        int defeated = 0;
        for (int i = clones.Count - 1; i >= 0 && defeated < removable; i--)
        {
            if (DefeatAndDetachClone(i, transform.position))
                defeated++;
        }

        targetCount -= removable;
        SyncClones();
        return removable;
    }

    public void SetEncounterTargets(List<Vector3> targetPositions, Vector3 fallback, float intensity)
    {
        encounterActive = true;
        encounterPaused = false;
        encounterFallbackPosition = fallback;
        encounterIntensity = Mathf.Clamp01(intensity);
        reformStartTime = -1f;
        encounterOpponentPositions.Clear();
        encounterOpponentPositions.AddRange(targetPositions);
    }

    public void SetEncounterPaused(bool paused)
    {
        encounterPaused = paused;
    }

    public void ClearEncounterTarget()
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

    private void SyncClones()
    {
        if (capsulePrefab == null || runtimeCloneParent == null) return;

        RemoveMissingUnits();

        while (clones.Count < targetCount)
        {
            GameObject clone = GetOrCreateClone();
            CrowdUnit unit = RegisterUnit(clone);
            unit.SnapTo(transform.position, transform.rotation, Vector3.zero);
            clones.Add(clone);
            reformOffsets.Add(GetClusterOffset(clones.Count - 1));
            spawnTimes[clone] = Time.time;
        }

        while (clones.Count > targetCount)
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
                crowdUnit.SetTarget(clone.transform.position, clone.transform.rotation, cloneBaseScale);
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
                cloneBaseScale * GetPopScale(clone));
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

        Vector3 combatTarget = GetNearestCombatTarget(currentPosition);

        return Vector3.Lerp(slotPosition, combatTarget, encounterIntensity);
    }

    private Vector3 GetNearestCombatTarget(Vector3 currentPosition)
    {
        Vector3 nearest = encounterFallbackPosition;
        float nearestSqr = float.MaxValue;

        for (int i = 0; i < encounterOpponentPositions.Count; i++)
        {
            float distSqr = (encounterOpponentPositions[i] - currentPosition).sqrMagnitude;
            if (distSqr < nearestSqr)
            {
                nearestSqr = distSqr;
                nearest = encounterOpponentPositions[i];
            }
        }

        nearest.y = currentPosition.y;
        Vector3 dir = nearest - currentPosition;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return currentPosition;

        return nearest - dir.normalized * encounterStandoffDistance;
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
        unit.Configure(unitMoveSharpness, unitRotationSpeed, unitScaleLerpSpeed);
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
        if (clone == null)
            return;

        clone.SetActive(false);
        clone.transform.SetParent(runtimeCloneParent, false);
        unitCache.Remove(clone);
        inactiveClones.Add(clone);
    }

    private void ReconfigureAllUnits()
    {
        foreach (var pair in unitCache)
            if (pair.Key != null && pair.Value != null)
                pair.Value.Configure(unitMoveSharpness, unitRotationSpeed, unitScaleLerpSpeed);
    }

    private void PrepareCloneParent()
    {
        GameObject container = new GameObject($"EnemyClones_{GetHashCode()}");
        runtimeCloneParent = container.transform;
    }

    private void ClearExistingSceneClones()
    {
        clones.Clear();
        inactiveClones.Clear();
        reformOffsets.Clear();
        unitCache.Clear();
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
            if (child == runtimeCloneParent) continue;

            if (child.name.Replace("(Clone)", "").Trim() == prefabName)
            {
                child.gameObject.SetActive(false);
                child.SetParent(runtimeCloneParent, false);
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

        for (int i = inactiveClones.Count - 1; i >= 0; i--)
        {
            if (inactiveClones[i] == null)
                inactiveClones.RemoveAt(i);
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

    public void ImmediateCleanup()
    {
        for (int i = clones.Count - 1; i >= 0; i--)
            if (clones[i] != null) Destroy(clones[i]);
        clones.Clear();
        reformOffsets.Clear();

        for (int i = inactiveClones.Count - 1; i >= 0; i--)
            if (inactiveClones[i] != null) Destroy(inactiveClones[i]);
        inactiveClones.Clear();

        unitCache.Clear();
        spawnTimes.Clear();
        targetCount = 0;
    }

    private void OnDestroy()
    {
        for (int i = inactiveClones.Count - 1; i >= 0; i--)
            if (inactiveClones[i] != null) Destroy(inactiveClones[i]);

        if (runtimeCloneParent != null)
            Destroy(runtimeCloneParent.gameObject, 0.05f);
    }

    private void OnValidate()
    {
        unitSpacing = Mathf.Max(0.01f, unitSpacing);
        unitMoveSharpness = Mathf.Max(0.01f, unitMoveSharpness);
        unitRotationSpeed = Mathf.Max(0.01f, unitRotationSpeed);
        unitScaleLerpSpeed = Mathf.Max(0.01f, unitScaleLerpSpeed);
        separationRadius = Mathf.Max(0f, separationRadius);
        separationStrength = Mathf.Max(0f, separationStrength);
        popDuration = Mathf.Max(0.01f, popDuration);
        encounterStandoffDistance = Mathf.Max(0f, encounterStandoffDistance);
        reformDuration = Mathf.Max(0f, reformDuration);
        defeatDuration = Mathf.Max(0.05f, defeatDuration);

        if (Application.isPlaying) ReconfigureAllUnits();
    }
}
