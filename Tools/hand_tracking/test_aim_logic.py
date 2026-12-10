import unittest

import numpy as np

import config
from aim_logic import Calibration, FireDetector, Smoother, finger_lift, HandSelector, MedianFilter, set_camera_position

DT = 1 / 30
config.FIRE_REQUIRE_RETURN = False  # 戻り判定はReturnTestで確認する
config.FIRE_MIN_RISE = 0.45  # テストは実機の調整値に左右されないようにする
config.FIRE_MIN_SPEED = 1.2
config.FIRE_WINDOW_SEC = 0.2
config.FIRE_MIN_PEAK = -9.0
config.FIRE_CEILING = None


def run(lifts):
    """30fpsで高さの列を流し、(フレーム番号, 着弾点)の一覧を返す。狙いのxにフレーム番号を入れる。"""
    d = FireDetector()
    shots = []
    for i, p in enumerate(lifts):
        hit = d.update(i * DT, p, np.array([i, 0.0]))
        if hit is not None:
            shots.append((i, hit))
    return shots


class FireTest(unittest.TestCase):
    def test_flick_fires_once_with_aim_before_motion(self):
        shots = run([0] * 15 + [0.15, 0.4, 0.55] + [0.55] * 20)
        self.assertEqual(len(shots), 1)
        self.assertLess(shots[0][1][0], 15)

    def test_slow_raise_does_not_fire(self):
        self.assertEqual(run(np.linspace(0, 0.6, 60)), [])

    def test_can_fire_again_after_return(self):
        flick = [0] * 15 + [0.25, 0.5] + [0] * 5
        self.assertEqual(len(run(flick + flick)), 2)

    def test_no_refire_without_return(self):
        self.assertEqual(len(run([0] * 15 + [0.5] * 20 + [0.9] * 5)), 1)


class LiftTest(unittest.TestCase):
    def test_pointing_at_camera_then_flicking_up(self):
        pts = [(0.5, 0.5, 0.0)] * 21
        pts[0], pts[17] = (0.5, 0.65, 0.0), (0.6, 0.5, 0.0)
        before = finger_lift(pts, 4 / 3)  # 指先と付け根が重なって映る
        pts[8] = (0.5, 0.42, 0.0)
        self.assertGreater(finger_lift(pts, 4 / 3) - before, 0.25)


def hand(x, size):
    pts = [(x, 0.5, 0.0)] * 21
    pts[0] = (x, 0.5 + size, 0.0)
    return pts


class HandSelectorTest(unittest.TestCase):
    def test_keeps_tracked_hand(self):
        s = HandSelector()
        self.assertEqual(s.select(0.0, [hand(0.2, 0.1), hand(0.7, 0.2)]), 1)
        # 別の手の方が大きくなっても乗り換えない
        self.assertEqual(s.select(0.1, [hand(0.2, 0.3), hand(0.72, 0.2)]), 1)
        # 一瞬見失っても乗り換えず、時間がたてば選び直す
        self.assertIsNone(s.select(0.2, [hand(0.2, 0.3)]))
        self.assertEqual(s.select(1.5, [hand(0.2, 0.3)]), 0)


class SmootherTest(unittest.TestCase):
    def test_reduces_jitter(self):
        s = Smoother()
        noise = np.random.default_rng(0).normal(0.5, 0.01, (90, 2))
        out = np.array([s.add(i * DT, v) for i, v in enumerate(noise)])
        self.assertLess(out[30:].std(), noise[30:].std() * 0.5)

    def test_follows_fast_move(self):
        s = Smoother()
        for i in range(10):
            s.add(i * DT, (0.2, 0.5))
        for i in range(10, 16):  # 0.2秒後には追いついている
            out = s.add(i * DT, (0.8, 0.5))
        self.assertAlmostEqual(out[0], 0.8, delta=0.05)


class RearmTest(unittest.TestCase):
    def test_small_drop_is_enough_to_fire_again(self):
        # 2回目は元の高さ(0)まで戻さず、途中まで下げて撃つ
        lifts = [0] * 15 + [0.25, 0.5] + [0.5] * 5 + [0.3] * 10 + [0.6, 0.9]
        self.assertEqual(len(run(lifts)), 2)


class MedianTest(unittest.TestCase):
    def test_removes_single_frame_spike(self):
        m = MedianFilter()
        out = [float(m.add(v)) for v in [0, 0, 0.9, 0, 0]]
        self.assertEqual(max(out), 0)


