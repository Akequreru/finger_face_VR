"""手の形(パー・グー・指さし)と、パーの傾きから移動の指示を決める。カメラやMediaPipeに依存しない。"""
import math

import numpy as np

import config

WRIST = 0
THUMB_TIP = 4
INDEX_MCP = 5
INDEX_PIP = 6
MIDDLE_MCP = 9
PINKY_MCP = 17
FINGERS = [(5, 6, 7, 8), (9, 10, 11, 12), (13, 14, 15, 16), (17, 18, 19, 20)]  # 人差し指〜小指(付け根→指先)

OPEN, FIST, POINT, OTHER = "open", "fist", "point", "other"
STOP, FORWARD, LEFT, RIGHT, BACK = "stop", "forward", "left", "right", "back"


def straightness(world_pts, finger):
    """指の伸び具合。まっすぐなら1、深く曲げるほど小さい。"""
    p = [np.array(world_pts[i], dtype=float) for i in finger]
    length = sum(np.linalg.norm(b - a) for a, b in zip(p, p[1:]))
    return float(np.linalg.norm(p[-1] - p[0]) / max(length, 1e-9))


def thumb_gap(world_pts):
    """親指の先が人差し指からどれだけ離れているか。畳むと小さい。"""
    tip, pip, mcp, wrist = (np.array(world_pts[i], dtype=float) for i in (THUMB_TIP, INDEX_PIP, INDEX_MCP, WRIST))
    return float(np.linalg.norm(tip - pip) / max(np.linalg.norm(mcp - wrist), 1e-9))


def reach(world_pts, finger):
    """指先が手首からどれだけ離れているか(手首→指の付け根との比)。握ると1より小さい。"""
    base, tip, wrist = (np.array(world_pts[i], dtype=float) for i in (finger[0], finger[-1], WRIST))
    return float(np.linalg.norm(tip - wrist) / max(np.linalg.norm(base - wrist), 1e-9))


def classify(world_pts):
    """親指はグーの確認にだけ使う(パーや指さしでは形のばらつきが大きいため)。"""
    values = [straightness(world_pts, f) for f in FINGERS]
    straight = [v >= config.FINGER_STRAIGHT for v in values]
    bent = [v <= config.FINGER_BENT for v in values]
    if (thumb_gap(world_pts) <= config.FIST_REACH_THUMB_MAX
            and all(reach(world_pts, f) <= config.FIST_REACH_MAX for f in FINGERS)):
        return FIST
    if all(straight):
        return OPEN
    if all(bent):
        # 指がカメラを向いた指銃も4本とも曲がって見えるので、親指で区別する
        return FIST if thumb_gap(world_pts) <= config.FIST_THUMB_MAX else OTHER
    if straight[0] and all(bent[1:]):
        return POINT
    return OTHER


def hand_angles(world_pts):
    """手首→中指の付け根の向き。(前への倒れ, 右への傾き)を度で返す。

    座標は右がx+、下がy+、カメラから遠いほうがz+。カメラは画面の側にあるので、前に倒すとzが小さくなる。
    """
    x, y, z = (world_pts[MIDDLE_MCP][i] - world_pts[WRIST][i] for i in range(3))
    length = max(math.sqrt(x * x + y * y + z * z), 1e-9)
    return math.degrees(math.atan2(-z, -y)), math.degrees(math.asin(x / length))


def palm_winding(world_pts):
    """画面に映る手首・人差し指の付け根・小指の付け根の並びの回り方。手を裏返すと符号が逆になる。"""
    wrist = np.array(world_pts[WRIST][:2], dtype=float)
    a = np.array(world_pts[INDEX_MCP][:2], dtype=float) - wrist
    b = np.array(world_pts[PINKY_MCP][:2], dtype=float) - wrist
    return float((a[0] * b[1] - a[1] * b[0]) / max(np.linalg.norm(a) * np.linalg.norm(b), 1e-9))


def finger_direction(pts):
    """画面上で人差し指〜薬指が指している向き(度)。真上が0、右が正。"""
    xy = np.array(pts, dtype=float)[:, :2]
    d = xy[[8, 12, 16]].mean(axis=0) - xy[WRIST]
    return math.degrees(math.atan2(d[0], -d[1]))


def finger_length(pts):
    """画面に映る指の長さ(手首から人差し指〜薬指の指先まで。一番長いもの)を、手の幅を1として表す。"""
    xy = np.array(pts, dtype=float)[:, :2]
    width = np.linalg.norm(xy[INDEX_MCP] - xy[PINKY_MCP])
    return float(max(np.linalg.norm(xy[i] - xy[WRIST]) for i in (8, 12, 16)) / max(width, 1e-9))


