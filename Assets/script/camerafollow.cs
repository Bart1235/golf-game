using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class CameraFollow : MonoBehaviour
{
    public static CameraFollow Instance; // 讓 PlayerController 可以呼叫

    [SerializeField] private Transform target;           // 要追蹤的球
    [SerializeField] private Vector3 offset = new Vector3(0, 5, -8); // 預設相對偏移
    [SerializeField] private float smoothSpeed = 5f;     // 跟隨平滑度

    [Header("手勢旋轉瞄準設定")]
    [SerializeField] private float orbitSpeed = 45f;     // 手勢旋轉的速度 (度/秒)
    [Header("鍵盤測試旋轉設定")]
    [SerializeField] private float keyboardOrbitSpeed = 90f;
    private float currentYRotation = 0f; // 記錄當前的水平旋轉角度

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

        // 鍵盤測試：按下 R 鍵可手動重置旋轉視角
        if (Input.GetKeyDown(KeyCode.R))
        {
            ResetRotation();
        }
        float keyboardRotation = 0f;

        if (Input.GetKey(KeyCode.LeftArrow))
        {
            keyboardRotation = -1f;
        }
        else if (Input.GetKey(KeyCode.RightArrow))
        {
            keyboardRotation = 1f;
        }

        currentYRotation += keyboardRotation * keyboardOrbitSpeed * Time.deltaTime;

        // 1. 將預設的 offset 以原點為中心旋轉指定的角度
        Quaternion rotation = Quaternion.Euler(0, currentYRotation, 0);
        Vector3 rotatedOffset = rotation * offset;

        // 2. 最終目標位置 = 球的位置 + 旋轉後的偏移
        Vector3 desiredPosition = target.position + rotatedOffset;

        // 3. 平滑移動攝影機
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);

        // 4. 讓攝影機永遠看著球
        transform.LookAt(target);
    }

    private void UpdateTargetToCurrentTurnBall()
    {
        ulong currentTurnId = GameManager.Instance.currentTurnPlayerId.Value;
        Rigidbody activeBall = GameManager.Instance.GetPlayerBall(currentTurnId);

        if (activeBall != null && target != activeBall.transform)
        {
            target = activeBall.transform;
            ResetRotation(); // 換人打擊時，視角旋轉自動對齊目標

            // 【修改】顯示玩家加 1
            Debug.Log($"[攝影機] 視角已切換至玩家 {currentTurnId + 1} 的球。");
        }
    }

    /// <summary>
    /// 由 NetworkPlayerController 接收到 UDP 封包後呼叫
    /// moveDelta: 來自 Python 的 0~1 速度值 (正為右，負為左)
    /// </summary>
    public void MoveCamera(float moveDelta)
    {
        // 將接收到的速度轉換為角度旋轉。
        // 當 moveDelta 是正數(右手勢)，增加角度讓鏡頭右轉；反之左轉。
        currentYRotation += moveDelta * orbitSpeed * Time.deltaTime;
    }

    /// <summary>
    /// 將視角旋轉量自動對準GameManager裡的Target Hole
    /// </summary>
    public void ResetRotation()
    {
        if (GameManager.Instance != null && GameManager.Instance.targetHole != null && target != null)
        {
            // 計算從「球」指向「洞」的水平向量
            Vector3 directionToHole = GameManager.Instance.targetHole.position - target.position;
            directionToHole.y = 0; // 忽略高度，只算平面水平角度

            if (directionToHole.sqrMagnitude > 0.001f)
            {
                // 計算旋轉度數，並套用到當前的 Y 軸選轉變數上
                currentYRotation = Quaternion.LookRotation(directionToHole).eulerAngles.y;
            }
            else
            {
                currentYRotation = 0f;
            }
        }
        else
        {
            currentYRotation = 0f; // 如果沒有綁定洞口，就歸零
        }
    }
}
