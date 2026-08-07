using UnityEngine;
using Unity.Netcode;
public class TestBallMove : NetworkBehaviour
{
    public float speed = 10f;
    public float inputThreshold = 0.05f; // 低於這個值視為沒有輸入
    private Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
    }

    void FixedUpdate()
    {
        if (!IsOwner) return; // 不是自己的球，不處理輸入

        float h = Input.GetAxis("Vertical");
        float v = Input.GetAxis("Horizontal");

        // 過濾掉極小的殘留輸入值
        if (Mathf.Abs(h) < inputThreshold) h = 0f;
        if (Mathf.Abs(v) < inputThreshold) v = 0f;

        if (h == 0f && v == 0f) return; // 沒有輸入就完全不施力

        Vector3 move = new Vector3(v, 0, -h) * speed;
        rb.AddForce(move, ForceMode.Force);
    }
}