"""Webカメラの手を認識し、狙い座標と発射回数をUDPでUnityへ送る。

--players 2 で2人プレイ。カメラ映像を左右に分けて、左に映る人が1P、右が2P。
送信先は1Pが5005番、2Pが5007番(Unityからの命令は5006番と5008番)。

キー: C=キャリブレーション(2人プレイでは1=1Pだけ、2=2Pだけもできる) / L=記録の開始・停止 / R=記録の取り直し / Space(か左手デバイスのボタン)=撃ったつもりの印(記録中) /
      V=カメラ映像の表示切替 / F=全画面切替 / Q,Esc=終了
Windowsではマウスのサイドボタンも使える: 戻る=撃ったつもり・おかしかったの印 / 進む=記録の開始・保存
"""
import argparse
import json
import os
import random
import socket
import sys
import time
import urllib.request
from concurrent.futures import ThreadPoolExecutor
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


def calibration_path(mode, suffix=""):
    return HERE / f"calibration_{mode}{suffix}.json"


def load_calibration(mode, suffix=""):
    """(変換, カメラが下か)を返す。"""
    path = calibration_path(mode, suffix)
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


def open_command_socket(port):
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        sock.bind((config.UDP_HOST, port))
    except OSError as e:
        print(f"ポート{port}を開けないので、Unityからの命令は受け取れません: {e}")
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


class SideButtons:
    """マウスのサイドボタン(Windowsのみ)。手を映す位置まで離れても、記録を操作できるように。"""
    CODES = {"mark": 0x05, "record": 0x06}  # 戻る、進む

    def __init__(self):
        self.user32 = None
        if sys.platform == "win32":
            import ctypes
            self.user32 = ctypes.windll.user32
        self.down = dict.fromkeys(self.CODES, False)

    def pressed(self):
        """今のコマで新しく押されたボタンの名前。"""
        names = []
        for name, code in self.CODES.items():
            state = self.user32.GetAsyncKeyState(code) if self.user32 else 0
            down = bool(state & 0x8000)
            # 下位ビットは、コマの間に押して離した分
            if (down or state & 1) and not self.down[name]:
                names.append(name)
            self.down[name] = down
        return names


class Recorder:
    """調整用の記録。1回の起動中に何度でも取り直せる。"""

    def __init__(self, folder=HERE, suffix=""):
        self.folder = folder
        self.suffix = suffix  # 2人プレイで、どちらの記録かを分ける
        self.file = self.path = None
        self.mark = 0  # スペースキーを押した回数(撃ったつもりの印)

    @property
    def recording(self):
        return self.file is not None

    def start(self):
        stem = f"lift_log_{time.strftime('%H%M%S')}{self.suffix}"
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


def to_px(p, width):
    return int(p[0] * (width - 1)), int(p[1] * (CANVAS_H - 1))


def text(canvas, s, y, color=(255, 255, 255)):
    cv2.putText(canvas, s, (20, y), cv2.FONT_HERSHEY_SIMPLEX, 0.7, color, 2)


def draw_gesture(canvas, g, bottom):
    """手の形と移動の指示を左下に大きく表示する。bottomは表示の下端。"""
    text(canvas, f"hand: {g.pose.upper()}", bottom - 140)
    text(canvas, f"move: {g.move.upper()}", bottom - 105, (0, 255, 255) if g.move != gesture.STOP else (255, 255, 255))
    if g.pose == gesture.OPEN:
        text(canvas, f"tilt {g.tilt:+.0f}  side {g.side:+.0f}", bottom - 70)
    arrow = {gesture.FORWARD: (0, -1), gesture.LEFT: (-0.7, -0.7), gesture.RIGHT: (0.7, -0.7),
             gesture.BACK: (0, 0.5)}.get(g.move)
    if arrow:
        start = (330, bottom - 60)
        end = (int(start[0] + arrow[0] * 90), int(start[1] + arrow[1] * 90))
        cv2.arrowedLine(canvas, start, end, (0, 255, 255), 8, tipLength=0.35)


