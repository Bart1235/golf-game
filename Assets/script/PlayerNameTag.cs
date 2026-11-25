using UnityEngine;
using Unity.Netcode;
using Unity.Collections;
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
    private NetworkPlayerController boundController;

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

        if (targetBall != null)
        {
            transform.SetParent(null);
        }

        TryBindAndRefreshName();
    }

    private void OnDestroy()
    {
        if (boundController != null)
        {
            boundController.syncedPlayerName.OnValueChanged -= HandlePlayerNameChanged;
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


        if (boundController == null)
        {
            TryBindAndRefreshName();
        }
    }

    private void HandlePlayerNameChanged(FixedString64Bytes prev, FixedString64Bytes current)
    {
        if (nameText == null) return;
        string updated = current.ToString();
        if (!string.IsNullOrEmpty(updated))
        {
            nameText.text = updated;
        }
    }

    private void TryBindAndRefreshName()
    {
        if (nameText == null) return;

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            if (ballScript != null)
            {
                nameText.text = $"Player {ballScript.GetBallId() + 1}";
            }
            return;
        }

        if (ballNetObj == null || !ballNetObj.IsSpawned) return;

        ulong ownerId = ballNetObj.OwnerClientId;

        if (GameManager.Instance != null)
        {
            nameText.text = GameManager.Instance.GetPlayerName(ownerId);
        }

        if (boundController == null && NetworkManager.Singleton.SpawnManager != null)
        {
            foreach (var obj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
            {
                if (obj.IsPlayerObject && obj.OwnerClientId == ownerId)
                {
                    NetworkPlayerController controller = obj.GetComponent<NetworkPlayerController>();
                    if (controller != null)
                    {
                        boundController = controller;
                        boundController.syncedPlayerName.OnValueChanged += HandlePlayerNameChanged;

                        string synced = boundController.syncedPlayerName.Value.ToString();
                        if (!string.IsNullOrEmpty(synced))
                        {
                            nameText.text = synced;
                        }
                        break;
                    }
                }
            }
        }
    }
}
