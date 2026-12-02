using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public enum GooGooRunStage : byte { SearchDumpster, CollectLoot, Regroup, Complete, Caught }

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(BoxCollider))]
public sealed class SharedNestZone : NetworkBehaviour
{
    [SerializeField] private TMP_Text scoreLabel;
    [SerializeField, Min(1)] private int missionTargetScore = 250;
    public readonly NetworkVariable<int> teamScore = new();
    public readonly NetworkVariable<GooGooRunStage> missionStage = new();
    public readonly NetworkVariable<int> pigeonsAtNest = new();
    internal int MissionTargetScore => missionTargetScore;
    internal NetworkDumpster MissionDumpster { get; private set; }
    private BoxCollider zone;
    private float nextMissionCheck;

    public override void OnNetworkSpawn()
    {
        zone = GetComponent<BoxCollider>();
        MissionDumpster = FindAnyObjectByType<NetworkDumpster>();
        nextMissionCheck = 0;
        teamScore.OnValueChanged += UpdateLabel;
        UpdateLabel(0, teamScore.Value);
    }

    public override void OnNetworkDespawn() => teamScore.OnValueChanged -= UpdateLabel;

    private void UpdateLabel(int previous, int current)
    {
        if (scoreLabel) scoreLabel.text = $"팀 점수 {current:N0}";
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsSpawned || !IsServer) return;
        var loot = other.GetComponentInParent<NetworkLootItem>();
        if (!loot || !loot.TryCollectServer()) return;
        teamScore.Value += loot.Score;
        loot.FinishCollectionServer();
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || Time.unscaledTime < nextMissionCheck) return;
        nextMissionCheck = Time.unscaledTime + .15f;
        RefreshMissionServer();
    }

    private void RefreshMissionServer()
    {
        if (missionStage.Value is GooGooRunStage.Complete or GooGooRunStage.Caught) return;

        int count = 0;
        int caught = 0;
        int returned = 0;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            if (!client.PlayerObject) continue;
            if (!client.PlayerObject.TryGetComponent(out PigeonPlayerController pigeon)) continue;
            count++;
            if (pigeon.isCaptured.Value) caught++;
            else if (IsInside(pigeon.transform.position + Vector3.up * .45f)) returned++;
        }
        pigeonsAtNest.Value = returned;
        if (count > 0 && caught == count)
        {
            missionStage.Value = GooGooRunStage.Caught;
            return;
        }

        if (MissionDumpster && !MissionDumpster.isOpened.Value)
            missionStage.Value = GooGooRunStage.SearchDumpster;
        else if (teamScore.Value < missionTargetScore)
            missionStage.Value = GooGooRunStage.CollectLoot;
        else
            missionStage.Value = count > 0 && returned == count ? GooGooRunStage.Complete : GooGooRunStage.Regroup;
    }

    private bool IsInside(Vector3 point)
    {
        Vector3 local = zone.transform.InverseTransformPoint(point) - zone.center;
        Vector3 half = zone.size * .5f;
        return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
    }
}
