import cv2
import numpy as np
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
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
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
    if getattr(sys, "frozen", False):
        return os.path.join(sys._MEIPASS, relative_path)
    return os.path.join(os.path.dirname(os.path.abspath(__file__)), relative_path)

def get_calibration_file():
    if getattr(sys, "frozen", False):
        app_data = os.environ.get("LOCALAPPDATA", os.path.expanduser("~"))
        settings_directory = os.path.join(app_data, "GolfGame", "UserSettings")
    else:
        settings_directory = os.path.join(os.path.dirname(os.path.abspath(__file__)), "UserSettings")
    return os.path.join(settings_directory, "swing_calibration.json")

def load_calibration():
    try:
        with open(CALIBRATION_FILE, "r", encoding="utf-8") as file:
            saved_speed = float(json.load(file)["speed_max_raw"])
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
UDP_PORT = 5052 # 發送給 Unity 的 Port
CMD_PORT = 5053 # 接收 Unity 指令的 Port
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

# Unity play mode uses an in-game HUD. Enable this only when debugging detection.
SHOW_DEBUG_WINDOW = True
STATUS_SEND_INTERVAL = 0.20
last_status_send_time = 0.0
last_status_signature = None

# Local preview stream for the Unity in-game RawImage.
PREVIEW_PORT = 5054
PREVIEW_PATH = "/frame.jpg"
PREVIEW_WIDTH = 480
PREVIEW_FPS = 10.0
PREVIEW_SMOOTH_FRAMES = 5
preview_landmark_history = [deque(maxlen=PREVIEW_SMOOTH_FRAMES) for _ in range(33)]
latest_preview_frame = None
preview_frame_lock = threading.Lock()
last_preview_frame_time = 0.0

# 動態開關控制
is_active = True  # Host 啟動偵測器時立即開始，避免第一個 wake_up 封包遺失。
WAKE_UP_COOLDOWN = 2.0
wake_up_cooldown_until = 0.0
reset_after_wake = False
calibration_requested = False

def command_listener():
    global is_active, wake_up_cooldown_until, reset_after_wake, target_id, calibration_requested
    cmd_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    cmd_sock.bind((UDP_IP, CMD_PORT))
    print(f"[系統] 啟動指令監聽器，Port: {CMD_PORT}")
    
    while True:
        try:
            data, _ = cmd_sock.recvfrom(1024)
            msg = json.loads(data.decode('utf-8'))
            command = msg.get("command")
            
            if command == "wake_up":
                target_id = int(msg.get("target_id", target_id))
                if not is_active:
                    print("\n[系統] 收到 wake_up 指令 喚醒偵測")
                    is_active = True
                    wake_up_cooldown_until = time.time() + WAKE_UP_COOLDOWN
                    reset_after_wake = True
            elif command == "target_update":
                target_id = int(msg.get("target_id", target_id))
                print(f"[選球] Unity 已切換至 Player {target_id + 1}")
            elif command == "start_calibration":
                calibration_requested = True
                print("[Calibration] Start request received from Unity.")
            elif command == "sleep":
                if is_active:
                    print("\n[系統] 收到 sleep 指令 暫停運算")
                    is_active = False
        except Exception as e:
            pass

# 啟動背景監聽執行緒
listener_thread = threading.Thread(target=command_listener, daemon=True)
listener_thread.start()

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
LEFT_WRIST  = 15
RIGHT_SHOULDER = 12
LEFT_SHOULDER  = 11
RIGHT_HIP = 24
LEFT_HIP  = 23

# ===== 參數設定 =====
SPEED_THRESHOLD      = 1.2   
SPEED_MIN_RAW        = 1.2   
SPEED_MAX_RAW        = 5.0   
CALIBRATION_SWINGS   = 3     
CALIBRATION_IMPACT_WINDOW = 0.2  
CALIBRATION_READY_HOLD_TIME = 1.0
STILL_THRESHOLD      = 0.40  
READY_UNSTABLE_GRACE_TIME = 0.35
READY_HOLD_TIME      = 5.0   
SWING_COOLDOWN       = 2.0   
WRIST_LOW_THRESHOLD  = 0.6   
# 開始 READY 讀條時使用較嚴格的低位門檻；讀條開始後則以
# WRIST_LOW_THRESHOLD 維持，避免手腕微小抖動反覆中斷讀條。
READY_START_LOW_THRESHOLD = 0.68
WRIST_RAISED_THRESHOLD = WRIST_LOW_THRESHOLD - 0.03  
RAISED_HOLD_TIME = 0.15
MAX_SHOULDER_WIDTH = 0.60
FRAME_MARGIN = 0.05
MIN_LANDMARK_VISIBILITY = 0.5
REQUIRED_BODY_LANDMARKS = (
    RIGHT_SHOULDER, LEFT_SHOULDER,
    RIGHT_HIP, LEFT_HIP,
)
SELECT_ANGLE_RANGE = 45   
SELECT_SPEED_MIN   = 0.8  
TARGET_SWITCH_COOLDOWN = 0.5  
target_id          = 0

