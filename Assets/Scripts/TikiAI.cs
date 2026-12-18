using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Photon.Pun;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(PhotonView))]
public class TikiAI : MonoBehaviourPun
{
    public enum AIState
    {
        Patrol,
        InvestigateSound,
        Chase,
        LungeWindup,
        Lunging,
        Cooldown
    }

    [Header("Random NavMesh Waypoints (Offline & Online)")]
    [SerializeField] private float patrolRadius = 25f;
    [SerializeField] private float minWaypointDistance = 6f;
    [SerializeField] private float minDistanceFromPreviousWaypoint = 6f;
    [SerializeField] private float minDistanceFromRecentWaypoints = 5f;
    [SerializeField] private float patrolSpeed = 3.0f;
    [SerializeField] private float waypointReachDistance = 1.6f;
    [SerializeField] private float waypointForgivenessRadius = 2.5f;
    [SerializeField] private float stuckTimeoutSeconds = 2.5f;
    [SerializeField] private float minMoveDeltaForProgress = 0.25f;
    [SerializeField] private float waitAtWaypointSeconds = 0.6f;
    [SerializeField] private int maxSampleAttempts = 45;
    [SerializeField] private float navMeshSampleRadius = 6f;

    [Header("Hearing & Distance-Scaled Mic Attraction")]
    [Tooltip("Maximum distance (meters) Tiki can hear a player's microphone.")]
    [SerializeField] private float hearingRange = 20f;
    [Tooltip("Base mic threshold (0 to 1) right next to Tiki (distance = 0).")]
    [Range(0.02f, 0.85f)]
    [SerializeField] private float baseCloseVolumeThreshold = 0.20f;
    [Tooltip("Extra mic threshold added at maximum hearingRange (e.g. +0.55 means max range needs ~0.75 volume).")]
    [Range(0f, 0.9f)]
    [SerializeField] private float farRangeExtraThreshold = 0.55f;
    [SerializeField] private float investigateSpeed = 4.0f;
    [SerializeField] private float investigateArriveDistance = 2.0f;
    [SerializeField] private float investigateListenSeconds = 1.5f;
    [Tooltip("Optional: override mic volume in Inspector (0 to 1) for testing. Leave < 0 to read VoiceChatManager.")]
    [SerializeField] private float debugMicVolumeOverride = -1f;
    [SerializeField] private bool enableDebugLogs = false;

    [Header("Detection, Chase & Look-At")]
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float detectionRadius = 10f;
    [SerializeField] private float chaseSpeed = 4.5f;
    [SerializeField] private float facePlayerTurnSpeed = 14f;
    [SerializeField] private float lungeTriggerDistance = 4.5f;

    [Header("Lunge & Damage")]
    [SerializeField] private float lungeWindupSeconds = 0.35f;
    [SerializeField] private float lungeSpeed = 14f;
    [SerializeField] private float lungeDuration = 0.35f;
    [SerializeField] private float lungeCooldownSeconds = 1.5f;
    [SerializeField] private float damageAmount = 20f;
    [SerializeField] private float hitRadius = 1.4f;

    [Header("Optional Animator Parameters")]
    [SerializeField] private Animator animator;
    [SerializeField] private string speedParam = "Speed";
    [SerializeField] private string lungeTriggerParam = "Lunge";

    private NavMeshAgent agent;
    private Collider bodyCollider;
    private PhotonView pv;
    private NavMeshPath reusablePath;

    private AIState currentState = AIState.Patrol;
    private Transform targetPlayer;
    private Vector3 spawnOrigin;
    private Vector3 currentDestination;
    private Vector3 heardSoundPosition;
    private Vector3 previousWaypoint;
    private Vector3 lastProgressPosition;
    private bool hasPreviousWaypoint;
    private bool hasActiveDestination;
    private bool hasSpawnOrigin;

    private readonly List<Vector3> recentWaypoints = new List<Vector3>();
    private const int MaxRecentHistory = 8;

    private float waitTimer;
    private float stuckTimer;
    private float stateTimer;
    private Vector3 lungeDirection;
    private bool hasDealtDamageThisLunge;

    private bool IsOnlineRoomReady =>
        PhotonNetwork.IsConnectedAndReady &&
        PhotonNetwork.InRoom &&
        pv != null &&
        pv.ViewID != 0;

