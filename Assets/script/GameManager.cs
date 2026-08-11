using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    public enum GameState { WaitingInLobby, Playing, GameOver }
    public NetworkVariable<GameState> currentGameState = new NetworkVariable<GameState>(GameState.WaitingInLobby);

    [Header("遊戲設定")]
    public GameObject[] ballPrefabs;
    public Transform teeStartPoint;
    public Transform targetHole;
    public int maxRounds = 10;
    public Dictionary<ulong, Rigidbody> playerBalls = new Dictionary<ulong, Rigidbody>();

    [Header("大廳 (Lobby) UI 設定")]
    public GameObject lobbyPanel;
    public TMP_Text joinCodeText;
    public TMP_Text playerListText;
    public Button readyButton;
    public Button startGameButton;
    public Button leaveButton;

    [Header("回合制設定")]
    public List<ulong> turnOrderList = new List<ulong>();
    public NetworkVariable<int> currentRound = new NetworkVariable<int>(1);
    public NetworkVariable<ulong> currentTurnPlayerId = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Dictionary<ulong, float> playerScores = new Dictionary<ulong, float>();
    private Dictionary<ulong, float> playerBestDistances = new Dictionary<ulong, float>();

    // 紀錄大廳中玩家的準備狀態 (僅 Server 端維護)
    private Dictionary<ulong, bool> playerReadyStatus = new Dictionary<ulong, bool>();
    private string roomJoinCode = "";

    public bool IsGameOver => currentGameState.Value == GameState.GameOver || currentGameState.Value == GameState.WaitingInLobby;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(false);

        // 綁定大廳按鈕事件
        if (readyButton != null) readyButton.onClick.AddListener(OnReadyButtonClicked);
        if (startGameButton != null) startGameButton.onClick.AddListener(OnStartGameButtonClicked);
        if (leaveButton != null) leaveButton.onClick.AddListener(LeaveRoom);
    }

    public override void OnNetworkSpawn()
    {
        currentTurnPlayerId.OnValueChanged += OnTurnChanged;
        currentRound.OnValueChanged += OnRoundChanged;

        if (IsServer)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnect;

            // 房主自己加入
            HandleClientConnected(NetworkManager.ServerClientId);
        }
        else
        {
            // Client 端連線成功後開啟大廳
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            if (startGameButton != null) startGameButton.gameObject.SetActive(false); // Client 不能按開始
        }
    }

    public override void OnNetworkDespawn()
    {
        currentTurnPlayerId.OnValueChanged -= OnTurnChanged;
        currentRound.OnValueChanged -= OnRoundChanged;

        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnect;
        }
    }

    // 由 StartScreenUI 呼叫 (僅限 Host)
    public void OpenLobby(string joinCode)
    {
        roomJoinCode = joinCode;
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        if (joinCodeText != null) joinCodeText.text = $"ROOMCODE : {joinCode}";
        if (startGameButton != null) startGameButton.gameObject.SetActive(true);
    }

    private void HandleClientConnected(ulong clientId)
    {
        if (!turnOrderList.Contains(clientId))
        {
            turnOrderList.Add(clientId);
            playerScores[clientId] = 0f;
            playerReadyStatus[clientId] = false;

            RefreshLobbyUI();
            Debug.Log($"[伺服器] 玩家 {clientId + 1} 加入大廳。");
        }
    }

    private void HandleClientDisconnect(ulong clientId)
    {
        if (turnOrderList.Contains(clientId))
        {
            turnOrderList.Remove(clientId);
            playerScores.Remove(clientId);
            playerReadyStatus.Remove(clientId);

            // 如果玩家在遊戲中斷線，把他的球刪掉
            if (playerBalls.ContainsKey(clientId))
            {
                if (playerBalls[clientId] != null) playerBalls[clientId].gameObject.GetComponent<NetworkObject>().Despawn();
                playerBalls.Remove(clientId);
            }

            RefreshLobbyUI();
            Debug.Log($"[伺服器] 玩家 {clientId + 1} 離開了房間。");
        }
    }

    // =============== 大廳 UI 同步系統 ===============

    private void OnReadyButtonClicked()
    {
        ToggleReadyServerRpc();
    }

    [ServerRpc(RequireOwnership = false)]
    private void ToggleReadyServerRpc(ServerRpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        if (playerReadyStatus.ContainsKey(clientId))
        {
            playerReadyStatus[clientId] = !playerReadyStatus[clientId];
            RefreshLobbyUI();
        }
    }

    private void RefreshLobbyUI()
    {
        if (!IsServer) return;

        string listStr = "PlayerList:\n\n";
        int readyCount = 0;

        foreach (var id in turnOrderList)
        {
            bool isReady = playerReadyStatus.ContainsKey(id) && playerReadyStatus[id];
            if (isReady) readyCount++;

            string readyMark = isReady ? "<color=#00FF00>[Ready]</color>" : "<color=#FF0000>[X]</color>";
            string hostMark = (id == NetworkManager.ServerClientId) ? " (Host)" : "";
            listStr += $"Player{id + 1}{hostMark} {readyMark}\n";
        }

        bool allReady = (readyCount == turnOrderList.Count);

        // 將最新的 UI 資訊廣播給所有玩家
        UpdateLobbyUIClientRpc(roomJoinCode, listStr, allReady);
    }

    [ClientRpc]
    private void UpdateLobbyUIClientRpc(string code, string listStr, bool allReady)
    {
        if (joinCodeText != null && !string.IsNullOrEmpty(code))
        {
            joinCodeText.text = $"ROOM CODE:{code}\n";
        }

        if (playerListText != null)
        {
            playerListText.text = listStr;
        }

        // 如果全部人都準備好了，房主的開始按鈕才會亮起
        if (IsServer && startGameButton != null)
        {
            startGameButton.interactable = allReady;
        }
    }

    // =============== 遊戲流程控制 ===============

    private void OnStartGameButtonClicked()
    {
        if (IsServer) StartGame();
    }

    private void StartGame()
    {
        currentGameState.Value = GameState.Playing;
        currentRound.Value = 1;
        currentTurnPlayerId.Value = turnOrderList[0];

        // 幫大家生成球
        foreach (var id in turnOrderList)
        {
            SpawnBallForPlayer(id);
        }

        StartGameClientRpc();
        Debug.Log($"[系統] 遊戲開始！現在輪到玩家 {turnOrderList[0] + 1} 打擊！");
    }

    [ClientRpc]
    private void StartGameClientRpc()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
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
    }

    public Rigidbody GetPlayerBall(ulong clientId)
    {
        if (playerBalls.TryGetValue(clientId, out Rigidbody rb)) return rb;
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
        if (!IsServer || turnOrderList.Count == 0 || IsGameOver) return;

        int currentIndex = turnOrderList.IndexOf(currentTurnPlayerId.Value);
        int nextIndex = (currentIndex + 1) % turnOrderList.Count;

        if (nextIndex == 0)
        {
            if (currentRound.Value >= maxRounds)
            {
                EndGameByScore();
                return;
            }
            currentRound.Value++;
        }

        currentTurnPlayerId.Value = turnOrderList[nextIndex];
        Debug.Log($"[回合結束] 現在輪到玩家 {currentTurnPlayerId.Value + 1} 打擊！");
    }

    private void EndGameByScore()
    {
        if (IsGameOver) return;
        currentGameState.Value = GameState.GameOver;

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
        string finalLeaderboard = GenerateLeaderboardString();
        GameOverClientRpc(winnerId, true, finalLeaderboard);
        StartCoroutine(ResetToLobbyRoutine());
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (IsGameOver) return;
        currentGameState.Value = GameState.GameOver;

        string finalLeaderboard = GenerateLeaderboardString();
        GameOverClientRpc(winnerId, false, finalLeaderboard);
        StartCoroutine(ResetToLobbyRoutine());
    }

    public void CalculateScore(ulong strikerId, ulong targetBallId, float beforeDist, float afterDist)
    {
        if (!IsServer || IsGameOver) return;

        float distanceDiff = beforeDist - afterDist;
        if (strikerId == targetBallId)
        {
            if (!playerBestDistances.ContainsKey(strikerId)) playerBestDistances[strikerId] = beforeDist;

            if (afterDist < playerBestDistances[strikerId])
            {
                float validProgress = playerBestDistances[strikerId] - afterDist;
                playerScores[strikerId] += validProgress;
                playerBestDistances[strikerId] = afterDist;
            }
        }
        else
        {
            if (distanceDiff < 0) playerScores[strikerId] += distanceDiff;
        }
    }

    private string GenerateLeaderboardString()
    {
        if (playerScores.Count == 0) return "目前無分數資料";
        var sortedScores = playerScores.OrderByDescending(x => x.Value).ToList();
        string leaderboard = "🏆 【當前排名與分數】 🏆\n";
        for (int i = 0; i < sortedScores.Count; i++)
        {
            leaderboard += $"第 {i + 1} 名 - 玩家 {sortedScores[i].Key + 1} : {sortedScores[i].Value:F2} 分\n";
        }
        return leaderboard;
    }

    [ClientRpc]
    private void GameOverClientRpc(ulong winnerId, bool isTimeOut, string leaderboardStr)
    {
        if (isTimeOut) Debug.Log($"遊戲結束！{maxRounds} 回合已滿，經比分結算，【玩家 {winnerId + 1}】獲得勝利！\n\n{leaderboardStr}");
        else Debug.Log($"遊戲結束！【玩家 {winnerId + 1}】率先進洞，獲得勝利！\n\n{leaderboardStr}");
    }

    // 遊戲結束後，自動返回大廳的流程
    private IEnumerator ResetToLobbyRoutine()
    {
        Debug.Log("[系統] 5 秒後將回到大廳...");
        yield return new WaitForSeconds(5f);

        // 1. 刪除所有場上的球
        foreach (var rb in playerBalls.Values)
        {
            if (rb != null) rb.gameObject.GetComponent<NetworkObject>().Despawn();
        }
        playerBalls.Clear();

        // 2. 分數歸零，並把所有人的「準備狀態」取消
        var keys = new List<ulong>(playerScores.Keys);
        foreach (var key in keys)
        {
            playerScores[key] = 0f;
            playerReadyStatus[key] = false;
        }
        playerBestDistances.Clear();

        // 3. 切換狀態回大廳，並更新 UI
        currentGameState.Value = GameState.WaitingInLobby;
        RefreshLobbyUI();
        ReturnToLobbyClientRpc();
    }

    [ClientRpc]
    private void ReturnToLobbyClientRpc()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
    }

    // 退出房間功能
    public void LeaveRoom()
    {
        NetworkManager.Singleton.Shutdown();

        if (lobbyPanel != null) lobbyPanel.SetActive(false);

        // 重新顯示首頁 StartScreen
        StartScreenUI startUI = FindObjectOfType<StartScreenUI>();
        if (startUI != null) startUI.ShowStartScreen();
    }
}