CAM_HAND_HIGH_Y    = 0.4
CAM_SEND_INTERVAL  = 0.05
last_cam_send_time = 0   
last_target_switch_time = 0.0
target_swipe_locked = False
target_selection_locked = False
cam_mode_locked = False
# 平滑濾波器參數
SMOOTH_FRAMES        = 8                             # 平均幾幀，越大越穩但揮桿反應越慢，建議 5~10
right_wrist_history  = deque(maxlen=SMOOTH_FRAMES) # 右手腕歷史座標佇列
left_wrist_history   = deque(maxlen=SMOOTH_FRAMES) # 左手腕歷史座標佇列

# ===== 狀態機變數 =====
STATE_CALIBRATING = "CALIBRATING"   # 啟動校正中
STATE_WAITING = "WAITING"   # 等待使用者進入預備姿勢
STATE_READY   = "READY"     # 偵測到預備姿勢，等待揮桿
STATE_SWINGING = "SWINGING" # 已開始上桿，等待回到低位擊球區間
STATE_COOLDOWN = "COOLDOWN" # 揮桿完成，冷卻中

saved_speed_max = load_calibration()
speed_max_raw = saved_speed_max if saved_speed_max is not None else SPEED_MAX_RAW
state = STATE_WAITING if saved_speed_max is not None else STATE_CALIBRATING

still_since = None  # 記錄「開始靜止」的時間點
last_still_time = 0.0
last_swing_time = 0
calibration_speeds = []
calibration_is_capturing = False
calibration_peak_speed = 0.0
calibration_capture_started = None
CALIBRATION_WAITING_FOR_READY = "WAITING_FOR_READY"
CALIBRATION_WAITING_FOR_RAISE = "WAITING_FOR_RAISE"
CALIBRATION_WAITING_FOR_IMPACT = "WAITING_FOR_IMPACT"
calibration_phase = CALIBRATION_WAITING_FOR_READY
calibration_still_since = None
calibration_raised_since = None
calibration_top_y = None
swing_is_capturing = False
swing_peak_speed = 0.0
swing_peak_angle = 0.0
swing_capture_started = None
swing_top_y = None
swing_impact_y = None
raised_since = None
prev_point = None
last_sent_speed = 0.0   # 最後一次送出封包時的 speed 快照
last_sent_angle = 0.0   # 最後一次送出封包時的 angle 快照
# 狀態對應的提示文字與顏色
STATE_UI = {
    STATE_WAITING:  ("WAITING - Get Ready", (200, 200, 0)),
    STATE_READY:    ("READY - Swing Now", (0, 255, 0)),
    STATE_SWINGING: ("SWINGING - Return Low", (0, 255, 255)),
    STATE_COOLDOWN: ("COOLDOWN - Reset", (0, 128, 255)),
    STATE_CALIBRATING: ("CALIBRATING - Swing Hard", (0, 165, 255)),
}

CALIBRATION_UI = {
    CALIBRATION_WAITING_FOR_READY: ("CALIBRATING - Hold Ready", (0, 165, 255)),
    CALIBRATION_WAITING_FOR_RAISE: ("CALIBRATING - Raise Right Hand", (0, 165, 255)),
    CALIBRATION_WAITING_FOR_IMPACT: ("CALIBRATING - Swing Hard", (0, 165, 255)),
}

def reset_calibration_attempt():
    """Discard an incomplete calibration swing and require a fresh ready pose."""
    global calibration_phase, calibration_still_since, calibration_raised_since
    global calibration_top_y, calibration_is_capturing, calibration_peak_speed
    global calibration_capture_started

    calibration_phase = CALIBRATION_WAITING_FOR_READY
    calibration_still_since = None
    calibration_raised_since = None
    calibration_top_y = None
    calibration_is_capturing = False
    calibration_peak_speed = 0.0
    calibration_capture_started = None

