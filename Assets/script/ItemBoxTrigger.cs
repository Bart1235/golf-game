using UnityEngine;

public class ItemBoxTrigger : MonoBehaviour
{
    [Header("【發光區域設定】")]
    [SerializeField] private float cooldownTime = 3f; // 踩完之後，要過幾秒才能再次觸發
    private bool isReady = true;

    private void OnTriggerEnter(Collider other)
    {
        // 檢查是不是高爾夫球進入區域（使用你上週設定的 Tag "Ball"）
        if (isReady && other.CompareTag("Ball"))
        {
            ItemManager itemManager = other.GetComponent<ItemManager>();

            if (itemManager != null)
            {
                // 觸發獲得道具
                itemManager.EarnRandomItem();

                // 進入冷卻時間，暫時關閉觸發功能（但發光區域不會在畫面上消失）
                StartCoroutine(TriggerCooldown());
            }
        }
    }

    private System.Collections.IEnumerator TriggerCooldown()
    {
        isReady = false;
        yield return new WaitForSeconds(cooldownTime);
        isReady = true;
        Debug.Log($"【道具區域】{gameObject.name} 已重置，可再次獲得道具！");
    }
}