    private bool IsAuthority
    {
        get
        {
            if (!IsOnlineRoomReady)
                return true;

            return PhotonNetwork.IsMasterClient;
        }
    }

    private void Reset()
    {
        EnsureRequiredComponents();
    }

    private void Awake()
    {
        EnsureRequiredComponents();
        reusablePath = new NavMeshPath();
        currentDestination = transform.position;
        heardSoundPosition = transform.position;
        lastProgressPosition = transform.position;
    }

    private void EnsureRequiredComponents()
    {
        agent = GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = gameObject.AddComponent<NavMeshAgent>();

        agent.updatePosition = true;
        agent.updateRotation = true;
        if (agent.stoppingDistance >= waypointReachDistance)
            agent.stoppingDistance = Mathf.Max(0.25f, waypointReachDistance * 0.4f);

        bodyCollider = GetComponent<Collider>();
        if (bodyCollider == null)
        {
            CapsuleCollider capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            capsule.radius = 0.5f;
            capsule.center = new Vector3(0f, 1f, 0f);
            bodyCollider = capsule;
        }

        pv = GetComponent<PhotonView>();
        if (pv == null)
            pv = gameObject.AddComponent<PhotonView>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();
    }

    private void Start()
    {
        EnsureAgentOnNavMesh();

        if (IsAuthority)
        {
            agent.isStopped = false;
            agent.speed = patrolSpeed;
            PickAndBroadcastRandomWaypoint();
        }
    }

