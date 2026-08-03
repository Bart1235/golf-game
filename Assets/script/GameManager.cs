using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    [Header("遊戲設定")]
    public GameObject ballPrefab;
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
        // 玩家連線時，先只把他們加入名單並初始化分數，不直接生成球
        if (!turnOrderList.Contains(clientId))
        {
            turnOrderList.Add(clientId);
            playerScores[clientId] = 0f;

            // 如果是第一位加入的玩家(通常是 Host)，直接設為當前回合，並先幫他生球
            if (turnOrderList.Count == 1)
            {
                currentTurnPlayerId.Value = clientId;
                SpawnBallForPlayer(clientId);
            }

            Debug.Log($"[伺服器] 玩家 {clientId} 加入房間。目前排序人數: {turnOrderList.Count}");
        }
    }

    // 獨立的生成球函式
    private void SpawnBallForPlayer(ulong clientId)
    {
        if (playerBalls.ContainsKey(clientId)) return;

        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);
        GameObject newBall = Instantiate(ballPrefab, spawnPos, Quaternion.identity);

        NetworkObject netObj = newBall.GetComponent<NetworkObject>();
        netObj.SpawnWithOwnership(clientId);

        Rigidbody ballRb = newBall.GetComponent<Rigidbody>();
        ballRb.velocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;

        // 剛生成時強制鎖死物理，確保不會亂滾
        ballRb.isKinematic = true;

        playerBalls[clientId] = ballRb;

        Debug.Log($"[伺服器] 為玩家 {clientId} 生成了高爾夫球！");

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

        // 當nextIndex回到0代表所有人該回合已結束揮桿
        if (nextIndex == 0)
        {
            // 檢查是否達到最大回合上限
            if (currentRound.Value >= maxRounds)
            {
                Debug.Log($"[系統] 已達 {maxRounds} 回合上限！準備結算最終比分...");
                EndGameByScore();
                return; // 遊戲結束，不再換人
            }

            currentRound.Value++;
            Debug.Log($"[系統] 進入第 {currentRound.Value} 回合！大亂鬥開始！");
        }

        ulong nextPlayerId = turnOrderList[nextIndex];
        currentTurnPlayerId.Value = nextPlayerId;

        // 檢查換到的這名玩家是否已經有球，沒有就立刻生給他
        if (!playerBalls.ContainsKey(nextPlayerId))
        {
            SpawnBallForPlayer(nextPlayerId);
        }

        Debug.Log($"[回合結束] 現在輪到玩家 {currentTurnPlayerId.Value} 打擊！");
    }

    // 透過最高分結算遊戲
    private void EndGameByScore()
    {
        if (isGameOver) return;
        isGameOver = true;

        ulong winnerId = 0;
        float highestScore = float.MinValue;

        // 找出分數最高的玩家
        foreach (var kvp in playerScores)
        {
            if (kvp.Value > highestScore)
            {
                highestScore = kvp.Value;
                winnerId = kvp.Key;
            }
            Debug.Log($"[結算] 玩家 {kvp.Key} 最終得分: {kvp.Value:F2}");
        }

        // 廣播給所有人因回合上限而勝利
        GameOverClientRpc(winnerId, true);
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

                Debug.Log($"[計分] 玩家 {strikerId} 有效推進 {validProgress:F2}。目前總分: {playerScores[strikerId]:F2}");
            }
            else
            {
                Debug.Log($"[計分] 玩家 {strikerId} 未突破歷史最近距離 ({playerBestDistances[strikerId]:F2})，本次打擊視為無效推進，不加分。");
            }
        }
        else
        {
            if (distanceDiff < 0)
            {
                playerScores[strikerId] += distanceDiff;
                Debug.Log($"[計分] 玩家 {strikerId} 擊退別人的球，遭到懲罰！扣除 {Mathf.Abs(distanceDiff):F2} 分。目前總分: {playerScores[strikerId]:F2}");
            }
        }
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (isGameOver) return;
        isGameOver = true;

        // 廣播給所有人標記為率先進洞勝利
        GameOverClientRpc(winnerId, false);
    }

    [ClientRpc]
    private void GameOverClientRpc(ulong winnerId, bool isTimeOut)
    {
        if (isTimeOut)
        {
            Debug.Log($" 遊戲結束！{maxRounds} 回合已滿，經比分結算，【玩家 {winnerId}】獲得勝利！");
        }
        else
        {
            Debug.Log($" 遊戲結束！【玩家 {winnerId}】率先進洞，獲得勝利！");
        }
        // 這裡可以呼叫 UI 顯示勝利畫面
    }
}
