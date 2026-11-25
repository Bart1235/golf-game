using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using System.Collections.Generic;
using System.Linq;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance;

    public enum GameState { WaitingInLobby, Playing, GameOver }
    public NetworkVariable<GameState> currentGameState = new NetworkVariable<GameState>(GameState.WaitingInLobby);

    [System.Serializable]
    public class MapConfig
    {
        public string mapName = "Map";
        public Transform teeStartPoint;
        public Transform targetHole;
        public Transform lobbyCameraPoint;
    }

    [Header("遊戲設定")]
    public GameObject[] ballPrefabs;
    public Transform teeStartPoint;
    public Transform targetHole;
    public int maxRounds = 10;
    public Dictionary<ulong, Rigidbody> playerBalls = new Dictionary<ulong, Rigidbody>();

    [Header("地圖選擇設定")]
    public MapConfig[] maps;
    public Button[] mapSelectButtons;
    public GameObject[] mapHighlightFrames;
    public TMP_Text selectedMapNameText;
    public NetworkVariable<int> selectedMapIndex = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    [Header("大廳 (Lobby) UI 設定")]
    public GameObject lobbyPanel;
    public TMP_Text joinCodeText;
    public TMP_Text playerListText;
    public Button readyButton;
    public Button startGameButton;
    public Button leaveButton;

    [Header("左上角即時播報 (HUD) UI 設定")]
    public GameObject hudPanel;
    public TMP_Text currentTurnText;
    public TMP_Text scoreRankText;
    public TMP_Text distanceRankText;

    [Header("結算播報 (GameOver) UI 設定")]
    public GameObject gameOverPanel;
    public TMP_Text winnerText;
    public TMP_Text finalScoreRankText;
    public Button returnToLobbyButton;
    public Button gameOverLeaveButton;

    [Header("回合制設定")]
    public List<ulong> turnOrderList = new List<ulong>();
    public NetworkVariable<int> currentRound = new NetworkVariable<int>(1);
    public NetworkVariable<ulong> currentTurnPlayerId = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public bool hasSwungThisTurn = false;

    private Dictionary<ulong, float> playerScores = new Dictionary<ulong, float>();
    private Dictionary<ulong, float> playerBestDistances = new Dictionary<ulong, float>();
    private Dictionary<ulong, bool> playerReadyStatus = new Dictionary<ulong, bool>();
    private Dictionary<ulong, string> playerNames = new Dictionary<ulong, string>();
    private string roomJoinCode = "";

    public bool IsGameOver => currentGameState.Value == GameState.GameOver || currentGameState.Value == GameState.WaitingInLobby;
    public bool IsInLobbyView => lobbyPanel != null && lobbyPanel.activeSelf;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (hudPanel != null) hudPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);

        if (readyButton != null) readyButton.onClick.AddListener(OnReadyButtonClicked);
        if (startGameButton != null) startGameButton.onClick.AddListener(OnStartGameButtonClicked);
        if (leaveButton != null) leaveButton.onClick.AddListener(LeaveRoom);
        if (returnToLobbyButton != null) returnToLobbyButton.onClick.AddListener(OnReturnToLobbyClicked);
        if (gameOverLeaveButton != null) gameOverLeaveButton.onClick.AddListener(LeaveRoom);

        if (mapSelectButtons != null)
        {
            for (int i = 0; i < mapSelectButtons.Length; i++)
            {
                int mapIdx = i;
                if (mapSelectButtons[i] != null)
                {
                    mapSelectButtons[i].onClick.AddListener(() => OnMapButtonClicked(mapIdx));
                }
            }
        }
    }

    public override void OnNetworkSpawn()
    {
        currentTurnPlayerId.OnValueChanged += HandleTurnChangedForVisibility;
        currentRound.OnValueChanged += HandleRoundChangedForVisibility;
        selectedMapIndex.OnValueChanged += HandleSelectedMapChanged;

        NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnect;

        UpdateMapButtonsInteractable();
        ApplyMapSelection(selectedMapIndex.Value);

        if (IsServer)
        {
            HandleClientConnected(NetworkManager.ServerClientId);
        }
        else
        {
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            if (hudPanel != null) hudPanel.SetActive(false);
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (startGameButton != null) startGameButton.gameObject.SetActive(false);
        }
    }

    public override void OnNetworkDespawn()
    {
        currentTurnPlayerId.OnValueChanged -= HandleTurnChangedForVisibility;
        currentRound.OnValueChanged -= HandleRoundChangedForVisibility;
        selectedMapIndex.OnValueChanged -= HandleSelectedMapChanged;

        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnect;
        }
    }

    private void HandleTurnChangedForVisibility(ulong prev, ulong current) => UpdateAllBallsVisibility();
    private void HandleRoundChangedForVisibility(int prev, int current) => UpdateAllBallsVisibility();
    private void HandleSelectedMapChanged(int prev, int current) => ApplyMapSelection(current);

    private void OnMapButtonClicked(int mapIndex)
    {
        if (!IsServer) return;
        if (currentGameState.Value == GameState.Playing) return;
        if (maps == null || mapIndex < 0 || mapIndex >= maps.Length) return;

        selectedMapIndex.Value = mapIndex;
    }

    private void UpdateMapButtonsInteractable()
    {
        if (mapSelectButtons == null) return;
        foreach (var btn in mapSelectButtons)
        {
            if (btn != null) btn.interactable = IsServer;
        }
    }

    private void ApplyMapSelection(int index)
    {
        if (maps != null && index >= 0 && index < maps.Length)
        {
            if (maps[index].teeStartPoint != null) teeStartPoint = maps[index].teeStartPoint;
            if (maps[index].targetHole != null) targetHole = maps[index].targetHole;
            if (selectedMapNameText != null) selectedMapNameText.text = maps[index].mapName;
        }

        if (mapHighlightFrames != null)
        {
            for (int i = 0; i < mapHighlightFrames.Length; i++)
            {
                if (mapHighlightFrames[i] != null)
                {
                    mapHighlightFrames[i].SetActive(i == index);
                }
            }
        }
    }

    public Transform GetCurrentLobbyCameraPoint()
    {
        int idx = selectedMapIndex.Value;
        if (maps != null && idx >= 0 && idx < maps.Length)
        {
            return maps[idx].lobbyCameraPoint;
        }
        return null;
    }

    public void OpenLobby(string joinCode)
    {
        roomJoinCode = joinCode;
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        if (hudPanel != null) hudPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (joinCodeText != null) joinCodeText.text = $"ROOM CODE: {joinCode}";
        if (startGameButton != null) startGameButton.gameObject.SetActive(true);

        UpdateMapButtonsInteractable();
        ApplyMapSelection(selectedMapIndex.Value);

        if (IsServer)
        {
            RefreshLobbyUI();
        }
    }

    public void RegisterPlayerName(ulong clientId, string playerName)
    {
        if (!IsServer) return;

        playerNames[clientId] = string.IsNullOrWhiteSpace(playerName)
            ? $"Player {clientId + 1}"
            : playerName;

        RefreshLobbyUI();

        if (currentGameState.Value == GameState.Playing)
        {
            RefreshHUD();
        }
    }

    public string GetPlayerName(ulong clientId)
    {
        if (playerNames.TryGetValue(clientId, out string cachedName) && !string.IsNullOrEmpty(cachedName))
        {
            return cachedName;
        }

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.SpawnManager != null)
        {
            foreach (var obj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
            {
                if (obj.IsPlayerObject && obj.OwnerClientId == clientId)
                {
                    NetworkPlayerController controller = obj.GetComponent<NetworkPlayerController>();
                    if (controller != null)
                    {
                        string syncedName = controller.syncedPlayerName.Value.ToString();
                        if (!string.IsNullOrEmpty(syncedName)) return syncedName;
                    }
                }
            }
        }

        return $"Player {clientId + 1}";
    }

    private void HandleClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        if (!turnOrderList.Contains(clientId))
        {
            turnOrderList.Add(clientId);
            playerScores[clientId] = 0f;
            playerReadyStatus[clientId] = false;
            if (!playerNames.ContainsKey(clientId))
            {
                playerNames[clientId] = $"Player {clientId + 1}";
            }
            RefreshLobbyUI();
        }
    }

    private void HandleClientDisconnect(ulong clientId)
    {
        if (!IsServer && (clientId == 0 || clientId == NetworkManager.Singleton.LocalClientId))
        {
            Debug.Log("[System] Disconnected from Host, returning to start screen.");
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
            playerBestDistances.Remove(clientId);
            playerReadyStatus.Remove(clientId);
            playerNames.Remove(clientId);

            if (playerBalls.ContainsKey(clientId))
            {
                if (playerBalls[clientId] != null)
                {
                    NetworkObject netObj = playerBalls[clientId].gameObject.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned) netObj.Despawn();
                }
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

                RefreshHUD();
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
            listStr += $"{GetPlayerName(id)}{hostMark} {readyMark}\n";
        }
        bool allReady = turnOrderList.Count > 0 && readyCount == turnOrderList.Count;
        UpdateLobbyUIClientRpc(roomJoinCode, listStr, allReady);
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

    private void DespawnAllBalls()
    {
        foreach (var rb in playerBalls.Values)
        {
            if (rb != null)
            {
                NetworkObject netObj = rb.gameObject.GetComponent<NetworkObject>();
                if (netObj != null && netObj.IsSpawned) netObj.Despawn();
            }
        }
        playerBalls.Clear();
    }

    private void StartGame()
    {
        if (turnOrderList.Count == 0) return;

        ApplyMapSelection(selectedMapIndex.Value);

        DespawnAllBalls();
        playerBestDistances.Clear();
        foreach (var id in turnOrderList)
        {
            playerScores[id] = 0f;
        }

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

        SpawnBallForPlayer(currentTurnPlayerId.Value);
        StartGameClientRpc();
        RefreshHUD();
    }

    [ClientRpc]
    private void StartGameClientRpc()
    {
        ApplyMapSelection(selectedMapIndex.Value);
        if (!IsServer)
        {
            playerBalls.Clear();
        }
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (hudPanel != null) hudPanel.SetActive(true);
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
        SpawnBallForPlayer(currentTurnPlayerId.Value);
        RefreshHUD();
    }

    private void RefreshHUD()
    {
        if (!IsServer || currentGameState.Value != GameState.Playing) return;

        string turnStr = $"Round {currentRound.Value}/{maxRounds}\nTurn: {GetPlayerName(currentTurnPlayerId.Value)}";
        string scoreStr = GenerateScoreLeaderboardString();
        string distStr = GenerateDistanceLeaderboardString();

        UpdateHUDClientRpc(turnStr, scoreStr, distStr);
    }

    [ClientRpc]
    private void UpdateHUDClientRpc(string turnStr, string scoreStr, string distStr)
    {
        if (currentTurnText != null) currentTurnText.text = turnStr;
        if (scoreRankText != null) scoreRankText.text = scoreStr;
        if (distanceRankText != null) distanceRankText.text = distStr;
    }

    private string GenerateScoreLeaderboardString()
    {
        if (turnOrderList.Count == 0) return "Score Rank\nNo Data";

        var sortedScores = turnOrderList
            .Select(id => new KeyValuePair<ulong, float>(id, playerScores.ContainsKey(id) ? playerScores[id] : 0f))
            .OrderByDescending(x => x.Value)
            .ToList();

        string leaderboard = "Score Rank\n";
        for (int i = 0; i < sortedScores.Count; i++)
        {
            leaderboard += $"{i + 1}. {GetPlayerName(sortedScores[i].Key)} : {sortedScores[i].Value:F2} pts\n";
        }
        return leaderboard.TrimEnd();
    }

    private string GenerateDistanceLeaderboardString()
    {
        if (turnOrderList.Count == 0) return "Distance to Hole\nNo Data";

        var spawnedList = new List<KeyValuePair<ulong, float>>();
        var unspawnedList = new List<ulong>();

        foreach (var id in turnOrderList)
        {
            if (targetHole != null && playerBalls.TryGetValue(id, out Rigidbody rb) && rb != null)
            {
                float dist = Vector3.Distance(rb.transform.position, targetHole.position);
                spawnedList.Add(new KeyValuePair<ulong, float>(id, dist));
            }
            else
            {
                unspawnedList.Add(id);
            }
        }

        spawnedList = spawnedList.OrderBy(x => x.Value).ToList();

        string leaderboard = "Distance to Hole\n";
        for (int i = 0; i < spawnedList.Count; i++)
        {
            leaderboard += $"{i + 1}. {GetPlayerName(spawnedList[i].Key)} : {spawnedList[i].Value:F1} m\n";
        }
        foreach (var id in unspawnedList)
        {
            leaderboard += $"- {GetPlayerName(id)} : Waiting\n";
        }
        return leaderboard.TrimEnd();
    }

    private void EndGameByScore()
    {
        if (!IsServer || IsGameOver) return;

        ulong winnerId = turnOrderList.Count > 0 ? turnOrderList[0] : 0;
        float highestScore = float.MinValue;
        foreach (var id in turnOrderList)
        {
            float score = playerScores.ContainsKey(id) ? playerScores[id] : 0f;
            if (score > highestScore)
            {
                highestScore = score;
                winnerId = id;
            }
        }

        FinishGame(winnerId, true);
    }

    public void OnBallHoleIn(ulong winnerId)
    {
        if (!IsServer || IsGameOver) return;
        FinishGame(winnerId, false);
    }

    private void FinishGame(ulong winnerId, bool isTimeOut)
    {
        currentGameState.Value = GameState.GameOver;

        foreach (var rb in playerBalls.Values)
        {
            if (rb != null)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }
        }

        string winnerName = GetPlayerName(winnerId);
        string finalLeaderboard = GenerateScoreLeaderboardString();

        foreach (var id in turnOrderList)
        {
            playerScores[id] = 0f;
            playerReadyStatus[id] = false;
        }
        playerBestDistances.Clear();
        RefreshLobbyUI();

        GameOverClientRpc(winnerName, isTimeOut, finalLeaderboard);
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

    [ClientRpc]
    private void GameOverClientRpc(string winnerName, bool isTimeOut, string finalLeaderboardStr)
    {
        if (hudPanel != null) hudPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(true);

        string reason = isTimeOut ? "Max Rounds Reached" : "Hole In!";
        if (winnerText != null)
        {
            winnerText.text = $"Winner: {winnerName}\n({reason})";
        }
        if (finalScoreRankText != null)
        {
            finalScoreRankText.text = finalLeaderboardStr;
        }

        Debug.Log($"[GameOver] Winner: {winnerName} ({reason})\n{finalLeaderboardStr}");
    }

    private void OnReturnToLobbyClicked()
    {
        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (hudPanel != null) hudPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
    }

    public void LeaveRoom()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.Shutdown();
        }
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (hudPanel != null) hudPanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);

        playerBalls.Clear();
        turnOrderList.Clear();
        playerScores.Clear();
        playerBestDistances.Clear();
        playerReadyStatus.Clear();
        playerNames.Clear();

        CameraFollow.Instance?.ResetToStartScreenView();

        StartScreenUI startUI = FindObjectOfType<StartScreenUI>();
        if (startUI != null) startUI.ShowStartScreen();
    }
}
