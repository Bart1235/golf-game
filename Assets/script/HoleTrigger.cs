using UnityEngine;
using Unity.Netcode;
 
public class HoleTrigger : MonoBehaviour
{
    [SerializeField] private string ballTag = "Ball"; // 球的Tag名稱
    
    private void OnTriggerEnter(Collider other)
    {
        // 只讓伺服器來判定進洞，避免重複觸發
        if (!NetworkManager.Singleton.IsServer) return;

        // 檢查進入Trigger的物件是不是球
        if (other.CompareTag(ballTag))
        {
            // 抓取這顆球的網路物件，確認是誰的球
            NetworkObject netObj = other.GetComponentInParent<NetworkObject>();
            if (netObj != null)
            {
                ulong winnerId = netObj.OwnerClientId;
                Debug.Log($"[系統公告] 恭喜！玩家 {winnerId} 的球進洞了！");

                OnBallEntered(other.gameObject);

                // 有人進洞了，結束遊戲
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.OnBallHoleIn(winnerId);
                }
            }
        }
    }

    private void OnBallEntered(GameObject ball)
    {
        // 之後可以在這裡加：
        // 1. 顯示結算畫面
        // 2. 播放音效/特效
        // 3. 通知GameManager進洞
        Debug.Log("球進洞");
    }
}