def send_sensor_status(status, message, force=False):
    """Send the current detector state to Unity without flooding the UDP receiver."""
    global last_status_send_time, last_status_signature

    now = time.time()
    signature = (status, message, target_id, round(last_sent_speed, 1), round(last_sent_angle, 1))
    if (not force and signature == last_status_signature and
            now - last_status_send_time < STATUS_SEND_INTERVAL):
        return

    payload = {
        "type": "sensor_status",
        "state": status,
        "message": message,
        "target_id": target_id,
        "speed": last_sent_speed,
        "angle": last_sent_angle,
    }
    sock.sendto(json.dumps(payload).encode("utf-8"), (UDP_IP, UDP_PORT))
    last_status_send_time = now
    last_status_signature = signature

def show_debug_window(image):
    """Keep the OpenCV preview available for debugging, but hide it in normal play."""
    if not SHOW_DEBUG_WINDOW:
        return None

    cv2.imshow("AI Golf Sensor", image)
    return cv2.waitKey(1) & 0xFF

class PreviewFrameHandler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path != PREVIEW_PATH:
            self.send_error(404)
            return

        with preview_frame_lock:
            frame = latest_preview_frame

        if frame is None:
            self.send_error(503, "Camera frame is not ready")
            return

        self.send_response(200)
        self.send_header("Content-Type", "image/jpeg")
        self.send_header("Content-Length", str(len(frame)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(frame)

    def log_message(self, format, *args):
        # Unity polls this endpoint frequently, so suppress HTTP access logs.
        pass

def start_preview_server():
    try:
        server = ThreadingHTTPServer((UDP_IP, PREVIEW_PORT), PreviewFrameHandler)
        server.daemon_threads = True
        threading.Thread(target=server.serve_forever, daemon=True).start()
        print(f"[Preview] Unity camera preview: http://{UDP_IP}:{PREVIEW_PORT}{PREVIEW_PATH}")
        return server
    except OSError as error:
        print(f"[Preview] Failed to start local preview server: {error}")
        return None

def publish_preview_frame(image, landmarks=None, message="", ready_progress=None):
    """Publish a skeleton-only preview without exposing the camera image."""
    global latest_preview_frame, last_preview_frame_time

    smoothed_points = [None] * len(preview_landmark_history)
    if landmarks is None:
        for history in preview_landmark_history:
            history.clear()
    else:
        for index, history in enumerate(preview_landmark_history):
            if index >= len(landmarks) or landmarks[index].visibility < MIN_LANDMARK_VISIBILITY:
                history.clear()
                continue
            landmark = landmarks[index]
            history.append((landmark.x, landmark.y))
            smoothed_points[index] = (
                sum(point[0] for point in history) / len(history),
                sum(point[1] for point in history) / len(history),
            )

    now = time.time()
    if now - last_preview_frame_time < 1.0 / PREVIEW_FPS:
        return

    height, width = image.shape[:2]
    preview_height = max(1, round(height * PREVIEW_WIDTH / width))
    preview = np.full((preview_height, PREVIEW_WIDTH, 3), (28, 24, 20), dtype=np.uint8)
    if landmarks:
        points = [
            (int(point[0] * PREVIEW_WIDTH), int(point[1] * preview_height)) if point else None
            for point in smoothed_points
        ]
        connections = (
            (11, 12), (11, 13), (13, 15), (12, 14), (14, 16),
            (11, 23), (12, 24), (23, 24),
            (23, 25), (25, 27), (27, 29), (29, 31), (27, 31),
            (24, 26), (26, 28), (28, 30), (30, 32), (28, 32),
            (15, 17), (15, 19), (15, 21), (17, 19),
            (16, 18), (16, 20), (16, 22), (18, 20),
        )
        for start, end in connections:
            if points[start] is not None and points[end] is not None:
                cv2.line(preview, points[start], points[end], (180, 220, 80), 2, cv2.LINE_AA)
        for point in points:
            if point is not None:
                cv2.circle(preview, point, 3, (100, 255, 120), -1, cv2.LINE_AA)

    if message:
        cv2.putText(preview, message, (8, 22), cv2.FONT_HERSHEY_SIMPLEX,
                    0.42, (255, 255, 255), 1, cv2.LINE_AA)
    if ready_progress is not None:
        progress = max(0.0, min(1.0, ready_progress))
        left, right = 10, PREVIEW_WIDTH - 10
        bottom = preview_height - 10
        top = bottom - 12
        cv2.rectangle(preview, (left, top), (right, bottom), (70, 70, 70), -1)
        if progress > 0:
            fill_right = left + int((right - left) * progress)
            cv2.rectangle(preview, (left, top), (fill_right, bottom), (60, 220, 80), -1)
    encoded, buffer = cv2.imencode(".jpg", preview, [cv2.IMWRITE_JPEG_QUALITY, 75])
    if not encoded:
        return

    with preview_frame_lock:
        latest_preview_frame = buffer.tobytes()
    last_preview_frame_time = now

def is_landmark_in_frame(landmark):
    visibility = getattr(landmark, "visibility", 1.0)
    return (
        visibility is not None and visibility >= MIN_LANDMARK_VISIBILITY and
        FRAME_MARGIN <= landmark.x <= 1.0 - FRAME_MARGIN and
        FRAME_MARGIN <= landmark.y <= 1.0 - FRAME_MARGIN
    )

preview_server = start_preview_server()

print("感測器啟動...")
print(f"將透過 UDP 發送資料到 {UDP_IP}:{UDP_PORT}")
print("按下鍵盤 'q' 鍵結束程式。")

cap = cv2.VideoCapture(0)   # 正式用攝影機
fps = cap.get(cv2.CAP_PROP_FPS) or 30
frame_index = 0

while cap.isOpened():
    success, image = cap.read()
    if not success:
        break

    h, w, _ = image.shape

    # 休眠模式：只顯示畫面，不跑 MediaPipe 運算
    if not is_active:
        # 清除歷史軌跡，避免喚醒時發生瞬間位移
        right_wrist_history.clear()
        left_wrist_history.clear()
        prev_point = None
        
        cv2.rectangle(image, (0, 0), (w, 80), (0, 0, 0), -1)
        cv2.putText(image, "SLEEPING MODE", (20, 50), cv2.FONT_HERSHEY_SIMPLEX, 1.2, (0, 0, 255), 3)
        cv2.putText(image, "Waiting for your turn...", (w//2 - 100, h//2), cv2.FONT_HERSHEY_SIMPLEX, 1, (200, 200, 200), 2)
        send_sensor_status("SLEEPING", "SLEEPING - Waiting for your turn")
        publish_preview_frame(image, message="SLEEPING - Waiting for your turn")
        if show_debug_window(image) == ord("q"):
            break
        continue

    # 以下為正常喚醒狀態下的 MediaPipe 運算
    image_rgb = cv2.cvtColor(image, cv2.COLOR_BGR2RGB)
    mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=image_rgb)

    now = time.time()
    if calibration_requested:
        calibration_requested = False
        calibration_speeds.clear()
        speed_max_raw = SPEED_MAX_RAW
        last_swing_time = 0
        still_since = None
        reset_calibration_attempt()
        state = STATE_CALIBRATING
        target_swipe_locked = True
        target_selection_locked = True
        cam_mode_locked = True
        print("[Calibration] Reset complete. Hold a stable ready pose.")

    if reset_after_wake:
        still_since = None
        last_still_time = 0.0
        raised_since = None
        target_swipe_locked = False
        target_selection_locked = False
        cam_mode_locked = False
        if state == STATE_CALIBRATING:
            reset_calibration_attempt()
        if state in (STATE_READY, STATE_SWINGING, STATE_COOLDOWN):
            state = STATE_WAITING
        reset_after_wake = False

    timestamp_ms = int(frame_index * (1000 / fps))
    result = landmarker.detect_for_video(mp_image, timestamp_ms)
    frame_index += 1

    if result.pose_landmarks:
        landmarks = result.pose_landmarks[0]
        
        # 繪製骨架節點
        for lm in landmarks:
            cx, cy = int(lm.x * w), int(lm.y * h)
            cv2.circle(image, (cx, cy), 4, (0, 255, 0), -1)

        shoulder_width = abs(
            landmarks[RIGHT_SHOULDER].x - landmarks[LEFT_SHOULDER].x
        )
        body_is_in_frame = all(
            is_landmark_in_frame(landmarks[index])
            for index in REQUIRED_BODY_LANDMARKS
        )
        if shoulder_width > MAX_SHOULDER_WIDTH or not body_is_in_frame:
            # 上半身未完整入鏡或過於靠近鏡頭時，關節點容易跳動；暫停所有手勢判定。
            right_wrist_history.clear()
            left_wrist_history.clear()
            prev_point = None
            still_since = None
            raised_since = None
            swing_is_capturing = False
            if state == STATE_CALIBRATING:
                reset_calibration_attempt()
            if state in (STATE_READY, STATE_SWINGING, STATE_COOLDOWN):
                state = STATE_WAITING

            cv2.putText(image, "STEP BACK - Keep upper body in frame", (10, 90),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)
            send_sensor_status("STEP_BACK", "STEP BACK - Keep upper body in frame")
            publish_preview_frame(image, landmarks, "STEP BACK - Keep upper body in frame")
            if show_debug_window(image) == ord("q"):
                break
            continue

        right_wrist = landmarks[RIGHT_WRIST]
        left_wrist  = landmarks[LEFT_WRIST]
        right_wrist_history.append((right_wrist.x, right_wrist.y))
        left_wrist_history.append((left_wrist.x,   left_wrist.y))

        smooth_rx = sum(p[0] for p in right_wrist_history) / len(right_wrist_history)
        smooth_ry = sum(p[1] for p in right_wrist_history) / len(right_wrist_history)
        smooth_lx = sum(p[0] for p in left_wrist_history)  / len(left_wrist_history)
        smooth_ly = sum(p[1] for p in left_wrist_history)  / len(left_wrist_history)

        cur_point = (smooth_rx, smooth_ry, now)
        left_hand_raised = smooth_ly < CAM_HAND_HIGH_Y 
        right_hand_raised = smooth_ry < CAM_HAND_HIGH_Y
        camera_direction = None

        # 攝影機轉向控制
        if (not cam_mode_locked and now >= wake_up_cooldown_until and
                state == STATE_WAITING and still_since is None):
            if left_hand_raised and not right_hand_raised:
                camera_direction = "left"
            elif right_hand_raised and not left_hand_raised:
                camera_direction = "right"

            if camera_direction is not None:
                cv2.putText(image, f"CAM MODE - {camera_direction.upper()}", (w - 260, 40),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255, 100, 255), 2)
                if (now - last_cam_send_time) > CAM_SEND_INTERVAL:
                    payload = {
                        "type": "camera",
                        "direction": camera_direction,
                        "speed": 1.0
                    }
                    message = json.dumps(payload)
                    sock.sendto(message.encode('utf-8'), (UDP_IP, UDP_PORT))
                    print(f"[攝影機] 發送 -> {message}")
                    last_cam_send_time = now

        if prev_point is not None:
            dx = cur_point[0] - prev_point[0]
            dy = cur_point[1] - prev_point[1]
            dt = cur_point[2] - prev_point[2]

            if dt > 0:
                dist = math.sqrt(dx**2 + dy**2)
                speed = dist / dt
                angle = math.degrees(math.atan2(-dy, dx))

                # 狀態機邏輯
                if state == STATE_CALIBRATING:
                    both_wrists_low = (
                        smooth_ry > WRIST_LOW_THRESHOLD and
                        smooth_ly > WRIST_LOW_THRESHOLD
                    )

                    if calibration_phase == CALIBRATION_WAITING_FOR_READY:
                        if both_wrists_low and speed < STILL_THRESHOLD:
                            if calibration_still_since is None:
                                calibration_still_since = now
                            elif (now - calibration_still_since) >= CALIBRATION_READY_HOLD_TIME:
                                calibration_phase = CALIBRATION_WAITING_FOR_RAISE
                                calibration_raised_since = None
                                print("[Calibration] Ready pose confirmed. Raise your right hand.")
                        else:
                            calibration_still_since = None

                    elif calibration_phase == CALIBRATION_WAITING_FOR_RAISE:
                        if smooth_ry < WRIST_RAISED_THRESHOLD:
                            if calibration_raised_since is None:
                                calibration_raised_since = now
                            elif (now - calibration_raised_since) >= RAISED_HOLD_TIME:
                                calibration_phase = CALIBRATION_WAITING_FOR_IMPACT
                                calibration_top_y = smooth_ry
                                calibration_raised_since = None
                                print("[Calibration] Backswing detected. Swing down hard.")
                        else:
                            calibration_raised_since = None

                    elif calibration_phase == CALIBRATION_WAITING_FOR_IMPACT:
                        calibration_top_y = min(calibration_top_y, smooth_ry)
                        wrist_is_low = smooth_ry > WRIST_LOW_THRESHOLD

                        if not calibration_is_capturing:
                            if (wrist_is_low and speed > SPEED_THRESHOLD and
                                    (now - last_swing_time) > SWING_COOLDOWN):
                                calibration_is_capturing = True
                                calibration_peak_speed = speed
                                calibration_capture_started = now
                                print("[Calibration] Impact detected. Recording speed...")
                        else:
                            if wrist_is_low:
                                calibration_peak_speed = max(calibration_peak_speed, speed)

                            if (now - calibration_capture_started) >= CALIBRATION_IMPACT_WINDOW:
                                calibration_speeds.append(calibration_peak_speed)
                                last_swing_time = now
                                print(f"[Calibration] Swing {len(calibration_speeds)} speed: {calibration_peak_speed:.3f}")

                                if len(calibration_speeds) >= CALIBRATION_SWINGS:
                                    speed_max_raw = calculate_calibration_speed(calibration_speeds)
                                    state = STATE_WAITING
                                    still_since = None
                                    target_swipe_locked = False
                                    target_selection_locked = False
                                    cam_mode_locked = False
                                    print(f"[Calibration complete] SPEED_MAX_RAW set to {speed_max_raw:.3f}")
                                    save_calibration(speed_max_raw)

                                reset_calibration_attempt()

                elif state == STATE_WAITING:
                    if (now - last_swing_time) > SWING_COOLDOWN and now >= wake_up_cooldown_until:
                        is_swipe_right = (speed > SELECT_SPEED_MIN and -SELECT_ANGLE_RANGE <= angle <= SELECT_ANGLE_RANGE)
                        if is_swipe_right and camera_direction is None and still_since is None:
                            if (not target_selection_locked and not target_swipe_locked and
                                    (now - last_target_switch_time) >= TARGET_SWITCH_COOLDOWN):
                                last_target_switch_time = now
                                target_swipe_locked = True
                                print("[選球] 偵測到手勢，已發送切換目標訊號給 Unity")
                                still_since = None  
                                
                                payload = {
                                    "type": "switch_target"
                                }
                                sock.sendto(json.dumps(payload).encode('utf-8'), (UDP_IP, UDP_PORT))
                                
                                
                        elif speed < SELECT_SPEED_MIN:
                            target_swipe_locked = False
                        
                        both_wrists_low = (
                            smooth_ry > WRIST_LOW_THRESHOLD and
                            smooth_ly > WRIST_LOW_THRESHOLD
                        )
                        ready_pose_is_valid = (
                            smooth_ry > READY_START_LOW_THRESHOLD and
                            smooth_ly > READY_START_LOW_THRESHOLD
                            if still_since is None
                            else both_wrists_low
                        )
                        if speed < STILL_THRESHOLD and ready_pose_is_valid:
                            last_still_time = now
                            if still_since is None:
                                still_since = now  # 開始計靜止時間
                            elif (now - still_since) >= READY_HOLD_TIME:
                                state = STATE_READY  # 靜止夠久，進入預備完成
                                raised_since = None
                                target_swipe_locked = True
                                target_selection_locked = True
                                cam_mode_locked = True
                                print("[狀態] 預備完成，等待揮桿")
                        else:
                            if (not is_swipe_right and
                                    (now - last_still_time) > READY_UNSTABLE_GRACE_TIME):
                                still_since = None

                elif state == STATE_READY:
                    if smooth_ry < WRIST_RAISED_THRESHOLD:
                        if raised_since is None:
                            raised_since = now
                        elif (now - raised_since) >= RAISED_HOLD_TIME:
                            state = STATE_SWINGING
                            swing_top_y = smooth_ry
                            swing_impact_y = None
                            raised_since = None
                            print("[狀態] 偵測到上桿，等待回到低位擊球區間")
                    else:
                        raised_since = None

                elif state == STATE_SWINGING:
                    wrist_is_low = smooth_ry > WRIST_LOW_THRESHOLD
                    if swing_top_y is None or smooth_ry < swing_top_y:
                        swing_top_y = smooth_ry

                    if not swing_is_capturing:
                        if wrist_is_low and speed > SPEED_THRESHOLD:
                            swing_is_capturing = True
                            swing_peak_speed = speed
                            swing_peak_angle = angle
                            swing_capture_started = now
                            swing_impact_y = smooth_ry
                            print("[揮桿] 偵測到低位擊球，正在記錄峰值...")

                    else:
                        swing_impact_y = max(swing_impact_y, smooth_ry)
                        if wrist_is_low and speed > swing_peak_speed:
                            swing_peak_speed = speed
                            swing_peak_angle = angle

                        if (now - swing_capture_started) >= CALIBRATION_IMPACT_WINDOW:
                            normalized = (swing_peak_speed - SPEED_MIN_RAW) / (speed_max_raw - SPEED_MIN_RAW)
                            normalized = max(0.0, min(1.0, normalized))
                            game_speed = round((normalized ** 1.5) * 100, 1)
                            swing_height = max(
                                0.0,
                                swing_impact_y - swing_top_y
                            )
                            required_lift = (
                                WRIST_LOW_THRESHOLD - WRIST_RAISED_THRESHOLD
                            )
                            effective_swing_height = max(
                                0.0,
                                swing_height - required_lift
                            )
                            game_angle = max(
                                10.0,
                                min(45.0, 10.0 + effective_swing_height * 60.0)
                            )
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
                            swing_top_y = None
                            swing_impact_y = None
                            raised_since = None
                            state = STATE_COOLDOWN

                elif state == STATE_COOLDOWN:
                    if (now - last_swing_time) > SWING_COOLDOWN:
                        state = STATE_WAITING
                        target_swipe_locked = False
                        target_selection_locked = False
                        cam_mode_locked = False
                        print("[狀態] 冷卻完成，請再次進入預備姿勢")

                # 畫面顯示即時速度與角度
                cv2.putText(image, f"Last Speed: {last_sent_speed:.1f}", (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(image, f"Last Angle: {last_sent_angle:.1f}", (10, 60), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(image, f"Raw Speed: {speed:.3f}", (10, 120), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (150, 150, 150), 1)

        prev_point = cur_point

    label, color = STATE_UI[state]
    if state == STATE_CALIBRATING:
        label, color = CALIBRATION_UI[calibration_phase]
        label = f"{label} ({len(calibration_speeds)} / {CALIBRATION_SWINGS})"
    status_state = state
    status_message = label
    if not result.pose_landmarks:
        status_state = "NO_POSE"
        status_message = "STEP INTO VIEW - Upper body required"
    if state == STATE_CALIBRATING:
        cv2.putText(image, f"Full swings: {len(calibration_speeds)} / {CALIBRATION_SWINGS}", (10, 90), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 165, 255), 2)
    if state == STATE_WAITING and still_since is not None:
        elapsed = now - still_since
        progress = min(elapsed / READY_HOLD_TIME, 1.0)
        bar_w = int(300 * progress)
        cv2.rectangle(image, (10, 95), (310, 115), (50, 50, 50), -1)
        cv2.rectangle(image, (10, 95), (10 + bar_w, 115), (0, 220, 0), -1)

    cv2.putText(image, label, (10, h - 20), cv2.FONT_HERSHEY_SIMPLEX, 0.9, color, 2)
    cv2.putText(image, f"Target: Player {target_id + 1}", (10, h - 50),
                cv2.FONT_HERSHEY_SIMPLEX, 0.9, (255, 200, 0), 2)
    
    
    if now < wake_up_cooldown_until:
        remaining = wake_up_cooldown_until - now
        cv2.putText(image, f"WAKING UP - Please wait {remaining:.1f}s", (10, 90),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 165, 255), 2)
        status_state = "WAKING_UP"
        status_message = "WAKING UP - Please wait"
    
    send_sensor_status(status_state, status_message)
    preview_landmarks = result.pose_landmarks[0] if result.pose_landmarks else None
    preview_ready_progress = None
    if preview_landmarks and status_state == STATE_WAITING:
        preview_ready_progress = 0.0 if still_since is None else min((now - still_since) / READY_HOLD_TIME, 1.0)
    elif status_state == STATE_READY:
        preview_ready_progress = 1.0
    publish_preview_frame(image, preview_landmarks, status_message, preview_ready_progress)
    key = show_debug_window(image)
    if key == ord("q"):
        break

    if key == ord("r"):
        calibration_speeds.clear()
        speed_max_raw = SPEED_MAX_RAW
        still_since = None
        last_swing_time = 0
        swing_is_capturing = False
        swing_top_y = None
        swing_impact_y = None
        reset_calibration_attempt()
        state = STATE_CALIBRATING

cap.release()
cv2.destroyAllWindows()
if preview_server is not None:
    preview_server.shutdown()
    preview_server.server_close()
sock.close()
