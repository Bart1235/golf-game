using UnityEngine;
using Unity.Netcode;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using System;
using System.Collections.Concurrent;

[Serializable]
public class SwingData
{
    public string type;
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

    // 接收 Python 資料的 Port
    private int receivePort = 5052;
    // 發送控制指令給 Python 的 Port (遙控器)
    private int sendPort = 5053;
    private string pythonIP = "127.0.0.1";

    private const float UdpStartRetryDelay = 0.5f;
    private float nextUdpStartAttemptTime;

    private ConcurrentQueue<SwingData> swingQueue = new ConcurrentQueue<SwingData>();

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.currentTurnPlayerId.OnValueChanged += HandleTurnChanged;

            if (GameManager.Instance.currentTurnPlayerId.Value == OwnerClientId)
            {
                StartUdpReceiver();
                SendUdpCommand("wake_up");
            }
            else
            {
                SendUdpCommand("sleep");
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
            StartUdpReceiver();
            SendUdpCommand("wake_up");
        }
        else if (previousTurnId == OwnerClientId)
        {
            Debug.Log("[Python 控制] 本機玩家回合結束，關閉監聽並休眠 Python");
            StopUdpReceiver();
            SendUdpCommand("sleep");
        }
    }

    private void SendUdpCommand(string command)
    {
        try
        {
            using (UdpClient sender = new UdpClient())
            {
                string jsonCommand = $"{{\"command\": \"{command}\"}}";
                byte[] data = Encoding.UTF8.GetBytes(jsonCommand);
                sender.Send(data, data.Length, pythonIP, sendPort);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[UDP 發送] 傳送指令 {command} 給 Python 失敗: {e.Message}");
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
            Debug.Log($"[UDP] 本機玩家啟動監聽 Port: {receivePort}");
        }
        catch (Exception e)
        {
            nextUdpStartAttemptTime = Time.unscaledTime + UdpStartRetryDelay;
            Debug.LogWarning($"[UDP] 監聽埠暫時被占用，將重試：{e.Message}");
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

        if (!isListening && GameManager.Instance != null && GameManager.Instance.currentTurnPlayerId.Value == OwnerClientId)
        {
            if (Time.unscaledTime >= nextUdpStartAttemptTime) StartUdpReceiver();
        }

        // 測試用：按下空白鍵模擬揮桿
        if (Input.GetKeyDown(KeyCode.Space))
        {
            Debug.Log("[測試] 使用鍵盤發出揮桿指令");
            SubmitSwingCommandServerRpc(4100f, 0f, (int)OwnerClientId);
        }

        while (swingQueue.TryDequeue(out SwingData data))
        {
            if (data.type == "swing")
            {
                SubmitSwingCommandServerRpc(data.speed, data.angle, data.target_id);
            }
            else if (data.type == "camera")
            {
                if (CameraFollow.Instance != null)
                {
                    float moveDelta = (data.direction == "right") ? data.speed : -data.speed;
                    CameraFollow.Instance.MoveCamera(moveDelta);
                }
            }
        }
    }

    [ServerRpc]
    public void SubmitSwingCommandServerRpc(float speed, float angle, int targetId)
    {
        // 防呆：如果是遊戲結算期間，直接丟棄揮桿指令
        if (GameManager.Instance.IsGameOver) return;

        if (OwnerClientId != GameManager.Instance.currentTurnPlayerId.Value)
        {
            Debug.LogWarning($"[伺服器擋下] 玩家 {OwnerClientId} 試圖在別人回合揮桿！");
            return;
        }

        ulong targetClientId = (ulong)targetId;
        Rigidbody targetBallRb = GameManager.Instance.GetPlayerBall(targetClientId);

        if (targetBallRb != null)
        {
            GolfBallPhysicsTest ballPhysics = targetBallRb.GetComponent<GolfBallPhysicsTest>();
            if (ballPhysics == null) return;
            if (!ballPhysics.CanHitBall()) return;

            ballPhysics.ExecuteHit(speed, angle, OwnerClientId);
        }
    }
}
