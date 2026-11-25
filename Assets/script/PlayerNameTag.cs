using UnityEngine;
using Unity.Netcode;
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
    private NetworkObject ballNetObj;

    void Start()
    {
        if (Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

        targetBall = transform.parent;

        if (ballScript != null)
        {
            ballNetObj = ballScript.GetComponent<NetworkObject>();
        }
        else if (targetBall != null)
        {
            ballNetObj = targetBall.GetComponent<NetworkObject>();
        }

        UpdateNameDisplay();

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

    private void UpdateNameDisplay()
    {
        if (nameText == null) return;

        if (ballNetObj != null && GameManager.Instance != null)
        {
            nameText.text = GameManager.Instance.GetPlayerName(ballNetObj.OwnerClientId);
        }
        else if (ballScript != null)
        {
            int displayId = ballScript.GetBallId() + 1;
            nameText.text = $"Player {displayId}";
        }
    }
}
