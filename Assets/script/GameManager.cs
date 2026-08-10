using UnityEngine;
using Unity.Netcode;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    [Header("遊戲設定")]
    public GameObject[] ballPrefabs;

    public Transform teeStartPoint;
    public Transform targetHole;

    [Tooltip("遊戲的最大回合數，達到此回合數若無人進洞則強制結算比分")]
    public int maxRounds = 10;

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

    // 開放給外部讀取的屬性，讓 PlayerController 知道現在是否在結算畫面
    public bool IsGameOver => isGameOver;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public override void OnNetworkSpawn()
    {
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
        if (!turnOrderList.Contains(clientId))
        {
            turnOrderList.Add(clientId);
            playerScores[clientId] = 0f;

            if (turnOrderList.Count == 1)
            {
                currentTurnPlayerId.Value = clientId;
                SpawnBallForPlayer(clientId);

                // 【新增】明確提示第一回合開始與首位打擊者
                Debug.Log($"[系統] 進入第 1 回合！遊戲開始！\n[系統] 現在輪到玩家 {clientId + 1} 打擊！");
            }

            // 顯示玩家加 1
            Debug.Log($"[伺服器] 玩家 {clientId + 1} 加入房間。目前排序人數: {turnOrderList.Count}");
        }
    }

    private void SpawnBallForPlayer(ulong clientId)
    {
        if (playerBalls.ContainsKey(clientId)) return;

        int playerIndex = turnOrderList.IndexOf(clientId);
        GameObject selectedPrefab = ballPrefabs[playerIndex % ballPrefabs.Length];

        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);

        GameObject newBall = Instantiate(selectedPrefab, spawnPos, Quaternion.identity);

        NetworkObject netObj = newBall.GetComponent<NetworkObject>();
        netObj.SpawnWithOwnership(clientId);

        Rigidbody ballRb = newBall.GetComponent<Rigidbody>();
        ballRb.velocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;
        ballRb.isKinematic = true;

        playerBalls[clientId] = ballRb;

        // 顯示玩家加 1
        Debug.Log($"[伺服器] 為玩家 {clientId + 1} (順位 {playerIndex + 1}) 生成了專屬的高爾夫球！");

        UpdateAllBallsVisibility();
    }

    public Rigidbody GetPlayerBall(ulong clientId)
    {
        if (playerBalls.TryGetValue(clientId, out Rigidbody rb))
            return rb;

        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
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

                MeshRenderer[] renderers = netObj.GetComponentsInChildren<MeshRenderer>();
                foreach (var r in renderers) r.enabled = shouldBeVisibleAndSolid;

                Collider[] colliders = netObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.enabled = shouldBeVisibleAndSolid;
            }
        }
    }

    public void NextTurn()
    {
        if (!IsServer || turnOrderList.Count == 0 || isGameOver) return;

        int currentIndex = turnOrderList.IndexOf(currentTurnPlayerId.Value);
        int nextIndex = (currentIndex + 1) % turnOrderList.Count;

        if (nextIndex == 0)
        {
            if (currentRound.Value >= maxRounds)
            {
                Debug.Log($"[系統] 已達 {maxRounds} 回合上限！準備結算最終比分...");
                EndGameByScore();
                return;
            }

            currentRound.Value++;

            if (currentRound.Value == 2)
            {
                Debug.Log($"[系統] 進入第 {currentRound.Value} 回合！大亂鬥開始！");
            }
            else
            {
                Debug.Log($"[系統] 進入第 {currentRound.Value} 回合！\n{GenerateLeaderboardString()}");
            }
        }

        ulong nextPlayerId = turnOrderList[nextIndex];
        currentTurnPlayerId.Value = nextPlayerId;

        if (!playerBalls.ContainsKey(nextPlayerId))
        {
            SpawnBallForPlayer(nextPlayerId);
        }

        // 顯示玩家加 1
        Debug.Log($"[系統] 現在輪到玩家 {currentTurnPlayerId.Value + 1} 打擊！");
    }

    // 產生排行榜字串的輔助函式
    private string GenerateLeaderboardString()
    {
        if (playerScores.Count == 0) return "目前無分數資料";

        // 將分數字典由大到小排序
        var sortedScores = playerScores.OrderByDescending(x => x.Value).ToList();

        string leaderboard = "🏆 【當前排名與分數】 🏆\n";
        for (int i = 0; i < sortedScores.Count; i++)
        {
            // 顯示玩家加 1
            leaderboard += $"第 {i + 1} 名 - 玩家 {sortedScores[i].Key + 1} : {sortedScores[i].Value:F2} 分\n";
        }
        return leaderboard;
    }

    private void EndGameByScore()
    {
        if (isGameOver) return;
        isGameOver = true;

        ulong winnerId = 0;
        float highestScore = float.MinValue;

        foreach (var kvp in playerScores)
        {
            if (kvp.Value > highestScore)
            {
                highestScore = kvp.Value;
                winnerId = kvp.Key;
            }
        }

        // 將排行榜字串傳遞給所有客戶端
        string finalLeaderboard = GenerateLeaderboardString();
        GameOverClientRpc(winnerId, true, finalLeaderboard);

        StartCoroutine(ResetGameRoutine());
    }

    public void CalculateScore(ulong strikerId, ulong targetBallId, float beforeDist, float afterDist)
    {
        if (!IsServer || isGameOver) return;

        float distanceDiff = beforeDist - afterDist;

        if (strikerId == targetBallId)
        {
            if (!playerBestDistances.ContainsKey(strikerId))
            {
                playerBestDistances[strikerId] = beforeDist;
            }

            if (afterDist < playerBestDistances[strikerId])
            {
                float validProgress = playerBestDistances[strikerId] - afterDist;
                playerScores[strikerId] += validProgress;
                playerBestDistances[strikerId] = afterDist;

                // 顯示玩家加 1
                Debug.Log($"[計分] 玩家 {strikerId + 1} 有效推進 {validProgress:F2}。目前總分: {playerScores[strikerId]:F2}");
            }
            else
            {
                // 顯示玩家加 1
                Debug.Log($"[計分] 玩家 {strikerId + 1} 未突破歷史最近距離 ({playerBestDistances[strikerId]:F2})，本次打擊視為無效推進，不加分。");
            }
        }
        else
        {
            if (distanceDiff < 0)
            {
                playerScores[strikerId] += distanceDiff;
                // 顯示玩家加 1
                Debug.Log($"[計分] 玩家 {strikerId + 1} 擊退別人的球，遭到懲罰！扣除 {Mathf.Abs(distanceDiff):F2} 分。目前總分: {playerScores[strikerId]:F2}");
            }
        }
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (isGameOver) return;
        isGameOver = true;

        // 進洞時也附帶最終排行榜
        string finalLeaderboard = GenerateLeaderboardString();
        GameOverClientRpc(winnerId, false, finalLeaderboard);

        StartCoroutine(ResetGameRoutine());
    }

    // 接收排行榜字串參數並印出
    [ClientRpc]
    private void GameOverClientRpc(ulong winnerId, bool isTimeOut, string leaderboardStr)
    {
        if (isTimeOut)
        {
            // 顯示玩家加 1
            Debug.Log($"遊戲結束！{maxRounds} 回合已滿，經比分結算，【玩家 {winnerId + 1}】獲得勝利！\n\n{leaderboardStr}");
        }
        else
        {
            // 顯示玩家加 1
            Debug.Log($"遊戲結束！【玩家 {winnerId + 1}】率先進洞，獲得勝利！\n\n{leaderboardStr}");
        }
    }

    private IEnumerator ResetGameRoutine()
    {
        Debug.Log("[系統] 5 秒後將清理場地，開始下一局...");

        yield return new WaitForSeconds(5f);

        var keys = new List<ulong>(playerScores.Keys);
        foreach (var key in keys)
        {
            playerScores[key] = 0f;
        }
        playerBestDistances.Clear();

        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);
        foreach (var rb in playerBalls.Values)
        {
            if (rb != null)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.transform.position = spawnPos;
                rb.transform.rotation = Quaternion.identity;
            }
        }

        currentRound.Value = 1;

        if (turnOrderList.Count > 0)
        {
            currentTurnPlayerId.Value = turnOrderList[0];
        }

        isGameOver = false;
        UpdateAllBallsVisibility();

        // 【修改】明確提示新的一局第一回合開始與首位打擊者
        Debug.Log($"[系統] 場地已重置，新的一局正式開始！\n[系統] 進入第 1 回合！遊戲開始！\n[系統] 現在輪到玩家 {turnOrderList[0] + 1} 打擊！");
    }
}
