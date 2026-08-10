using UnityEngine;
using TMPro;

public class PlayerNameTag : MonoBehaviour
{
    [Header("UI 元件綁定")]
    [Tooltip("請拖入這顆球身上的 GolfBallPhysicsTest 腳本")]
    public GolfBallPhysicsTest ballScript;

    [Tooltip("請拖入 Canvas 底下的 TextMeshPro 文字元件")]
    public TextMeshProUGUI nameText;

    [Header("位置設定")]
    [Tooltip("標籤距離球中心的偏移量（高度）")]
    public Vector3 offset = new Vector3(0f, 0.8f, 0f);

    private Transform mainCameraTransform;
    private Transform targetBall; // 用來記錄要追蹤的球

    void Start()
    {
        // 1. 自動尋找場景中的主攝影機
        if (Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

        // 2. 自動抓取球的編號
        if (ballScript != null && nameText != null)
        {
            nameText.text = $"Player {ballScript.GetBallId()}";
        }

        // 【抗滾動核心 1：記住球是誰，然後解除父子關係】
        // 抓取原本的父物件（高爾夫球）
        targetBall = transform.parent;

        if (targetBall != null)
        {
            // 將 UI 拔離高爾夫球，移到場景的最上層！
            // 這樣球在地上怎麼翻滾，都不會影響到 UI 的座標軸了。
            transform.SetParent(null);
        }
    }

    void LateUpdate()
    {
        // 如果追蹤的高爾夫球被刪除了（或進洞被消滅了），這個浮空 UI 也要跟著自我銷毀
        if (targetBall == null)
        {
            Destroy(gameObject);
            return;
        }

        // 【抗滾動核心 2：手動追蹤球的位置】
        // 每一幀都把 UI 的位置，鎖死在「球的目前位置 + 往上偏移一段高度」
        transform.position = targetBall.position + offset;

        // 【抗滾動核心 3：廣告看板效應】
        // 永遠保持正對攝影機鏡頭
        if (mainCameraTransform != null)
        {
            transform.rotation = mainCameraTransform.rotation;
        }
    }
}
