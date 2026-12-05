"""Webカメラの手を認識し、狙い座標と発射回数をUDPでUnityへ送る。

キー: C=キャリブレーション / V=カメラ映像の表示切替 / Space=撃ったつもりの印(--log時) / F=全画面切替 / Q,Esc=終了
"""
import argparse
import json
import socket
import time
import urllib.request
from pathlib import Path

import cv2
import mediapipe as mp
import numpy as np
from mediapipe.tasks import python as mp_python
from mediapipe.tasks.python import vision

import config
from aim_logic import Calibration, FireDetector, HandSelector, MedianFilter, Smoother, pitch_deg, aim_feature, finger_lift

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
    path = calibration_path(mode)
    if path.exists():
        return Calibration(json.loads(path.read_text()))
    return default_calibration(mode)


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


def to_px(p):
    return int(p[0] * (CANVAS_W - 1)), int(p[1] * (CANVAS_H - 1))


def text(canvas, s, y, color=(255, 255, 255)):
    cv2.putText(canvas, s, (20, y), cv2.FONT_HERSHEY_SIMPLEX, 0.7, color, 2)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--camera", type=int, default=config.CAMERA_INDEX)
    parser.add_argument("--mode", choices=["mid", "tip", "dir", "mix"], default=config.AIM_MODE)
    parser.add_argument("--no-window", action="store_true", help="ゲーム中用。表示せず送信のみ")
    parser.add_argument("--log", action="store_true", help="調整用にlift_log_日時.csvへ記録する")
    args = parser.parse_args()
    log = open(HERE / f"lift_log_{time.strftime('%H%M%S')}.csv", "w") if args.log else None
    if log:
        log.write("time,hand,lift,shots,raw,detected,pitch,mark,"
                  + ",".join(f"{k}{i}{a}" for k in ("p", "w") for i in range(21) for a in "xyz") + "\n")
    mark = 0  # スペースキーを押した回数(撃ったつもりの印)

    landmarker = load_landmarker()
    cap = cv2.VideoCapture(args.camera, cv2.CAP_DSHOW)
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, config.FRAME_WIDTH)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, config.FRAME_HEIGHT)
    cap.set(cv2.CAP_PROP_FPS, 30)
    if not cap.isOpened():
        raise SystemExit(f"camera {args.camera} を開けません")
    print("camera:", setup_exposure(cap))

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    calib = load_calibration(args.mode)
    calibrator = None
    smoother = Smoother()
    feature_median = MedianFilter()
    lift_median = MedianFilter()
    detector = FireDetector()
    pitch_detector = FireDetector("PITCH_FIRE_")
    pitch_median = MedianFilter()
    last_fire = -1e9
    selector = HandSelector()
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

            feature = None
            image_pts = world_pts = None
            hands = [[(p.x, p.y, p.z) for p in h] for h in result.hand_landmarks]
            index = selector.select(now, hands)
            if index is not None:
                image_pts = hands[index]
                world_pts = [(p.x, p.y, p.z) for p in result.hand_world_landmarks[index]]
                pitch = pitch_deg(world_pts)
                aspect = frame.shape[1] / frame.shape[0]
                feature = aim_feature(image_pts, aspect, args.mode)
                last_seen = now
                aim = smoother.add(now, calib.apply(feature_median.add(feature)))
                raw_lift = finger_lift(image_pts, aspect)
                lift = float(lift_median.add(raw_lift))
                if calibrator is None:
                    hit = detector.update(now, lift, aim)
                    if config.PITCH_FIRE_ENABLED:
                        pitch_hit = pitch_detector.update(now, float(pitch_median.add(pitch)), aim)
                        if hit is None:
                            hit = pitch_hit
                    # 2つの判定が同じ跳ね上げで続けて反応しないようにする
                    if hit is not None and now - last_fire < config.FIRE_COOLDOWN_SEC:
                        hit = None
                    if hit is not None:
                        last_fire = now
                        fire_count += 1
                        fire_pos = hit
                        fire_shown_at = now
            elif now - last_seen > config.LOST_RESET_SEC:
                smoother.reset()
                feature_median.reset()
                lift_median.reset()
                detector.reset()
                pitch_median.reset()
                pitch_detector.reset()

            if calibrator is not None and calibrator.update(now, feature):
                try:
                    calib = Calibration.fit(calibrator.features, calibrator.targets)
                    calibration_path(args.mode).write_text(json.dumps(calib.matrix.tolist()))
                    print("calibration saved")
                except ValueError as e:
                    print(f"calibration failed: {e}")
                calibrator = None
                smoother.reset()
                feature_median.reset()
                lift_median.reset()
                detector.reset()
                pitch_median.reset()
                pitch_detector.reset()

            if log:
                log.write(f"{now:.3f},{int(feature is not None)},{lift:.3f},{fire_count},{raw_lift:.3f},{len(hands)},{pitch:.1f},{mark},"
                          + ",".join(f"{v:.4f}" for pts in (image_pts, world_pts) for p in (pts or [(0, 0, 0)] * 21) for v in p) + "\n")

            # 座標は画面の左上が(0,0)、右下が(1,1)
            sock.sendto(json.dumps({
                "session": session,
                "hasHand": feature is not None,
                "aimX": float(aim[0]), "aimY": float(aim[1]),
                "fireCount": fire_count,
                "fireX": float(fire_pos[0]), "fireY": float(fire_pos[1]),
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
            text(canvas, f"{fps:.0f}fps  mode={args.mode}  shots={fire_count}  lift={lift:+.2f} "
                         f"{'READY' if detector.rearm_below is None and detector.pending is None else 'WAIT'}  "
                         "[C]alibrate [V]ideo [F]ullscreen [Q]uit", 40)
            if feature is None:
                text(canvas, "NO HAND", 120, (0, 0, 255))

            cv2.imshow(WINDOW, canvas)
            key = cv2.waitKey(1) & 0xFF
            if key in (ord("q"), 27) or cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE) < 1:
                break
            if key == ord(" "):
                mark += 1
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
        if log:
            log.close()


if __name__ == "__main__":
    main()
