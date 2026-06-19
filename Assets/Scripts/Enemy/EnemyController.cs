using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public class EnemyController : MonoBehaviour
{
    private static int nextEncounterId;

    [SerializeField] private EnemyCrowdController enemyCrowd;
    [SerializeField] private CrowdController playerCrowd;
    [SerializeField] private Transform playerTarget;
    [SerializeField] private Transform[] spawnPoints;

    [Header("Enemy Setup")]
    [SerializeField] private int minEnemyCount = 1;
    [SerializeField] private int maxEnemyCount = 10;

    [Header("Crowd-Based Scaling")]
    [Tooltip("Scale the enemy count to the player's current crowd size")]
    [SerializeField] private bool scaleToPlayerCrowd = true;
    [Tooltip("Smallest enemy group as a fraction of the player's crowd")]
    [SerializeField] private float minCrowdFactor = 0.3f;
    [Tooltip("Largest enemy group as a fraction of the player's crowd")]
    [SerializeField] private float maxCrowdFactor = 0.6f;

    [Header("Approach")]
    [SerializeField] private float engageDistance = 8f;
    [SerializeField] private float moveSpeed = 5f;

    [Header("Combat")]
    [Tooltip("How close a player capsule and enemy capsule must be to annihilate each other")]
    [SerializeField] private float contactDistance = 0.4f;
    [SerializeField] private float destroyDelay = 0.2f;
    [SerializeField] private bool destroyWhenDefeated = true;

    public bool IsEncounterActive => encounterStarted && !battleResolved;

    private bool encounterStarted;
    private bool battleResolved;
    private int encounterId;
    private PlayerMovement playerMovement;
    private int crowdCountAtSpawn;
    private int enemyCountAtSpawn;

    private readonly List<Vector3> playerPositions = new List<Vector3>();
    private readonly List<Vector3> enemyPositions = new List<Vector3>();
    private readonly List<(float distSqr, int player, int enemy)> _contactPairs = new List<(float, int, int)>();
    private readonly HashSet<int> _usedPlayers = new HashSet<int>();
    private readonly HashSet<int> _usedEnemies = new HashSet<int>();
    private readonly List<int> _removePlayers = new List<int>();
    private readonly List<int> _removeEnemies = new List<int>();

    private static readonly Comparison<(float distSqr, int, int)> ByDistAscending =
        (a, b) => a.distSqr.CompareTo(b.distSqr);
    private static readonly Comparison<int> ByIndexDescending = (a, b) => b.CompareTo(a);

    private void Awake()
    {
        encounterId = ++nextEncounterId;
        AutoAssignReferences();
    }

    private void Reset()
    {
        enemyCrowd = GetComponent<EnemyCrowdController>();
        AutoAssignReferences();
    }

    private void Start()
    {
        MatchScaleToPlayer();

        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            Transform spawn = spawnPoints[Random.Range(0, spawnPoints.Length)];
            if (spawn != null) { transform.position = spawn.position; transform.rotation = spawn.rotation; }
        }

        if (enemyCrowd != null)
        {
            crowdCountAtSpawn = playerCrowd != null ? playerCrowd.CombatantCount : 0;
            enemyCountAtSpawn = DecideEnemyCount();
            enemyCrowd.SetCloneCount(enemyCountAtSpawn);
        }
    }

    private int DecideEnemyCount()
    {
        // Prefer the real-time balance director when present.
        GameBalanceDirector director = GameBalanceDirector.Instance;
        if (director != null && director.IsBalancingActive)
            return director.GetEnemyCount();

        if (!scaleToPlayerCrowd)
            return Random.Range(minEnemyCount, maxEnemyCount + 1);

        int playerCrowdCount = playerCrowd != null ? playerCrowd.CombatantCount : 0;
        float factor = Random.Range(minCrowdFactor, maxCrowdFactor);
        int scaled = Mathf.RoundToInt(playerCrowdCount * factor);
        return Mathf.Clamp(scaled, minEnemyCount, maxEnemyCount);
    }

    private void Update()
    {
        if (battleResolved || enemyCrowd == null || playerTarget == null || playerCrowd == null) return;

        // If the player has pulled past the enemy, release the encounter so the player never
        // stays stuck at encounter speed. Without this the slowdown can leak forever.
        if (encounterStarted && playerTarget.position.z - transform.position.z > engageDistance)
        {
            FinishBattle();
            return;
        }

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > engageDistance * engageDistance) return;

        if (!encounterStarted) StartEncounter();

        // Enemy charges in; the player keeps advancing too (see PlayerMovement encounter speed),
        // so the two crowds meet in the middle and grind through each other.
        ChargeTowardPlayer();

        // First-contact removal: any touching player/enemy capsule pair annihilates instantly.
        ResolveContacts();

        if (playerCrowd.CombatantCount <= 0 || enemyCrowd.CloneCount <= 0)
            FinishBattle();
    }

    private void ChargeTowardPlayer()
    {
        if (moveSpeed <= 0f) return;

        Vector3 target = playerTarget.position;
        target.y = transform.position.y;

        transform.position = Vector3.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);

        Vector3 lookDir = target - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(lookDir);
    }

    private void ResolveContacts()
    {
        playerCrowd.FillClonePositions(playerPositions);
        enemyCrowd.FillClonePositions(enemyPositions);

        if (playerPositions.Count == 0 || enemyPositions.Count == 0) return;

        float contactSqr = contactDistance * contactDistance;

        _contactPairs.Clear();
        for (int p = 0; p < playerPositions.Count; p++)
        {
            for (int e = 0; e < enemyPositions.Count; e++)
            {
                Vector3 delta = playerPositions[p] - enemyPositions[e];
                delta.y = 0f;
                float ds = delta.sqrMagnitude;
                if (ds <= contactSqr)
                    _contactPairs.Add((ds, p, e));
            }
        }

        if (_contactPairs.Count == 0) return;

        _contactPairs.Sort(ByDistAscending);

        _usedPlayers.Clear();
        _usedEnemies.Clear();
        _removePlayers.Clear();
        _removeEnemies.Clear();

        foreach (var (_, p, e) in _contactPairs)
        {
            if (_usedPlayers.Contains(p) || _usedEnemies.Contains(e)) continue;
            _usedPlayers.Add(p);
            _usedEnemies.Add(e);
            _removePlayers.Add(p);
            _removeEnemies.Add(e);
        }

        // Remove highest indices first so swap-with-last doesn't shift pending indices.
        _removePlayers.Sort(ByIndexDescending);
        _removeEnemies.Sort(ByIndexDescending);

        foreach (int p in _removePlayers)
        {
            Vector3 impact = p < playerPositions.Count ? playerPositions[p] : transform.position;
            playerCrowd.TryRemoveCloneAt(p, impact);
        }

        foreach (int e in _removeEnemies)
        {
            Vector3 impact = e < enemyPositions.Count ? enemyPositions[e] : playerTarget.position;
            enemyCrowd.TryRemoveCloneAt(e, impact);
        }
    }

    private void FinishBattle()
    {
        if (battleResolved) return;
        battleResolved = true;

        bool enemyDefeated = enemyCrowd == null || enemyCrowd.CloneCount <= 0;
        bool playerDefeated = playerCrowd == null || playerCrowd.CombatantCount <= 0;

        GameBalanceDirector.Instance?.ReportBattleResult(
            crowdCountAtSpawn,
            enemyCountAtSpawn,
            playerCrowd != null ? playerCrowd.CombatantCount : 0);

        if (playerDefeated)
            playerMovement?.StopAfterDefeat();

        EndEncounter();

        if (enemyDefeated && destroyWhenDefeated)
            Destroy(gameObject, destroyDelay);
    }

    private void StartEncounter()
    {
        encounterStarted = true;
        playerMovement?.BeginEnemyEncounter(encounterId);
    }

    private void EndEncounter()
    {
        if (!encounterStarted) return;
        encounterStarted = false;
        playerMovement?.EndEnemyEncounter(encounterId);
        playerCrowd?.ClearEnemyEncounterTarget();
        enemyCrowd?.ClearEncounterTarget();
    }

    private void AutoAssignReferences()
    {
        if (enemyCrowd == null) enemyCrowd = GetComponent<EnemyCrowdController>();

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            var found = new List<Transform>();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.name.StartsWith("EnemyPosition")) found.Add(child);
            }
            if (found.Count > 0) spawnPoints = found.ToArray();
        }

        if (playerCrowd == null) playerCrowd = FindAnyObjectByType<CrowdController>();

        if (playerTarget == null || playerMovement == null)
        {
            playerMovement = FindAnyObjectByType<PlayerMovement>();
            if (playerMovement != null) playerTarget = playerMovement.transform;
        }
    }

    private void MatchScaleToPlayer()
    {
        if (playerTarget == null) return;

        Vector3 desiredScale = playerTarget.lossyScale;
        Transform parentTransform = transform.parent;

        transform.localScale = parentTransform != null
            ? new Vector3(
                SafeDivide(desiredScale.x, parentTransform.lossyScale.x),
                SafeDivide(desiredScale.y, parentTransform.lossyScale.y),
                SafeDivide(desiredScale.z, parentTransform.lossyScale.z))
            : desiredScale;

        enemyCrowd?.SetCloneBaseScale(desiredScale);
    }

    private float SafeDivide(float value, float divisor)
    {
        return Mathf.Abs(divisor) < 0.0001f ? value : value / divisor;
    }

    private void OnValidate()
    {
        minEnemyCount = Mathf.Max(1, minEnemyCount);
        maxEnemyCount = Mathf.Max(minEnemyCount, maxEnemyCount);
        minCrowdFactor = Mathf.Max(0f, minCrowdFactor);
        maxCrowdFactor = Mathf.Max(minCrowdFactor, maxCrowdFactor);
        engageDistance = Mathf.Max(0f, engageDistance);
        moveSpeed = Mathf.Max(0f, moveSpeed);
        contactDistance = Mathf.Max(0.01f, contactDistance);
    }

    private void OnDestroy()
    {
        EndEncounter();
    }
}
