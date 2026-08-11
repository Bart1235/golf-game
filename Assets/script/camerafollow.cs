using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class CameraFollow : MonoBehaviour
{
    public static CameraFollow Instance;

    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0, 5, -8);
    [SerializeField] private float smoothSpeed = 5f;

    [Header("手勢旋轉瞄準設定")]
    [SerializeField] private float orbitSpeed = 45f;
    [Header("鍵盤測試旋轉設定")]
    [SerializeField] private float keyboardOrbitSpeed = 90f;

    public float currentYRotation = 0f;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    void LateUpdate()
    {
        if (GameManager.Instance == null || !NetworkManager.Singleton.IsListening) return;

        UpdateTargetToCurrentTurnBall();
        if (target == null) return;

        ulong currentTurnId = GameManager.Instance.currentTurnPlayerId.Value;
        bool isMyTurn = (currentTurnId == NetworkManager.Singleton.LocalClientId);

        if (isMyTurn)
        {
            if (Input.GetKeyDown(KeyCode.R)) ResetRotation();

            float keyboardRotation = 0f;
            if (Input.GetKey(KeyCode.LeftArrow)) keyboardRotation = -1f;
            else if (Input.GetKey(KeyCode.RightArrow)) keyboardRotation = 1f;

            currentYRotation += keyboardRotation * keyboardOrbitSpeed * Time.deltaTime;
        }
        else
        {
            // 別人的回合，視角強制同步為「當前擊球者廣播出來的視角」
            NetworkPlayerController activeController = GetActivePlayerController(currentTurnId);
            if (activeController != null)
            {
                currentYRotation = activeController.syncedCamRotation.Value;
            }
        }

        Quaternion rotation = Quaternion.Euler(0, currentYRotation, 0);
        Vector3 rotatedOffset = rotation * offset;
        Vector3 desiredPosition = target.position + rotatedOffset;

        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        transform.LookAt(target);
    }

    private void UpdateTargetToCurrentTurnBall()
    {
        ulong currentTurnId = GameManager.Instance.currentTurnPlayerId.Value;
        Rigidbody activeBall = GameManager.Instance.GetPlayerBall(currentTurnId);

        if (activeBall != null)
        {
            if (target != activeBall.transform)
            {
                target = activeBall.transform;
                ResetRotation();
            }
        }
        else
        {
            target = null;
        }
    }

    private NetworkPlayerController GetActivePlayerController(ulong turnId)
    {
        foreach (var obj in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if (obj.IsPlayerObject && obj.OwnerClientId == turnId)
            {
                return obj.GetComponent<NetworkPlayerController>();
            }
        }
        return null;
    }

    public void MoveCamera(float moveDelta)
    {
        currentYRotation += moveDelta * orbitSpeed * Time.deltaTime;
    }

    public void ResetRotation()
    {
        if (GameManager.Instance != null && GameManager.Instance.targetHole != null && target != null)
        {
            Vector3 directionToHole = GameManager.Instance.targetHole.position - target.position;
            directionToHole.y = 0;
            if (directionToHole.sqrMagnitude > 0.001f)
            {
                currentYRotation = Quaternion.LookRotation(directionToHole).eulerAngles.y;
            }
            else currentYRotation = 0f;
        }
        else currentYRotation = 0f;
    }
}
