using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TestBallMove : MonoBehaviour
{
    public float speed = 10f;
    private Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody>();
        }
    }

    void FixedUpdate()
    {
        float h = Input.GetAxis("Vertical"); // A/D 或 左右鍵
        float v = Input.GetAxis("Horizontal");   // W/S 或 上下鍵

        Vector3 move = new Vector3(-h, 0, v) * speed;
        rb.AddForce(move, ForceMode.Force);
    }
}
