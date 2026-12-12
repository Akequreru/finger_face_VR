"""カメラやMediaPipeに依存しない、狙いと発射判定のロジック。"""
import math
from collections import deque

import numpy as np

import config

WRIST = 0
INDEX_MCP = 5
PINKY_MCP = 17
INDEX_TIP = 8


def finger_offset(image_pts, aspect):
    """付け根から指先への画像上のずれ(右と下が正、手の大きさとの比)。aspectは画像の幅/高さ。

    指が正面を向くと3次元の角度は不安定になるので、画像上の位置だけを使う。
    """
    def delta(a, b):
        return np.array([(image_pts[b][0] - image_pts[a][0]) * aspect,
                         image_pts[b][1] - image_pts[a][1]])

    # 向きによって片方は縮んで映るので、大きい方を手の大きさにする
    size = max(np.linalg.norm(delta(WRIST, INDEX_MCP)),
               np.linalg.norm(delta(INDEX_MCP, PINKY_MCP)), 1e-6)
    return delta(INDEX_MCP, INDEX_TIP) / size


def pitch_deg(world_pts):
    """人差し指(付け根→指先)の3次元の仰角。上向きが正。正面を向いても縮まないが、ブレやすい。"""
    x, y, z = (world_pts[INDEX_TIP][i] - world_pts[INDEX_MCP][i] for i in range(3))
    return math.degrees(math.atan2(-y, math.hypot(x, z)))


def finger_lift(image_pts, aspect):
    """指先が付け根よりどれだけ上にあるか。"""
    return float(-finger_offset(image_pts, aspect)[1])


_ABOVE_CAMERA = {name: getattr(config, name) for name in config.BELOW_CAMERA}


def set_camera_position(below):
    """カメラが画面の下か上かに合わせて、configの値を切り替える。"""
    for name, value in (config.BELOW_CAMERA if below else _ABOVE_CAMERA).items():
        setattr(config, name, value)


def aim_feature(image_pts, aspect, mode):
    """画面座標に変換する前の2次元の特徴量。image_ptsは21点の(x, y, z)。"""
    position = np.array(image_pts[config.AIM_LANDMARK][:2], dtype=float)
    if mode == "tip":
        return position
    if mode == "mid":
        base = np.array(image_pts[INDEX_MCP][:2], dtype=float)
        tip = np.array(image_pts[INDEX_TIP][:2], dtype=float)
        return base + config.AIM_TIP_WEIGHT * (tip - base)
    if mode == "dir":
        return finger_offset(image_pts, aspect)
    if mode == "mix":
        return position + config.MIX_DIR_WEIGHT * finger_offset(image_pts, aspect)
    raise ValueError(f"unknown AIM_MODE: {mode}")


class HandSelector:
    """複数の手から追う1つを選ぶ。最初は一番大きい手、以後は前の位置に近い手。"""

    def __init__(self):
        self.center = None
        self.last_seen = -math.inf

    def select(self, t, hands):
        """handsは手ごとの21点。選んだ手の番号か、該当なしならNone。"""
        def center(h):
            return np.array(h[INDEX_MCP][:2], dtype=float)

        def size(h):
            return max(math.dist(h[WRIST][:2], h[INDEX_MCP][:2]),
                       math.dist(h[INDEX_MCP][:2], h[PINKY_MCP][:2]))

        if t - self.last_seen > config.HAND_KEEP_SEC:
            self.center = None
        candidates = [i for i, h in enumerate(hands) if size(h) >= config.HAND_MIN_SIZE]
        if self.center is None:
            best = max(candidates, key=lambda i: size(hands[i]), default=None)
        else:
            def gap(i):
                return np.linalg.norm(center(hands[i]) - self.center)

            best = min(candidates, key=gap, default=None)
            if best is not None and gap(best) > config.HAND_MAX_JUMP:
                best = None
        if best is not None:
            self.center, self.last_seen = center(hands[best]), t
        return best


class Calibration:
    """特徴量(2次元) → 画面座標(0〜1、左上原点)の変換。5点から最小二乗で求める。"""

    def __init__(self, matrix):
        self.matrix = np.array(matrix, dtype=float)  # 3x2

    @classmethod
    def fit(cls, features, targets):
        a = np.hstack([np.array(features, dtype=float), np.ones((len(features), 1))])
        if np.linalg.matrix_rank(a, tol=1e-3) < 3:
            raise ValueError("calibration points are too close together")
        matrix, *_ = np.linalg.lstsq(a, np.array(targets, dtype=float), rcond=None)
        return cls(matrix)

    def apply(self, feature):
        p = np.append(feature, 1.0) @ self.matrix
        return np.clip(p, 0.0, 1.0)


class MedianFilter:
    """直近3コマの中央値。1コマだけの認識の飛びを消す(約1コマ遅れる)。"""

    def __init__(self):
        self.samples = deque(maxlen=3)

    def add(self, value):
        self.samples.append(value)
        return np.median(list(self.samples), axis=0)

    def reset(self):
        self.samples.clear()


