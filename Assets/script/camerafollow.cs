using System.Collections;
using System.Collections.Generic;
using UnityEngine;
 
public class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;          // 要追蹤的球
    [SerializeField] private Vector3 offset = new Vector3(0, 5, -8); // 攝影機相對球的偏移位置
    [SerializeField] private float smoothSpeed = 5f;     // 跟隨平滑度
 
    void LateUpdate()
    {
        if (target == null) return;
 
        Vector3 desiredPosition = target.position + offset;
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        transform.LookAt(target);
    }
}
 
