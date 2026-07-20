using UnityEngine;

// 1. 自動防呆：確保掛上此腳本的物件一定有 Rigidbody，沒有的話 Unity 會自動補上
[RequireComponent(typeof(Rigidbody))]
public class GolfBallPhysicsTest : MonoBehaviour
{
    private Rigidbody rb;

    // 【助教優化項：狀態鎖】用來記錄球是否正在飛行，防止球在空中時又重複接收擊球封包
    private bool isBallFlying = false;

    // 2. Unity 內建神奇函式：當腳本被掛上物件，或在 Inspector 點擊 Reset 時會自動執行
    // 讓你再也不用手動去面板調整剛體參數！
    void Reset()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.drag = 3.0f; // 自動鎖定空氣阻力，控制滾動距離
            rb.angularDrag = 2.0f; // 自動鎖定旋轉阻力
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous; // 自動鎖定連續偵測，徹底防穿地！
            Debug.Log($"<color=cyan>【物理防呆】已自動為 {gameObject.name} 設定最佳 Rigidbody 參數！</color>");
        }
    }

    void Awake()
    {
        // 3. 在遊戲執行的百萬分之一秒，自動抓取自己身上的剛體，完全不需要用滑鼠手動拖曳綁定
        rb = GetComponent<Rigidbody>();

        if (rb != null)
        {
            rb.drag = 3.0f;
            rb.angularDrag = 2.0f;
        }
    }

    void Start()
    {
        // 保持原本的 Start（若 Awake 已經抓到，這裡當作雙重保險）
        if (rb == null) rb = GetComponent<Rigidbody>();
    }

    void Update()
    {
        // 【狀態鎖自動解除機制】
        // 如果球被判定正在飛行，但剛體的運動速度已經小於 0.05f（幾乎靜止），就自動解鎖
        if (isBallFlying && rb != null && !rb.isKinematic)
        {
            if (rb.velocity.magnitude < 0.05f)
            {
                isBallFlying = false;
                Debug.Log("【物理通知】高爾夫球已完全靜止，解鎖通訊，可以進行下一次揮桿！");
            }
        }
    }

    public void ExecuteHit(float speed, float angle)
    {
        // 【助教優化項：攔截檢查】如果球還在飛，直接跳出不執行，達成「發完一個封包停止偵測」的效果！
        if (isBallFlying)
        {
            Debug.LogWarning("【通訊鎖定】球還在飛行或前一桿未結束，忽略本次擊球資料。");
            return;
        }

        Debug.Log($"【物理核心】成功接收擊球資料！力道: {speed}, 角度: {angle}");

        // 啟動通訊鎖，鎖定擊球
        isBallFlying = true;

        // 【相容版：重置球的速度與物理狀態】
        // 將 linearVelocity 改為傳統的 velocity，完美解決版本衝突報錯！
        rb.isKinematic = false;
        transform.localScale = Vector3.one; // 重置球的體積（防止前一桿進洞變小後沒有恢復）
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // 三角函數公式轉換
        float radian = angle * Mathf.Deg2Rad;

        // 力道調整係數（目前已微調至最完美的 0.1f）
        float forceForward = speed * Mathf.Cos(radian) * 0.05f;
        float forceUp = speed * Mathf.Sin(radian) * 0.05f;

        // 【精準方向】
        // X 軸為 -forceForward（往左前進）
        // Y 軸為 forceUp（往上飛）
        // Z 軸為 0f
        Vector3 finalForce = new Vector3(-forceForward, forceUp, 0f);

        // 使用 Impulse 瞬間力道把球精準轟出去！
        rb.AddForce(finalForce, ForceMode.Impulse);
    }

    // 【助教優化項：進洞偽裝與判定】當高爾夫球滾進剛才設定好 Is Trigger 的 Hole 區域時，Unity 會自動觸發這段
    void OnTriggerEnter(Collider other)
    {
        // 判談撞到的物件名字是不是叫 "Hole"
        if (other.gameObject.name == "Hole")
        {
            Debug.Log("【進洞判定】高爾夫球已成功滾入球洞範圍！");

            // 1. 終極解法：直接開啟 Kinematic 鎖定狀態，不再手動動到速度，保證 0 警告
            if (rb != null)
            {
                rb.isKinematic = true;
            }

            // 2. 視覺偽裝：將球的位置移到 Hole 物件的中心，並往地面下沉 0.05 公尺模擬掉進洞裡的感覺
            Vector3 holePos = other.transform.position;
            transform.position = new Vector3(holePos.x, holePos.y - 0.05f, holePos.z);

            // 3. 視覺偽裝：將球等比例縮小，模擬球掉進深處時的遠近視覺感
            transform.localScale = Vector3.one * 0.4f;

            // 擊球成功後，同時把通訊鎖解開，讓玩家可以測試下一球
            isBallFlying = false;
        }
    }
}