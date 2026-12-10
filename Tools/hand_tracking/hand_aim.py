"""Webカメラの手を認識し、狙い座標と発射回数をUDPでUnityへ送る。

キー: C=キャリブレーション / L=記録の開始・停止 / R=記録の取り直し / Space(か左手デバイスのボタン)=撃ったつもりの印(記録中) /
      V=カメラ映像の表示切替 / F=全画面切替 / Q,Esc=終了
"""
import argparse
import json
import socket
import sys
import time
import urllib.request
from pathlib import Path

import cv2
import mediapipe as mp
import numpy as np
from mediapipe.tasks import python as mp_python
from mediapipe.tasks.python import vision

import config
import gesture
from aim_logic import Calibration, FireDetector, HandSelector, MedianFilter, Smoother, pitch_deg, aim_feature, finger_lift, set_camera_position

HERE = Path(__file__).resolve().parent
MODEL_PATH = HERE / "hand_landmarker.task"
MODEL_URL = ("https://storage.googleapis.com/mediapipe-models/hand_landmarker/"
             "hand_landmarker/float16/latest/hand_landmarker.task")
WINDOW = "hand_aim"
CANVAS_W, CANVAS_H = 1280, 720


def load_landmarker():
    if not MODEL_PATH.exists():
        print("downloading model...")
        tmp = MODEL_PATH.with_suffix(".part")
        urllib.request.urlretrieve(MODEL_URL, tmp)
        tmp.replace(MODEL_PATH)
    options = vision.HandLandmarkerOptions(
        # パスに日本語があっても読めるように、中身を渡す
        base_options=mp_python.BaseOptions(model_asset_buffer=MODEL_PATH.read_bytes()),
        running_mode=vision.RunningMode.VIDEO,
        num_hands=config.MAX_HANDS,
        min_hand_detection_confidence=config.DETECT_CONFIDENCE,
        min_hand_presence_confidence=config.TRACK_CONFIDENCE,
        min_tracking_confidence=config.TRACK_CONFIDENCE,
    )
    return vision.HandLandmarker.create_from_options(options)


def default_calibration(mode):
    """未キャリブレーションでも一応動く初期値。"""
    if mode in ("mid", "tip", "mix"):  # 画像の中央60%を画面全体にする
        return Calibration([[1 / 0.6, 0], [0, 1 / 0.6], [-1 / 3, -1 / 3]])
    return Calibration([[1.0, 0], [0, 1.0], [0.5, 0.5]])


def calibration_path(mode):
    return HERE / f"calibration_{mode}.json"


def load_calibration(mode):
    """(変換, カメラが下か)を返す。"""
    path = calibration_path(mode)
    if not path.exists():
        return default_calibration(mode), False
    data = json.loads(path.read_text())
    if isinstance(data, list):  # カメラ位置を保存していない古い形式
        return Calibration(data), False
    return Calibration(data["matrix"]), data["below"]


def calibration_sample(image_pts, aspect, mode):
    """カメラが上の場合と下の場合の特徴量、指の上がり幅。どちらかは取り終えてから決める。"""
    features = []
    for below in (False, True):
        set_camera_position(below)
        features.append(aim_feature(image_pts, aspect, mode))
    return np.concatenate([*features, [finger_lift(image_pts, aspect)]])


def finish_calibration(samples, targets, forced_below):
    """samplesは点ごとのcalibration_sampleの平均。最初の点は画面中央。(変換, カメラが下か)を返す。"""
    below = forced_below if forced_below is not None else bool(samples[0][4] >= config.BELOW_MIN_LIFT)
    columns = slice(2, 4) if below else slice(0, 2)
    return Calibration.fit([s[columns] for s in samples], targets), below


