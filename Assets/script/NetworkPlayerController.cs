using UnityEngine;
using Unity.Netcode;
using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using System;
using System.Collections.Concurrent;

//解析Python傳來的JSON格式封包
[Serializable]
public class SwingData
{
    public string type;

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

    private ConcurrentQueue<SwingData> swingQueue = new ConcurrentQueue<SwingData>();

    public override void OnNetworkSpawn()
    {
        // 只有當回合onwer才啟動UDP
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

                // 資料放進佇列 給主執行緒處理
                swingQueue.Enqueue(swingData);
            }
            catch (SocketException)
            {
                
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
            // 只處理真正的揮桿封包
            if (data.type != "swing")
                continue;

            Debug.Log($"[本機接收] 速度: {data.speed}, 角度: {data.angle}, 目標球: {data.target_id}");

            SubmitSwingCommandServerRpc(
                data.speed,
                data.angle,
                data.target_id
            );
        }
        void Update()
        {
            if (!IsOwner) return;

            // --- 測試用：按下空白鍵模擬揮桿 ---
            if (Input.GetKeyDown(KeyCode.Space))
            {
                Debug.Log("[測試] 使用鍵盤發出揮桿指令");
                // 隨便給個力道 50，角度 0，目標球 ID 就是自己的 OwnerClientId
                SubmitSwingCommandServerRpc(50f, 0f, (int)OwnerClientId);
            }
        }

    [ServerRpc]
    public void SubmitSwingCommandServerRpc(float speed, float angle, int targetId)
    {

        if (OwnerClientId != GameManager.Instance.currentTurnPlayerId.Value)
        {
            Debug.LogWarning($"[伺服器擋下] 玩家 {OwnerClientId} 試圖在 玩家 {GameManager.Instance.currentTurnPlayerId.Value} 的回合揮桿！已拒絕。");
            return; // 直接中斷
        }

        ulong targetClientId = (ulong)targetId;

        // 檢查 GameManager 是否有這顆球的紀錄
        // 【修改這裡】使用新版的安全獲取方法
        Rigidbody targetBallRb = GameManager.Instance.GetPlayerBall(targetClientId);

        if (targetBallRb != null)
        {
            Debug.Log($"[伺服器] 正在處理 玩家 {targetClientId} 的揮桿！力道: {speed}");

            // 取得球上的 GolfBallPhysicsTest
            GolfBallPhysicsTest ballPhysics =
                targetBallRb.GetComponent<GolfBallPhysicsTest>();

            if (ballPhysics == null)
            {
                Debug.LogError(
                    $"[伺服器] 玩家 {targetClientId} 的球找不到 GolfBallPhysicsTest！"
                );
                return;
            }

            // 球尚未停止，不接受下一次擊球
            if (!ballPhysics.CanHitBall())
            {
                Debug.LogWarning(
                    $"[伺服器] 玩家 {targetClientId} 的球仍在移動，忽略此次揮桿。"
                );
                return;
            }

            // 真正的球物理由 GolfBallPhysicsTest 負責
            ballPhysics.ExecuteHit(speed, angle, targetId);
        }
        else
        {
            Debug.LogWarning($"[伺服器] 找不到目標球！目標ID: {targetId}");
        }
    }
