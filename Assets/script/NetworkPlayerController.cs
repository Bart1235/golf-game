using UnityEngine;
using Unity.Netcode;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using System;
using System.Collections.Concurrent;

// 用來解析 Python 傳來的 JSON 格式
[Serializable]
public class SwingData
{
    public float speed;
    public float angle;
    public int target_id;
}

public class NetworkPlayerController : NetworkBehaviour
{
    private UdpClient udpClient;
    private Thread receiveThread;
    private bool isListening = false;
    private int port = 5052;

    // 使用執行緒安全的佇列存放收到的 UDP 資料
    private ConcurrentQueue<SwingData> swingQueue = new ConcurrentQueue<SwingData>();

    public override void OnNetworkSpawn()
    {
        // 只有「擁有這個遙控器的本機玩家」才啟動 UDP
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

                // 將資料放進佇列，交給主執行緒處理
                swingQueue.Enqueue(swingData);
            }
            catch (SocketException)
            {
                // 關閉 Socket 時會觸發此例外，屬預期行為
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

        // 在主執行緒檢查是否有收到新的揮桿資料
        while (swingQueue.TryDequeue(out SwingData data))
        {
            Debug.Log($"[本機接收] 速度: {data.speed}, 角度: {data.angle}, 目標球: {data.target_id}");

            // 呼叫伺服器處理打擊邏輯
            SubmitSwingCommandServerRpc(data.speed, data.angle, data.target_id);
        }
    }

    // [ServerRpc] 標籤代表這段程式碼只會在「伺服器端」執行
    [ServerRpc]
    public void SubmitSwingCommandServerRpc(float speed, float angle, int targetId)
    {
        ulong targetClientId = (ulong)targetId;

        // 檢查 GameManager 是否有這顆球的紀錄
        if (GameManager.Instance.playerBalls.TryGetValue(targetClientId, out Rigidbody targetBallRb))
        {
            Debug.Log($"[伺服器] 正在對 玩家 {targetClientId} 的球施加打擊！力道: {speed}");

            // 將 Python 傳來的角度轉換為 Unity 的方向向量
            // 假設 Z 軸是前方，X 軸是右方
            Vector3 hitDirection = Quaternion.Euler(0, angle, 0) * Vector3.forward;

            // 施加物理力量 (ForceMode.Impulse 適合瞬間的打擊力)
            targetBallRb.AddForce(hitDirection * speed, ForceMode.Impulse);
        }
        else
        {
            Debug.LogWarning($"[伺服器] 找不到目標球！目標ID: {targetId}");
        }
    }
}
