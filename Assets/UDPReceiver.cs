using UnityEngine;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

// 1. 定義與 Python 完全對應的資料結構
[System.Serializable]
public class SwingData
{
    public float speed;
    public float angle;
}

public class UDPReceiver : MonoBehaviour
{
    Thread receiveThread;
    UdpClient client;
    public int port = 5052;

    // 暫存接收到的最新揮桿資料
    private SwingData latestSwing = null;
    private bool isNewDataReceived = false;

    void Start()
    {
        // 啟動背景執行緒來監聽網路封包
        receiveThread = new Thread(new ThreadStart(ReceiveData));
        receiveThread.IsBackground = true;
        receiveThread.Start();
        Debug.Log("UDP 接收器已啟動，等待揮桿訊號...");
    }

    private void ReceiveData()
    {
        client = new UdpClient(port);
        while (true)
        {
            try
            {
                IPEndPoint anyIP = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = client.Receive(ref anyIP);
                string text = Encoding.UTF8.GetString(data);

                // 將收到的 JSON 字串反序列化成 C# 物件
                SwingData parsedData = JsonUtility.FromJson<SwingData>(text);

                // 將資料存入變數，通知主執行緒處理
                latestSwing = parsedData;
                isNewDataReceived = true;
            }
            catch (System.Exception err)
            {
                Debug.LogWarning(err.ToString());
            }
        }
    }

    void Update()
    {
        // 只有 Unity 的主執行緒可以操作遊戲物件，所以要在 Update 裡檢查是否有新資料
        if (isNewDataReceived && latestSwing != null)
        {
            Debug.Log($"<color=green>收到揮桿訊號！</color> 力道: {latestSwing.speed}, 仰角: {latestSwing.angle}");

            // ==========================================
            // 【改這裡！】主動去場景中找出你的物理球，並把資料砸過去！
            GolfBallPhysicsTest golfBall = FindObjectOfType<GolfBallPhysicsTest>();
            if (golfBall != null)
            {
                golfBall.ExecuteHit(latestSwing.speed, latestSwing.angle);
            }
            // ==========================================

            isNewDataReceived = false; // 處理完後重置狀態
        }
    }

    void OnApplicationQuit()
    {
        // 關閉遊戲時，務必切斷連線與執行緒
        if (receiveThread != null) receiveThread.Abort();
        if (client != null) client.Close();

    }
}