    private void EnsureAgentOnNavMesh()
    {
        if (agent == null)
            return;

        if (!agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, Mathf.Max(10f, navMeshSampleRadius * 2f), NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                if (!hasSpawnOrigin)
                {
                    spawnOrigin = hit.position;
                    hasSpawnOrigin = true;
                }
            }
            else if (enableDebugLogs)
            {
                Debug.LogWarning($"[TikiAI] '{name}' is not on a NavMesh near {transform.position}. Bake a NavMesh first.", this);
            }
        }
        else if (!hasSpawnOrigin)
        {
            spawnOrigin = transform.position;
            hasSpawnOrigin = true;
        }
    }

    private void Update()
    {
        UpdateAnimator();

        if (!IsAuthority)
            return;

        EnsureAgentOnNavMesh();

        switch (currentState)
        {
            case AIState.Patrol:
                UpdatePatrol();
                break;
            case AIState.InvestigateSound:
                UpdateInvestigateSound();
                break;
            case AIState.Chase:
                UpdateChase();
                break;
            case AIState.LungeWindup:
                UpdateLungeWindup();
                break;
            case AIState.Lunging:
                UpdateLunging();
                break;
            case AIState.Cooldown:
                UpdateCooldown();
                break;
        }
    }

    private float GetRequiredVolumeAtDistance(float distance)
    {
        float safeRange = Mathf.Max(0.01f, hearingRange);
        float t = Mathf.Clamp01(distance / safeRange);
        // Farther away = higher required volume
        return Mathf.Clamp01(baseCloseVolumeThreshold + (farRangeExtraThreshold * t));
    }

    private float GetPlayerMicVolume(GameObject playerObj)
    {
        if (debugMicVolumeOverride >= 0f)
            return Mathf.Clamp01(debugMicVolumeOverride);

        VoiceChatManager vcm = VoiceChatManager.ActiveInstance;
        if (vcm == null)
            vcm = FindObjectOfType<VoiceChatManager>();

        if (vcm == null)
            return 0f;

        PhotonView playerPv = playerObj.GetComponentInParent<PhotonView>();
        if (IsOnlineRoomReady && playerPv != null && !playerPv.IsMine)
            return 0f;

        return Mathf.Clamp01(vcm.CurrentVolume01);
    }

    private bool TryHearMediumLoudPlayer(out Transform sourcePlayer, out Vector3 soundPos)
    {
        sourcePlayer = null;
        soundPos = transform.position;

        if (hearingRange <= 0.01f)
            return false;

        GameObject[] players = GameObject.FindGameObjectsWithTag(playerTag);
        float bestRatio = 1f;

        foreach (GameObject p in players)
        {
            if (p == null) continue;
            float dist = Vector3.Distance(transform.position, p.transform.position);
            if (dist > hearingRange) continue;

            float micVol = GetPlayerMicVolume(p);
            float requiredVol = GetRequiredVolumeAtDistance(dist);

            if (micVol >= requiredVol && requiredVol > 0.0001f)
            {
                float loudnessExcess = micVol / requiredVol;
                if (loudnessExcess >= bestRatio)
                {
                    bestRatio = loudnessExcess;
                    sourcePlayer = p.transform;
                    soundPos = p.transform.position;
                }
            }
        }

        return sourcePlayer != null;
    }

    private void FaceTargetHorizontally(Vector3 worldTarget, float turnSpeed, bool snap = false)
    {
        Vector3 dir = worldTarget - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude <= 0.0001f)
            return;

        Quaternion desiredRot = Quaternion.LookRotation(dir.normalized);
        if (snap)
            transform.rotation = desiredRot;
        else
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Time.deltaTime * turnSpeed);
    }

    private void UpdatePatrol()
    {
        Transform nearest = FindNearestPlayer(detectionRadius);
        if (nearest != null)
        {
            EnterChase(nearest);
            return;
        }

        if (TryHearMediumLoudPlayer(out Transform heardPlayer, out Vector3 soundPos))
        {
            EnterInvestigateSound(heardPlayer, soundPos);
            return;
        }

        if (!agent.isOnNavMesh)
            return;

        if (!hasActiveDestination)
        {
            PickAndBroadcastRandomWaypoint();
            return;
        }

        agent.isStopped = false;
        agent.speed = patrolSpeed;
        if (!agent.hasPath && !agent.pathPending)
        {
            agent.SetDestination(currentDestination);
        }

        float distToDest = Vector3.Distance(transform.position, currentDestination);
        bool withinReach = (!agent.pathPending && agent.hasPath && agent.remainingDistance <= waypointReachDistance) ||
                           distToDest <= waypointForgivenessRadius;
        bool pathBlockedOrPartial = !agent.pathPending &&
                                    (agent.pathStatus == NavMeshPathStatus.PathInvalid ||
                                     (agent.pathStatus == NavMeshPathStatus.PathPartial && distToDest <= waypointForgivenessRadius * 1.5f));

        float movedSinceCheck = Vector3.Distance(transform.position, lastProgressPosition);
        if (movedSinceCheck >= minMoveDeltaForProgress)
        {
            lastProgressPosition = transform.position;
            stuckTimer = 0f;
        }
        else
        {
            stuckTimer += Time.deltaTime;
        }

        bool isStuck = stuckTimer >= stuckTimeoutSeconds;

        if (withinReach || pathBlockedOrPartial || isStuck)
        {
            if (isStuck || pathBlockedOrPartial)
            {
                stuckTimer = 0f;
                lastProgressPosition = transform.position;
                PickAndBroadcastRandomWaypoint();
                return;
            }

            waitTimer += Time.deltaTime;
            if (waitTimer >= waitAtWaypointSeconds)
            {
                waitTimer = 0f;
                stuckTimer = 0f;
                lastProgressPosition = transform.position;
                PickAndBroadcastRandomWaypoint();
            }
        }
    }

    private void EnterInvestigateSound(Transform heardPlayer, Vector3 soundPos)
    {
        targetPlayer = heardPlayer;
        heardSoundPosition = soundPos;
        currentState = AIState.InvestigateSound;
        hasActiveDestination = true;
        stuckTimer = 0f;
        stateTimer = 0f;
        lastProgressPosition = transform.position;

        if (agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = investigateSpeed;
            if (NavMesh.SamplePosition(soundPos, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
                heardSoundPosition = hit.position;
            agent.SetDestination(heardSoundPosition);
        }
    }

    private void UpdateInvestigateSound()
    {
        Transform nearest = FindNearestPlayer(detectionRadius);
        if (nearest != null)
        {
            EnterChase(nearest);
            return;
        }

        if (TryHearMediumLoudPlayer(out Transform heardPlayer, out Vector3 updatedSoundPos))
        {
            targetPlayer = heardPlayer;
            heardSoundPosition = updatedSoundPos;
            stateTimer = 0f;
            if (agent.isOnNavMesh && NavMesh.SamplePosition(updatedSoundPos, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
            {
                heardSoundPosition = hit.position;
                agent.SetDestination(heardSoundPosition);
            }
        }

        FaceTargetHorizontally(heardSoundPosition, facePlayerTurnSpeed);

        float distToSound = Vector3.Distance(transform.position, heardSoundPosition);
        bool reachedSound = distToSound <= investigateArriveDistance ||
                            (agent.isOnNavMesh && !agent.pathPending && agent.hasPath && agent.remainingDistance <= investigateArriveDistance);

        float movedSinceCheck = Vector3.Distance(transform.position, lastProgressPosition);
        if (movedSinceCheck >= minMoveDeltaForProgress)
        {
            lastProgressPosition = transform.position;
            stuckTimer = 0f;
        }
        else
        {
            stuckTimer += Time.deltaTime;
        }

        if (reachedSound || stuckTimer >= stuckTimeoutSeconds)
        {
            if (agent.isOnNavMesh)
                agent.isStopped = true;

            stateTimer += Time.deltaTime;
            if (stateTimer >= investigateListenSeconds)
            {
                stateTimer = 0f;
                stuckTimer = 0f;
                currentState = AIState.Patrol;
                PickAndBroadcastRandomWaypoint();
            }
        }
    }

    private void EnterChase(Transform player)
    {
        targetPlayer = player;
        currentState = AIState.Chase;
        hasActiveDestination = false;
        stuckTimer = 0f;
        if (agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = chaseSpeed;
        }
        FaceTargetHorizontally(targetPlayer.position, facePlayerTurnSpeed);
    }

    private void PickAndBroadcastRandomWaypoint()
    {
        if (agent == null || !agent.isOnNavMesh)
            return;

        Vector3 chosenPoint = FindDistinctRandomNavMeshWaypoint();
        hasActiveDestination = true;
        stuckTimer = 0f;
        waitTimer = 0f;
        lastProgressPosition = transform.position;

        if (enableDebugLogs)
            Debug.Log($"[TikiAI] '{name}' picked waypoint {chosenPoint} (dist={Vector3.Distance(transform.position, chosenPoint):F1})", this);

        if (IsOnlineRoomReady)
            pv.RPC(nameof(RPC_SetDestination), RpcTarget.All, chosenPoint, patrolSpeed);
        else
            ApplyDestination(chosenPoint, patrolSpeed);
    }

    private Vector3 FindDistinctRandomNavMeshWaypoint()
    {
        Vector3 center = hasSpawnOrigin ? spawnOrigin : transform.position;
        float effectiveMinFromCurrent = Mathf.Min(minWaypointDistance, patrolRadius * 0.5f);
        float effectiveMinFromPrev = Mathf.Min(minDistanceFromPreviousWaypoint, patrolRadius * 0.5f);
        float effectiveMinFromRecent = Mathf.Min(minDistanceFromRecentWaypoints, patrolRadius * 0.45f);

        Vector3 bestValidCandidate = transform.position;
        float bestValidScore = -1f;

        for (int i = 0; i < maxSampleAttempts; i++)
        {
            // Mix sampling around spawnOrigin and around current position so waypoints stay varied
            Vector3 anchor = (i % 2 == 0) ? center : transform.position;
            Vector2 dir2D = Random.insideUnitCircle.normalized;
            if (dir2D.sqrMagnitude < 0.01f)
                dir2D = Vector2.right;

            float distRoll = Random.Range(Mathf.Max(2f, effectiveMinFromCurrent), Mathf.Max(3f, patrolRadius));
            Vector3 candidateRaw = anchor + new Vector3(dir2D.x * distRoll, 0f, dir2D.y * distRoll);

            if (!NavMesh.SamplePosition(candidateRaw, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
                continue;

            Vector3 candidate = hit.position;
            float distFromCurrent = Vector3.Distance(transform.position, candidate);
            if (distFromCurrent < 1.5f)
                continue;

            float distFromPrev = hasPreviousWaypoint
                ? Vector3.Distance(previousWaypoint, candidate)
                : effectiveMinFromPrev + 1f;

            float minRecentDist = float.MaxValue;
            for (int r = 0; r < recentWaypoints.Count; r++)
            {
                float d = Vector3.Distance(recentWaypoints[r], candidate);
                if (d < minRecentDist)
                    minRecentDist = d;
            }

            bool pathValid = agent.CalculatePath(candidate, reusablePath) &&
                             reusablePath.status != NavMeshPathStatus.PathInvalid;
            if (!pathValid)
                continue;

            float score = distFromCurrent + distFromPrev + (recentWaypoints.Count > 0 ? Mathf.Min(minRecentDist, 15f) : 10f);
            if (score > bestValidScore)
            {
                bestValidScore = score;
                bestValidCandidate = candidate;
            }

            bool meetsAllSpacing = distFromCurrent >= effectiveMinFromCurrent &&
                                   distFromPrev >= effectiveMinFromPrev &&
                                   (recentWaypoints.Count == 0 || minRecentDist >= effectiveMinFromRecent);

            if (meetsAllSpacing)
            {
                RecordWaypoint(candidate);
                return candidate;
            }
        }

        if (bestValidScore >= 0f && Vector3.Distance(transform.position, bestValidCandidate) >= 1.5f)
        {
            RecordWaypoint(bestValidCandidate);
            return bestValidCandidate;
        }

        // Last-resort wide angle scan around current position
        for (int angleStep = 0; angleStep < 16; angleStep++)
        {
            float angle = (angleStep / 16f) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            float r = Mathf.Max(3f, patrolRadius * 0.65f);
            Vector3 probe = transform.position + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
            if (NavMesh.SamplePosition(probe, out NavMeshHit hit, navMeshSampleRadius * 2f, NavMesh.AllAreas))
            {
                if (Vector3.Distance(transform.position, hit.position) >= 1.5f &&
                    agent.CalculatePath(hit.position, reusablePath) &&
                    reusablePath.status != NavMeshPathStatus.PathInvalid)
                {
                    RecordWaypoint(hit.position);
                    return hit.position;
                }
            }
        }

        RecordWaypoint(transform.position);
        return transform.position;
    }

    private void RecordWaypoint(Vector3 point)
    {
        previousWaypoint = point;
        hasPreviousWaypoint = true;

        recentWaypoints.Add(point);
        if (recentWaypoints.Count > MaxRecentHistory)
            recentWaypoints.RemoveAt(0);
    }

    [PunRPC]
    private void RPC_SetDestination(Vector3 targetPos, float speed)
    {
        ApplyDestination(targetPos, speed);
    }

    private void ApplyDestination(Vector3 targetPos, float speed)
    {
        currentDestination = targetPos;
        if (agent == null || !agent.isOnNavMesh)
            return;

        agent.updatePosition = true;
        agent.isStopped = false;
        agent.speed = speed;
        agent.SetDestination(currentDestination);
    }

    private void UpdateChase()
    {
        if (targetPlayer == null || Vector3.Distance(transform.position, targetPlayer.position) > detectionRadius * 1.35f)
        {
            targetPlayer = FindNearestPlayer(detectionRadius);
            if (targetPlayer == null)
            {
                if (TryHearMediumLoudPlayer(out Transform heardPlayer, out Vector3 soundPos))
                {
                    EnterInvestigateSound(heardPlayer, soundPos);
                }
                else
                {
                    currentState = AIState.Patrol;
                    PickAndBroadcastRandomWaypoint();
                }
                return;
            }
        }

        FaceTargetHorizontally(targetPlayer.position, facePlayerTurnSpeed);

        if (agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = chaseSpeed;
            agent.SetDestination(targetPlayer.position);
        }

        float dist = Vector3.Distance(transform.position, targetPlayer.position);
        if (dist <= lungeTriggerDistance)
        {
            StartLungeWindup();
        }
    }

    private void StartLungeWindup()
    {
        currentState = AIState.LungeWindup;
        stateTimer = lungeWindupSeconds;
        hasDealtDamageThisLunge = false;

        if (agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        if (targetPlayer != null)
        {
            FaceTargetHorizontally(targetPlayer.position, facePlayerTurnSpeed, snap: true);
            Vector3 lookDir = targetPlayer.position - transform.position;
            lookDir.y = 0f;
            lungeDirection = lookDir.sqrMagnitude > 0.001f ? lookDir.normalized : transform.forward;
        }
        else
        {
            lungeDirection = transform.forward;
        }

        if (IsOnlineRoomReady)
            pv.RPC(nameof(RPC_TriggerLungeAnim), RpcTarget.All);
        else
            TriggerLungeAnim();
    }

    [PunRPC]
    private void RPC_TriggerLungeAnim()
    {
        TriggerLungeAnim();
    }

    private void TriggerLungeAnim()
    {
        if (animator != null && !string.IsNullOrEmpty(lungeTriggerParam))
            animator.SetTrigger(lungeTriggerParam);
    }

    private void UpdateLungeWindup()
    {
        if (targetPlayer != null)
        {
            FaceTargetHorizontally(targetPlayer.position, facePlayerTurnSpeed * 1.4f);
            Vector3 lookDir = targetPlayer.position - transform.position;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
                lungeDirection = lookDir.normalized;
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            if (lungeDirection.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(lungeDirection);

            currentState = AIState.Lunging;
            stateTimer = lungeDuration;
        }
    }

    private void UpdateLunging()
    {
        if (lungeDirection.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(lungeDirection);

        if (agent.isOnNavMesh)
        {
            Vector3 step = lungeDirection * lungeSpeed * Time.deltaTime;
            agent.Move(step);
        }

        if (!hasDealtDamageThisLunge)
        {
            CheckLungeHit();
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            currentState = AIState.Cooldown;
            stateTimer = lungeCooldownSeconds;
        }
    }

    private void CheckLungeHit()
    {
        Collider[] hits = Physics.OverlapSphere(transform.position + transform.forward * 0.6f, hitRadius);
        foreach (Collider col in hits)
        {
            if (col.CompareTag(playerTag))
            {
                hasDealtDamageThisLunge = true;
                ApplyDamageToTarget(col.gameObject);
                break;
            }
        }
    }

    private void ApplyDamageToTarget(GameObject playerObj)
    {
        PlayerHealth health = playerObj.GetComponentInParent<PlayerHealth>();
        if (health != null)
        {
            if (IsOnlineRoomReady && health.photonView != null && health.photonView.ViewID != 0)
            {
                health.photonView.RPC(nameof(PlayerHealth.TakeDamage), RpcTarget.All, damageAmount);
            }
            else
            {
                health.TakeDamage(damageAmount);
            }
        }
        else
        {
            playerObj.SendMessageUpwards("TakeDamage", damageAmount, SendMessageOptions.DontRequireReceiver);
        }
    }

    private void UpdateCooldown()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            if (agent.isOnNavMesh)
                agent.isStopped = false;

            targetPlayer = FindNearestPlayer(detectionRadius);
            if (targetPlayer != null)
            {
                EnterChase(targetPlayer);
            }
            else if (TryHearMediumLoudPlayer(out Transform heardPlayer, out Vector3 soundPos))
            {
                EnterInvestigateSound(heardPlayer, soundPos);
            }
            else
            {
                currentState = AIState.Patrol;
                PickAndBroadcastRandomWaypoint();
            }
        }
    }

    private Transform FindNearestPlayer(float radius)
    {
        GameObject[] players = GameObject.FindGameObjectsWithTag(playerTag);
        Transform best = null;
        float bestDist = radius;

        foreach (GameObject p in players)
        {
            float d = Vector3.Distance(transform.position, p.transform.position);
            if (d <= bestDist)
            {
                bestDist = d;
                best = p.transform;
            }
        }

        return best;
    }

    private void UpdateAnimator()
    {
        if (animator == null || string.IsNullOrEmpty(speedParam))
            return;

        float speed = agent != null ? agent.velocity.magnitude : 0f;
        animator.SetFloat(speedParam, speed);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying && hasSpawnOrigin ? spawnOrigin : transform.position;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(center, patrolRadius);

        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, minWaypointDistance);

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, hearingRange);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, lungeTriggerDistance);

        if (Application.isPlaying)
        {
            if (currentState == AIState.Patrol)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawSphere(currentDestination, 0.35f);
                Gizmos.DrawLine(transform.position, currentDestination);
                Gizmos.color = new Color(0f, 1f, 0f, 0.25f);
                Gizmos.DrawWireSphere(currentDestination, waypointForgivenessRadius);
            }
            else if (currentState == AIState.InvestigateSound)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawSphere(heardSoundPosition, 0.4f);
                Gizmos.DrawLine(transform.position, heardSoundPosition);
            }
        }
    }
}