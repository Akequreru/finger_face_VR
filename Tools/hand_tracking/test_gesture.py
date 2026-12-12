import math
import unittest

import numpy as np

from gesture import BACK, FINGERS, FIST, FORWARD, LEFT, OPEN, OTHER, POINT, RIGHT, STOP, Gesture, classify


def hand(extended=(True, True, True, True), forward=0.0, side=0.0, thumb_out=False):
    """指定した指を伸ばし、前にforward度、右にside度傾けた手。親指は畳むか、thumb_outで離す。"""
    f, s = math.radians(forward), math.radians(side)
    up = np.array([math.sin(s), -math.cos(s) * math.cos(f), -math.cos(s) * math.sin(f)])
    pts = np.zeros((21, 3))
    for n, (finger, straight) in enumerate(zip(FINGERS, extended)):
        base = up * 0.09 + np.array([(n - 1) * 0.02, 0, 0])
        steps = [up, up, up] if straight else [up, np.array([0, 0, 1.0]), -up]  # 曲げた指は折り返す
        pts[finger[0]] = base
        for i, step in zip(finger[1:], steps):
            base = base + step * 0.03
            pts[i] = base
    pts[9] = up * 0.09
    pts[4] = pts[6] + np.array([-0.08 if thumb_out else -0.02, 0, 0])
    return pts


class ClassifyTest(unittest.TestCase):
    def test_shapes(self):
        self.assertEqual(classify(hand()), OPEN)
        self.assertEqual(classify(hand((False,) * 4)), FIST)
        self.assertEqual(classify(hand((True, False, False, False))), POINT)
        self.assertEqual(classify(hand((True, True, False, False))), OTHER)

    def test_fingertips_near_wrist_is_fist_even_if_fingers_look_straight(self):
        pts = hand()
        for finger in FINGERS:  # 指はまっすぐのまま、手首の方へ折り返す
            base = pts[finger[0]].copy()
            for n, i in enumerate(finger[1:], 1):
                pts[i] = base * (1 - n * 0.15)
        pts[4] = pts[6]
        self.assertEqual(classify(pts), FIST)

    def test_bent_fingers_with_thumb_out_is_not_fist(self):
        # 指がカメラを向いた指銃
        self.assertEqual(classify(hand((False,) * 4, thumb_out=True)), OTHER)


class FistHoldTest(unittest.TestCase):
    def run_for(self, gesture, pts, start, seconds=0.5):
        for i in range(int(seconds * 30)):
            gesture.update(start + i / 30, pts)
        return start + seconds

    def test_stays_fist_while_thumb_is_tucked(self):
        g = Gesture()
        t = self.run_for(g, hand((False,) * 4), 0)
        self.assertEqual(g.pose, FIST)
        # 握ったままなのに指が伸びていると推定された
        self.run_for(g, hand(), t, 2.0)
        self.assertEqual(g.pose, FIST)

    def test_opening_thumb_releases(self):
        for fingers, expected in (((True,) * 4, OPEN), ((True, False, False, False), POINT)):
            g = Gesture()
            t = self.run_for(g, hand((False,) * 4), 0)
            self.run_for(g, hand(fingers, thumb_out=True), t)
            self.assertEqual(g.pose, expected)


class BackTest(unittest.TestCase):
    def run_for(self, gesture, pts, start, seconds=0.5):
        for i in range(int(seconds * 30)):
            gesture.update(start + i / 30, pts)
        return start + seconds

    def test_showing_back_of_hand_moves_back(self):
        for mirror in (1, -1):  # 右手でも左手でも同じ
            palm = hand() * np.array([mirror, 1, 1])
            back = palm * np.array([-1, 1, 1])
            g = Gesture()
            t = self.run_for(g, palm, 0)
            self.assertEqual((g.pose, g.move), (OPEN, STOP))
            t = self.run_for(g, back, t)
            self.assertEqual((g.pose, g.move), (OPEN, BACK))
            self.run_for(g, palm, t)
            self.assertEqual(g.move, STOP)


class ForwardTest(unittest.TestCase):
    def test_short_fingers_move_forward_even_if_depth_is_wrong(self):
        g = Gesture()
        for i in range(15):
            g.update(i / 30, hand())
        tipped = hand() * np.array([1, 0.35, 1])  # 画面上で縦に縮む
        tipped[:, 2] = -tipped[:, 1]               # 奥行きは逆向き(後ろに倒れたように)推定される
        tipped[4] = tipped[6] + np.array([-0.08, 0, 0])
        for i in range(15, 30):
            g.update(i / 30, tipped)
        self.assertEqual((g.pose, g.move), (OPEN, FORWARD))


class GestureTest(unittest.TestCase):
    def run_for(self, gesture, pts, start, seconds=0.5):
        for i in range(int(seconds * 30)):
            gesture.update(start + i / 30, pts)
        return start + seconds

    def test_tilting_forward_moves_and_standing_up_stops(self):
        g = Gesture()
        t = self.run_for(g, hand(), 0)
        self.assertEqual((g.pose, g.move), (OPEN, STOP))
        t = self.run_for(g, hand(forward=40), t)
        self.assertEqual(g.move, FORWARD)
        self.run_for(g, hand(), t)
        self.assertEqual(g.move, STOP)

    def test_tilting_sideways_is_enough(self):
        for side, expected in ((-35, LEFT), (35, RIGHT)):
            g = Gesture()
            t = self.run_for(g, hand(), 0)
            t = self.run_for(g, hand(side=side), t)
            self.assertEqual(g.move, expected)
            self.run_for(g, hand(), t)
            self.assertEqual(g.move, STOP)

    def test_stronger_direction_wins(self):
        for pts, expected in ((hand(forward=50, side=27), FORWARD), (hand(forward=27, side=45), RIGHT)):
            g = Gesture()
            t = self.run_for(g, hand(), 0)
            self.run_for(g, pts, t)
            self.assertEqual(g.move, expected)

    def test_side_is_relative_to_how_the_hand_was_raised(self):
        g = Gesture()
        t = self.run_for(g, hand(side=15), 0)  # 少し右に傾けて出す
        self.run_for(g, hand(side=30), t)
        self.assertEqual(g.move, STOP)

    def test_neutral_depends_on_camera_angle(self):
        g = Gesture()
        t = self.run_for(g, hand(forward=-30), 0)  # 下のカメラからは奥に倒れて見える
        self.run_for(g, hand(forward=10), t)
        self.assertEqual(g.move, FORWARD)

    def test_fist_stops(self):
        g = Gesture()
        t = self.run_for(g, hand(), 0)
        t = self.run_for(g, hand(forward=40), t)
        self.run_for(g, hand((False,) * 4, forward=40), t)
        self.assertEqual((g.pose, g.move), (FIST, STOP))

    def test_leaves_open_quickly_even_while_the_shape_wavers(self):
        g = Gesture()
        t = self.run_for(g, hand(), 0)
        shapes = [hand((True, False, False, False)), hand((True, True, False, False))]  # 指さしと中途半端な形
        for i in range(5):  # 約0.17秒
            g.update(t + i / 30, shapes[i % 2])
        self.assertNotEqual(g.pose, OPEN)

    def test_one_bad_frame_is_ignored(self):
        g = Gesture()
        t = self.run_for(g, hand(), 0)
        t = self.run_for(g, hand(forward=40), t)
        g.update(t, hand((False,) * 4))
        self.assertEqual((g.pose, g.move), (OPEN, FORWARD))


if __name__ == "__main__":
    unittest.main()