class WarmupTest(unittest.TestCase):
    def test_no_shot_right_after_hand_appears(self):
        self.assertEqual(run([-0.9, -0.9, -0.2, -0.2] + [-0.2] * 30), [])


class ReturnTest(unittest.TestCase):
    def setUp(self):
        config.FIRE_REQUIRE_RETURN = True

    def tearDown(self):
        config.FIRE_REQUIRE_RETURN = False

    def test_flick_and_return_fires_with_aim_before_motion(self):
        shots = run([0] * 20 + [0.4, 0.6, 0.6, 0.2, 0] + [0] * 10)
        self.assertEqual(len(shots), 1)
        self.assertLess(shots[0][1][0], 20)

    def test_raise_and_hold_does_not_fire(self):
        self.assertEqual(run([0] * 20 + [0.4, 0.7] + [0.7] * 30 + [0] * 10), [])

    def test_can_fire_twice(self):
        flick = [0] * 20 + [0.6, 0.6, 0]
        self.assertEqual(len(run(flick + flick)), 2)


class SpeedTest(unittest.TestCase):
    def setUp(self):
        config.FIRE_MIN_SPEED = 8.0

    def tearDown(self):
        config.FIRE_MIN_SPEED = 1.2

    def test_sharp_flick_fires_without_return(self):
        self.assertEqual(len(run([0] * 20 + [0.7] + [0.7] * 20)), 1)

    def test_large_but_gradual_raise_does_not_fire(self):
        # 0.2秒かけて0.9上げる(狙いを上げる動き)
        self.assertEqual(run([0] * 20 + [0.15, 0.3, 0.45, 0.6, 0.75, 0.9] + [0.9] * 20), [])


class PrefixTest(unittest.TestCase):
    def test_pitch_detector_uses_its_own_thresholds(self):
        d = FireDetector("PITCH_FIRE_")
        shots = [d.update(i * DT, p, np.zeros(2)) for i, p in enumerate([-20] * 30 + [10, 35] + [35] * 10)]
        self.assertEqual(sum(s is not None for s in shots), 1)
        d = FireDetector("PITCH_FIRE_")
        slow = np.linspace(-20, 35, 30)  # 1秒かけて上げる
        shots = [d.update(i * DT, p, np.zeros(2)) for i, p in enumerate([-20] * 30 + list(slow))]
        self.assertEqual(sum(s is not None for s in shots), 0)


class HeadroomTest(unittest.TestCase):
    def setUp(self):
        config.FIRE_CEILING = 1.0

    def tearDown(self):
        config.FIRE_CEILING = None

    def test_small_flick_fires_when_already_pointing_up(self):
        # 0.6から0.9へ(上がる余地0.4のうち0.3)
        self.assertEqual(len(run([0.6] * 20 + [0.75, 0.9] + [0.9] * 10)), 1)

    def test_same_small_flick_does_not_fire_from_level(self):
        self.assertEqual(run([0.0] * 20 + [0.15, 0.3] + [0.3] * 10), [])


class CameraPositionTest(unittest.TestCase):
    def tearDown(self):
        set_camera_position(False)

    def test_switches_and_restores(self):
        above = config.AIM_TIP_WEIGHT
        set_camera_position(True)
        self.assertEqual(config.AIM_TIP_WEIGHT, config.BELOW_CAMERA["AIM_TIP_WEIGHT"])
        set_camera_position(False)
        self.assertEqual(config.AIM_TIP_WEIGHT, above)


class CalibrationTest(unittest.TestCase):
    TARGETS = [(0.5, 0.5), (0.1, 0.1), (0.9, 0.1), (0.1, 0.9), (0.9, 0.9)]

    def test_fit_recovers_linear_mapping(self):
        features = [(0.3 + x * 0.4, 0.2 + y * 0.3) for x, y in self.TARGETS]
        c = Calibration.fit(features, self.TARGETS)
        np.testing.assert_allclose(c.apply(np.array([0.5, 0.35])), [0.5, 0.5])

    def test_degenerate_points_are_rejected(self):
        with self.assertRaises(ValueError):
            Calibration.fit([(0.5, 0.5)] * 5, self.TARGETS)


if __name__ == "__main__":
    unittest.main()
