using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
public sealed class GooGooSession : MonoBehaviour
{
    [SerializeField] private SharedNestZone nest;
    [SerializeField] private NetworkBirdCage cage;
    private readonly Vector3[] spawns =
    {
        new(-4, 0, -6), new(-2, 0, -6), new(0, 0, -6), new(2, 0, -6)
    };
    private NetworkManager manager;
    private UnityTransport transport;
    private Camera lobbyCamera;
    private string address = "127.0.0.1";
    private string status;
    private GUIStyle labelStyle;
    private GUIStyle centerStyle;
    private Font uiFont;
    private PigeonHandGrabber localHands;
    private PigeonPlayerController localPlayer;
    private Camera playerCamera;
    private string interactionHint;
    private float nextHintRefresh;
    private bool reloadAfterShutdown;

    private void Awake()
    {
        Application.runInBackground = true;
        manager = GetComponent<NetworkManager>();
        transport = GetComponent<UnityTransport>();
        manager.NetworkConfig ??= new NetworkConfig();
        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback = Approve;
        manager.OnClientDisconnectCallback += OnDisconnected;

        lobbyCamera = new GameObject("GooGoo lobby camera").AddComponent<Camera>();
        lobbyCamera.transform.SetParent(transform, false);
        lobbyCamera.transform.SetPositionAndRotation(new Vector3(0, 20, -19), Quaternion.Euler(46, 0, 0));
        lobbyCamera.depth = -10;
        uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 15);
    }

    private void LateUpdate()
    {
        if (reloadAfterShutdown && !manager.IsListening && !manager.ShutdownInProgress)
        {
            reloadAfterShutdown = false;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
            {
                SceneManager.LoadScene(scene.buildIndex);
                Destroy(gameObject);
                return;
            }
        }
        var player = manager.IsConnectedClient ? manager.LocalClient.PlayerObject : null;
        lobbyCamera.enabled = !player;
        if (!player)
        {
            localHands = null;
            localPlayer = null;
            playerCamera = null;
            interactionHint = null;
            return;
        }
        if (!localHands || localHands.NetworkObject != player)
        {
            localHands = player.GetComponent<PigeonHandGrabber>();
            localPlayer = player.GetComponent<PigeonPlayerController>();
            playerCamera = player.GetComponentInChildren<Camera>();
            nextHintRefresh = 0;
        }
        if (localHands && Time.unscaledTime >= nextHintRefresh)
        {
            nextHintRefresh = Time.unscaledTime + .12f;
            interactionHint = localHands.GetInteractionHint();
        }
    }

    private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.Approved = manager.ConnectedClients.Count < spawns.Length;
        response.CreatePlayerObject = response.Approved;
        response.Position = spawns[(int)(request.ClientNetworkId % (ulong)spawns.Length)];
        if (!response.Approved) response.Reason = "GooGoo supports up to four players including the host.";
    }

    private void OnDisconnected(ulong clientId)
    {
        if (clientId == manager.LocalClientId || !manager.IsServer)
            status = string.IsNullOrEmpty(manager.DisconnectReason) ? "Disconnected." : manager.DisconnectReason;
    }

    private void OnGUI()
    {
        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            if (uiFont) labelStyle.font = uiFont;
            centerStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleCenter };
        }
        GUILayout.BeginArea(new Rect(12, 12, Mathf.Min(350, Screen.width - 24), 184));
        GUILayout.BeginVertical(GUI.skin.box);
        if (!manager.IsListening)
        {
            GUILayout.Label("GooGoo · 골목 비둘기단", labelStyle);
            GUILayout.Label("첫 순찰  /  쓰레기통 → 전리품 → 둥지", labelStyle);
            address = GUILayout.TextField(address, 64);
            if (GUILayout.Button("Host"))
            {
                transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
                status = manager.StartHost() ? "" : "Unable to start host.";
            }
            if (GUILayout.Button("Join"))
            {
                transport.SetConnectionData(address.Trim(), 7777);
                status = manager.StartClient() ? "Connecting…" : "Unable to start client.";
            }
        }
        else
        {
            if (!manager.IsConnectedClient) GUILayout.Label("Connecting…");
            if (nest && nest.IsSpawned) DrawMission();
            if (GUILayout.Button(manager.IsHost ? "End run" : "Disconnect"))
            {
                reloadAfterShutdown = true;
                manager.Shutdown();
            }
        }
        if (!manager.IsListening && !string.IsNullOrEmpty(status)) GUILayout.Label(status);
        GUILayout.EndVertical();
        GUILayout.EndArea();

        if (!manager.IsConnectedClient) return;
        if (!string.IsNullOrEmpty(interactionHint))
        {
            float width = Mathf.Min(420f, Screen.width - 24f);
            var prompt = new Rect((Screen.width - width) * .5f, Screen.height - 76f, width, 37f);
            GUI.Box(prompt, GUIContent.none);
            GUI.Label(prompt, interactionHint, centerStyle);
        }
        if (localPlayer && localPlayer.MaxStamina > 0f)
        {
            float ratio = Mathf.Clamp01(localPlayer.Stamina / localPlayer.MaxStamina);
            var bar = new Rect(16, Screen.height - 45, Mathf.Min(212f, Screen.width - 32f), 26);
            GUI.Box(bar, GUIContent.none);
            var saved = GUI.color;
            GUI.color = new Color(.38f, .78f, .36f);
            GUI.DrawTexture(new Rect(bar.x + 2, bar.y + 2, (bar.width - 4) * ratio, bar.height - 4), Texture2D.whiteTexture);
            GUI.color = saved;
            GUI.Label(bar, $"스태미나 {Mathf.CeilToInt(localPlayer.Stamina)} / {Mathf.RoundToInt(localPlayer.MaxStamina)}", centerStyle);
        }
        DrawWaypoint();
    }

    private void DrawMission()
    {
        var stage = nest.missionStage.Value;
        bool dumpsterOpened = stage != GooGooRunStage.SearchDumpster;
        bool scoreReached = nest.teamScore.Value >= nest.MissionTargetScore;
        GUILayout.Label(stage == GooGooRunStage.Complete ? "첫 순찰 완료" :
            stage == GooGooRunStage.Caught ? "첫 순찰 실패 · 전원 포획" : "첫 순찰", labelStyle);
        if (stage != GooGooRunStage.Caught)
        {
            GUILayout.Label(dumpsterOpened ? "완료 · 쓰레기통 뒤지기" : "1  쓰레기통 뒤지기  [E 길게]", labelStyle);
            GUILayout.Label($"{(scoreReached ? "완료" : "2")} · 둥지에 전리품 반납  {nest.teamScore.Value}/{nest.MissionTargetScore}", labelStyle);
            if (stage == GooGooRunStage.Regroup)
                GUILayout.Label($"3  전원 둥지 복귀  ·  현재 {nest.pigeonsAtNest.Value}명", labelStyle);
        }
        if (cage && cage.IsSpawned && cage.HasPrisoner && stage != GooGooRunStage.Caught)
            GUILayout.Label($"동료 포획 · 구출 {cage.rescueProgress.Value:P0}", labelStyle);
    }

    private void DrawWaypoint()
    {
        if (!playerCamera || !nest || !nest.IsSpawned || !localHands) return;
        var stage = nest.missionStage.Value;
        if (stage is GooGooRunStage.Complete or GooGooRunStage.Caught) return;
        bool rescuing = cage && cage.IsSpawned && cage.HasPrisoner;
        bool dumpster = stage == GooGooRunStage.SearchDumpster && nest.MissionDumpster;
        var target = rescuing ? cage.transform : dumpster ? nest.MissionDumpster.transform : nest.transform;
        string label = rescuing ? "동료가 갇힌 새장" : dumpster ? "쓰레기통" : "공유 둥지";
        Vector3 position = target.position + Vector3.up * 1.5f;
        Vector3 screen = playerCamera.WorldToScreenPoint(position);
        if (screen.z <= 0) return;
        float x = Mathf.Clamp(screen.x, 76f, Screen.width - 76f);
        float y = Mathf.Clamp(Screen.height - screen.y, 42f, Screen.height - 112f);
        float distance = Vector3.Distance(localHands.transform.position, target.position);
        var marker = new Rect(x - 75f, y - 16f, 150f, 32f);
        GUI.Box(marker, GUIContent.none);
        GUI.Label(marker, $"{label}  {distance:0}m", centerStyle);
    }

    private void OnDestroy()
    {
        if (manager) manager.OnClientDisconnectCallback -= OnDisconnected;
        if (uiFont) Destroy(uiFont);
    }
}
