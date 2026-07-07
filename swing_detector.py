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

# ===== 1. UDP 設定 =====
UDP_IP = "127.0.0.1"   # Unity 若跑在同一台電腦，用 localhost
UDP_PORT = 5052        # 與組員 B 約定好的 Port
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

# ===== 2. 下載/載入姿勢模型 =====
MODEL_PATH = "pose_landmarker.task"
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

# ===== 3. 開啟攝影機（即時用，正式 Demo 建議用攝影機而非影片檔）=====
cap = cv2.VideoCapture(0)   # 改回攝影機；測試時也可用 'swing.mp4'
fps = cap.get(cv2.CAP_PROP_FPS) or 30
frame_index = 0

RIGHT_WRIST = 16

# 用於計算速度/角度的歷史紀錄
prev_point = None       # (x, y, time)
SPEED_THRESHOLD = 1.2    # 正規化單位/秒，超過這個值才視為「揮桿瞬間」(需依現場測試調整)
SWING_COOLDOWN = 1.0     # 秒，避免同一次揮桿被重複偵測
last_swing_time = 0

print("感測器啟動，開始偵測揮桿動作...")
print(f"將透過 UDP 發送資料到 {UDP_IP}:{UDP_PORT}")
print("按下鍵盤 'q' 鍵結束程式。")

while cap.isOpened():
    success, image = cap.read()
    if not success:
        print("無法讀取畫面，請確認攝影機狀態。")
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
        cur_point = (right_wrist.x, right_wrist.y, now)

        if prev_point is not None:
            dx = cur_point[0] - prev_point[0]
            dy = cur_point[1] - prev_point[1]
            dt = cur_point[2] - prev_point[2]

            if dt > 0:
                dist = math.sqrt(dx ** 2 + dy ** 2)
                speed = dist / dt  # 正規化單位/秒

                # 計算移動方向角度（以畫面座標系，0度=向右，90度=向上）
                # 注意：影像 y 軸朝下，所以取 -dy 才是「向上揮」對應正角度
                angle = math.degrees(math.atan2(-dy, dx))

                # 在畫面上顯示即時數據（方便除錯）
                cv2.putText(image, f"Speed: {speed:.2f}", (10, 30),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(image, f"Angle: {angle:.1f}", (10, 60),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)

                # ===== 判斷是否為「揮桿瞬間」 =====
                if speed > SPEED_THRESHOLD and (now - last_swing_time) > SWING_COOLDOWN:
                    last_swing_time = now

                    # 將正規化速度轉換成遊戲可用的數值範圍（這裡用簡單線性映射，
                    # 實際數值需要跟組員 B 一起測試調整，讓球的飛行手感正確）
                    game_speed = min(speed * 30, 100)  # 映射到 0~100，可依需求調整係數
                    game_angle = round(angle, 1)

                    payload = {
                        "speed": round(game_speed, 1),
                        "angle": game_angle
                    }
                    message = json.dumps(payload)
                    sock.sendto(message.encode('utf-8'), (UDP_IP, UDP_PORT))

                    print(f"[揮桿偵測] 發送 -> {message}")
                    cv2.putText(image, "SWING DETECTED!", (10, 100),
                                cv2.FONT_HERSHEY_SIMPLEX, 1.0, (0, 0, 255), 3)

        prev_point = cur_point

    cv2.imshow('AI Golf Sensor', image)

    if cv2.waitKey(1) & 0xFF == ord('q'):
        break

cap.release()
cv2.destroyAllWindows()
sock.close()