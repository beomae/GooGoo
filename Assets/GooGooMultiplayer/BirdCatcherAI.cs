using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(NavMeshAgent))]
public sealed class BirdCatcherAI : NetworkBehaviour
{
    private enum State { Patrol, Investigate, Chase, Stunned }

    [SerializeField] private Transform[] patrolPoints = System.Array.Empty<Transform>();
    [SerializeField] private NetworkBirdCage[] cages = System.Array.Empty<NetworkBirdCage>();
    [SerializeField] private LayerMask obstructionMask = 1;
    [SerializeField] private float sightDistance = 12f;
    [SerializeField, Range(1, 180)] private float sightAngle = 115f;
    [SerializeField] private float catchDistance = 1.5f;
    [SerializeField] private float patrolSpeed = 3.2f;
    [SerializeField] private float chaseSpeed = 6.2f;
    [SerializeField] private float investigateSeconds = 5f;
    [SerializeField] private Transform stunVisual;
    [SerializeField] private CatcherTrap trapPrefab;
    public readonly NetworkVariable<bool> isStunned = new();

    private NavMeshAgent agent;
    private State state;
    private Quaternion uprightRotation;
    private PigeonPlayerController forcedTarget;
    private PigeonPlayerController chaseTarget;
    private Vector3 lastSeenPosition;
    private Vector3 noisePosition;
    private float lastSeenAt;
    private float forcedUntil;
    private float stunnedUntil;
    private float investigateUntil;
    private float nextDecision;
    private float nextTrap;
    private int waypoint;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (stunVisual) uprightRotation = stunVisual.localRotation;
        agent.enabled = false;
    }

    public override void OnNetworkSpawn()
    {
        isStunned.OnValueChanged += ApplyStun;
        ApplyStun(false, isStunned.Value);
        if (!IsServer) return;
        forcedTarget = chaseTarget = null;
        state = State.Patrol;
        nextTrap = Time.time + 15f;
        agent.enabled = true;
        NetworkLootItem.OnNoiseEmitted += HearNoise;
    }

    public override void OnNetworkDespawn()
    {
        isStunned.OnValueChanged -= ApplyStun;
        ApplyStun(true, false);
        NetworkLootItem.OnNoiseEmitted -= HearNoise;
        agent.enabled = false;
    }

    private void HearNoise(Vector3 position, float radius)
    {
        if ((position - transform.position).sqrMagnitude > radius * radius || state is State.Chase or State.Stunned) return;
        Investigate(position);
    }

    private void Investigate(Vector3 position)
    {
        state = State.Investigate;
        noisePosition = position;
        investigateUntil = Time.time + investigateSeconds;
        chaseTarget = null;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || !agent.isOnNavMesh || Time.time < nextDecision) return;
        if (state == State.Stunned)
        {
            if (Time.time < stunnedUntil) return;
            agent.isStopped = false;
            state = State.Patrol;
            isStunned.Value = false;
        }

        nextDecision = Time.time + 0.1f;
        bool forced = IsAvailable(forcedTarget) && Time.time < forcedUntil && !IsDisguised(forcedTarget);
        var target = forced ? forcedTarget : FindVisiblePlayer();
        if (target)
        {
            if (chaseTarget != target || CanSee(target)) lastSeenAt = Time.time;
            chaseTarget = target;
            lastSeenPosition = target.transform.position;
            state = State.Chase;
            agent.speed = chaseSpeed;
            if (CanCapture(target))
            {
                foreach (var cage in cages)
                {
                    if (!cage || !cage.TryCaptureServer(target)) continue;
                    forcedTarget = chaseTarget = null;
                    state = State.Patrol;
                    agent.ResetPath();
                    return;
                }
            }
            SetDestination(lastSeenPosition);
            return;
        }

        if (state == State.Chase && IsAvailable(chaseTarget) && !IsDisguised(chaseTarget) &&
            Time.time - lastSeenAt < 1f)
        {
            agent.speed = chaseSpeed;
            SetDestination(lastSeenPosition);
            return;
        }

        if (state == State.Chase) Investigate(lastSeenPosition);
        agent.speed = patrolSpeed;
        if (state == State.Investigate && Time.time < investigateUntil)
        {
            SetDestination(noisePosition);
            return;
        }

        state = State.Patrol;
        PlaceTrapWhenReady();
        if (patrolPoints.Length == 0) { agent.ResetPath(); return; }
        if (!patrolPoints[waypoint] ||
            Vector3.Distance(transform.position, patrolPoints[waypoint].position) <= Mathf.Max(0.5f, agent.stoppingDistance))
            waypoint = (waypoint + 1) % patrolPoints.Length;
        if (patrolPoints[waypoint]) SetDestination(patrolPoints[waypoint].position);
    }

    private void PlaceTrapWhenReady()
    {
        if (Time.time < nextTrap || !trapPrefab ||
            !NetworkManager.NetworkConfig.Prefabs.Contains(trapPrefab.gameObject)) return;
        nextTrap = Time.time + 15f;
        int count = 0;
        Vector3 position = transform.position + transform.forward * 0.9f;
        foreach (var trap in FindObjectsByType<CatcherTrap>())
        {
            if (!trap.IsSpawned || trap.NetworkManager != NetworkManager) continue;
            if (++count >= 3 || (trap.transform.position - position).sqrMagnitude < 2.25f) return;
        }
        if (!NavMesh.SamplePosition(position, out var hit, 1f, agent.areaMask)) return;
        var placed = Instantiate(trapPrefab, hit.position + Vector3.up * 0.025f, Quaternion.identity);
        placed.NetworkObject.Spawn();
    }

    internal static void RedirectNearbyServer(PigeonPlayerController player, float radius)
    {
        foreach (var catcher in FindObjectsByType<BirdCatcherAI>())
        {
            if (!catcher.IsSpawned || !catcher.IsServer || catcher.NetworkManager != player.NetworkManager ||
                (catcher.transform.position - player.transform.position).sqrMagnitude > radius * radius) continue;
            catcher.forcedTarget = player;
            catcher.forcedUntil = Time.time + 5f;
            catcher.nextDecision = 0;
            if (catcher.state == State.Stunned || !catcher.agent.isOnNavMesh) continue;
            catcher.chaseTarget = player;
            catcher.lastSeenAt = Time.time;
            catcher.lastSeenPosition = player.transform.position;
            catcher.state = State.Chase;
            catcher.agent.speed = catcher.chaseSpeed;
            catcher.SetDestination(player.transform.position);
        }
    }

    internal static void ObserveDisguiseServer(PigeonPlayerController player, PigeonDisguise disguise)
    {
        foreach (var catcher in FindObjectsByType<BirdCatcherAI>())
        {
            if (!catcher.IsSpawned || !catcher.IsServer || catcher.NetworkManager != player.NetworkManager ||
                catcher.state == State.Stunned) continue;
            bool tracking = catcher.chaseTarget == player;
            if (catcher.CanSee(player) || (tracking && Time.time - catcher.lastSeenAt < 1f))
            {
                disguise.RevealServer();
                return;
            }
        }
        foreach (var catcher in FindObjectsByType<BirdCatcherAI>())
        {
            if (!catcher.IsSpawned || !catcher.IsServer || catcher.NetworkManager != player.NetworkManager) continue;
            if (catcher.forcedTarget == player) catcher.forcedTarget = null;
            if (catcher.chaseTarget == player && catcher.state != State.Stunned)
                catcher.Investigate(catcher.lastSeenPosition);
        }
    }

    internal bool TryStunServer(float duration = 2.5f)
    {
        if (!IsSpawned || !IsServer || state == State.Stunned || !agent.isOnNavMesh) return false;
        stunnedUntil = Time.time + duration;
        state = State.Stunned;
        agent.isStopped = true;
        isStunned.Value = true;
        return true;
    }

    private void ApplyStun(bool previous, bool stunned)
    {
        if (stunVisual)
            stunVisual.localRotation = uprightRotation * (stunned ? Quaternion.Euler(0, 0, 90f) : Quaternion.identity);
    }

    private void SetDestination(Vector3 position)
    {
        if (NavMesh.SamplePosition(position, out var hit, 3f, agent.areaMask)) agent.SetDestination(hit.position);
    }

    private bool CanCapture(PigeonPlayerController player)
    {
        Vector3 position = player.transform.position;
        return (transform.position - position).sqrMagnitude <= catchDistance * catchDistance &&
            Mathf.Abs(transform.position.y - position.y) <= 0.65f &&
            NavMesh.SamplePosition(position, out var ground, 0.65f, agent.areaMask) &&
            Mathf.Abs(ground.position.y - position.y) <= 0.45f && HasClearSight(player);
    }

    private bool HasClearSight(PigeonPlayerController player) =>
        !Physics.Linecast(transform.position + Vector3.up * 1.2f, player.transform.position + Vector3.up * 0.5f,
            obstructionMask, QueryTriggerInteraction.Ignore);

    private bool CanSee(PigeonPlayerController player)
    {
        Vector3 offset = player.transform.position - transform.position;
        return offset.sqrMagnitude <= sightDistance * sightDistance &&
            Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(offset, Vector3.up)) <= sightAngle * 0.5f &&
            HasClearSight(player);
    }

    private static bool IsAvailable(PigeonPlayerController player) => player && player.IsSpawned && !player.isCaptured.Value;

    private static bool IsDisguised(PigeonPlayerController player) =>
        player.TryGetComponent(out PigeonDisguise disguise) && disguise.isDisguised.Value;

    private PigeonPlayerController FindVisiblePlayer()
    {
        PigeonPlayerController nearest = null;
        float distance = sightDistance * sightDistance;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            if (!client.PlayerObject || !client.PlayerObject.TryGetComponent(out PigeonPlayerController player) ||
                !IsAvailable(player) || IsDisguised(player)) continue;
            float candidate = (player.transform.position - transform.position).sqrMagnitude;
            if (candidate >= distance || !CanSee(player)) continue;
            distance = candidate;
            nearest = player;
        }
        return nearest;
    }
}
