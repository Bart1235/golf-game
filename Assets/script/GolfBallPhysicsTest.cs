using UnityEngine;

// 1. 自動防呆：確保掛上此腳本的物件一定有 Rigidbody，沒有的話 Unity 會自動補上
[RequireComponent(typeof(Rigidbody))]
public class GolfBallPhysicsTest : MonoBehaviour
{
    private Rigidbody rb;

    // 2. Unity 內建神奇函式：當腳本被掛上物件，或在 Inspector 點擊 Reset 時會自動執行
    // 讓你再也不用手動去面板調整剛體參數！
    void Reset()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.drag = 0.5f; // 自動鎖定空氣阻力，控制滾動距離
            rb.angularDrag = 0.05f; // 自動鎖定旋轉阻力
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous; // 自動鎖定連續偵測，徹底防穿地！
            Debug.Log($"<color=cyan>【物理防呆】已自動為 {gameObject.name} 設定最佳 Rigidbody 參數！</color>");
        }
    }

    void Awake()
    {
        // 3. 在遊戲執行的百萬分之一秒，自動抓取自己身上的剛體，完全不需要用滑鼠手動拖曳綁定
        rb = GetComponent<Rigidbody>();
    }

    void Start()
    {
        // 保持原本的 Start（若 Awake 已經抓到，這裡當作雙重保險）
        if (rb == null) rb = GetComponent<Rigidbody>();
    }

    public void ExecuteHit(float speed, float angle)
    {
        Debug.Log($"【物理核心】成功接收擊球資料！力道: {speed}, 角度: {angle}");

        // 【相容版：重置球的速度】
        // 將 linearVelocity 改為傳統的 velocity，完美解決版本衝突報錯！
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // 三角函數公式轉換
        float radian = angle * Mathf.Deg2Rad;

        // 力道調整係數（目前已微調至最完美的 0.1f）
        float forceForward = speed * Mathf.Cos(radian) * 0.1f;
        float forceUp = speed * Mathf.Sin(radian) * 0.1f;

        // 【精準方向】
        // X 軸為 -forceForward（往左前進）
        // Y 軸為 forceUp（往上飛）
        // Z 軸為 0f
        Vector3 finalForce = new Vector3(-forceForward, forceUp, 0f);

        rb.isKinematic = false;

        // 使用 Impulse 瞬間力道把球精準轟出去！
        rb.AddForce(finalForce, ForceMode.Impulse);
    }
}