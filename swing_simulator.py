import socket
import json
import random


UDP_IP = "127.0.0.1"
UDP_PORT = 5052
TOTAL_TARGETS = 3

sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
target_id = 0

print(f"模擬揮桿資料發送，目標 {UDP_IP}:{UDP_PORT}")
print("按 Enter 模擬一次揮桿")
print("輸入 <力道> <起飛仰角> 手動揮桿，例如：70 25")
print(f"輸入 t <目標編號> 切換目標（0 到 {TOTAL_TARGETS - 1}）")
print("輸入 q 結束程式")

while True:
    user_input = input(f"[目標 {target_id}] >> ").strip().lower()

    if user_input == "q":
        break

    if user_input.startswith("t "):
        try:
            new_target_id = int(user_input.split(maxsplit=1)[1])
            if 0 <= new_target_id < TOTAL_TARGETS:
                target_id = new_target_id
                print(f"已切換至目標球員 {target_id}")
            else:
                print(f"目標編號必須介於 0 到 {TOTAL_TARGETS - 1}")
        except ValueError:
            print("格式錯誤，請輸入例如：t 1")
        continue

    if user_input:
        try:
            manual_speed, manual_angle = map(float, user_input.split())
        except ValueError:
            print("格式錯誤。請輸入例如：70 25")
            continue

        if not 0 <= manual_speed <= 100:
            print("力道必須介於 0 到 100")
            continue

        if not 8 <= manual_angle <= 45:
            print("起飛仰角必須介於 8 到 45 度")
            continue

        fake_speed = round(manual_speed, 1)
        fake_angle = round(manual_angle, 1)
    else:
        fake_speed = round(random.uniform(20, 90), 1)
        fake_angle = round(random.uniform(8, 45), 1)

    # Keep this payload identical to swing_detector.py's swing message.
    payload = {
        "type": "swing",
        "speed": fake_speed,
        "angle": fake_angle,
        "target_id": target_id,
    }
    message = json.dumps(payload)

    sock.sendto(message.encode("utf-8"), (UDP_IP, UDP_PORT))
    print(f"已發送 -> {message}")

sock.close()
