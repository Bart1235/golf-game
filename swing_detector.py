import cv2
import mediapipe as mp
from mediapipe.tasks import python
from mediapipe.tasks.python import vision
import urllib.request
import os
import socket
import json
import math
import time
import sys
from collections import deque 


if os.name == "nt":
    import ctypes

    ctypes.windll.kernel32.SetConsoleOutputCP(65001)
    ctypes.windll.kernel32.SetConsoleCP(65001)

try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
except AttributeError:
    pass


def get_resource_path(relative_path):
    """Return a path to a bundled resource in source and PyInstaller builds."""
    if getattr(sys, "frozen", False):
        return os.path.join(sys._MEIPASS, relative_path)

    return os.path.join(os.path.dirname(os.path.abspath(__file__)), relative_path)


def get_calibration_file():
    """Keep per-user calibration outside the installed game files."""
    if getattr(sys, "frozen", False):
        app_data = os.environ.get("LOCALAPPDATA", os.path.expanduser("~"))
        settings_directory = os.path.join(
            app_data,
            "GolfGame",
            "UserSettings"
        )
    else:
        settings_directory = os.path.join(
            os.path.dirname(os.path.abspath(__file__)),
            "UserSettings"
        )

    return os.path.join(settings_directory, "swing_calibration.json")
def load_calibration():
    try:
        with open(CALIBRATION_FILE, "r", encoding="utf-8") as file:
            saved_speed = float(json.load(file)["speed_max_raw"])

        # 避免讀到不合理數值
        return saved_speed if saved_speed > SPEED_MIN_RAW else None

    except (FileNotFoundError, KeyError, ValueError, json.JSONDecodeError):
        return None


def calculate_calibration_speed(speeds):
    return sum(speeds) / len(speeds)


def save_calibration(speed_max_raw):
    os.makedirs(os.path.dirname(CALIBRATION_FILE), exist_ok=True)

    with open(CALIBRATION_FILE, "w", encoding="utf-8") as file:
        json.dump({"speed_max_raw": speed_max_raw}, file)
# ===== UDP 設定 =====
UDP_IP = "127.0.0.1"
UDP_PORT = 5052
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

# ===== 下載/載入姿勢模型 =====
MODEL_PATH = get_resource_path("pose_landmarker.task")
if not os.path.exists(MODEL_PATH):
    print("下載姿勢模型中...")
    url = "https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/latest/pose_landmarker_lite.task"
    urllib.request.urlretrieve(url, MODEL_PATH)
    print("模型下載完成！")

