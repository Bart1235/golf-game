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
    private Transform targetBall;

    void Start()
    {
        if (Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

        // 修改處：將取得的 ballId + 1，讓 0,1,2 變成 Player 1, 2, 3
        if (ballScript != null && nameText != null)
        {
            int displayId = ballScript.GetBallId() + 1;
            nameText.text = $"Player {displayId}";
        }

        targetBall = transform.parent;

        if (targetBall != null)
        {
            transform.SetParent(null);
        }
    }

    void LateUpdate()
    {
        if (targetBall == null)
        {
            Destroy(gameObject);
            return;
        }

        transform.position = targetBall.position + offset;

        if (mainCameraTransform != null)
        {
            transform.rotation = mainCameraTransform.rotation;
        }
    }
}
