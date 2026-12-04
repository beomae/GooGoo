using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(BoxCollider))]
public sealed class NetworkDumpster : NetworkBehaviour
{
    [SerializeField] private List<GameObject> lootPrefabs = new();
    [SerializeField] private NetworkLootItem foodPrefab;
    [SerializeField] private Transform lid;
    [SerializeField] private Transform handle;
    [SerializeField] private Transform lootExit;
    [SerializeField] private Vector3 openLidEuler = new(-105, 0, 0);

    public readonly NetworkVariable<float> openProgress = new();
    public readonly NetworkVariable<bool> isOpened = new(false);
    private PigeonHandGrabber opener;
    private float lastHold;
    private Quaternion closedRotation;

    internal Vector3 HandlePosition => handle ? handle.position : transform.position;

    private void Awake()
    {
        if (lid) closedRotation = lid.localRotation;
    }

    public override void OnNetworkSpawn()
    {
        isOpened.OnValueChanged += ApplyLid;
        ApplyLid(false, isOpened.Value);
    }

    public override void OnNetworkDespawn()
    {
        isOpened.OnValueChanged -= ApplyLid;
        opener = null;
        ApplyLid(true, false);
    }

    internal void RefreshOpenServer(PigeonHandGrabber hand, bool holding)
    {
        if (!IsSpawned || !IsServer || isOpened.Value) return;
        if (!holding)
        {
            if (opener == hand) ResetHold();
            return;
        }

        if ((opener && opener != hand) || !hand.CanRescue(HandlePosition)) return;
        opener = hand;
        lastHold = Time.unscaledTime;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || isOpened.Value) return;
        if (!opener || !opener.CanRescue(HandlePosition) || Time.unscaledTime - lastHold > 0.5f)
        {
            if (opener || openProgress.Value > 0) ResetHold();
            return;
        }

        openProgress.Value = Mathf.MoveTowards(openProgress.Value, 1, Time.deltaTime / 2f);
        if (openProgress.Value < 1) return;
        opener = null;
        isOpened.Value = true;
        SpawnLootServer();
    }

    private void ResetHold()
    {
        opener = null;
        openProgress.Value = 0;
    }

    private void ApplyLid(bool previous, bool opened)
    {
        if (lid) lid.localRotation = closedRotation * (opened ? Quaternion.Euler(openLidEuler) : Quaternion.identity);
    }

    private void SpawnLootServer()
    {
        var valid = lootPrefabs.FindAll(prefab => prefab && prefab.TryGetComponent(out NetworkObject _) &&
            prefab.TryGetComponent(out NetworkLootItem _) && NetworkManager.NetworkConfig.Prefabs.Contains(prefab));
        if (valid.Count == 0)
        {
            Debug.LogWarning("Dumpster requires a registered loot prefab.", this);
            return;
        }

        Vector3 origin = lootExit ? lootExit.position : transform.position + Vector3.up;
        int count = Random.Range(2, 5);
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = transform.right * ((i - (count - 1) * 0.5f) * 0.28f);
            var item = Instantiate(valid[Random.Range(0, valid.Count)], origin + offset, transform.rotation);
            item.GetComponent<NetworkObject>().Spawn();
            Vector3 impulse = transform.forward * Random.Range(2f, 4f) + Vector3.up * Random.Range(2.8f, 5f)
                + transform.right * Random.Range(-1.5f, 1.5f);
            item.GetComponent<Rigidbody>().AddForce(impulse, ForceMode.VelocityChange);
        }
        if (!foodPrefab || !NetworkManager.NetworkConfig.Prefabs.Contains(foodPrefab.gameObject)) return;
        var food = Instantiate(foodPrefab, origin + Vector3.up * .38f, transform.rotation);
        food.NetworkObject.Spawn();
        food.GetComponent<Rigidbody>().AddForce(transform.forward * 3f + Vector3.up * 3f, ForceMode.VelocityChange);
    }
}
