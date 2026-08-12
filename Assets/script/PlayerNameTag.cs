using UnityEngine;
using TMPro;

public class PlayerNameTag : MonoBehaviour
{
    [Header("UI 元件綁定")]
    public GolfBallPhysicsTest ballScript;

    public TextMeshProUGUI nameText;

    [Header("位置設定")]
    public Vector3 offset = new Vector3(0f, 0.8f, 0f);

    private Transform mainCameraTransform;
    private Transform targetBall;

    void Start()
    {
        if (Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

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
