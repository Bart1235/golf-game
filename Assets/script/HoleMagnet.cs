using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HoleMagnet : MonoBehaviour
{
    [SerializeField] private float magnetForce = 15f;
    [SerializeField] private float maxBallSpeedToCapture = 6f;

    private void OnTriggerStay(Collider other)
    {
        if (!other.CompareTag("Ball")) return;

        Rigidbody rb = other.attachedRigidbody;
        if (rb == null) return;

        if (rb.velocity.magnitude > maxBallSpeedToCapture) return;

        Vector3 toCenter = transform.position - other.transform.position;
        toCenter.y = 0;
        rb.AddForce(toCenter.normalized * magnetForce, ForceMode.Acceleration);
    }
}