using UnityEngine;
using Unity.Netcode;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

[Serializable]
public class SwingData
{
    public string type;
    public string state;
    public string message;
    public float speed;
    public float angle;
    public int target_id;
    public string direction;
}

public class NetworkPlayerController : NetworkBehaviour
{
    private UdpClient udpClient;
    private Thread receiveThread;
    private bool isListening = false;

    private int receivePort = 5052;
    private int sendPort = 5053;
    private string pythonIP = "127.0.0.1";

    private const float UdpStartRetryDelay = 0.5f;
    private float nextUdpStartAttemptTime;
    private float lastStateSyncTime = 0f;
    private const float StateSyncInterval = 1.0f;
    private bool isCalibrating;

    private ConcurrentQueue<SwingData> swingQueue = new ConcurrentQueue<SwingData>();

    public NetworkVariable<float> syncedCamRotation = new NetworkVariable<float>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public NetworkVariable<bool> shotControlsLocked = new NetworkVariable<bool>(false);

    // 同步當前瞄準的目標球 ID
    public NetworkVariable<ulong> syncedTargetId = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.currentTurnPlayerId.OnValueChanged += HandleTurnChanged;

            if (GameManager.Instance.currentTurnPlayerId.Value == OwnerClientId)
            {
                syncedTargetId.Value = OwnerClientId; // 開局預設瞄準自己的球
                StartUdpReceiver();
                SendUdpCommand("wake_up");
            }
            else
            {
                SendUdpCommand("sleep");
                SwingStatusUI.Instance?.ShowStatus("SLEEPING", "SLEEPING - Waiting for your turn", (int)syncedTargetId.Value, 0f, 0f);
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        if (!IsOwner) return;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.currentTurnPlayerId.OnValueChanged -= HandleTurnChanged;
        }
        StopUdpReceiver();
        SendUdpCommand("sleep");
    }

    private void HandleTurnChanged(ulong previousTurnId, ulong currentTurnId)
    {
        if (currentTurnId == OwnerClientId)
        {
            Debug.Log("[Python 控制] 輪到本機玩家，啟動監聽並喚醒 Python");
            syncedTargetId.Value = OwnerClientId; // 換我的回合時，預設切回打自己的球
            StartUdpReceiver();
            SendUdpCommand("wake_up");
            lastStateSyncTime = Time.unscaledTime;
        }
        else if (previousTurnId == OwnerClientId)
        {
            Debug.Log("[Python 控制] 本機玩家回合結束，關閉監聽並休眠 Python");
            StopUdpReceiver();
            SendUdpCommand("sleep");
            isCalibrating = false;
            SwingStatusUI.Instance?.ShowStatus("SLEEPING", "SLEEPING - Waiting for your turn", (int)syncedTargetId.Value, 0f, 0f);
            lastStateSyncTime = Time.unscaledTime;
        }
    }

    private void SendUdpCommand(string command)
    {
        try
        {
            using (UdpClient sender = new UdpClient())
            {
                string jsonCommand = command == "sleep"
                    ? $"{{\"command\": \"{command}\"}}"
                    : $"{{\"command\": \"{command}\", \"target_id\": {syncedTargetId.Value}}}";
                byte[] data = Encoding.UTF8.GetBytes(jsonCommand);
                sender.Send(data, data.Length, pythonIP, sendPort);
            }
        }
        catch (Exception)
        {
            Debug.LogError($"[UDP 發送] 傳送指令 {command} 失敗");
        }
    }

    private void StartUdpReceiver()
    {
        if (isListening) return;
        try
        {
            udpClient = new UdpClient(receivePort);
            isListening = true;
            receiveThread = new Thread(ReceiveData);
            receiveThread.IsBackground = true;
            receiveThread.Start();
            nextUdpStartAttemptTime = 0f;
        }
        catch (Exception)
        {
            nextUdpStartAttemptTime = Time.unscaledTime + UdpStartRetryDelay;
        }
    }

    private void ReceiveData()
    {
        IPEndPoint anyIP = new IPEndPoint(IPAddress.Any, 0);
        while (isListening)
        {
            try
            {
                UdpClient activeClient = udpClient;
                if (activeClient == null) break;
                byte[] data = activeClient.Receive(ref anyIP);
                string text = Encoding.UTF8.GetString(data);
                SwingData swingData = JsonUtility.FromJson<SwingData>(text);
                swingQueue.Enqueue(swingData);
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private void StopUdpReceiver()
    {
        isListening = false;
        if (udpClient != null) udpClient.Close();
        if (receiveThread != null && receiveThread.IsAlive) receiveThread.Join(500);
        udpClient = null;
        receiveThread = null;
    }

    void Update()
    {
        if (!IsOwner) return;

        bool isMyTurn = (GameManager.Instance != null && GameManager.Instance.currentTurnPlayerId.Value == OwnerClientId);
        bool isGamePlaying = GameManager.Instance != null &&
                             GameManager.Instance.currentGameState.Value == GameManager.GameState.Playing;

        CameraPreviewUI.Instance?.SetPreviewVisible(isGamePlaying && isMyTurn);

        if (Time.unscaledTime - lastStateSyncTime >= StateSyncInterval)
        {
            SendUdpCommand(isMyTurn ? "wake_up" : "sleep");
            lastStateSyncTime = Time.unscaledTime;
        }

        if (isMyTurn && CameraFollow.Instance != null)
        {
            syncedCamRotation.Value = CameraFollow.Instance.currentYRotation;
        }

        if (!isListening && isMyTurn)
        {
            if (Time.unscaledTime >= nextUdpStartAttemptTime) StartUdpReceiver();
        }

        // 鍵盤測試：按空白鍵揮桿
        if (Input.GetKeyDown(KeyCode.M) && isMyTurn && !shotControlsLocked.Value &&
            GameManager.Instance.currentGameState.Value == GameManager.GameState.Playing)
        {
            isCalibrating = true;
            SendUdpCommand("start_calibration");
            Debug.Log("[Calibration] Started from M key.");
        }

        if (Input.GetKeyDown(KeyCode.Space) && isMyTurn && !isCalibrating && !shotControlsLocked.Value)
        {
            Vector3 myCamForward = Camera.main.transform.forward;
            SubmitSwingCommandServerRpc(4100f, 0f, (int)syncedTargetId.Value, myCamForward);
        }

        // 鍵盤測試：按 Tab 鍵切換目標球
        if (Input.GetKeyDown(KeyCode.Tab) && isMyTurn && !isCalibrating && !shotControlsLocked.Value)
        {
            SwitchToNextAvailableTarget();
        }

        while (swingQueue.TryDequeue(out SwingData data))
        {
            if (!isMyTurn) continue;

            if (data.type == "swing")
            {
                if (isCalibrating || shotControlsLocked.Value) continue;
                Vector3 myCamForward = Camera.main.transform.forward;
                SubmitSwingCommandServerRpc(data.speed, data.angle, (int)syncedTargetId.Value, myCamForward);
            }
            else if (data.type == "camera")
            {
                if (!shotControlsLocked.Value && CameraFollow.Instance != null)
                {
                    float moveDelta = (data.direction == "right") ? data.speed : -data.speed;
                    CameraFollow.Instance.MoveCamera(moveDelta);
                }
            }
            else if (data.type == "switch_target")
            {
                if (!shotControlsLocked.Value) SwitchToNextAvailableTarget();
            }
            else if (data.type == "sensor_status")
            {
                if (data.state == "CALIBRATING") isCalibrating = true;
                else if (data.state == "WAITING" || data.state == "READY" ||
                         data.state == "SWINGING" || data.state == "COOLDOWN" ||
                         data.state == "SLEEPING") isCalibrating = false;

                SwingStatusUI.Instance?.ShowStatus(
                    data.state,
                    data.message,
                    data.target_id,
                    data.speed,
                    data.angle);
            }
        }
    }

    private void SwitchToNextAvailableTarget()
    {
        List<ulong> availableIds = new List<ulong>();
        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if (netObj.gameObject.name.Contains("ball") || netObj.gameObject.name.Contains("Ball"))
            {
                if (!availableIds.Contains(netObj.OwnerClientId))
                {
                    availableIds.Add(netObj.OwnerClientId);
                }
            }
        }

        if (availableIds.Count > 0)
        {
            availableIds.Sort(); // 確保切換順序是 Player 1 -> 2 -> 3
            int currentIndex = availableIds.IndexOf(syncedTargetId.Value);
            if (currentIndex == -1) currentIndex = 0; // 防呆

            int nextIndex = (currentIndex + 1) % availableIds.Count;
            syncedTargetId.Value = availableIds[nextIndex];
            SendUdpCommand("target_update");
            Debug.Log($"[目標切換] 成功切換目標球為 Player {syncedTargetId.Value + 1}");
        }
    }

    [ServerRpc]
    public void SubmitSwingCommandServerRpc(float speed, float angle, int targetId, Vector3 camForward)
    {
        if (GameManager.Instance.IsGameOver) return;
        if (OwnerClientId != GameManager.Instance.currentTurnPlayerId.Value) return;
        if (shotControlsLocked.Value) return;

        ulong targetClientId = (ulong)targetId;
        Rigidbody targetBallRb = GameManager.Instance.GetPlayerBall(targetClientId);

        if (targetBallRb != null)
        {
            Collider ballCollider = targetBallRb.GetComponent<Collider>();
            if (ballCollider != null && !ballCollider.enabled)
            {
                Debug.LogWarning($"玩家 {targetId + 1} 的球目前是虛體狀態 無法擊打 請切換 target_id！");
                return;
            }

            GolfBallPhysicsTest ballPhysics = targetBallRb.GetComponent<GolfBallPhysicsTest>();
            if (ballPhysics == null || !ballPhysics.CanHitBall()) return;

            GameManager.Instance.hasSwungThisTurn = true;
            shotControlsLocked.Value = true;
            ballPhysics.ExecuteHit(speed, angle, OwnerClientId, camForward);
        }
    }
}
