using UnityEngine;
using Unity.Netcode; //加入 Netcode 函式庫以支援 NetworkObject

/// <summary>
/// 高爾夫球物理測試系統。
///
/// 此腳本負責：
/// 1. 接收 MediaPipe／Python 傳入的揮桿資料。
/// 2. 將感測器力道轉換成球的初始速度。
/// 3. 控制球的飛行、落地、滾動與停止判定。
/// 4. 防止球尚未停止時重複接受擊球。
/// 5. 根據 target_id 判斷哪一顆球應該被擊出。
///
/// Python 傳入的 swing 封包格式：
/// {
///     "type": "swing",
///     "speed": 0～100,
///     "angle": -180～180,
///     "target_id": 球的編號
/// }
///
/// 注意：
/// Python 的 angle 是手腕在攝影機畫面中的移動方向，
/// 不是高爾夫球真正的起飛仰角。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SphereCollider))]
public class GolfBallPhysicsTest : MonoBehaviour
{
    #region 球的狀態

    /// <summary>
    /// 高爾夫球目前的物理狀態。
    /// </summary>
    private enum BallState
    {
        /// <summary>
        /// 球已停止，可以接收下一次擊球。
        /// </summary>
        Ready,

        /// <summary>
        /// 球正在飛行、彈跳或滾動。
        /// </summary>
        Moving
    }

    /// <summary>
    /// 球目前的狀態。
    /// </summary>
    private BallState currentState = BallState.Ready;

    //計分專用變數
    private ulong currentStrikerId; // 紀錄這桿是「誰」打的
    private float distToHoleBeforeHit; // 擊球前，球與洞口的距離
    private bool wasDirectlyHit = false; // 紀錄這顆球是「被球桿打出」還是「被其他球撞出」
    // ===========================================

    #endregion

    #region 基本元件與球編號

    /// <summary>
    /// 此物件上的 Rigidbody。
    /// </summary>
    private Rigidbody rb;

    [Header("球的基本設定")]

    [Tooltip(
        "這顆球的編號。" +
        "必須與 Python swing payload 中的 target_id 對應。"
    )]
    [SerializeField]
    private int ballId = 0;

    #endregion

    #region MediaPipe 感測器輸入

    [Header("MediaPipe 感測器輸入")]

    [Tooltip(
        "Python 傳入的最大遊戲力道。" +
        "目前 swing_detector.py 將力道限制在 0～100。"
    )]
    [SerializeField, Min(0.01f)]
    private float maximumSensorSpeed = 100f;

    [Tooltip(
        "低於此數值的感測器力道不會執行擊球。" +
        "可用來過濾過小的錯誤輸入。"
    )]
    [SerializeField, Min(0f)]
    private float minimumSensorSpeed = 1f;

    [Tooltip(
        "是否檢查 MediaPipe 傳入的手腕移動方向。" +
        "初期測試建議先關閉，確認角度分布後再開啟。"
    )]
    [SerializeField]
    private bool validateSensorAngle = false;

    [Tooltip(
        "預期的手腕移動方向角度。" +
        "Python 中 0° 代表往攝影機畫面右方，" +
        "180° 或 -180° 代表往畫面左方。"
    )]
    [SerializeField, Range(-180f, 180f)]
    private float expectedSensorAngle = 0f;

    [Tooltip(
        "允許的手腕移動方向誤差。" +
        "例如設定 60，代表預期角度正負 60° 內都可以接受。"
    )]
    [SerializeField, Range(0f, 180f)]
    private float allowedSensorAngleError = 60f;

    #endregion

    #region 擊球參數

    [Header("擊球設定")]

    [Tooltip(
        "高爾夫球真正的起飛仰角。" +
        "這個角度不是直接使用 Python 傳入的 angle。"
    )]
    [SerializeField, Range(0f, 80f)]
    private float launchAngle = 20f;

    [Tooltip(
        "當 Python 傳入 speed = 100 時，" +
        "球所能得到的最大初始速度，單位為公尺／秒。"
    )]
    [SerializeField, Min(0f)]
    private float maximumLaunchSpeed = 15f;

