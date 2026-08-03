using UnityEngine;

public class BallTrailEffectController : MonoBehaviour
{
    [Header("特效參照")]
    [SerializeField]
    public TrailRenderer trailRenderer;
    private GolfBallPhysicsTest ballPhysics;

    void Start()
    {
        ballPhysics = GetComponent<GolfBallPhysicsTest>();

        if (trailRenderer != null)
        {
            // 一開始先不要顯示拖尾
            trailRenderer.emitting = false;
        }
    }

    void Update()
    {
        if (ballPhysics == null || trailRenderer == null)
        {
            return;
        }

        bool isMoving = ballPhysics.IsBallMoving();

        // 球正在移動，但拖尾沒有在畫 → 開始畫
        if (isMoving && !trailRenderer.emitting)
        {
            trailRenderer.emitting = true;
        }
        // 球已經停止，但拖尾還在畫 → 停止畫
        else if (!isMoving && trailRenderer.emitting)
        {
            trailRenderer.emitting = false;
        }
    }
}