class Player:
    """1人分の認識の状態。2人のときは、映像の自分の側だけを見る。"""

    def __init__(self, index, count, args):
        self.index, self.count = index, count
        self.mode, self.forced_below = args.mode, args.forced_below
        # 1人と2人では映る範囲が違うので、キャリブレーションは別に保存する
        self.suffix = f"_2p{index + 1}" if count > 1 else ""
        self.calib, self.below = load_calibration(self.mode, self.suffix)
        if self.forced_below is not None:
            self.below = self.forced_below
        self.landmarker = load_landmarker()
        self.port = config.UDP_PORT + 2 * index
        self.command_sock = open_command_socket(config.UDP_COMMAND_PORT + 2 * index)
        self.recorder = Recorder(suffix=f"_p{index + 1}" if count > 1 else "")
        self.calibrator = None
        self.smoother = Smoother()
        self.feature_median = MedianFilter()
        self.lift_median = MedianFilter()
        self.detector = FireDetector()
        self.pitch_detector = FireDetector("PITCH_FIRE_")
        self.pitch_median = MedianFilter()
        self.selector = HandSelector()
        self.gesture = gesture.Gesture()
        self.session = random.randrange(1, 2 ** 31)  # Unity側がPythonの再起動や人数の切り替えを見分けるため
        self.requested_players = None  # Unityから人数の切り替えを頼まれたら入る
        self.fire_count = 0
        self.fire_pos = np.array([0.5, 0.5])
        self.aim = np.array([0.5, 0.5])
        self.fire_shown_at = self.last_fire = -1e9
        self.last_seen = 0.0
        self.lift = self.raw_lift = self.pitch = 0.0
        self.image_pts = None
        self.has_hand = False

    def crop(self, frame):
        """映像のうち、この人の側。"""
        width = frame.shape[1] // self.count
        return frame[:, self.index * width:(self.index + 1) * width]

    def detect(self, frame, ms):
        """手を探す。2人分を並列に呼べる。"""
        image = mp.Image(image_format=mp.ImageFormat.SRGB,
                         data=cv2.cvtColor(self.crop(frame), cv2.COLOR_BGR2RGB))
        return self.landmarker.detect_for_video(image, ms)

    def reset_filters(self):
        self.smoother.reset()
        self.feature_median.reset()
        self.lift_median.reset()
        self.detector.reset()
        self.pitch_median.reset()
        self.pitch_detector.reset()

    def start_calibration(self, now):
        self.calibrator = Calibrator(now)

    def toggle_recording(self):
        if self.recorder.recording:
            self.recorder.stop()
        else:
            self.recorder.start()

    def read_commands(self, now):
        for command in read_commands(self.command_sock):
            if command == "calibrate":
                self.start_calibration(now)
            elif command == "cancel":
                self.calibrator = None
            elif command == "record":
                self.toggle_recording()
            elif command == "mark" and self.recorder.recording:
                self.recorder.mark += 1
            elif command in ("players1", "players2"):
                self.requested_players = int(command[-1])

    def update(self, now, frame, result, button):
        """1コマ分の認識結果から、狙い・発射・手の形を更新する。"""
        if button and self.recorder.recording:
            # 記録中のボタンは印にする。撃つと指の跳ね上げの結果と混ざるので撃たない
            self.recorder.mark += 1
            button = False
        feature = sample = None
        image_pts = world_pts = None
        hands = [[(p.x, p.y, p.z) for p in h] for h in result.hand_landmarks]
        index = self.selector.select(now, hands)
        if index is not None:
            image_pts = hands[index]
            world_pts = [(p.x, p.y, p.z) for p in result.hand_world_landmarks[index]]
            self.pitch = pitch_deg(world_pts)
            view = self.crop(frame)
            aspect = view.shape[1] / view.shape[0]
            if self.calibrator is not None:
                sample = calibration_sample(image_pts, aspect, self.mode)
            set_camera_position(self.below)
            feature = aim_feature(image_pts, aspect, self.mode)
            self.last_seen = now
            self.aim = self.smoother.add(now, self.calib.apply(self.feature_median.add(feature)))
            self.raw_lift = finger_lift(image_pts, aspect)
            self.lift = float(self.lift_median.add(self.raw_lift))
            self.gesture.update(now, world_pts, image_pts, aspect)
            if self.calibrator is None:
                self._fire(now, button)
        elif now - self.last_seen > config.LOST_RESET_SEC:
            self.gesture.reset()
            self.reset_filters()
        self.image_pts = image_pts
        self.has_hand = feature is not None

        if self.calibrator is not None and self.calibrator.update(now, sample):
            self._finish_calibration()

        if self.recorder.recording:
            self.recorder.write(
                f"{now:.3f},{int(self.has_hand)},{self.lift:.3f},{self.fire_count},{self.raw_lift:.3f},"
                f"{len(hands)},{self.pitch:.1f},{self.recorder.mark},"
                + ",".join(f"{v:.4f}" for pts in (image_pts, world_pts) for p in (pts or [(0, 0, 0)] * 21) for v in p)
                + f",{self.gesture.pose}\n")

    def _fire(self, now, button):
        hit = self.detector.update(now, self.lift, self.aim)
        if config.PITCH_FIRE_ENABLED:
            pitch_hit = self.pitch_detector.update(now, float(self.pitch_median.add(self.pitch)), self.aim)
            if hit is None:
                hit = pitch_hit
        # パーやグーの手を起こす動きで撃たないようにする
        if self.gesture.pose in (gesture.OPEN, gesture.FIST):
            hit = None
        if button:  # ボタンは今の狙いに撃つ
            hit = self.aim
        # ボタンや2つの判定が続けて反応しないようにする
        if hit is not None and now - self.last_fire >= config.FIRE_COOLDOWN_SEC:
            self.last_fire = now
            self.fire_count += 1
            self.fire_pos = hit
            self.fire_shown_at = now

    def _finish_calibration(self):
        try:
            self.calib, self.below = finish_calibration(
                self.calibrator.features, self.calibrator.targets, self.forced_below)
            calibration_path(self.mode, self.suffix).write_text(
                json.dumps({"matrix": self.calib.matrix.tolist(), "below": self.below}))
            print(f"P{self.index + 1} calibration saved (camera {'below' if self.below else 'above'}, "
                  f"center lift {self.calibrator.features[0][4]:+.2f})")
        except ValueError as e:
            print(f"P{self.index + 1} calibration failed: {e}")
        self.calibrator = None
        self.reset_filters()

    def packet(self, now):
        """Unityへ送る内容。座標は画面(2人なら自分の側)の左上が(0,0)、右下が(1,1)。"""
        c = self.calibrator
        return {
            "session": self.session,
            "hasHand": self.has_hand,
            "aimX": float(self.aim[0]), "aimY": float(self.aim[1]),
            "fireCount": self.fire_count,
            "fireX": float(self.fire_pos[0]), "fireY": float(self.fire_pos[1]),
            # calibStepは何点目か(1〜5)。0ならキャリブレーション中でない
            "calibStep": len(c.features) + 1 if c else 0,
            "calibX": c.target[0] if c else 0.0,
            "calibY": c.target[1] if c else 0.0,
            "calibRecording": bool(c and now >= c.start),
            "pose": self.gesture.pose,  # openならUnityは移動指示モードになる
            "move": self.gesture.move,
            "recording": self.recorder.recording,
            "marks": self.recorder.mark,
            "players": self.count,
        }

    def draw(self, pane, now):
        """確認用の画面の、この人の分を描く。"""
        width = pane.shape[1]
        c = self.calibrator
        if c is not None:
            color = (0, 255, 255) if now >= c.start else (128, 128, 128)
            cv2.circle(pane, to_px(c.target, width), 25, color, 3)
            cv2.circle(pane, to_px(c.target, width), 4, color, -1)
            text(pane, f"Aim at the circle and hold ({len(c.features) + 1}/5)", 80)
        else:
            if self.has_hand:
                cv2.drawMarker(pane, to_px(self.aim, width), (0, 255, 0), cv2.MARKER_CROSS, 40, 2)
            if self.fire_count:
                flash = now - self.fire_shown_at < 0.2
                cv2.circle(pane, to_px(self.fire_pos, width), 30 if flash else 8,
                           (0, 0, 255), -1 if flash else 2)
        name = f"P{self.index + 1}  " if self.count > 1 else ""
        ready = self.detector.rearm_below is None and self.detector.pending is None
        text(pane, f"{name}shots={self.fire_count}  lift={self.lift:+.2f} {'READY' if ready else 'WAIT'}  "
                   f"cam={'below' if self.below else 'above'}", 40)
        if self.recorder.recording:
            text(pane, f"REC marks={self.recorder.mark} [Space]mark [L]save [R]etry", 160, (0, 0, 255))
        else:
            text(pane, "[L]start recording", 160, (128, 128, 128))
        if not self.has_hand:
            text(pane, "NO HAND", 120, (0, 0, 255))
        elif c is None:
            # 2人のときは、中央下のカメラ映像に隠れないように上へずらす
            draw_gesture(pane, self.gesture, CANVAS_H - (200 if self.count > 1 else 0))

    def close(self):
        self.landmarker.close()
        self.command_sock.close()
        self.recorder.stop()