class Calibrator:
    """中央→左上→右上→左下→右下の順に、1点ずつ特徴量の平均を取る。"""

    def __init__(self, now):
        m = config.CALIB_MARGIN
        self.targets = [(0.5, 0.5), (m, m), (1 - m, m), (m, 1 - m), (1 - m, 1 - m)]
        self.features = []
        self._next_point(now)

    def _next_point(self, now):
        self.samples = []
        self.start = now + config.CALIB_SETTLE_SEC

    @property
    def target(self):
        return self.targets[len(self.features)]

    def update(self, now, feature):
        """全点を取り終えたらTrue。"""
        if feature is None:  # 見失ったらその点をやり直す
            self._next_point(now)
            return False
        if now < self.start:
            return False
        self.samples.append(feature)
        if now - self.start < config.CALIB_HOLD_SEC:
            return False
        self.features.append(np.mean(self.samples, axis=0))
        if len(self.features) == len(self.targets):
            return True
        self._next_point(now)
        return False


def measure(cap, seconds=0.5):
    """コマ数(fps)と平均の明るさを測る。"""
    for _ in range(3):  # 設定変更直後のコマを捨てる
        cap.read()
    start, frames, brightness = time.monotonic(), 0, 0.0
    while time.monotonic() - start < seconds:
        ok, frame = cap.read()
        if ok:
            frames += 1
            brightness = float(frame.mean())
    return frames / seconds, brightness


def setup_exposure(cap):
    """カメラごとに露出を決める。戻り値は表示用の説明。"""
    def manual(value):
        cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.25)  # DirectShowでは0.25が手動
        cap.set(cv2.CAP_PROP_EXPOSURE, value)

    if config.CAMERA_EXPOSURE is not None:
        manual(config.CAMERA_EXPOSURE)
        return f"exposure {config.CAMERA_EXPOSURE} (fixed)"
    measure(cap, 1.5)  # 開いた直後は自動露出が落ち着いていない
    fps, auto_brightness = measure(cap, 1.0)
    if not config.CAMERA_AUTO_TUNE or fps >= config.CAMERA_MIN_FPS:
        return f"auto exposure ({fps:.0f}fps)"
    for value in config.CAMERA_EXPOSURE_CANDIDATES:
        manual(value)
        fps, brightness = measure(cap)
        print(f"  exposure {value}: {fps:.0f}fps, brightness {brightness:.0f}")
        if fps >= config.CAMERA_MIN_FPS and brightness >= auto_brightness * config.CAMERA_MIN_BRIGHTNESS_RATIO:
            return f"exposure {value} ({fps:.0f}fps)"
        if fps >= config.CAMERA_MIN_FPS:
            break  # これより暗い値は明るさが足りない
    cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.75)
    return f"auto exposure (tuning failed, {fps:.0f}fps)"


def open_command_socket():
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        sock.bind((config.UDP_HOST, config.UDP_COMMAND_PORT))
    except OSError as e:
        print(f"ポート{config.UDP_COMMAND_PORT}を開けないので、Unityからの命令は受け取れません: {e}")
    sock.setblocking(False)
    return sock


def read_commands(sock):
    """届いている命令をすべて返す。"""
    commands = []
    while True:
        try:
            commands.append(sock.recv(64).decode(errors="ignore"))
        except OSError:  # もう届いていない
            return commands


def open_remote():
    """左手デバイスの発射ボタン。使えなければNone。"""
    if sys.platform != "darwin" or not config.REMOTE_FIRE_BUTTONS:
        return None
    try:
        import remote
        return remote.FireButtons()
    except (ImportError, OSError) as e:
        print(f"左手デバイスは使いません: {e}")
        return None


class Recorder:
    """調整用の記録。1回の起動中に何度でも取り直せる。"""

    def __init__(self, folder=HERE):
        self.folder = folder
        self.file = self.path = None
        self.mark = 0  # スペースキーを押した回数(撃ったつもりの印)

    @property
    def recording(self):
        return self.file is not None

    def start(self):
        stem = f"lift_log_{time.strftime('%H%M%S')}"
        self.path = self.folder / f"{stem}.csv"
        n = 1
        while self.path.exists():  # 同じ秒に取り直しても上書きしない
            n += 1
            self.path = self.folder / f"{stem}_{n}.csv"
        self.file = open(self.path, "w")
        self.file.write("time,hand,lift,shots,raw,detected,pitch,mark,"
                        + ",".join(f"{k}{i}{a}" for k in ("p", "w") for i in range(21) for a in "xyz") + ",pose\n")
        self.mark = 0
        print("記録開始:", self.path.name)

    def stop(self):
        if self.file:
            self.file.close()
            self.file = None
            print(f"記録を保存: {self.path.name} (印 {self.mark}回)")

    def restart(self):
        """今の記録を捨てて、最初から取り直す。"""
        if self.file:
            self.file.close()
            self.file = None
            self.path.unlink()
            print("記録を破棄:", self.path.name)
        self.start()

    def write(self, line):
        if self.file:
            self.file.write(line)


