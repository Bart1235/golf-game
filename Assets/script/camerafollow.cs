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
        // 如果目前沒有目標，就執行尋找邏輯
        if (target == null)
        {
            FindLocalPlayerBall();
            return; // 找到之前先不執行跟隨運算
        }

        Vector3 desiredPosition = target.position + offset;
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        transform.LookAt(target);
    }

    private void FindLocalPlayerBall()
    {
        // 如果網路還沒啟動，就不浪費效能去搜尋
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) return;

        // 找出場景中所有的 NetworkObject
        NetworkObject[] allNetObjs = FindObjectsOfType<NetworkObject>();
        foreach (var netObj in allNetObjs)
        {
            // 條件 1：這顆球的網路所有權屬於本機玩家 (IsOwner == true)
            // 條件 2：確保它抓到的是球，而不是同樣屬於玩家的 PlayerController (隱形遙控器)
            if (netObj.IsOwner && netObj.gameObject.name.Contains("ball"))
            {
                target = netObj.transform;
                Debug.Log("[攝影機] 已鎖定本機玩家的高爾夫球。");
                break; // 找到就跳出迴圈
            }
        }
    }
}