def process_alive(pid):
    """プロセスがまだ動いているか。"""
    if sys.platform == "win32":
        import ctypes
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
        if not handle:
            return False
        try:
            return kernel32.WaitForSingleObject(handle, 0) == 0x102  # WAIT_TIMEOUT
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)
        return True
    except ProcessLookupError:
        return False
    except PermissionError:
        return True


def make_players(count, args):
    players = [Player(i, count, args) for i in range(count)]
    for p in players:
        print(f"P{p.index + 1}: port {p.port}, camera position {'below' if p.below else 'above'}")
    return players


MAC_PERMISSION_TIMEOUT = 180  # カメラの許可を押してもらうのを待つ秒数


def mac_camera_status():
    """Macのカメラの許可。0=まだ聞いていない、1=制限、2=拒否、3=許可。調べられなければNone。"""
    if sys.platform != "darwin":
        return None
    try:
        import objc
        objc.loadBundle("AVFoundation", {}, bundle_path="/System/Library/Frameworks/AVFoundation.framework",
                        scan_classes=False)
        return int(objc.lookUpClass("AVCaptureDevice").authorizationStatusForMediaType_("vide"))
    except Exception as e:
        print(f"カメラの許可を調べられません(続けます): {e}")
        return None


def wait_for_mac_permission(index, parent_pid):
    """
    Macで許可がまだなら、求めて、答えが出るまで待つ。
    OpenCVは許可を求めるとすぐ「開けない」と返すので、そこで終わると、答える前に要求した側がいなくなる。
    """
    status = mac_camera_status()
    if status == 0:
        print("カメラの許可を待っています。画面のダイアログで「許可」を押してください")
        cv2.VideoCapture(index).release()  # ここで許可のダイアログが出る
        deadline = time.monotonic() + MAC_PERMISSION_TIMEOUT
        while (status := mac_camera_status()) == 0:
            if parent_pid and not process_alive(parent_pid):
                raise SystemExit("Unityが終了したので終わります")
            if time.monotonic() > deadline:
                raise SystemExit("カメラの許可が得られませんでした。もう一度再生して、ダイアログで「許可」を押してください")
            time.sleep(0.5)
    if status in (1, 2):
        raise SystemExit("カメラの使用が許可されていません。システム設定 > プライバシーとセキュリティ > カメラ で、"
                         "Unity(ターミナルから起動したならターミナル)をオンにしてから、もう一度再生してください")