    [Tooltip(
        "將 Python 的感測器力道映射為球速比例。" +
        "橫軸為正規化輸入力道 0～1，" +
        "縱軸為實際球速比例 0～1。"
    )]
    [SerializeField]
    private AnimationCurve powerCurve =
        AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Tooltip(
        "測試用的防呆擊球方向，當找不到攝影機時使用。"
    )]
    [SerializeField]
    private Vector3 testShotDirection = Vector3.left;

    #endregion

    #region Rigidbody 物理參數

    [Header("Rigidbody 物理設定")]

    [Tooltip(
        "球在空中的線性阻尼。" +
        "數值不宜太高，否則球在空中會快速減速。"
    )]
    [SerializeField, Min(0f)]
    private float airDrag = 0.02f;

    [Tooltip(
        "球旋轉時受到的阻尼。" +
        "數值越大，球的旋轉速度下降得越快。"
    )]
    [SerializeField, Min(0f)]
    private float angularDrag = 0.05f;

    [Tooltip(
        "是否使用 Rigidbody 插值，" +
        "使球在畫面上的移動更加平滑。"
    )]
    [SerializeField]
    private bool useInterpolation = true;

    #endregion

    #region 地面滾動阻力

    [Header("地面滾動阻力")]

    [Tooltip(
        "球接觸地面後，每秒減少多少沿著地面的速度。" +
        "數值越高，球在地面上越快停止。"
    )]
    [SerializeField, Min(0f)]
    private float rollingDeceleration = 0.8f;

    [Tooltip(
        "碰撞接觸點法線的 Y 值至少要達到此數值，" +
        "才會被判定為地面。" +
        "可以避免球撞到牆壁時被誤判為落地。"
    )]
    [SerializeField, Range(0f, 1f)]
    private float minimumGroundNormalY = 0.4f;

    [Tooltip(
        "球暫時離開碰撞面後，仍保留接地狀態的時間。" +
        "可以避免相鄰物理幀之間接地狀態反覆跳動。"
    )]
    [SerializeField, Min(0f)]
    private float groundedGraceTime = 0.1f;

    /// <summary>
    /// 最近一次偵測到地面接觸的時間。
    /// </summary>
    private float lastGroundedTime = -999f;

    /// <summary>
    /// 最近一次有效地面接觸的法線。
    /// 在斜坡上不一定等於 Vector3.up。
    /// </summary>
    private Vector3 groundNormal = Vector3.up;

    #endregion

    #region 停止判定

    [Header("停止判定")]

    [Tooltip(
        "球的線速度低於此值時，" +
        "視為接近停止。"
    )]
    [SerializeField, Min(0f)]
    private float stopSpeed = 0.05f;

    [Tooltip(
        "球的角速度低於此值時，" +
        "視為接近停止旋轉。"
    )]
    [SerializeField, Min(0f)]
    private float stopAngularSpeed = 0.1f;

    [Tooltip(
        "球必須持續維持低線速度與低角速度多久，" +
        "才會正式被判定為停止。"
    )]
    [SerializeField, Min(0f)]
    private float stopDuration = 0.8f;

    /// <summary>
    /// 球目前已維持低速狀態的累計時間。
    /// </summary>
    private float stopTimer = 0f;

    #endregion

    #region 初始位置

    /// <summary>
    /// 球在遊戲開始時的位置。
    /// 用於無參數 ResetBall()。
    /// </summary>
    private Vector3 initialPosition;

    /// <summary>
    /// 球在遊戲開始時的旋轉。
    /// </summary>
    private Quaternion initialRotation;

    #endregion

    #region Unity 初始化

    /// <summary>
    /// 第一次將腳本掛到物件上，
    /// 或在 Inspector 對此元件執行 Reset 時呼叫。
    ///
    /// 此方法只提供建議的 Rigidbody 初始設定。
    /// </summary>
    private void Reset()
    {
        Rigidbody body = GetComponent<Rigidbody>();

        if (body == null)
        {
            return;
        }

        // 真實高爾夫球質量約為 0.046 公斤。
        body.mass = 0.045f;

        // 空中阻力保持低值。
        body.drag = 0.02f;
        body.angularDrag = 0.05f;

        // 高爾夫球必須受到 Unity 重力影響。
        body.useGravity = true;

        // 高速小球使用 Continuous Dynamic，
        // 可降低穿過地面或薄碰撞體的機率。
        body.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        // 啟用插值，使畫面顯示較平滑。
        body.interpolation =
            RigidbodyInterpolation.Interpolate;
    }

    /// <summary>
    /// 遊戲物件初始化時取得 Rigidbody，
    /// 並套用 Inspector 中的物理設定。
    /// </summary>
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (rb == null)
        {
            Debug.LogError(
                $"【高爾夫球物理】{gameObject.name} 找不到 Rigidbody。"
            );

            enabled = false;
            return;
        }

        ApplyRigidbodySettings();

        // 記錄球在場景中的初始位置與旋轉。
        initialPosition = rb.position;
        initialRotation = rb.rotation;

        // 清除可能殘留的速度。
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // 取消鎖定，讓所有球都可以成為撞擊目標
        rb.isKinematic = false;

        currentState = BallState.Ready;
    }

    /// <summary>
    /// 將 Inspector 中的 Rigidbody 參數套用至球。
    /// </summary>
    private void ApplyRigidbodySettings()
    {
        rb.drag = airDrag;
        rb.angularDrag = angularDrag;
        rb.useGravity = true;

        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        rb.interpolation = useInterpolation
            ? RigidbodyInterpolation.Interpolate
            : RigidbodyInterpolation.None;
    }

    #endregion

    #region Unity 物理更新

    /// <summary>
    /// Unity 固定物理更新。
    ///
    /// Rigidbody 相關的持續計算應放在 FixedUpdate，
    /// 不應放在一般的 Update。
    /// </summary>
    private void FixedUpdate()
    {
        if (rb == null) return;

        // 偵測是否被其他球撞擊產生位移
        if (currentState == BallState.Ready)
        {
            if (!rb.isKinematic && rb.velocity.sqrMagnitude > (stopSpeed * stopSpeed))
            {
                currentState = BallState.Moving;
                stopTimer = 0f;
                lastGroundedTime = -999f;

                // 標記這是一次「連帶位移(撞擊)」，不算直接擊打
                wasDirectlyHit = false;

                if (GameManager.Instance != null && GameManager.Instance.targetHole != null)
                {
                    distToHoleBeforeHit = Vector3.Distance(transform.position, GameManager.Instance.targetHole.position);
                    // 記錄是誰的回合把球撞出去的
                    currentStrikerId = GameManager.Instance.currentTurnPlayerId.Value;
                }

                Debug.Log($"【物理碰撞】球 {ballId + 1} 被撞飛，進入移動狀態！");
            }
            return;
        }

        if (rb.isKinematic) return;

        bool isGrounded = Time.time - lastGroundedTime <= groundedGraceTime;
        if (isGrounded) ApplyRollingResistance();
        CheckBallStopped(isGrounded);
    }

    #endregion

    #region 地面滾動處理

    /// <summary>
    /// 模擬球在地面上的額外滾動阻力。
    ///
    /// 此方法只減少沿著碰撞表面的速度，
    /// 不會直接清除垂直於表面的速度。
    ///
    /// 因此：
    /// 1. 球在平地上會逐漸減速。
    /// 2. 球在斜坡上會沿斜坡方向減速。
    /// 3. 不會因為滾動阻力而直接消除彈跳速度。
    /// </summary>
    private void ApplyRollingResistance()
    {
        if (rollingDeceleration <= 0f)
        {
            return;
        }

        // 取得球沿著碰撞表面移動的速度。
        Vector3 planarVelocity =
            Vector3.ProjectOnPlane(
                rb.velocity,
                groundNormal
            );

        // 取得垂直於碰撞表面的速度。
        Vector3 normalVelocity =
            rb.velocity - planarVelocity;

        // 將沿地面的速度逐漸降低到零。
        Vector3 reducedPlanarVelocity =
            Vector3.MoveTowards(
                planarVelocity,
                Vector3.zero,
                rollingDeceleration * Time.fixedDeltaTime
            );

        // 保留垂直接觸面的速度，
        // 只替換沿地面的速度。
        rb.velocity =
            reducedPlanarVelocity + normalVelocity;
    }

    #endregion

    #region 停止判定

    /// <summary>
    /// 判斷球是否已穩定停止。
    ///
    /// 球必須同時符合：
    /// 1. 正在接觸地面。
    /// 2. 線速度低於 stopSpeed。
    /// 3. 角速度低於 stopAngularSpeed。
    /// 4. 上述狀態持續 stopDuration 秒。
    /// </summary>
    private void CheckBallStopped(bool isGrounded)
    {
        // 球還在空中時，不應開始停止計時。
        if (!isGrounded)
        {
            stopTimer = 0f;
            return;
        }

        /*
         * 使用 sqrMagnitude 而不是 magnitude，
         * 可以避免每個物理幀執行平方根運算。
         */
        bool linearSpeedIsLow =
            rb.velocity.sqrMagnitude <=
            stopSpeed * stopSpeed;

        /*
         * 球即使畫面上已經停止位移，
         * Rigidbody 仍可能保留很小的角速度，
         * 導致 Rotation 持續變化。
         *
         * 因此停止判定只看線速度；
         * 達到停止條件後，StopBall() 會將
         * velocity 與 angularVelocity 一起清零。
         */
        if (!linearSpeedIsLow)
        {
            // 只要球再次明顯移動，就重新計時。
            stopTimer = 0f;
            return;
        }

        stopTimer += Time.fixedDeltaTime;

        if (stopTimer >= stopDuration)
        {
            StopBall();
        }
    }

    /// <summary>
    /// 球穩定停止後執行。
    /// </summary>
    private void StopBall()
    {
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.Sleep();

        // 停下後保持不鎖定，讓其他球仍可撞擊
        rb.isKinematic = false;

        stopTimer = 0f;
        currentState = BallState.Ready;
        Debug.Log($"【物理通知】球 {ballId + 1} 已停止。");

        NetworkObject netObj = GetComponent<NetworkObject>();
        if (netObj != null && NetworkManager.Singleton.IsServer)
        {
            if (GameManager.Instance != null && GameManager.Instance.targetHole != null)
            {
                float distAfterHit = Vector3.Distance(transform.position, GameManager.Instance.targetHole.position);
                // 傳遞 wasDirectlyHit 供 GameManager 判斷是否計分
                GameManager.Instance.CalculateScore(currentStrikerId, netObj.OwnerClientId, distToHoleBeforeHit, distAfterHit, wasDirectlyHit);
            }

            // 請 GameManager 檢查是否所有球都已停下，若是則進行回合交接
            if (GameManager.Instance != null)
            {
                GameManager.Instance.CheckAllBallsStoppedAndNextTurn();
            }
        }
    }

    #endregion

    #region 擊球公開函式

    /// <summary>
    /// 執行擊球的全新版本
    /// 
    /// sensorSpeed： Python 傳入的遊戲化力道
    /// sensorAngle： Python 傳入的手腕方向
    /// strikerId：   發出這桿攻擊的玩家 ID
    /// camForward：  Client 真實的攝影機面向
    /// </summary>
    public void ExecuteHit(
        float sensorSpeed,
        float sensorAngle,
        ulong strikerId,
        Vector3 camForward
    )
    {
        ExecuteHitInternal(
            sensorSpeed,
            sensorAngle,
            strikerId,
            camForward
        );
    }

    /// <summary>
    /// 實際處理感測器資料與擊球物理。
    /// </summary>
    private void ExecuteHitInternal(
        float sensorSpeed,
        float sensorAngle,
        ulong strikerId,
        Vector3 camForward
    )
    {
        #region 擊球前檢查

        if (rb == null)
        {
            Debug.LogError(
                "【擊球失敗】找不到 Rigidbody。"
            );

            return;
        }

        // 球尚未停止時，忽略新的 UDP 揮桿資料。
        if (currentState == BallState.Moving)
        {
            Debug.LogWarning(
                $"【通訊鎖定】球 {ballId + 1} 仍在移動，" +
                "忽略本次擊球資料。"
            );

            return;
        }

        // 防止 UDP 或 JSON 中出現 NaN、Infinity。
        if (!IsFinite(sensorSpeed) ||
            !IsFinite(sensorAngle))
        {
            Debug.LogWarning(
                "【資料錯誤】感測器速度或角度包含 " +
                "NaN／Infinity。"
            );

            return;
        }

        // 避免 maximumSensorSpeed 為零造成除以零。
        if (maximumSensorSpeed <= 0f)
        {
            Debug.LogError(
                "【設定錯誤】Maximum Sensor Speed 必須大於 0。"
            );

            return;
        }

        #endregion

        // 標記這是被玩家直接揮桿打擊
        wasDirectlyHit = true;
        currentStrikerId = strikerId;

        if (GameManager.Instance != null && GameManager.Instance.targetHole != null)
        {
            distToHoleBeforeHit = Vector3.Distance(transform.position, GameManager.Instance.targetHole.position);
        }

        #region 感測器資料整理

        /*
         * Python 端已經使用：
         *
         * game_speed = min(speed * 30, 100)
         *
         * 將力道限制在 0～100。
         *
         * Unity 端仍再次 Clamp，
         * 避免收到異常或手動偽造的 UDP 封包。
         */
        sensorSpeed = Mathf.Clamp(
            sensorSpeed,
            0f,
            maximumSensorSpeed
        );

        /*
         * 將任何角度統一整理成 -180～180。
         *
         * 例如：
         * 270° 會被整理成 -90°。
         * 360° 會被整理成 0°。
         */
        sensorAngle = Mathf.Clamp(sensorAngle, 8f, 45f);

        if (sensorSpeed < minimumSensorSpeed)
        {
            Debug.LogWarning(
                $"【擊球忽略】輸入力道過低：" +
                $"{sensorSpeed:F1}"
            );

            return;
        }

        #endregion

        #region 揮桿方向驗證

        /*
         * swing_detector.py 的 angle 計算：
         *
         * angle = degrees(atan2(-dy, dx))
         *
         * 其意義為：
         *   0°：往畫面右方
         *  90°：往畫面上方
         * -90°：往畫面下方
         * ±180°：往畫面左方
         *
         * 這只是手腕在攝影機畫面中的移動方向，
         * 不能直接作為球的起飛仰角。
         */
        if (validateSensorAngle)
        {
            float angleError = Mathf.Abs(
                Mathf.DeltaAngle(
                    expectedSensorAngle,
                    sensorAngle
                )
            );

            if (angleError > allowedSensorAngleError)
            {
                Debug.LogWarning(
                    "【揮桿方向錯誤】\n" +
                    $"感測器角度：{sensorAngle:F1}°\n" +
                    $"預期角度：{expectedSensorAngle:F1}°\n" +
                    $"角度誤差：{angleError:F1}°\n" +
                    $"允許誤差：±{allowedSensorAngleError:F1}°"
                );

                return;
            }
        }

        #endregion

        #region 將感測器力道轉換為球速

        /*
         * 將 Python 的 0～100 力道正規化為 0～1。
         *
         * 例如：
         * speed = 0   → normalizedPower = 0
         * speed = 50  → normalizedPower = 0.5
         * speed = 100 → normalizedPower = 1
         */
        float normalizedPower =
            Mathf.Clamp01(
                sensorSpeed / maximumSensorSpeed
            );

        /*
         * 使用 AnimationCurve 調整力道手感。
         *
         * 例如可以做成：
         * 1. 低力道更柔和。
         * 2. 中力道較容易控制。
         * 3. 高力道提升更明顯。
         *
         * 如果 powerCurve 意外為 null，
         * 則直接使用線性的 normalizedPower。
         */
        float curvedPower = normalizedPower;

        if (powerCurve != null)
        {
            curvedPower = Mathf.Clamp01(
                powerCurve.Evaluate(normalizedPower)
            );
        }

        // 將 0～1 力道比例轉換為實際初始球速。
        float ballLaunchSpeed =
            curvedPower * maximumLaunchSpeed;

        #endregion

        #region 計算球的擊出方向

        Vector3 forwardDir = camForward;

        if (forwardDir.sqrMagnitude < 0.0001f)
        {
            Debug.LogWarning("【攝影機防呆】沒有收到正確的攝影機方向，使用預設 Vector3.left");
            forwardDir = testShotDirection;
        }

        Vector3 horizontalDirection =
            Vector3.ProjectOnPlane(
                forwardDir,
                Vector3.up
            );

        if (horizontalDirection.sqrMagnitude < 0.0001f)
        {
            Debug.LogWarning(
                "【攝影機防呆】攝影機完全朝下，使用防呆預設方向 Vector3.left"
            );
            horizontalDirection = Vector3.left;
        }

        horizontalDirection.Normalize();

        /*
         * launchAngle 才是球真正的起飛仰角。
         *
         * Python 傳入的 sensorAngle 只用於判斷
         * 使用者是否朝預期方向揮動手腕。
         */
        float launchRadians =
            sensorAngle * Mathf.Deg2Rad;

        // 將總初速度拆成水平與垂直速度。
        float horizontalSpeed =
            ballLaunchSpeed *
            Mathf.Cos(launchRadians);

        float verticalSpeed =
            ballLaunchSpeed *
            Mathf.Sin(launchRadians);

        // 組合高爾夫球最終的初始速度向量。
        Vector3 initialVelocity =
            horizontalDirection * horizontalSpeed +
            Vector3.up * verticalSpeed;

        #endregion

        #region 執行擊球

        // 先切換狀態，避免同一時間再次接受擊球。
        currentState = BallState.Moving;

        stopTimer = 0f;

        /*
         * 清除前一次的接地紀錄。
         *
         * 否則球剛起飛時可能還會在 groundedGraceTime 內
         * 被誤認為仍在接觸地面。
         */
        lastGroundedTime = -999f;
        groundNormal = Vector3.up;

        // 解除固定狀態，重新參與 Unity 物理模擬。
        rb.isKinematic = false;
        rb.WakeUp();

        // 清除上一桿可能殘留的速度與旋轉。
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        /*
         * 這裡直接設定初始速度，
         * 而不是使用 AddForce(..., ForceMode.Impulse)。
         *
         * 原因：
         * Python 傳入的 speed 是攝影機畫面中的手腕移動速度，
         * 經過遊戲化映射後得到的 0～100 數值。
         *
         * 它不是：
         * 1. 牛頓。
         * 2. 牛頓秒。
         * 3. 真實球桿速度。
         *
         * 直接映射到 m/s 的優點：
         * 1. 比較容易校正球的飛行距離。
         * 2. Rigidbody Mass 改變時，擊球距離不會跟著改變。
         * 3. MediaPipe 數值與遊戲結果之間更穩定。
         *
         * 球被擊出後的重力、碰撞、反彈與摩擦，
         * 仍然由 Unity 物理引擎負責計算。
         */
        rb.velocity = initialVelocity;

        Debug.Log(
            "【物理核心】成功執行擊球！\n" +
            $"打擊者：玩家 {strikerId + 1}\n" +
            $"球編號：{ballId + 1}\n" +
            $"感測器力道：{sensorSpeed:F1} / " +
            $"{maximumSensorSpeed:F1}\n" +
            $"起飛仰角：{sensorAngle:F1}°\n" +
            $"正規化力道：{normalizedPower:F3}\n" +
            $"曲線調整後力道：{curvedPower:F3}\n" +
            $"球的初始速度：{ballLaunchSpeed:F2} m/s\n" +
            $"初始速度向量：{initialVelocity}"
        );

        #endregion
    }

    #endregion

    #region 球的位置重置

    /// <summary>
    /// 將球重置到遊戲開始時的位置與旋轉。
    /// </summary>
    public void ResetBall()
    {
        ResetBall(
            initialPosition,
            initialRotation
        );
    }

    /// <summary>
    /// 將球重置到指定位置，
    /// 並使用遊戲開始時的旋轉。
    /// </summary>
    public void ResetBall(Vector3 position)
    {
        ResetBall(
            position,
            initialRotation
        );
    }

    /// <summary>
    /// 將球重置到指定位置與旋轉。
    /// </summary>
    public void ResetBall(
        Vector3 position,
        Quaternion rotation
    )
    {
        if (rb == null)
        {
            Debug.LogError(
                "【球體重置失敗】找不到 Rigidbody。"
            );

            return;
        }

        rb.isKinematic = false;

        // 清除球目前的移動與旋轉。
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // 直接透過 Rigidbody 設定位置與旋轉。
        rb.position = position;
        rb.rotation = rotation;

        // 清除物理狀態資料。
        stopTimer = 0f;
        lastGroundedTime = -999f;
        groundNormal = Vector3.up;

        currentState = BallState.Ready;
        wasDirectlyHit = false;

        Debug.Log(
            $"【球體重置】球 {ballId + 1} 已重置至 " +
            $"{position}。"
        );
    }

    #endregion

    #region 地面碰撞偵測

    /// <summary>
    /// 球持續接觸 Collider 時由 Unity 呼叫。
    ///
    /// 此方法會檢查所有碰撞接觸點，
    /// 找出可以視為地面的表面。
    /// </summary>
    private void OnCollisionStay(Collision collision)
    {
        for (int i = 0;
             i < collision.contactCount;
             i++)
        {
            ContactPoint contact =
                collision.GetContact(i);

            /*
             * 法線 Y 值過低時，
             * 通常代表球撞到接近垂直的牆面，
             * 不應視為接觸地面。
             */
            if (contact.normal.y < minimumGroundNormalY)
            {
                continue;
            }

            // 記錄目前接觸面的法線。
            groundNormal =
                contact.normal.normalized;

            // 記錄最近一次接觸地面的時間。
            lastGroundedTime =
                Time.time;

            /*
             * 找到一個有效地面接觸點後即可結束。
             * 不必繼續檢查其他接觸點。
             */
            break;
        }
    }

    #endregion

    #region 提供其他腳本查詢

    /// <summary>
    /// 測試用：強制停止球的移動與旋轉。
    /// </summary>
    public void ForceStop()
    {
        if (rb == null) return;

        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.Sleep();
        rb.isKinematic = false;

        stopTimer = 0f;
        currentState = BallState.Ready;

        Debug.Log($"【測試】球 {ballId + 1} 已被強制停止。");

        NetworkObject netObj = GetComponent<NetworkObject>();

        // 先印出來確認每個條件的狀態
        Debug.Log($"netObj: {netObj != null}, IsServer: {NetworkManager.Singleton.IsServer}, GameManager: {GameManager.Instance != null}");

        if (netObj != null && NetworkManager.Singleton.IsServer && GameManager.Instance != null)
        {
            GameManager.Instance.CheckAllBallsStoppedAndNextTurn();
            Debug.Log("已呼叫 CheckAllBallsStoppedAndNextTurn()");
        }
        else
        {
            Debug.LogWarning("條件不成立，CheckAllBallsStoppedAndNextTurn() 沒有被呼叫！");
        }
    }
    /// <summary>
    /// 回傳這顆球的編號。
    /// </summary>
    public int GetBallId()
    {
        return ballId;
    }

    /// <summary>
    /// 回傳這顆球目前是否可以接受擊球。
    /// </summary>
    public bool CanHitBall()
    {
        return currentState ==
               BallState.Ready;
    }

    /// <summary>
    /// 回傳這顆球目前是否正在飛行、彈跳或滾動。
    /// </summary>
    public bool IsBallMoving()
    {
        return currentState ==
               BallState.Moving;
    }

    /// <summary>
    /// 判斷浮點數是否為有效有限數值。
    ///
    /// Unity 2022.3 使用的 .NET 環境不一定提供
    /// float.IsFinite，因此自行組合 NaN 與 Infinity 判斷。
    /// </summary>
    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }

    #endregion
}
