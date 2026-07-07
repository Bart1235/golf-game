using UnityEngine;

public class GolfBallPhysicsTest : MonoBehaviour
{
    private Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
    }

    public void ExecuteHit(float speed, float angle)
    {
        Debug.Log($"【物理核心】成功接收擊球資料！力道: {speed}, 角度: {angle}");

        // 1. 【相容版：重置球的速度】
        // 將 linearVelocity 改為傳統的 velocity，完美解決版本衝突報錯！
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // 三角函數公式轉換
        float radian = angle * Mathf.Deg2Rad;

        // 力道調整係數（目前是 0.3f）
        float forceForward = speed * Mathf.Cos(radian) * 0.1f;
        float forceUp = speed * Mathf.Sin(radian) * 0.1f;

        // 2. 【精準方向】
        // X 軸為 -forceForward（往左前進）
        // Y 軸為 forceUp（往上飛）
        // Z 軸為 0f
        Vector3 finalForce = new Vector3(-forceForward, forceUp, 0f);

        rb.isKinematic = false;

        // 使用 Impulse 瞬間力道把球精準轟出去！
        rb.AddForce(finalForce, ForceMode.Impulse);
    }
}