CAMERA_SEARCH = 5  # 指定の番号で開けないとき、0からこの番号の手前まで順に試す


def open_camera(index, backend):
    """指定の番号のカメラを開く。開けなければ、ほかの番号も順に試して、最初に開けたものを使う。"""
    cap = cv2.VideoCapture(index, backend)
    if cap.isOpened():
        return cap
    cap.release()
    for other in range(CAMERA_SEARCH):
        if other == index:
            continue
        cap = cv2.VideoCapture(other, backend)
        if cap.isOpened():
            print(f"camera {index} を開けなかったので、camera {other} を使います")
            return cap
        cap.release()
    return cv2.VideoCapture(index, backend)  # 開けなかったことを、呼び出し側が調べる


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
    parser.add_argument("--players", type=int, choices=[1, 2], default=1,
                        help="2なら映像を左右に分けて、2人の手を認識する")
    parser.add_argument("--hd", action="store_true",
                        help="1280x720で撮る。2人で手が小さく映るとき用(コマ数が落ちないか画面のfpsで確かめる)")
    parser.add_argument("--parent-pid", type=int,
                        help="Unityから起動されたとき用。このプロセスが終わったら終了し、出力はauto_run.logに書く")
    args = parser.parse_args()

    if args.parent_pid:
        log = open(HERE / "auto_run.log", "w", encoding="utf-8", buffering=1)
        sys.stdout = sys.stderr = log
    next_parent_check = 0.0

    # DirectShowはWindows専用
    backend = cv2.CAP_DSHOW if sys.platform == "win32" else cv2.CAP_ANY
    wait_for_mac_permission(args.camera, args.parent_pid)
    cap = open_camera(args.camera, backend)
    if args.hd:  # 720pは非圧縮だとコマ数が出ないカメラが多いので、MJPGにする
        cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, 1280 if args.hd else config.FRAME_WIDTH)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, 720 if args.hd else config.FRAME_HEIGHT)
    cap.set(cv2.CAP_PROP_FPS, 30)
    if not cap.isOpened():
        raise SystemExit(
            f"カメラを開けません(0〜{CAMERA_SEARCH - 1}番を試しました)。次を確かめてください:\n"
            "  ・ほかのアプリ(Zoom・ブラウザ・前に起動した hand_aim.py)がカメラを使っていないか\n"
            "  ・Windows: 設定 > プライバシー > カメラ で、デスクトップアプリのアクセスが許可されているか\n"
            "  ・Mac: システム設定 > プライバシーとセキュリティ > カメラ で、Unity(または起動したターミナル)が許可されているか\n"
            "  ・使うカメラの番号が違うなら、--camera 番号 で指定する")
    print("camera:", setup_exposure(cap))

    players = make_players(args.players, args)
    if args.log:
        for p in players:
            p.recorder.start()
    pool = ThreadPoolExecutor(2)
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    buttons = open_remote()
    side_buttons = SideButtons()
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
            if args.parent_pid and now >= next_parent_check:
                next_parent_check = now + 1.0
                if not process_alive(args.parent_pid):
                    print("Unityが終了したので終わります")
                    break
            frame = cv2.flip(frame, 1)  # 鏡像にして、右に動かすと右へ行くようにする
            last_ms = max(last_ms + 1, int(now * 1000))
            results = list(pool.map(lambda p: p.detect(frame, last_ms), players))

            button = buttons is not None and buttons.pressed()
            for name in side_buttons.pressed():
                for p in players:
                    if name == "record":
                        p.toggle_recording()
                    elif p.recorder.recording:
                        p.recorder.mark += 1
            for p, result in zip(players, results):
                p.read_commands(now)
                p.update(now, frame, result, button and p.index == 0)  # 左手デバイスは1P用
                sock.sendto(json.dumps(p.packet(now)).encode(), (config.UDP_HOST, p.port))

            requested = players[0].requested_players
            if requested and requested != len(players):
                print(f"{requested}人プレイに切り替えます")
                for p in players:
                    p.close()
                players = make_players(requested, args)
                continue

            if args.no_window:
                continue

            panes = [np.zeros((CANVAS_H, CANVAS_W // len(players), 3), np.uint8) for _ in players]
            for p, pane in zip(players, panes):
                p.draw(pane, now)
            canvas = np.hstack(panes)
            if len(players) > 1:
                cv2.line(canvas, (CANVAS_W // 2, 0), (CANVAS_W // 2, CANVAS_H), (128, 128, 128), 2)
            if show_preview:
                preview = cv2.resize(frame, (320, 240))
                for p in players:
                    for x, y, _ in p.image_pts or []:
                        cv2.circle(preview, (int((p.index + x) / len(players) * 320), int(y * 240)),
                                   3, (0, 255, 0), -1)
                if len(players) > 1:
                    cv2.line(preview, (160, 0), (160, 240), (255, 255, 255), 1)
                x0, y0 = (CANVAS_W - 320) // 2, CANVAS_H - 240
                canvas[y0:y0 + 240, x0:x0 + 320] = preview
            calibrate_keys = "[C]alibrate" if len(players) == 1 else "[C]alibrate both [1][2]one player"
            text(canvas, f"{fps:.0f}fps  mode={args.mode}  {calibrate_keys} [V]ideo [F]ullscreen [Q]uit", 200,
                 (128, 128, 128))

            cv2.imshow(WINDOW, canvas)
            key = cv2.waitKey(1) & 0xFF
            if key in (ord("q"), 27) or cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE) < 1:
                break
            for p in players:
                if key == ord(" ") and p.recorder.recording:
                    p.recorder.mark += 1
                if key == ord("l"):
                    p.toggle_recording()
                if key == ord("r"):
                    p.recorder.restart()
                if key in (ord("c"), ord(str(p.index + 1))):  # 数字はその人だけ
                    p.start_calibration(now)
            if key == ord("v"):
                show_preview = not show_preview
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
        pool.shutdown()
        sock.close()
        for p in players:
            p.close()


if __name__ == "__main__":
    main()
