using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode; // 必須引入 Netcode 才能判斷所有權

public class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;           // 要追蹤的球
    [SerializeField] private Vector3 offset = new Vector3(0, 5, -8); // 相對偏移
    [SerializeField] private float smoothSpeed = 5f;     // 跟隨平滑度

    void LateUpdate()
    {
        if (GameManager.Instance == null || !NetworkManager.Singleton.IsListening) return;

        UpdateTargetToCurrentTurnBall();

        // 如果目前沒有目標，就執行尋找邏輯
        if (target == null)
        {
            return; // 找到之前先不執行跟隨運算
        }

        Vector3 desiredPosition = target.position + offset;
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        transform.LookAt(target);
    }

    private void UpdateTargetToCurrentTurnBall()
    {
        ulong currentTurnId = GameManager.Instance.currentTurnPlayerId.Value;

        Rigidbody activeBall = GameManager.Instance.GetPlayerBall(currentTurnId);

        if (activeBall != null && target != activeBall.transform)
        {
            target = activeBall.transform;
            Debug.Log($"[攝影機] 視角已切換至玩家 {currentTurnId} 的球。");
        }
    }
}
