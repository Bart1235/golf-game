using System.Collections;
using System.Collections.Generic;
using UnityEngine;
 
public class HoleTrigger : MonoBehaviour
{
    [SerializeField] private string ballTag = "Ball"; // 球的Tag名稱
    
    private void OnTriggerEnter(Collider other)
    {
        // 檢查進入Trigger的物件是不是球
        if (other.CompareTag(ballTag))
        {
            Debug.Log("進洞了！");
            OnBallEntered(other.gameObject);
        }
    }
    
    private void OnBallEntered(GameObject ball)
    {
        // 之後可以在這裡加：
        // 1. 顯示結算畫面
        // 2. 播放音效/特效
        // 3. 通知GameManager進洞
        Debug.Log("球進洞");
    }
}