class Gesture:
    """手の形は少しの間続いたら確定する。移動は、パーを出したときの角度からどちらにどれだけ倒したかで決める。"""

    def __init__(self):
        self.reset()

    def reset(self):
        self.pose = OTHER
        self.move = STOP
        self.tilt = 0.0     # 基準からの前への倒れ(度)
        self.side = 0.0     # 基準からの右への倒れ(度)。左は負
        self.neutral = None  # パーを立てて構えたときの(前への倒れ, 右への傾き)
        self._candidate = OTHER
        self._since = 0.0
        self._samples = []
        self._not_open_since = None
        self._palm = 0.0            # パーを出したときの回り方(+1か-1)
        self._last_open = -1e9
        self._flipped_since = None
        self._short_since = None    # 指が短く映り始めた時刻
        self._next_move, self._next_since = STOP, 0.0  # 角度で出かかっている指示

    def update(self, t, world_pts, image_pts=None, aspect=1.0):
        """image_ptsは画像内の点(0〜1)、aspectは画像の横÷縦。指の長さと手の表裏は画面上の形で見る。"""
        # 画面上の形はimage_ptsの方が正確(world_ptsは手を前に倒しても指が短くならないことがある)
        screen = world_pts if image_pts is None else np.array(image_pts, dtype=float) * [aspect, 1.0, 1.0]
        pose = classify(world_pts)
        if self.pose == FIST and pose != POINT and thumb_gap(world_pts) <= config.FIST_THUMB_RELEASE:
            pose = FIST
        forward, side = hand_angles(world_pts)
        length = finger_length(screen)
        winding = palm_winding(screen)
        # 画面上で指の付け根が手首より上にある量
        rise = screen[0][1] - screen[9][1]
        # パーの認識を始めるのは、指を上に向けて立てているときだけ。
        # 下向きや横向きの手を基準にすると、手の表裏や指の長さを取り違える
        if self.pose != OPEN and pose == OPEN and not (
                rise > abs(screen[9][0] - screen[0][0]) and length >= config.OPEN_UPRIGHT_LENGTH):
            pose = OTHER
        # 手の甲が見えている。深く前に倒したときも表裏が逆に映るが、その場合は付け根が手首より下になる
        turned = self.pose == OPEN and winding * self._palm <= -config.PALM_FLIP_MIN
        knuckle = math.degrees(math.atan2(screen[9][0] - screen[0][0], rise))
        flipped = turned and abs(knuckle) < config.BACK_MAX_ANGLE
        direction = finger_direction(screen)
        sideways = False
        if self.pose == OPEN:
            turn = direction - self.neutral[4]
            sideways = (abs(turn) >= config.MOVE_SCREEN_SIDE
                        and (side - self.neutral[1]) * math.copysign(1.0, turn) >= config.MOVE_SIDE_WEAK_START)
        start, stop = ((config.MOVE_SHORT_SIDEWAYS_START, config.MOVE_SHORT_SIDEWAYS_STOP) if sideways
                       else (config.MOVE_SHORT_START, config.MOVE_SHORT_STOP))
        # パーを前に倒して指が短く映っている(指さしやグーは別)。形が崩れて見えてもパーのままにする
        # 深く倒して手が横向きのまま裏返って映るときや、付け根が手首より下になるときも同じ
        short = (self.pose == OPEN and not flipped and pose not in (FIST, POINT) and (turned or rise <= 0 or length
                 < self.neutral[2] * (stop if self.move == FORWARD else start)))
        if short:
            pose = OPEN
        if pose != self._candidate:
            self._candidate, self._since, self._samples = pose, t, []
        self._samples.append((forward, side, length, winding, direction))

        if pose == OPEN:
            self._not_open_since = None
        elif self._not_open_since is None:
            self._not_open_since = t
        # パーを抜けるときは、次の形が定まるのを待たない(指さしは途中で判定が揺れやすい)
        left_open = self.pose == OPEN and pose != OPEN and t - self._not_open_since >= config.OPEN_EXIT_SEC

        if left_open or (pose != self.pose and t - self._since >= config.POSE_HOLD_SEC):
            self.pose = pose
            self.neutral = np.median(self._samples, axis=0) if pose == OPEN else None
            if pose == OPEN and t - self._last_open > config.PALM_KEEP_SEC:
                self._palm = math.copysign(1.0, self.neutral[3])

        if self.pose != OPEN:
            self.move, self.tilt, self.side = STOP, 0.0, 0.0
            self._flipped_since = None
            self._next_move = STOP
            return
        self._last_open = t
        if pose != OPEN:  # 形が崩れかけの間は、直前の指示のまま
            return
        if flipped:
            if self._flipped_since is None:
                self._flipped_since = t
            self.move = BACK if t - self._flipped_since >= config.POSE_HOLD_SEC else STOP
            self.tilt, self.side = 0.0, 0.0
            return
        self._flipped_since = None
        if flipped or short:
            self._next_move = STOP
        if short:  # 角度は当てにならないので、前とみなす
            if self._short_since is None:
                self._short_since = t
            if t - self._short_since >= config.POSE_HOLD_SEC:
                self.move = FORWARD
            self.tilt, self.side = 0.0, 0.0
            return
        self._short_since = None
        self.tilt = float(forward - self.neutral[0])
        self.side = float(side - self.neutral[1])

        # 始めるときより戻すときの境目を低くして、境目付近で指示が出たり消えたりしないようにする
        screen_side = direction - self.neutral[4]

        def strength(value, direction):
            """境目の何倍倒したか。1以上でその方向の指示になる。"""
            if direction == FORWARD:
                start, stop = config.MOVE_TILT_START, config.MOVE_TILT_STOP
            elif screen_side * (1 if direction == RIGHT else -1) >= config.MOVE_SCREEN_SIDE:
                start, stop = config.MOVE_SIDE_WEAK_START, config.MOVE_SIDE_WEAK_STOP
            else:
                start, stop = config.MOVE_SIDE_START, config.MOVE_SIDE_STOP
            return value / (stop if self.move == direction else start)

        # 斜めに倒れたときは、よりはっきり倒した方向にする
        scores = {FORWARD: strength(self.tilt, FORWARD), LEFT: strength(-self.side, LEFT),
                  RIGHT: strength(self.side, RIGHT)}
        best = max(scores, key=scores.get)
        move = best if scores[best] >= 1 else STOP
        if move != self._next_move:
            self._next_move, self._next_since = move, t
        if move in (STOP, self.move) or t - self._next_since >= config.MOVE_HOLD_SEC:
            self.move = move