class Smoother:
    """One Euro Filter。ゆっくりのときは強く、速いときは弱くならす。"""

    def __init__(self):
        self.reset()

    def reset(self):
        self.t = None
        self.value = None
        self.speed = None

    @staticmethod
    def _alpha(cutoff, dt):
        return 1.0 / (1.0 + 1.0 / (2 * math.pi * cutoff * dt))

    def add(self, t, value):
        value = np.array(value, dtype=float)
        if self.t is None:
            self.t, self.value, self.speed = t, value, np.zeros_like(value)
            return value
        dt = max(t - self.t, 1e-3)
        a = self._alpha(config.SMOOTH_D_CUTOFF, dt)
        self.speed = self.speed + a * ((value - self.value) / dt - self.speed)
        cutoff = config.SMOOTH_MIN_CUTOFF + config.SMOOTH_BETA * np.linalg.norm(self.speed)
        self.value = self.value + self._alpha(cutoff, dt) * (value - self.value)
        self.t = t
        return self.value


class FireDetector:
    """人差し指の素早い跳ね上げを検出し、跳ねる直前の狙い座標を返す。"""

    HISTORY_SEC = 0.5

    def __init__(self, prefix="FIRE_"):
        """prefixの設定(例: PITCH_FIRE_MIN_RISE)を優先し、無ければFIRE_の設定を使う。"""
        self.prefix = prefix
        self.history = deque()  # (t, lift, aim)
        self.since = None
        self.pending = None
        self.last_fire = -math.inf
        self.rearm_below = None  # Noneなら発射可能
        self.peak = 0.0

    def _c(self, name):
        return getattr(config, self.prefix + name, getattr(config, "FIRE_" + name))

    def reset(self):
        """手を見失ったとき。クールダウンは維持する。"""
        self.history.clear()
        self.rearm_below = None
        self.pending = None  # 戻りを待っている跳ね上げ
        self.since = None  # 手が映り始めた時刻

    def update(self, t, lift, aim):
        """発射したら着弾点を、しなければNoneを返す。"""
        if self.since is None:
            self.since = t
        self.history.append((t, lift, aim))
        while t - self.history[0][0] > self.HISTORY_SEC:
            self.history.popleft()

        if self.pending is not None:
            return self._wait_return(t, lift, aim)

        if self.rearm_below is not None:
            self.peak = max(self.peak, lift)
            if lift > max(self.rearm_below, self.peak - self._c("REARM_DROP")):
                return None
            self.rearm_below = None
            # 戻る前の動きで次の判定をしないようにする
            self.history = deque([(t, lift, aim)])
            return None
        if t - self.since < self._c("WARMUP_SEC"):
            return None
        if t - self.last_fire < self._c("COOLDOWN_SEC"):
            return None

        # 窓内のどこから測っても「十分上がった」かつ「十分速い」ものを探す。
        # 新しい方(=跳ね始めに近い方)を優先する
        start = None
        if lift < self._c("MIN_PEAK"):
            return None
        for s in reversed(self.history):
            if t - s[0] > self._c("WINDOW_SEC"):
                break
            rise = lift - s[1]
            # 最初から上を向いていると上がる余地が少ないので、必要な幅と速さを縮める
            scale = 1.0
            if self._c("CEILING") is not None:
                headroom = self._c("CEILING") - s[1]
                scale = min(1.0, max(self._c("HEADROOM_RATIO") * headroom / self._c("MIN_RISE"),
                                     self._c("MIN_SCALE")))
            if (s[0] < t and rise >= self._c("MIN_RISE") * scale
                    and rise / (t - s[0]) >= self._c("MIN_SPEED") * scale):
                start = s
                break
        if start is None:
            return None
        start_t, start_lift, _ = start

        lock_t = start_t - self._c("AIM_BACKTRACK_SEC")
        before = [s for s in self.history if s[0] <= lock_t]
        locked = before[-1][2] if before else self.history[0][2]
        if self._c("REQUIRE_RETURN"):
            self.pending = (t, start_lift, lift, locked)
            return None
        self.last_fire = t
        self.rearm_below = start_lift + self._c("REARM")
        self.peak = lift
        return locked

    def _wait_return(self, t, lift, aim):
        """跳ね上げのあと戻れば発射。上げたままなら狙いを動かしただけとみなす。"""
        detected_t, start_lift, peak, locked = self.pending
        peak = max(peak, lift)
        returned = lift <= peak - self._c("RETURN_RATIO") * (peak - start_lift)
        if not returned and t - detected_t <= self._c("RETURN_SEC"):
            self.pending = (detected_t, start_lift, peak, locked)
            return None
        self.pending = None
        # 今の動きで次の判定をしないようにする
        self.history = deque([(t, lift, aim)])
        if not returned:
            return None
        self.last_fire = t
        return locked