base_options = python.BaseOptions(model_asset_path=MODEL_PATH)
options = vision.PoseLandmarkerOptions(
    base_options=base_options,
    running_mode=vision.RunningMode.VIDEO,
    min_pose_detection_confidence=0.5,
    min_tracking_confidence=0.5,
)
landmarker = vision.PoseLandmarker.create_from_options(options)
CALIBRATION_FILE = get_calibration_file()
RIGHT_WRIST = 16
DEBUG_CALIBRATION = False
DEBUG_CALIBRATION_SPEEDS = (3.8, 4.1, 4.0)
LEFT_WRIST  = 15
# ===== 參數設定（依現場測試調整） =====
SPEED_THRESHOLD      = 1.2   # 超過這個速度才算「揮桿」
SPEED_MIN_RAW        = 1.2   # 對應 SPEED_THRESHOLD
SPEED_MAX_RAW        = 5.0   # 預估全力揮桿的 speed 值，需實測調整
CALIBRATION_SWINGS   = 3     # 校正時需要的全力揮桿次數
CALIBRATION_IMPACT_WINDOW = 0.2  # 進入低位擊球區間後，收集峰值的時間（秒）
STILL_THRESHOLD      = 0.05  # 低於這個速度才算「靜止/預備中」
READY_HOLD_TIME      = 1.5   # 需要靜止幾秒才算「預備完成」
SWING_COOLDOWN       = 2.0   # 揮桿後冷卻幾秒才能進入下一次預備
WRIST_LOW_THRESHOLD  = 0.6   # 手腕 Y 座標夠低 才進入預備
WRIST_RAISED_THRESHOLD = WRIST_LOW_THRESHOLD - 0.05  # 上桿時手腕需先離開低位區間
SELECT_ANGLE_RANGE = 45   # 往右揮的角度容許誤差（-45° 到 45° 算往右）
SELECT_SPEED_MIN   = 0.8  # 觸發選球的最低速度（比揮桿門檻低一點）
TARGET_SWITCH_COOLDOWN = 0.5  # 同一次選球手勢的最短切換間隔（秒）
total_targets      = 3    # 場上總共幾顆球可以選（跟組員 B 確認）
target_id          = 0    # 目前選中的目標球（0 = 自己的球）
# 攝影機
CAM_HAND_HIGH_Y    = 0.4
CAM_MOVE_THRESHOLD = 0.3 
CAM_SEND_INTERVAL  = 0.05
last_cam_send_time = 0   
last_target_switch_time = 0.0
target_swipe_locked = False
# 平滑濾波器參數
SMOOTH_FRAMES        = 5                          # 平均幾幀，越大越穩但揮桿反應越慢，建議 5~10
right_wrist_history  = deque(maxlen=SMOOTH_FRAMES)  # 右手腕歷史座標佇列
left_wrist_history   = deque(maxlen=SMOOTH_FRAMES)  # 左手腕歷史座標佇列
# ===== 狀態機變數 =====
STATE_CALIBRATING = "CALIBRATING" # 啟動校正中
STATE_WAITING = "WAITING"   # 等待使用者進入預備姿勢
STATE_READY   = "READY"     # 偵測到預備姿勢，等待揮桿
STATE_SWINGING = "SWINGING" # 已開始上桿，等待回到低位擊球區間
STATE_COOLDOWN = "COOLDOWN" # 揮桿完成，冷卻中
saved_speed_max = load_calibration()
speed_max_raw = (
    saved_speed_max
    if saved_speed_max is not None
    else SPEED_MAX_RAW
)
state = (
    STATE_WAITING
    if saved_speed_max is not None
    else STATE_CALIBRATING
)
still_since = None       # 記錄「開始靜止」的時間點
last_swing_time = 0

calibration_speeds = []
calibration_is_capturing = False
calibration_peak_speed = 0.0
calibration_capture_started = None
swing_is_capturing = False
swing_peak_speed = 0.0
swing_peak_angle = 0.0
swing_capture_started = None
prev_point = None
prev_left       = None 
last_sent_speed = 0.0  # 最後一次送出封包時的 speed 快照
last_sent_angle = 0.0  # 最後一次送出封包時的 angle 快照
# 狀態對應的提示文字與顏色
STATE_UI = {
    STATE_WAITING:  ("WAITING - Get Ready", (200, 200, 0)),
    STATE_READY:    ("READY - Swing Now", (0, 255, 0)),
    STATE_SWINGING: ("SWINGING - Return Low", (0, 255, 255)),
    STATE_COOLDOWN: ("COOLDOWN - Reset", (0, 128, 255)),
    STATE_CALIBRATING: ("CALIBRATING - Swing Hard", (0, 165, 255)),
}

print("感測器啟動...")
print(f"將透過 UDP 發送資料到 {UDP_IP}:{UDP_PORT}")
print("按下鍵盤 'q' 鍵結束程式。")

if DEBUG_CALIBRATION:
    debug_state = STATE_CALIBRATING
    debug_speeds = DEBUG_CALIBRATION_SPEEDS

    print("[校正測試] 使用模擬速度，不會開啟攝影機或寫入校正檔。")
    for index, speed in enumerate(debug_speeds, start=1):
        print(f"[校正] 第 {index}/{CALIBRATION_SWINGS} 桿：{speed:.3f}")

    speed_max_raw = calculate_calibration_speed(debug_speeds)
    debug_state = STATE_WAITING
    print(f"[校正完成] SPEED_MAX_RAW: {SPEED_MAX_RAW:.3f} -> {speed_max_raw:.3f}")
    print(f"[校正測試] 狀態：{debug_state}")

    sock.close()
    raise SystemExit(0)

