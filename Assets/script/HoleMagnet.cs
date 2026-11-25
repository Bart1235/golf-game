using UnityEngine;
using Unity.Netcode;

public class HoleMagnet : MonoBehaviour
{
    [SerializeField] private float magnetForce = 15f;
    [SerializeField] private float maxBallSpeedToCapture = 6f;
    [SerializeField] private float stopRadius = 0.08f;        // 進入此半徑內改為減速煞車，不再猛拉
    [SerializeField] private float dampingStrength = 8f;      // 洞內水平阻尼，抑制左右晃動

    private void OnTriggerStay(Collider other)
    {
        if (!other.CompareTag("Ball")) return;

        // 連線模式僅由 Server 計算磁吸，避免 Client 本地物理跟同步位置打架
        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening &&
            !NetworkManager.Singleton.IsServer)
        {
            return;
        }

        // 遊戲已結束就停止磁吸
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) return;

        Rigidbody rb = other.attachedRigidbody;
        if (rb == null || rb.isKinematic) return;

        if (rb.velocity.magnitude > maxBallSpeedToCapture) return;

        Vector3 toCenter = transform.position - other.transform.position;
        toCenter.y = 0f;
        float distance = toCenter.magnitude;

        if (distance <= stopRadius)
        {
            // 已在洞心附近：施加反向水平阻尼讓球平滑停下
            Vector3 horizontalVel = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
            rb.AddForce(-horizontalVel * dampingStrength, ForceMode.Acceleration);
            return;
        }

        // 距離越近吸力越柔和，避免衝過頭彈壁
        float forceScale = Mathf.Clamp01(distance / 0.5f);
        rb.AddForce(toCenter.normalized * (magnetForce * forceScale), ForceMode.Acceleration);
    }
}
