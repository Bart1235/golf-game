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

    public bool hasSwungThisTurn = false;

    private Dictionary<ulong, float> playerScores = new Dictionary<ulong, float>();
    private Dictionary<ulong, float> playerBestDistances = new Dictionary<ulong, float>();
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
        if (readyButton != null) readyButton.onClick.AddListener(OnReadyButtonClicked);
        if (startGameButton != null) startGameButton.onClick.AddListener(OnStartGameButtonClicked);
        if (leaveButton != null) leaveButton.onClick.AddListener(LeaveRoom);
    }

    public override void OnNetworkSpawn()
    {
        currentTurnPlayerId.OnValueChanged += (prev, current) => UpdateAllBallsVisibility();
        currentRound.OnValueChanged += (prev, current) => UpdateAllBallsVisibility();

        NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnect;

        if (IsServer)
        {
            HandleClientConnected(NetworkManager.ServerClientId);
        }
        else
        {
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            if (startGameButton != null) startGameButton.gameObject.SetActive(false);
        }
    }

    public override void OnNetworkDespawn()
    {
        currentTurnPlayerId.OnValueChanged -= (prev, current) => UpdateAllBallsVisibility();
        currentRound.OnValueChanged -= (prev, current) => UpdateAllBallsVisibility();

        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnect;
        }
    }

    public void OpenLobby(string joinCode)
    {
        roomJoinCode = joinCode;
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        if (joinCodeText != null) joinCodeText.text = $"ROOM CODE: {joinCode}";
        if (startGameButton != null) startGameButton.gameObject.SetActive(true);
    }

    private void HandleClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        if (!turnOrderList.Contains(clientId))
        {
            turnOrderList.Add(clientId);
            playerScores[clientId] = 0f;
            playerReadyStatus[clientId] = false;
            RefreshLobbyUI();
        }
    }

    private void HandleClientDisconnect(ulong clientId)
    {
        if (!IsServer && (clientId == 0 || clientId == NetworkManager.Singleton.LocalClientId))
        {
            Debug.Log("[系統] 與伺服器(Host)失去連線，返回開始畫面！");
            LeaveRoom();
            return;
        }

        if (!IsServer) return;

        if (turnOrderList.Contains(clientId))
        {
            bool wasCurrentTurn = (currentTurnPlayerId.Value == clientId);
            int disconnectedIndex = turnOrderList.IndexOf(clientId);

            turnOrderList.Remove(clientId);
            playerScores.Remove(clientId);
            playerReadyStatus.Remove(clientId);

            if (playerBalls.ContainsKey(clientId))
            {
                if (playerBalls[clientId] != null) playerBalls[clientId].gameObject.GetComponent<NetworkObject>().Despawn();
                playerBalls.Remove(clientId);
            }

            RefreshLobbyUI();

            if (currentGameState.Value == GameState.Playing)
            {
                if (turnOrderList.Count <= 1)
                {
                    EndGameByScore();
                    return;
                }

                if (wasCurrentTurn)
                {
                    int nextIndex = disconnectedIndex % turnOrderList.Count;
                    if (nextIndex == 0 && disconnectedIndex > 0)
                    {
                        if (currentRound.Value >= maxRounds)
                        {
                            EndGameByScore();
                            return;
                        }
                        currentRound.Value++;
                    }

                    currentTurnPlayerId.Value = turnOrderList[nextIndex];
                    hasSwungThisTurn = false;
                    SpawnBallForPlayer(currentTurnPlayerId.Value);
                }
            }
        }
    }

    private void OnReadyButtonClicked() => ToggleReadyServerRpc();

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
        UpdateLobbyUIClientRpc(roomJoinCode, listStr, readyCount == turnOrderList.Count);
    }

    [ClientRpc]
    private void UpdateLobbyUIClientRpc(string code, string listStr, bool allReady)
    {
        if (joinCodeText != null && !string.IsNullOrEmpty(code)) joinCodeText.text = $"ROOM CODE: {code}\n";
        if (playerListText != null) playerListText.text = listStr;
        if (IsServer && startGameButton != null) startGameButton.interactable = allReady;
    }

    private void OnStartGameButtonClicked()
    {
        if (IsServer) StartGame();
    }

    private void StartGame()
    {
        foreach (var client in NetworkManager.Singleton.ConnectedClients.Values)
        {
            if (client.PlayerObject == null) continue;
            NetworkPlayerController controller = client.PlayerObject.GetComponent<NetworkPlayerController>();
            if (controller != null) controller.shotControlsLocked.Value = false;
        }

        currentGameState.Value = GameState.Playing;
        currentRound.Value = 1;
        hasSwungThisTurn = false;
        currentTurnPlayerId.Value = turnOrderList[0];
        Debug.Log($"[系統] 第 {currentRound.Value} 回合開始，輪到玩家 {currentTurnPlayerId.Value + 1} 擊球！\n{GenerateLeaderboardString()}");

        SpawnBallForPlayer(currentTurnPlayerId.Value);
        StartGameClientRpc();
    }

    [ClientRpc]
    private void StartGameClientRpc()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
    }

    private void SpawnBallForPlayer(ulong clientId)
    {
        if (playerBalls.ContainsKey(clientId) && playerBalls[clientId] != null) return;
        int playerIndex = turnOrderList.IndexOf(clientId);
        GameObject selectedPrefab = ballPrefabs[playerIndex % ballPrefabs.Length];
        Vector3 spawnPos = teeStartPoint != null ? teeStartPoint.position : new Vector3(0, 1, 0);
        GameObject newBall = Instantiate(selectedPrefab, spawnPos, Quaternion.identity);
        NetworkObject netObj = newBall.GetComponent<NetworkObject>();
        netObj.SpawnWithOwnership(clientId);
        Rigidbody ballRb = newBall.GetComponent<Rigidbody>();
        ballRb.velocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;
        ballRb.isKinematic = false;
        playerBalls[clientId] = ballRb;

        UpdateAllBallsVisibility();
    }

    public Rigidbody GetPlayerBall(ulong clientId)
    {
        if (playerBalls.TryGetValue(clientId, out Rigidbody rb))
        {
            if (rb != null) return rb;
            else playerBalls.Remove(clientId);
        }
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

    private void UpdateAllBallsVisibility()
    {
        ulong activePlayerId = currentTurnPlayerId.Value;
        int round = currentRound.Value;

        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if (netObj.gameObject.name.Contains("ball") || netObj.gameObject.name.Contains("Ball"))
            {
                bool isMyTurn = (netObj.OwnerClientId == activePlayerId);
                bool shouldBeSolid = (round >= 2) || isMyTurn;

                // 顯示永遠開啟，不隱藏
                MeshRenderer[] renderers = netObj.GetComponentsInChildren<MeshRenderer>();
                foreach (var r in renderers) r.enabled = true;

                Collider[] colliders = netObj.GetComponentsInChildren<Collider>();
                foreach (var c in colliders) c.enabled = shouldBeSolid;

                Rigidbody rb = netObj.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    if (!shouldBeSolid)
                    {
                        rb.isKinematic = true;
                        rb.velocity = Vector3.zero;
                    }
                    else
                    {
                        rb.isKinematic = false;
                    }
                }
            }
        }
    }

    public void CheckAllBallsStoppedAndNextTurn()
    {
        if (!IsServer || IsGameOver) return;

        if (!hasSwungThisTurn) return;

        foreach (var rb in playerBalls.Values)
        {
            if (rb != null)
            {
                GolfBallPhysicsTest physics = rb.GetComponent<GolfBallPhysicsTest>();
                if (physics != null && physics.IsBallMoving())
                {
                    Debug.Log($"[系統] 場上還有球在移動，等待中...");
                    return;
                }
            }
        }

        NextTurn();
    }

    public void NextTurn()
    {
        if (!IsServer || turnOrderList.Count == 0 || IsGameOver) return;

        if (NetworkManager.Singleton.ConnectedClients.TryGetValue(currentTurnPlayerId.Value, out var currentClient) &&
            currentClient.PlayerObject != null)
        {
            NetworkPlayerController controller = currentClient.PlayerObject.GetComponent<NetworkPlayerController>();
            if (controller != null) controller.shotControlsLocked.Value = false;
        }

        hasSwungThisTurn = false;

        int currentIndex = turnOrderList.IndexOf(currentTurnPlayerId.Value);
        int nextIndex = (currentIndex + 1) % turnOrderList.Count;

        bool isNewRound = false;

        if (nextIndex == 0)
        {
            if (currentRound.Value >= maxRounds)
            {
                EndGameByScore();
                return;
            }
            currentRound.Value++;
            isNewRound = true;
        }

        currentTurnPlayerId.Value = turnOrderList[nextIndex];

        if (isNewRound)
        {
            Debug.Log($"[系統] 第 {currentRound.Value} 回合開始，輪到玩家 {currentTurnPlayerId.Value + 1} 擊球！\n{GenerateLeaderboardString()}");
        }
        else
        {
            Debug.Log($"[系統] 輪到玩家 {currentTurnPlayerId.Value + 1} 擊球！");
        }

        SpawnBallForPlayer(currentTurnPlayerId.Value);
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
        GameOverClientRpc(winnerId, true, GenerateLeaderboardString());
        StartCoroutine(ResetToLobbyRoutine());
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (IsGameOver) return;
        currentGameState.Value = GameState.GameOver;
        GameOverClientRpc(winnerId, false, GenerateLeaderboardString());
        StartCoroutine(ResetToLobbyRoutine());
    }

    public void CalculateScore(ulong strikerId, ulong targetBallId, float beforeDist, float afterDist, bool isDirectHit)
    {
        if (!IsServer || IsGameOver) return;

        if (!isDirectHit) return;

        if (strikerId == targetBallId)
        {
            if (!playerBestDistances.ContainsKey(strikerId))
                playerBestDistances[strikerId] = beforeDist;

            if (afterDist < playerBestDistances[strikerId])
            {
                playerScores[strikerId] += (playerBestDistances[strikerId] - afterDist);
                playerBestDistances[strikerId] = afterDist;
            }
        }
        else
        {
            if (afterDist > beforeDist)
            {
                float distanceDiff = afterDist - beforeDist;
                playerScores[strikerId] -= distanceDiff;
            }
        }
    }

    private string GenerateLeaderboardString()
    {
        if (playerScores.Count == 0) return "No Data";
        var sortedScores = playerScores.OrderByDescending(x => x.Value).ToList();
        string leaderboard = " Leaderboard \n";
        for (int i = 0; i < sortedScores.Count; i++)
        {
            leaderboard += $"Rank {i + 1} - Player {sortedScores[i].Key + 1} : {sortedScores[i].Value:F2} Pts\n";
        }
        return leaderboard;
    }

    [ClientRpc]
    private void GameOverClientRpc(ulong winnerId, bool isTimeOut, string leaderboardStr)
    {
        if (isTimeOut) Debug.Log($"Timeout! Player {winnerId + 1} wins!\n\n{leaderboardStr}");
        else Debug.Log($"Hole In! Player {winnerId + 1} wins!\n\n{leaderboardStr}");
    }

    private IEnumerator ResetToLobbyRoutine()
    {
        yield return new WaitForSeconds(5f);
        foreach (var rb in playerBalls.Values)
        {
            if (rb != null) rb.gameObject.GetComponent<NetworkObject>().Despawn();
        }
        playerBalls.Clear();
        var keys = new List<ulong>(playerScores.Keys);
        foreach (var key in keys)
        {
            playerScores[key] = 0f;
            playerReadyStatus[key] = false;
        }
        playerBestDistances.Clear();
        currentGameState.Value = GameState.WaitingInLobby;
        RefreshLobbyUI();
        ReturnToLobbyClientRpc();
    }

    [ClientRpc]
    private void ReturnToLobbyClientRpc()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        playerBalls.Clear();
    }

    public void LeaveRoom()
    {
        NetworkManager.Singleton.Shutdown();
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        StartScreenUI startUI = FindObjectOfType<StartScreenUI>();
        if (startUI != null) startUI.ShowStartScreen();
    }
}
