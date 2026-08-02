using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    [Header("生成設定")]
    public GameObject ballPrefab;
    public Transform teeStartPoint;

    public Dictionary<ulong, Rigidbody> playerBalls = new Dictionary<ulong, Rigidbody>();

    [Header("回合制設定")]
    public List<ulong> turnOrderList = new List<ulong>();

    public NetworkVariable<ulong> currentTurnPlayerId = new NetworkVariable<ulong>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public override void OnNetworkSpawn()
    {
        // 監聽回合改變事件 (當伺服器換人時，所有客戶端都會觸發此事件來切換隱身)
        currentTurnPlayerId.OnValueChanged += OnTurnChanged;

        // 監聽新物件生成事件 (解決晚加入的玩家，或剛生成的球沒有被正確隱身的問題)
        NetworkManager.Singleton.SpawnManager.OnSpawned += OnObjectSpawned;

        if (IsServer)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
        }
    }

    public override void OnNetworkDespawn()
    {
        currentTurnPlayerId.OnValueChanged -= OnTurnChanged;

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager != null)
        {
            NetworkManager.Singleton.SpawnManager.OnSpawned -= OnObjectSpawned;
        }

        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
        }
    }

    private void HandleClientConnected(ulong clientId)
    {
        // 如果這個玩家 ID 已經有球了就直接中斷避免生成第二顆
        if (playerBalls.ContainsKey(clientId)) return;

        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);
        GameObject newBall = Instantiate(ballPrefab, spawnPos, Quaternion.identity);

        NetworkObject netObj = newBall.GetComponent<NetworkObject>();

        //將這顆球的所有權賦予給該連線玩家
        netObj.SpawnWithOwnership(clientId);

        Rigidbody ballRb = newBall.GetComponent<Rigidbody>();
        ballRb.velocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;

        playerBalls[clientId] = ballRb;
        turnOrderList.Add(clientId);

        if (turnOrderList.Count == 1)
        {
            currentTurnPlayerId.Value = clientId;
        }

        Debug.Log($"[伺服器] 玩家 {clientId} 加入。當前回合玩家: {currentTurnPlayerId.Value}");
    }

    public Rigidbody GetPlayerBall(ulong clientId)
    {
        // 優先從字典找 (Server 端通常會直接命中)
        if (playerBalls.TryGetValue(clientId, out Rigidbody rb))
            return rb;

        // 如果字典裡沒有，就從網路生成清單中掃描並緩存
        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            // 確保抓到的是球
            if (netObj.OwnerClientId == clientId && (netObj.gameObject.name.Contains("ball") || netObj.gameObject.name.Contains("Ball")))
            {
                playerBalls[clientId] = netObj.GetComponent<Rigidbody>();
                return playerBalls[clientId];
            }
        }
        return null;
    }

    private void OnTurnChanged(ulong previousTurnId, ulong currentTurnId)
    {
        UpdateAllBallsVisibility(currentTurnId);
    }

    private void OnObjectSpawned(NetworkObject spawnedObject)
    {
        if (spawnedObject.gameObject.name.Contains("ball") || spawnedObject.gameObject.name.Contains("Ball"))
        {
            UpdateAllBallsVisibility(currentTurnPlayerId.Value);
        }
    }

    private void UpdateAllBallsVisibility(ulong activePlayerId)
    {
        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if (netObj.gameObject.name.Contains("ball") || netObj.gameObject.name.Contains("Ball"))
            {
                bool isMyTurn = (netObj.OwnerClientId == activePlayerId);

                // 控制網格顯示 (使用 GetComponentsInChildren 確保有子物件模型也能隱藏)
                MeshRenderer[] renderers = netObj.GetComponentsInChildren<MeshRenderer>();
                foreach (var r in renderers) r.enabled = isMyTurn;

                // 控制碰撞體 (關閉碰撞器以防物理擠壓)
                Collider[] colliders = netObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.enabled = isMyTurn;
            }
        }
    }

    public void NextTurn()
    {
        if (!IsServer || turnOrderList.Count == 0) return;

        int currentIndex = turnOrderList.IndexOf(currentTurnPlayerId.Value);
        int nextIndex = (currentIndex + 1) % turnOrderList.Count;

        currentTurnPlayerId.Value = turnOrderList[nextIndex];
        Debug.Log($"[回合結束] 現在輪到玩家 {currentTurnPlayerId.Value} 打擊！");
    }
}