cap = cv2.VideoCapture(0)   # 正式用攝影機
# cap = cv2.VideoCapture('swing.mp4')
fps = cap.get(cv2.CAP_PROP_FPS) or 30
frame_index = 0

while cap.isOpened():
    success, image = cap.read()
    if not success:
        print("無法讀取畫面。")
        break

    h, w, _ = image.shape
    image_rgb = cv2.cvtColor(image, cv2.COLOR_BGR2RGB)
    mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=image_rgb)

    now = time.time()
    timestamp_ms = int(frame_index * (1000 / fps))
    result = landmarker.detect_for_video(mp_image, timestamp_ms)
    frame_index += 1

    if result.pose_landmarks:
        landmarks = result.pose_landmarks[0]

        for lm in landmarks:
            cx, cy = int(lm.x * w), int(lm.y * h)
            cv2.circle(image, (cx, cy), 4, (0, 255, 0), -1)

        right_wrist = landmarks[RIGHT_WRIST]
        left_wrist  = landmarks[LEFT_WRIST]
        right_wrist_history.append((right_wrist.x, right_wrist.y))
        left_wrist_history.append((left_wrist.x,   left_wrist.y))

        # 計算平均值作為平滑後座標
        smooth_rx = sum(p[0] for p in right_wrist_history) / len(right_wrist_history)
        smooth_ry = sum(p[1] for p in right_wrist_history) / len(right_wrist_history)
        smooth_lx = sum(p[0] for p in left_wrist_history)  / len(left_wrist_history)
        smooth_ly = sum(p[1] for p in left_wrist_history)  / len(left_wrist_history)

        cur_point = (smooth_rx, smooth_ry, now)
        cur_left  = (smooth_lx, smooth_ly, now)
        left_hand_raised = smooth_ly < CAM_HAND_HIGH_Y 

        if left_hand_raised: # 左手舉高才進入攝影機控制邏輯
            cv2.putText(image, "CAM MODE", (w - 200, 40),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.9, (255, 100, 255), 2) # 畫面右上角顯示攝影機模式提示

            if prev_left is not None:  # 需要有上一幀才能算速度
                dl_x = cur_left[0] - prev_left[0] # 左手水平位移
                dl_t = cur_left[2] - prev_left[2] # 時間差

                if dl_t > 0:
                    left_speed_x = dl_x / dl_t # 水平移動速度（正=往右，負=往左）

                    if abs(left_speed_x) > CAM_MOVE_THRESHOLD:           # 速度夠快才送（過濾抖動）
                        if (now - last_cam_send_time) > CAM_SEND_INTERVAL:  # 頻率限制
                            direction = "right" if left_speed_x > 0 else "left"  # 判斷方向
                            cam_speed = round(min(abs(left_speed_x) / 2.0, 1.0), 2)  # 映射到 0~1

                            # 攝影機指令封包格式（type="camera"，跟揮桿封包用 type 區分）
                            payload = {
                                "type": "camera",
                                "direction": direction,
                                "speed": cam_speed
                            }
                            message = json.dumps(payload)
                            sock.sendto(message.encode('utf-8'), (UDP_IP, UDP_PORT)) 
                            print(f"[攝影機] 發送 -> {message}")
                            last_cam_send_time = now # 更新上次發送時間

        prev_left = cur_left # 更新左手腕上一幀位置（每幀都要更新，不管有沒有舉高）
        if prev_point is not None:
            dx = cur_point[0] - prev_point[0]
            dy = cur_point[1] - prev_point[1]
            dt = cur_point[2] - prev_point[2]

            if dt > 0:
                dist = math.sqrt(dx**2 + dy**2)
                speed = dist / dt
                angle = math.degrees(math.atan2(-dy, dx))

                # ===== 狀態機邏輯 =====
                if state == STATE_CALIBRATING:
                    # 只在手腕位於低位擊球區間時收集速度，避免量到起揮速度。
                    wrist_is_low = smooth_ry > WRIST_LOW_THRESHOLD

                    if not calibration_is_capturing:
                        if (
                            wrist_is_low
                            and speed > SPEED_THRESHOLD
                            and (now - last_swing_time) > SWING_COOLDOWN
                        ):
                            calibration_is_capturing = True
                            calibration_peak_speed = speed
                            calibration_capture_started = now
                            print("[校正] 偵測到低位揮桿，正在記錄擊球區間峰值...")

                    else:
                        if wrist_is_low:
                            calibration_peak_speed = max(calibration_peak_speed, speed)

                        if (now - calibration_capture_started) >= CALIBRATION_IMPACT_WINDOW:
                            calibration_speeds.append(calibration_peak_speed)
                            last_swing_time = now
                            calibration_is_capturing = False
                            calibration_capture_started = None

                            print(
                                f"[校正] 第 {len(calibration_speeds)}/{CALIBRATION_SWINGS} 桿"
                                f"擊球區間峰值：{calibration_peak_speed:.3f}"
                            )

                            if len(calibration_speeds) >= CALIBRATION_SWINGS:
                                speed_max_raw = calculate_calibration_speed(calibration_speeds)
                                state = STATE_WAITING
                                still_since = None

                                print(
                                    f"[校正完成] SPEED_MAX_RAW: "
                                    f"{SPEED_MAX_RAW:.3f} -> {speed_max_raw:.3f}"
                                )
                                save_calibration(speed_max_raw)

                            calibration_peak_speed = 0.0

                elif state == STATE_WAITING:
                    if (now - last_swing_time) > SWING_COOLDOWN:
                        is_swipe_right = (
                            speed > SELECT_SPEED_MIN and
                            -SELECT_ANGLE_RANGE <= angle <= SELECT_ANGLE_RANGE
                        )
                        if is_swipe_right:
                            if (
                                not target_swipe_locked
                                and (now - last_target_switch_time) >= TARGET_SWITCH_COOLDOWN
                            ):
                                target_id = (target_id + 1) % total_targets
                                last_target_switch_time = now
                                target_swipe_locked = True
                                print(f"[選球] 切換目標 → 球員 {target_id} 的球")

                            still_since = None  # 右揮期間不進入預備姿勢
                        elif speed < SELECT_SPEED_MIN:
                            # 手腕速度回到低於選球門檻後，才允許下一次右揮切換。
                            target_swipe_locked = False
                        wrist_is_low = smooth_ry > WRIST_LOW_THRESHOLD
                        if speed < STILL_THRESHOLD and wrist_is_low:
                            if still_since is None:
                                still_since = now  # 開始計靜止時間
                            elif (now - still_since) >= READY_HOLD_TIME:
                                state = STATE_READY  # 靜止夠久，進入預備完成
                                print("[狀態] 預備完成，等待揮桿")
                        else:
                            if not is_swipe_right:
                                still_since = None

                elif state == STATE_READY:
                    # 手腕先抬離低位，才視為開始上桿，避免起桿立即被判定為擊球。
                    if smooth_ry < WRIST_RAISED_THRESHOLD:
                        state = STATE_SWINGING
                        print("[狀態] 偵測到上桿，等待回到低位擊球區間")

                elif state == STATE_SWINGING:
                    wrist_is_low = smooth_ry > WRIST_LOW_THRESHOLD

                    if not swing_is_capturing:
                        if wrist_is_low and speed > SPEED_THRESHOLD:
                            swing_is_capturing = True
                            swing_peak_speed = speed
                            swing_peak_angle = angle
                            swing_capture_started = now
                            print("[揮桿] 偵測到低位擊球，正在記錄峰值...")

                    else:
                        if wrist_is_low and speed > swing_peak_speed:
                            swing_peak_speed = speed
                            swing_peak_angle = angle

                        if (now - swing_capture_started) >= CALIBRATION_IMPACT_WINDOW:
                            normalized = (swing_peak_speed - SPEED_MIN_RAW) / (speed_max_raw - SPEED_MIN_RAW)
                            normalized = max(0.0, min(1.0, normalized))
                            game_speed = round((normalized ** 1.5) * 100, 1)
                            game_angle = max(8.0, min(45.0, 20.0 + swing_peak_angle * 0.2))
                            game_angle = round(game_angle, 1)

                            payload = {
                                "type": "swing",
                                "speed": game_speed,
                                "angle": game_angle,
                                "target_id": target_id
                            }
                            message = json.dumps(payload)
                            sock.sendto(message.encode('utf-8'), (UDP_IP, UDP_PORT))
                            last_sent_speed = game_speed
                            last_sent_angle = game_angle
                            print(f"[揮桿偵測] 發送 -> {message}")

                            last_swing_time = now
                            still_since = None
                            swing_is_capturing = False
                            swing_peak_speed = 0.0
                            swing_capture_started = None
                            state = STATE_COOLDOWN

                elif state == STATE_COOLDOWN:
                    if (now - last_swing_time) > SWING_COOLDOWN:
                        state = STATE_WAITING
                        print("[狀態] 冷卻完成，請再次進入預備姿勢")

                # 畫面顯示即時速度與角度
                cv2.putText(image, f"Last Speed: {last_sent_speed:.1f}", (10, 30),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(image, f"Last Angle: {last_sent_angle:.1f}", (10, 60),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(image, f"Raw Speed: {speed:.3f}", (10, 120),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.7, (150, 150, 150), 1)

        prev_point = cur_point

    # ===== 顯示目前狀態提示 =====
    label, color = STATE_UI[state]
    if state == STATE_CALIBRATING:
        cv2.putText(
            image,
            f"Full swings: {len(calibration_speeds)} / {CALIBRATION_SWINGS}",
            (10, 90),
            cv2.FONT_HERSHEY_SIMPLEX,
            0.7,
            (0, 165, 255),
            2,
        )
    # WAITING 時額外顯示靜止進度條
    if state == STATE_WAITING and still_since is not None:
        elapsed = now - still_since
        progress = min(elapsed / READY_HOLD_TIME, 1.0)
        bar_w = int(300 * progress)
        cv2.rectangle(image, (10, 95), (310, 115), (50, 50, 50), -1)
        cv2.rectangle(image, (10, 95), (10 + bar_w, 115), (0, 220, 0), -1)
        cv2.putText(image, f"Hold still: {elapsed:.1f}s / {READY_HOLD_TIME}s",
                    (10, 90), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (200, 200, 200), 1)

    cv2.putText(image, label, (10, h - 20),
                cv2.FONT_HERSHEY_SIMPLEX, 0.9, color, 2)
    cv2.putText(image, f"Target: Player {target_id}", (10, h - 50),  # 顯示目前選中的目標球
                cv2.FONT_HERSHEY_SIMPLEX, 0.9, (255, 200, 0), 2)
    
    cv2.imshow('AI Golf Sensor', image)
    key = cv2.waitKey(1) & 0xFF

    if key == ord('q'):
        break

    elif key == ord('r'):
        calibration_speeds.clear()
        speed_max_raw = SPEED_MAX_RAW
        still_since = None
        last_swing_time = 0
        swing_is_capturing = False
        swing_peak_speed = 0.0
        swing_capture_started = None
        state = STATE_CALIBRATING
        print("[校正] 已重新開始校正，請全力揮桿三次。")

cap.release()
cv2.destroyAllWindows()
sock.close()
