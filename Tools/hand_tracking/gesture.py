"""手の形(パー・グー・指さし)と、パーの傾きから移動の指示を決める。カメラやMediaPipeに依存しない。"""
import math

import numpy as np

import config

WRIST = 0
THUMB_TIP = 4
INDEX_MCP = 5
INDEX_PIP = 6
MIDDLE_MCP = 9
FINGERS = [(5, 6, 7, 8), (9, 10, 11, 12), (13, 14, 15, 16), (17, 18, 19, 20)]  # 人差し指〜小指(付け根→指先)

OPEN, FIST, POINT, OTHER = "open", "fist", "point", "other"
STOP, FORWARD, LEFT, RIGHT = "stop", "forward", "left", "right"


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

    def update(self, t, world_pts):
        pose = classify(world_pts)
        if self.pose == FIST and pose != POINT and thumb_gap(world_pts) <= config.FIST_THUMB_RELEASE:
            pose = FIST
        forward, side = hand_angles(world_pts)
        if pose != self._candidate:
            self._candidate, self._since, self._samples = pose, t, []
        self._samples.append((forward, side))

        if pose == OPEN:
            self._not_open_since = None
        elif self._not_open_since is None:
            self._not_open_since = t
        # パーを抜けるときは、次の形が定まるのを待たない(指さしは途中で判定が揺れやすい)
        left_open = self.pose == OPEN and pose != OPEN and t - self._not_open_since >= config.OPEN_EXIT_SEC

        if left_open or (pose != self.pose and t - self._since >= config.POSE_HOLD_SEC):
            self.pose = pose
            self.neutral = np.median(self._samples, axis=0) if pose == OPEN else None

        if self.pose != OPEN:
            self.move, self.tilt, self.side = STOP, 0.0, 0.0
            return
        if pose != OPEN:  # 形が崩れかけの間は、直前の指示のまま
            return
        self.tilt = float(forward - self.neutral[0])
        self.side = float(side - self.neutral[1])

        # 始めるときより戻すときの境目を低くして、境目付近で指示が出たり消えたりしないようにする
        def strength(value, direction):
            """境目の何倍倒したか。1以上でその方向の指示になる。"""
            start, stop = ((config.MOVE_TILT_START, config.MOVE_TILT_STOP) if direction == FORWARD
                           else (config.MOVE_SIDE_START, config.MOVE_SIDE_STOP))
            return value / (stop if self.move == direction else start)

        # 斜めに倒れたときは、よりはっきり倒した方向にする
        scores = {FORWARD: strength(self.tilt, FORWARD), LEFT: strength(-self.side, LEFT),
                  RIGHT: strength(self.side, RIGHT)}
        best = max(scores, key=scores.get)
        self.move = best if scores[best] >= 1 else STOP
