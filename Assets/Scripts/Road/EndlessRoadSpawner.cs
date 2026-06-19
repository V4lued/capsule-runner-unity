using System.Collections.Generic;
using UnityEngine;

public class EndlessRoadSpawner : MonoBehaviour
{
    [SerializeField] private GameObject roadInitial;
    [SerializeField] private GameObject[] roadPrefabs;
    [SerializeField] private int initialSegmentCount = 1;
    [SerializeField] private float startZ = 0f;
    [SerializeField] private int guaranteedGateSegmentsAtStart = 3;
    [SerializeField] private bool spawnSegmentsOnStart;
    [SerializeField] private PlayerMovement player;
    [SerializeField] private float cleanupBufferDistance = 6f;
    [Tooltip("Spawn the next segment when the player is this many units from the far end of the last segment.")]
    [SerializeField] private float spawnLookAheadDistance = 12f;
    [Tooltip("Extra look-ahead added per unit of forward speed, so fast players always have road ready.")]
    [SerializeField] private float lookAheadSpeedScale = 1.5f;

    [Header("Crowd-Based Balancing")]
    [SerializeField] private PlayerValue playerValue;
    [Tooltip("At or below this crowd count, gates spawn at the small-crowd rate")]
    [SerializeField] private int lowCrowdThreshold = 5;
    [Tooltip("At or above this crowd count, gates spawn at the large-crowd rate")]
    [SerializeField] private int highCrowdThreshold = 30;
    [Tooltip("Chance a segment is a gate when the crowd is small (recover/grow)")]
    [SerializeField] [Range(0f, 1f)] private float smallCrowdGateChance = 0.8f;
    [Tooltip("Chance a segment is a gate when the crowd is large (more challenge)")]
    [SerializeField] [Range(0f, 1f)] private float largeCrowdGateChance = 0.3f;

    private readonly List<GameObject> spawnedSegments = new List<GameObject>();
    private int spawnedSegmentCountExcludingInitial;

    private void Start()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerMovement>();

        if (playerValue == null)
            playerValue = FindAnyObjectByType<PlayerValue>();

        bool roadInitialCanTrigger = roadInitial != null && HasSegmentTrigger(roadInitial);

        if (roadInitial != null)
        {
            startZ = roadInitial.transform.position.z;
            RegisterSegment(roadInitial);
        }
        else if (TryGetRoadPrefabForNextSpawn(out GameObject firstRoadPrefab))
        {
            Vector3 firstSpawnPosition = new Vector3(0f, 0f, startZ);
            GameObject firstSegment = Instantiate(
                firstRoadPrefab,
                firstSpawnPosition,
                firstRoadPrefab.transform.rotation,
                transform
            );
            RegisterSegment(firstSegment);
        }

        if (!spawnSegmentsOnStart)
        {
            if (roadInitial != null && !roadInitialCanTrigger)
            {
                SpawnSegmentAfter(GetLastTrackedSegment());
            }

            return;
        }

        int segmentsToSpawn = Mathf.Max(0, initialSegmentCount - spawnedSegments.Count);

