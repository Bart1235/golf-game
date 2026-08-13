  elif state == STATE_COOLDOWN:
                    if (now - last_swing_time) > SWING_COOLDOWN:
                        state = STATE_WAITING
                        target_swipe_locked = False
                        target_selection_locked = False
                        cam_mode_locked = False
                        print("[狀態] 冷卻完成，請再次進入預備姿勢")
