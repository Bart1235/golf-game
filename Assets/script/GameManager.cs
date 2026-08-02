using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    [Header("生成設定")]
    public GameObject ballPrefab;
    public Transform teeStartPoint;
    public Transform targetHole;

    public Dictionary<ulong, Rigidbody> playerBalls = new Dictionary<ulong, Rigidbody>();

    [Header("回合制設定")]
    public List<ulong> turnOrderList = new List<ulong>();

    public NetworkVariable<int> currentRound = new NetworkVariable<int>(1);

    public NetworkVariable<ulong> currentTurnPlayerId = new NetworkVariable<ulong>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    // 玩家分數板 (正分=靠近，負分=扣分)
    private Dictionary<ulong, float> playerScores = new Dictionary<ulong, float>();

    // 歷史最近距離紀錄 (高水位線防刷分機制)
    private Dictionary<ulong, float> playerBestDistances = new Dictionary<ulong, float>();

    private bool isGameOver = false;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public override void OnNetworkSpawn()
    {
        // 監聽回合改變事件 (當伺服器換人時，所有客戶端都會觸發此事件來切換隱身)
        currentTurnPlayerId.OnValueChanged += OnTurnChanged;
        currentRound.OnValueChanged += OnRoundChanged;

        if (IsServer)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
        }
    }

    public override void OnNetworkDespawn()
    {
        currentTurnPlayerId.OnValueChanged -= OnTurnChanged;
        currentRound.OnValueChanged -= OnRoundChanged;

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
        playerScores[clientId] = 0f;

        if (turnOrderList.Count == 1)
        {
            currentTurnPlayerId.Value = clientId;
        }

        Debug.Log($"[伺服器] 玩家 {clientId} 加入。當前回合玩家: {currentTurnPlayerId.Value}");

        UpdateAllBallsVisibility();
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

    private void OnTurnChanged(ulong previousTurnId, ulong currentTurnId) => UpdateAllBallsVisibility();
    private void OnRoundChanged(int previousRound, int newRound) => UpdateAllBallsVisibility();

    private void UpdateAllBallsVisibility()
    {
        ulong activePlayerId = currentTurnPlayerId.Value;
        int round = currentRound.Value;

        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if (netObj.gameObject.name.Contains("ball") || netObj.gameObject.name.Contains("Ball"))
            {
                bool isMyTurn = (netObj.OwnerClientId == activePlayerId);
                bool shouldBeVisibleAndSolid = (round >= 2) || isMyTurn;

                // 控制網格顯示 (使用 GetComponentsInChildren 確保有子物件模型也能隱藏)
                MeshRenderer[] renderers = netObj.GetComponentsInChildren<MeshRenderer>();
                foreach (var r in renderers) r.enabled = shouldBeVisibleAndSolid;

                // 控制碰撞體 (關閉碰撞器以防物理擠壓)
                Collider[] colliders = netObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.enabled = shouldBeVisibleAndSolid;
            }
        }
    }

    public void NextTurn()
    {
        if (!IsServer || turnOrderList.Count == 0) return;

        int currentIndex = turnOrderList.IndexOf(currentTurnPlayerId.Value);
        int nextIndex = (currentIndex + 1) % turnOrderList.Count;

        if (nextIndex == 0)
        {
            currentRound.Value++;
            Debug.Log($"[系統] 進入第 {currentRound.Value} 回合！大亂鬥開始！");
        }

        currentTurnPlayerId.Value = turnOrderList[nextIndex];
        Debug.Log($"[回合結束] 現在輪到玩家 {currentTurnPlayerId.Value} 打擊！");
    }

    public void CalculateScore(ulong strikerId, ulong targetBallId, float beforeDist, float afterDist)
    {
        if (!IsServer || isGameOver) return;

        float distanceDiff = beforeDist - afterDist;

        if (strikerId == targetBallId)
        {
            // 如果這是該玩家的第一桿，把起點設定為他的歷史最近距離
            if (!playerBestDistances.ContainsKey(strikerId))
            {
                playerBestDistances[strikerId] = beforeDist;
            }

            // 打自己的球：高水位線機制 (只獎勵突破歷史最近距離的進度)
            if (afterDist < playerBestDistances[strikerId])
            {
                float validProgress = playerBestDistances[strikerId] - afterDist;
                playerScores[strikerId] += validProgress;
                playerBestDistances[strikerId] = afterDist; // 更新歷史紀錄

                Debug.Log($"[計分] 玩家 {strikerId} 突破個人紀錄！有效推進 {validProgress:F2}。目前總分: {playerScores[strikerId]:F2}");
            }
            else
            {
                Debug.Log($"[計分] 玩家 {strikerId} 未突破歷史最近距離 ({playerBestDistances[strikerId]:F2})，本次打擊視為還債/無效推進，不加分。");
            }
        }
        else
        {
            // 打別人的球：打遠離洞口就扣分 (因為 distanceDiff 是負的，所以用 += 就是扣分)
            if (distanceDiff < 0)
            {
                playerScores[strikerId] += distanceDiff;
                Debug.Log($"[計分] 玩家 {strikerId} 惡意擊退別人的球，遭到懲罰！扣除 {Mathf.Abs(distanceDiff):F2} 分。目前總分: {playerScores[strikerId]:F2}");
            }
        }
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (isGameOver) return;
        isGameOver = true;

        // 廣播給所有人，遊戲結束
        GameOverClientRpc(winnerId);
    }

    [ClientRpc]
    private void GameOverClientRpc(ulong winnerId)
    {
        Debug.Log($"遊戲結束！玩家 {winnerId} 率先進洞，獲得勝利！");
        // 這裡可以呼叫 UI 顯示勝利畫面
    }
}