        for (int i = 0; i < segmentsToSpawn; i++)
        {
            SpawnSegmentAfter(GetLastTrackedSegment());
        }
    }

    private void LateUpdate()
    {
        RemoveMissingSegments();

        // --- Proactive fill ---
        // Trigger colliders can be tunnelled through at high speed (physics discrete mode fires
        // OnTriggerEnter only once per fixed step; fast capsules can skip over thin colliders).
        // This ensures the pool is always full even when every segment trigger is missed.
        if (spawnedSegments.Count < initialSegmentCount)
        {
            GameBalanceDirector.Instance?.BeginAfterFirstSegment();
            while (spawnedSegments.Count < initialSegmentCount)
                SpawnSegmentAfter(GetLastTrackedSegment());
        }

        // --- Look-ahead spawn ---
        // Push one extra segment when the player is approaching the far end of the last segment
        // so there is always visible road ahead regardless of speed.
        if (player != null && spawnedSegments.Count > 0)
        {
            GameObject last = spawnedSegments[spawnedSegments.Count - 1];
            if (last != null)
            {
                float playerZ = player.transform.position.z;
                float lastFrontZ = GetSegmentFrontProgress(last, Vector3.forward);
                float effectiveLookAhead = spawnLookAheadDistance + player.ForwardSpeed * lookAheadSpeedScale;
                if (playerZ + effectiveLookAhead >= lastFrontZ)
                {
                    GameBalanceDirector.Instance?.BeginAfterFirstSegment();
                    SpawnSegmentAfter(GetLastTrackedSegment());
                    TrimToPoolCap();
                }
            }
        }

        // --- Safety cleanup ---
        if (player != null && spawnedSegments.Count > initialSegmentCount
            && IsSegmentFullyBehindPlayer(spawnedSegments[0])
            && !HasActiveEnemyEncounter(spawnedSegments[0]))
            DestroyTrackedSegmentAt(0);
    }

    public void HandleSegmentTrigger(GameObject segmentRoot)
    {
        if (segmentRoot == null) return;

        RemoveMissingSegments();
        EnsureSegmentIsTracked(segmentRoot);

        GameBalanceDirector.Instance?.BeginAfterFirstSegment();

        // Always spawn exactly one segment ahead.
        SpawnSegmentAfter(GetLastTrackedSegment());

        // Remove oldest segment(s) to stay within the pool cap.
        TrimToPoolCap();
    }

    private void SpawnSegmentAfter(GameObject previousSegment)
    {
        if (previousSegment == null || !TryGetRoadPrefabForNextSpawn(out GameObject roadPrefab))
        {
            return;
        }

        GameObject segment = Instantiate(
            roadPrefab,
            Vector3.zero,
            previousSegment.transform.rotation,
            transform
        );

        AlignSegmentAfter(previousSegment, segment);
        PrepareNewSegment(segment);
        RegisterSegment(segment);
        spawnedSegmentCountExcludingInitial++;
    }

    private void PrepareNewSegment(GameObject segment)
    {
        GameBalanceDirector director = GameBalanceDirector.Instance;
        if (segment == null || director == null || !director.IsBalancingActive)
            return;

        GateSideController[] gates = segment.GetComponentsInChildren<GateSideController>(true);
        for (int i = 0; i < gates.Length; i++)
            gates[i].PrepareForCurrentCrowd(true);
    }

    private void RegisterSegment(GameObject segment)
    {
        if (segment == null)
        {
            return;
        }

        ConfigureSegment(segment);
        spawnedSegments.Add(segment);

        GameBalanceDirector director = GameBalanceDirector.Instance;
        if (director != null && director.IsBalancingActive)
        {
            bool isGateSegment = segment.GetComponentInChildren<GateTrigger>(true) != null;
            director.RecordRoadSegment(isGateSegment);
        }
    }

    private void ConfigureSegment(GameObject segment)
    {
        EndlessRoadSegmentTrigger segmentTrigger = segment.GetComponentInChildren<EndlessRoadSegmentTrigger>(true);
        if (segmentTrigger != null)
        {
            segmentTrigger.Initialize(this, segment);
        }
    }

    private GameObject GetLastTrackedSegment()
    {
        RemoveMissingSegments();

        if (spawnedSegments.Count == 0)
        {
            return null;
        }

        return spawnedSegments[spawnedSegments.Count - 1];
    }

    private void RemoveMissingSegments()
    {
        for (int i = spawnedSegments.Count - 1; i >= 0; i--)
        {
            if (spawnedSegments[i] == null)
            {
                spawnedSegments.RemoveAt(i);
            }
        }
    }

    private void TrimToPoolCap()
    {
        int i = 0;
        while (spawnedSegments.Count > initialSegmentCount && i < spawnedSegments.Count)
        {
            if (HasActiveEnemyEncounter(spawnedSegments[i]))
                i++;
            else
                DestroyTrackedSegmentAt(i);
        }
    }

    private bool HasActiveEnemyEncounter(GameObject segment)
    {
        if (segment == null) return false;
        EnemyController[] enemies = segment.GetComponentsInChildren<EnemyController>(true);
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null && enemies[i].IsEncounterActive)
                return true;
        return false;
    }

    private void DestroyTrackedSegmentAt(int index)
    {
        if (index < 0 || index >= spawnedSegments.Count)
            return;

        GameObject segment = spawnedSegments[index];
        spawnedSegments.RemoveAt(index);

        if (segment != null)
        {
            CleanupSegmentContents(segment);
            Destroy(segment);
        }
    }

    private void CleanupSegmentContents(GameObject segment)
    {
        EnemyCrowdController[] enemyCrowds = segment.GetComponentsInChildren<EnemyCrowdController>(true);
        for (int i = 0; i < enemyCrowds.Length; i++)
            if (enemyCrowds[i] != null) enemyCrowds[i].ImmediateCleanup();
    }

    private bool IsSegmentFullyBehindPlayer(GameObject segment)
    {
        if (segment == null || player == null)
            return false;

        Vector3 playerForward = player.transform.forward;
        playerForward.y = 0f;
        if (playerForward.sqrMagnitude <= 0.0001f)
            playerForward = Vector3.forward;
        else
            playerForward.Normalize();

        float playerProgress = Vector3.Dot(player.transform.position, playerForward);
        float segmentFrontProgress = GetSegmentFrontProgress(segment, playerForward);
        return playerProgress - segmentFrontProgress > cleanupBufferDistance;
    }

    private float GetSegmentFrontProgress(GameObject segment, Vector3 forward)
    {
        if (segment == null)
            return float.NegativeInfinity;

        bool hasBounds = TryGetSegmentBounds(segment, out Bounds bounds);
        if (hasBounds)
            return GetBoundsFrontProgress(bounds, forward);

        RoadSegmentLayout layout = segment.GetComponent<RoadSegmentLayout>();
        if (layout != null && layout.EndPoint != null)
            return Vector3.Dot(layout.EndPoint.position, forward);

        return Vector3.Dot(segment.transform.position, forward);
    }

    private bool TryGetSegmentBounds(GameObject segment, out Bounds bounds)
    {
        Renderer[] renderers = segment.GetComponentsInChildren<Renderer>(true);
        if (TryEncapsulateBounds(renderers, out bounds))
            return true;

        Collider[] colliders = segment.GetComponentsInChildren<Collider>(true);
        return TryEncapsulateBounds(colliders, out bounds);
    }

    private bool TryEncapsulateBounds<T>(T[] components, out Bounds bounds) where T : Component
    {
        bounds = default;
        bool found = false;

        for (int i = 0; i < components.Length; i++)
        {
            T component = components[i];
            if (component == null)
                continue;

            Bounds componentBounds = component switch
            {
                Renderer renderer => renderer.bounds,
                Collider collider => collider.bounds,
                _ => default
            };

            if (!found)
            {
                bounds = componentBounds;
                found = true;
                continue;
            }

            bounds.Encapsulate(componentBounds);
        }

        return found;
    }

    private float GetBoundsFrontProgress(Bounds bounds, Vector3 forward)
    {
        Vector3 extents = bounds.extents;
        float projectedRadius =
            Mathf.Abs(forward.x) * extents.x +
            Mathf.Abs(forward.y) * extents.y +
            Mathf.Abs(forward.z) * extents.z;

        return Vector3.Dot(bounds.center, forward) + projectedRadius;
    }

    private void EnsureSegmentIsTracked(GameObject segmentRoot)
    {
        if (!spawnedSegments.Contains(segmentRoot))
        {
            spawnedSegments.Add(segmentRoot);
        }
    }

    private bool HasSegmentTrigger(GameObject segment)
    {
        return segment != null && segment.GetComponentInChildren<EndlessRoadSegmentTrigger>(true) != null;
    }

    private void AlignSegmentAfter(GameObject previousSegment, GameObject newSegment)
    {
        if (previousSegment == null || newSegment == null)
        {
            return;
        }

        RoadSegmentLayout previousLayout = previousSegment.GetComponent<RoadSegmentLayout>();
        RoadSegmentLayout newLayout = newSegment.GetComponent<RoadSegmentLayout>();

        if (previousLayout != null && newLayout != null)
        {
            Vector3 desiredStartPosition = previousLayout.EndPoint.position;
            Vector3 newStartOffset = newLayout.StartPoint.position - newSegment.transform.position;
            newSegment.transform.position = desiredStartPosition - newStartOffset;
            newSegment.transform.rotation = previousSegment.transform.rotation;
            return;
        }

        Vector3 fallbackPosition = previousSegment.transform.position;
        fallbackPosition.z += GetFallbackAdvance(previousSegment);
        newSegment.transform.position = fallbackPosition;
    }

    private float GetFallbackAdvance(GameObject previousSegment)
    {
        if (previousSegment != null)
        {
            return Mathf.Max(1f, Mathf.Abs(previousSegment.transform.localScale.z));
        }

        if (TryGetRandomRoadPrefab(out GameObject roadPrefab))
        {
            return Mathf.Max(1f, Mathf.Abs(roadPrefab.transform.localScale.z));
        }

        return 1f;
    }

    private bool TryGetRandomRoadPrefab(out GameObject roadPrefab)
    {
        roadPrefab = null;

        if (roadPrefabs == null || roadPrefabs.Length == 0)
        {
            return false;
        }

        List<GameObject> validPrefabs = new List<GameObject>();

        for (int i = 0; i < roadPrefabs.Length; i++)
        {
            if (roadPrefabs[i] != null)
            {
                validPrefabs.Add(roadPrefabs[i]);
            }
        }

        if (validPrefabs.Count == 0)
        {
            return false;
        }

        roadPrefab = validPrefabs[Random.Range(0, validPrefabs.Count)];
        return true;
    }

    private bool TryGetRoadPrefabForNextSpawn(out GameObject roadPrefab)
    {
        if (spawnedSegmentCountExcludingInitial < guaranteedGateSegmentsAtStart
            && TryGetGateRoadPrefab(out roadPrefab))
        {
            return true;
        }

        GameBalanceDirector director = GameBalanceDirector.Instance;
        bool shouldSpawnGate = director != null && director.IsBalancingActive
            ? director.ShouldSpawnGateSegment()
            : Random.value < GetGateChance(GetCurrentCrowd());

        if (shouldSpawnGate)
        {
            if (TryGetGateRoadPrefab(out roadPrefab)) return true;
            return TryGetNonGateRoadPrefab(out roadPrefab) || TryGetRandomRoadPrefab(out roadPrefab);
        }

        if (TryGetNonGateRoadPrefab(out roadPrefab)) return true;
        return TryGetGateRoadPrefab(out roadPrefab) || TryGetRandomRoadPrefab(out roadPrefab);
    }

    private int GetCurrentCrowd()
    {
        return playerValue != null ? playerValue.VisibleCrowdCount : 1;
    }

    private float GetGateChance(int crowd)
    {
        // Prefer the real-time balance director when present.
        GameBalanceDirector director = GameBalanceDirector.Instance;
        if (director != null && director.IsBalancingActive)
            return director.GetGateChance();

        // crowd <= low  -> smallCrowdGateChance (more gates)
        // crowd >= high -> largeCrowdGateChance (more challenge)
        float t = Mathf.InverseLerp(lowCrowdThreshold, highCrowdThreshold, crowd);
        return Mathf.Lerp(smallCrowdGateChance, largeCrowdGateChance, t);
    }

    private bool TryGetNonGateRoadPrefab(out GameObject roadPrefab)
    {
        roadPrefab = null;

        if (roadPrefabs == null || roadPrefabs.Length == 0)
        {
            return false;
        }

        List<GameObject> nonGatePrefabs = new List<GameObject>();

        for (int i = 0; i < roadPrefabs.Length; i++)
        {
            GameObject prefab = roadPrefabs[i];
            if (prefab != null && prefab.GetComponentInChildren<GateTrigger>(true) == null)
            {
                nonGatePrefabs.Add(prefab);
            }
        }

        if (nonGatePrefabs.Count == 0)
        {
            return false;
        }

        roadPrefab = nonGatePrefabs[Random.Range(0, nonGatePrefabs.Count)];
        return true;
    }

    private bool TryGetGateRoadPrefab(out GameObject roadPrefab)
    {
        roadPrefab = null;

        if (roadPrefabs == null || roadPrefabs.Length == 0)
        {
            return false;
        }

        List<GameObject> gatePrefabs = new List<GameObject>();

        for (int i = 0; i < roadPrefabs.Length; i++)
        {
            GameObject prefab = roadPrefabs[i];
            if (prefab != null && prefab.GetComponentInChildren<GateTrigger>(true) != null)
            {
                gatePrefabs.Add(prefab);
            }
        }

        if (gatePrefabs.Count == 0)
        {
            return false;
        }

        roadPrefab = gatePrefabs[Random.Range(0, gatePrefabs.Count)];
        return true;
    }

    private void OnValidate()
    {
        if (initialSegmentCount < 1)
            initialSegmentCount = 1;

        if (guaranteedGateSegmentsAtStart < 0)
            guaranteedGateSegmentsAtStart = 0;

        cleanupBufferDistance = Mathf.Max(0.5f, cleanupBufferDistance);
        spawnLookAheadDistance = Mathf.Max(1f, spawnLookAheadDistance);
        lookAheadSpeedScale = Mathf.Max(0f, lookAheadSpeedScale);

        lowCrowdThreshold = Mathf.Max(0, lowCrowdThreshold);
        highCrowdThreshold = Mathf.Max(lowCrowdThreshold + 1, highCrowdThreshold);
    }
}
