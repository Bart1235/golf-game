import socket
import json
import random

UDP_IP = "127.0.0.1"
UDP_PORT = 5052

sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

print(f"模擬揮桿資料發送（手動模式），目標 {UDP_IP}:{UDP_PORT}")
print("按 Enter 模擬一次揮桿，輸入 q 後 Enter 結束程式")

while True:
    user_input = input(">> ")
    if user_input.strip().lower() == 'q':
        break

    fake_speed = round(random.uniform(20, 90), 1)
    fake_angle = round(random.uniform(-30, 60), 1)

    payload = {"speed": fake_speed, "angle": fake_angle}
    message = json.dumps(payload)

    sock.sendto(message.encode('utf-8'), (UDP_IP, UDP_PORT))
    print(f"已發送 -> {message}")

sock.close()