using UnityEngine;
using Unity.Netcode;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using System;
using System.Collections.Concurrent;

// 解析 Python 傳來的 JSON 格式封包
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
    private int port = 5052;

    private ConcurrentQueue<SwingData> swingQueue = new ConcurrentQueue<SwingData>();

    public override void OnNetworkSpawn()
    {
        // 只有當前玩家實體才啟動 UDP 監聽
        if (!IsOwner) return;
        StartUdpReceiver();
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner) StopUdpReceiver();
    }

    private void StartUdpReceiver()
    {
        try
        {
            udpClient = new UdpClient(port);
            isListening = true;
            receiveThread = new Thread(ReceiveData);
            receiveThread.IsBackground = true;
            receiveThread.Start();
            Debug.Log($"[UDP] 本機玩家啟動監聽 Port: {port}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[UDP] 啟動失敗: {e.Message}");
        }
    }

    private void ReceiveData()
    {
        IPEndPoint anyIP = new IPEndPoint(IPAddress.Any, 0);
        while (isListening)
        {
            try
            {
                byte[] data = udpClient.Receive(ref anyIP);
                string text = Encoding.UTF8.GetString(data);

                // 解析 JSON 資料
                SwingData swingData = JsonUtility.FromJson<SwingData>(text);
                swingQueue.Enqueue(swingData);
            }
            catch (SocketException)
            {
                // 執行緒關閉時的預期例外，不需特別處理
            }
        }
    }

    private void StopUdpReceiver()
    {
        isListening = false;
        if (udpClient != null)
        {
            udpClient.Close();
        }
        if (receiveThread != null && receiveThread.IsAlive)
        {
            receiveThread.Join(500);
        }
    }

    void Update()
    {
        if (!IsOwner) return;

        // 測試用：按下空白鍵模擬揮桿
        if (Input.GetKeyDown(KeyCode.Space))
        {
            Debug.Log("[測試] 使用鍵盤發出揮桿指令");
            SubmitSwingCommandServerRpc(50f, 0f, (int)OwnerClientId);
        }

        // 在主執行緒檢查是否有收到新的揮桿資料
        // 在主執行緒檢查是否有收到新的揮桿資料
        while (swingQueue.TryDequeue(out SwingData data))
        {
            if (data.type == "swing")
            {
                Debug.Log($"[本機接收] 速度: {data.speed}, 角度: {data.angle}, 目標球: {data.target_id}");

                SubmitSwingCommandServerRpc(
                    data.speed,
                    data.angle,
                    data.target_id
                );
            }
            else if (data.type == "camera")
            {
                Debug.Log($"[攝影機] 方向: {data.direction}, 速度: {data.speed}");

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
        // 防呆：檢查發出指令的玩家是否為當前回合玩家
        if (OwnerClientId != GameManager.Instance.currentTurnPlayerId.Value)
        {
            Debug.LogWarning($"[伺服器擋下] 玩家 {OwnerClientId} 試圖在 玩家 {GameManager.Instance.currentTurnPlayerId.Value} 的回合揮桿！已拒絕。");
            return; 
        }

        ulong targetClientId = (ulong)targetId;

        // 安全獲取目標球的 Rigidbody
        Rigidbody targetBallRb = GameManager.Instance.GetPlayerBall(targetClientId);

        if (targetBallRb != null)
        {
            Debug.Log($"[伺服器] 正在處理 玩家 {targetClientId} 的揮桿！力道: {speed}");

            GolfBallPhysicsTest ballPhysics = targetBallRb.GetComponent<GolfBallPhysicsTest>();

            if (ballPhysics == null)
            {
                Debug.LogError($"[伺服器] 玩家 {targetClientId} 的球找不到 GolfBallPhysicsTest！");
                return;
            }

            // 防呆：球尚未停止，不接受下一次擊球
            if (!ballPhysics.CanHitBall())
            {
                Debug.LogWarning($"[伺服器] 玩家 {targetClientId} 的球仍在移動，忽略此次揮桿。");
                return;
            }

            // 執行物理打擊
            ballPhysics.ExecuteHit(speed, angle, OwnerClientId);
        }
        else
        {
            Debug.LogWarning($"[伺服器] 找不到目標球！目標ID: {targetId}");
        }
    }
}
