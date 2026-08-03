using UnityEngine;

public class TestForceStopKey : MonoBehaviour
{
    public KeyCode forceStopKey = KeyCode.F;

    private GolfBallPhysicsTest ballPhysics;

    void Start()
    {
        ballPhysics = GetComponent<GolfBallPhysicsTest>();
    }

    void Update()
    {
        if (Input.GetKeyDown(forceStopKey))
        {
            if (ballPhysics != null)
            {
                ballPhysics.ForceStop();
            }
        }
    }
}