def to_px(p):
    return int(p[0] * (CANVAS_W - 1)), int(p[1] * (CANVAS_H - 1))


def text(canvas, s, y, color=(255, 255, 255)):
    cv2.putText(canvas, s, (20, y), cv2.FONT_HERSHEY_SIMPLEX, 0.7, color, 2)


def draw_gesture(canvas, g):
    """手の形と移動の指示を左下に大きく表示する。"""
    text(canvas, f"hand: {g.pose.upper()}", CANVAS_H - 140)
    text(canvas, f"move: {g.move.upper()}", CANVAS_H - 105, (0, 255, 255) if g.move != gesture.STOP else (255, 255, 255))
    if g.pose == gesture.OPEN:
        text(canvas, f"tilt {g.tilt:+.0f}  side {g.side:+.0f}", CANVAS_H - 70)
    arrow = {gesture.FORWARD: (0, -1), gesture.LEFT: (-0.7, -0.7), gesture.RIGHT: (0.7, -0.7)}.get(g.move)
    if arrow:
        start = (330, CANVAS_H - 60)
        end = (int(start[0] + arrow[0] * 90), int(start[1] + arrow[1] * 90))
        cv2.arrowedLine(canvas, start, end, (0, 255, 255), 8, tipLength=0.35)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--camera", type=int, default=config.CAMERA_INDEX)
    parser.add_argument("--mode", choices=["mid", "tip", "dir", "mix"], default=config.AIM_MODE)
    position = parser.add_mutually_exclusive_group()
    position.add_argument("--below", dest="forced_below", action="store_const", const=True,
                          help="カメラが画面の下(指定しなければキャリブレーションで自動判定)")
    position.add_argument("--above", dest="forced_below", action="store_const", const=False,
                          help="カメラが画面の上")
    parser.add_argument("--no-window", action="store_true", help="ゲーム中用。表示せず送信のみ")
    parser.add_argument("--log", action="store_true", help="起動と同時にlift_log_日時.csvへの記録を始める(Lキーでも開始できる)")
    args = parser.parse_args()
    recorder = Recorder()
    if args.log:
        recorder.start()

    landmarker = load_landmarker()
    # DirectShowはWindows専用
    backend = cv2.CAP_DSHOW if sys.platform == "win32" else cv2.CAP_ANY
    cap = cv2.VideoCapture(args.camera, backend)
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, config.FRAME_WIDTH)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, config.FRAME_HEIGHT)
    cap.set(cv2.CAP_PROP_FPS, 30)
    if not cap.isOpened():
        raise SystemExit(f"camera {args.camera} を開けません")
    print("camera:", setup_exposure(cap))

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    command_sock = open_command_socket()
    buttons = open_remote()
    calib, below = load_calibration(args.mode)
    if args.forced_below is not None:
        below = args.forced_below
    print("camera position:", "below" if below else "above")
    calibrator = None
    smoother = Smoother()
    feature_median = MedianFilter()
    lift_median = MedianFilter()
    detector = FireDetector()
    pitch_detector = FireDetector("PITCH_FIRE_")
    pitch_median = MedianFilter()
    last_fire = -1e9
    selector = HandSelector()
    hand_gesture = gesture.Gesture()
    session = int(time.time())  # Unity側がPythonの再起動を見分けるため
    fire_count = 0
    fire_pos = np.array([0.5, 0.5])
    aim = np.array([0.5, 0.5])
    fire_shown_at = -1.0
    last_seen = 0.0
    lift = raw_lift = pitch = 0.0
    world_pts = None
    last_ms = -1
    fullscreen = False
    fps = 0.0
    prev_frame = time.monotonic()
    show_preview = True

    if not args.no_window:
        cv2.namedWindow(WINDOW, cv2.WINDOW_NORMAL)
        cv2.resizeWindow(WINDOW, CANVAS_W, CANVAS_H)

    try:
        while True:
            ok, frame = cap.read()
            if not ok:
                raise SystemExit("カメラから読み取れません")
            now = time.monotonic()
            fps = 0.9 * fps + 0.1 / max(now - prev_frame, 1e-3)
            prev_frame = now
            frame = cv2.flip(frame, 1)  # 鏡像にして、右に動かすと右へ行くようにする
            last_ms = max(last_ms + 1, int(now * 1000))
            image = mp.Image(image_format=mp.ImageFormat.SRGB,
                             data=cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
            result = landmarker.detect_for_video(image, last_ms)

            for command in read_commands(command_sock):
                if command == "calibrate":
                    calibrator = Calibrator(now)
                elif command == "cancel":
                    calibrator = None
                elif command == "record":
                    if recorder.recording:
                        recorder.stop()
                    else:
                        recorder.start()
                elif command == "mark" and recorder.recording:
                    recorder.mark += 1

            button = buttons is not None and buttons.pressed()
            if button and recorder.recording:
                # 記録中のボタンは印にする。撃つと指の跳ね上げの結果と混ざるので撃たない
                recorder.mark += 1
                button = False
            feature = sample = None
            image_pts = world_pts = None
            hands = [[(p.x, p.y, p.z) for p in h] for h in result.hand_landmarks]
            index = selector.select(now, hands)
            if index is not None:
                image_pts = hands[index]
                world_pts = [(p.x, p.y, p.z) for p in result.hand_world_landmarks[index]]
                pitch = pitch_deg(world_pts)
                aspect = frame.shape[1] / frame.shape[0]
                if calibrator is not None:
                    sample = calibration_sample(image_pts, aspect, args.mode)
                set_camera_position(below)
                feature = aim_feature(image_pts, aspect, args.mode)
                last_seen = now
                aim = smoother.add(now, calib.apply(feature_median.add(feature)))
                raw_lift = finger_lift(image_pts, aspect)
                lift = float(lift_median.add(raw_lift))
                hand_gesture.update(now, world_pts)
                if calibrator is None:
                    hit = detector.update(now, lift, aim)
                    if config.PITCH_FIRE_ENABLED:
                        pitch_hit = pitch_detector.update(now, float(pitch_median.add(pitch)), aim)
                        if hit is None:
                            hit = pitch_hit
                    # パーやグーの手を起こす動きで撃たないようにする
                    if hand_gesture.pose in (gesture.OPEN, gesture.FIST):
                        hit = None
                    if button:  # ボタンは今の狙いに撃つ
                        hit = aim
                    # ボタンや2つの判定が続けて反応しないようにする
                    if hit is not None and now - last_fire < config.FIRE_COOLDOWN_SEC:
                        hit = None
                    if hit is not None:
                        last_fire = now
                        fire_count += 1
                        fire_pos = hit
                        fire_shown_at = now
            elif now - last_seen > config.LOST_RESET_SEC:
                hand_gesture.reset()
                smoother.reset()
                feature_median.reset()
                lift_median.reset()
                detector.reset()
                pitch_median.reset()
                pitch_detector.reset()

            if calibrator is not None and calibrator.update(now, sample):
                try:
                    calib, below = finish_calibration(calibrator.features, calibrator.targets, args.forced_below)
                    calibration_path(args.mode).write_text(
                        json.dumps({"matrix": calib.matrix.tolist(), "below": below}))
                    print(f"calibration saved (camera {'below' if below else 'above'}, "
                          f"center lift {calibrator.features[0][4]:+.2f})")
                except ValueError as e:
                    print(f"calibration failed: {e}")
                calibrator = None
                smoother.reset()
                feature_median.reset()
                lift_median.reset()
                detector.reset()
                pitch_median.reset()
                pitch_detector.reset()

            if recorder.recording:
                recorder.write(f"{now:.3f},{int(feature is not None)},{lift:.3f},{fire_count},{raw_lift:.3f},{len(hands)},{pitch:.1f},{recorder.mark},"
                          + ",".join(f"{v:.4f}" for pts in (image_pts, world_pts) for p in (pts or [(0, 0, 0)] * 21) for v in p)
                          + f",{hand_gesture.pose}\n")

            # 座標は画面の左上が(0,0)、右下が(1,1)
            sock.sendto(json.dumps({
                "session": session,
                "hasHand": feature is not None,
                "aimX": float(aim[0]), "aimY": float(aim[1]),
                "fireCount": fire_count,
                "fireX": float(fire_pos[0]), "fireY": float(fire_pos[1]),
                # calibStepは何点目か(1〜5)。0ならキャリブレーション中でない
                "calibStep": len(calibrator.features) + 1 if calibrator else 0,
                "calibX": calibrator.target[0] if calibrator else 0.0,
                "calibY": calibrator.target[1] if calibrator else 0.0,
                "calibRecording": bool(calibrator and now >= calibrator.start),
                "pose": hand_gesture.pose,  # openならUnityは移動指示モードになる
                "move": hand_gesture.move,
                "recording": recorder.recording,
                "marks": recorder.mark,
            }).encode(), (config.UDP_HOST, config.UDP_PORT))

            if args.no_window:
                continue

            canvas = np.zeros((CANVAS_H, CANVAS_W, 3), np.uint8)
            preview = cv2.resize(frame, (320, 240))
            if image_pts:
                for x, y, _ in image_pts:
                    cv2.circle(preview, (int(x * 320), int(y * 240)), 3, (0, 255, 0), -1)
            x0, y0 = (CANVAS_W - 320) // 2, CANVAS_H - 240
            if show_preview:
                canvas[y0:y0 + 240, x0:x0 + 320] = preview

            if calibrator is not None:
                color = (0, 255, 255) if now >= calibrator.start else (128, 128, 128)
                cv2.circle(canvas, to_px(calibrator.target), 25, color, 3)
                cv2.circle(canvas, to_px(calibrator.target), 4, color, -1)
                text(canvas, f"Aim at the circle and hold ({len(calibrator.features) + 1}/5)", 80)
            else:
                if feature is not None:
                    cv2.drawMarker(canvas, to_px(aim), (0, 255, 0), cv2.MARKER_CROSS, 40, 2)
                if fire_count:
                    flash = now - fire_shown_at < 0.2
                    cv2.circle(canvas, to_px(fire_pos), 30 if flash else 8,
                               (0, 0, 255), -1 if flash else 2)
            text(canvas, f"{fps:.0f}fps  mode={args.mode} cam={'below' if below else 'above'}  shots={fire_count}  lift={lift:+.2f} "
                         f"{'READY' if detector.rearm_below is None and detector.pending is None else 'WAIT'}  "
                         "[C]alibrate [V]ideo [F]ullscreen [Q]uit", 40)
            if recorder.recording:
                text(canvas, f"REC  marks={recorder.mark}  [Space/button]mark [L]save [R]etry", 160, (0, 0, 255))
            else:
                text(canvas, "[L]start recording", 160, (128, 128, 128))
            if feature is None:
                text(canvas, "NO HAND", 120, (0, 0, 255))
            elif calibrator is None:
                draw_gesture(canvas, hand_gesture)

            cv2.imshow(WINDOW, canvas)
            key = cv2.waitKey(1) & 0xFF
            if key in (ord("q"), 27) or cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE) < 1:
                break
            if key == ord(" ") and recorder.recording:
                recorder.mark += 1
            if key == ord("l"):
                if recorder.recording:
                    recorder.stop()
                else:
                    recorder.start()
            if key == ord("r"):
                recorder.restart()
            if key == ord("v"):
                show_preview = not show_preview
            if key == ord("c"):
                calibrator = Calibrator(now)
            if key == ord("f"):
                fullscreen = not fullscreen
                cv2.setWindowProperty(
                    WINDOW, cv2.WND_PROP_FULLSCREEN,
                    cv2.WINDOW_FULLSCREEN if fullscreen else cv2.WINDOW_NORMAL)
    except KeyboardInterrupt:
        pass
    finally:
        cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.75)  # 他のアプリのために自動露出へ戻す
        cap.release()
        cv2.destroyAllWindows()
        landmarker.close()
        sock.close()
        command_sock.close()
        recorder.stop()


if __name__ == "__main__":
    main()
