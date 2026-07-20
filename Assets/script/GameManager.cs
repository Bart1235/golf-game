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

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
            // 刪除舊版的手動呼叫，並依賴系統的 Callback
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
        }
    }

    private void HandleClientConnected(ulong clientId)
    {
        // 防呆：如果這個玩家 ID 已經有球了，就直接中斷，避免生成第二顆
        if (playerBalls.ContainsKey(clientId)) return;

        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);
        GameObject newBall = Instantiate(ballPrefab, spawnPos, Quaternion.identity);

        NetworkObject netObj = newBall.GetComponent<NetworkObject>();

        // 【重要修改】將這顆球的所有權賦予給該連線玩家，而非預設的伺服器
        netObj.SpawnWithOwnership(clientId);

        Rigidbody ballRb = newBall.GetComponent<Rigidbody>();
        playerBalls[clientId] = ballRb;

        Debug.Log($"[伺服器] 玩家 {clientId} 加入，已生成對應的高爾夫球。目前場上總球數: {playerBalls.Count}");
    }
}
