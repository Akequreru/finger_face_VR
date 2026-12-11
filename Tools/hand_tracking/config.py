"""調整用の定数。実機で触りながらここを変える。"""

# --- カメラ / 通信 ---
CAMERA_INDEX = 0
FRAME_WIDTH = 640
FRAME_HEIGHT = 480
# 暗い部屋では自動露出だとコマ数が落ちる(15fpsなど)。起動時に露出を明るい側から試し、
# CAMERA_MIN_FPS以上で、自動露出の明るさのCAMERA_MIN_BRIGHTNESS_RATIO倍以上の値を使う。無ければ自動露出のまま。
# 値の意味はカメラごとに違う(多くは2のべき乗秒: -6=1/64秒)。
CAMERA_AUTO_TUNE = True
CAMERA_EXPOSURE_CANDIDATES = [-4, -5, -6, -7, -8]
CAMERA_MIN_FPS = 25
CAMERA_MIN_BRIGHTNESS_RATIO = 0.5  # 暗くなりすぎると手を見失うため
CAMERA_EXPOSURE = None        # 数値を入れると自動調整せずその値に固定
UDP_HOST = "127.0.0.1"
UDP_PORT = 5005
UDP_COMMAND_PORT = 5006       # Unityからの命令(キャリブレーション開始など)を受けるポート

# --- 左手デバイス(ボタンでも発射できる。macOSのみ) ---
REMOTE_VENDOR_ID = 0x045E     # ELECOM VR Remote
REMOTE_PRODUCT_ID = 0x0040
# 発射に使うボタン(page, usage)。key_check.pyで調べる。空にすると使わない
REMOTE_FIRE_BUTTONS = [(0x0C, 0xB5), (0x0C, 0xB6)]  # 曲送り、曲戻し

# --- 手の認識(MediaPipe) ---
# 下げると見失いにくいが、手でないものを拾いやすい。指が正面を向くと信頼度が下がる
DETECT_CONFIDENCE = 0.3
TRACK_CONFIDENCE = 0.3

# --- 手の選択 ---
MAX_HANDS = 1                 # 検出する手の数。2以上にすると、手が1つのとき毎コマ残りを探すので遅くなる(30→15fps)
HAND_MAX_JUMP = 0.2           # 1フレームでこれ以上離れた手は別の手とみなす
HAND_MIN_SIZE = 0.05          # これより小さく映る手(遠くの人など)は無視
HAND_KEEP_SEC = 0.7           # 見失ってもこの間は別の手に乗り換えない

# --- 狙い ---
# "tip": 手(下のAIM_LANDMARK)の画像内の位置で狙う / "dir": 画像上の付け根から指先への向きで狙う
# "mix": 位置と向きの両方
# "mid": 人差し指の付け根と指先の中点
AIM_MODE = "mid"
MIX_DIR_WEIGHT = 0.15          # mixでの角度の効き。大きいほど傾きで大きく動く。変えたら再キャリブレーション
AIM_LANDMARK = 5              # tipで使う点。5=人差し指の付け根 / 8=指先。変えたら再キャリブレーション
AIM_TIP_WEIGHT = 0.5           # midでの指先の重み。0=付け根だけ / 0.5=中点 / 1=指先だけ。変えたら再キャリブレーション
# One Euro Filter (単位は画面幅=1)
SMOOTH_MIN_CUTOFF = 0.8       # 静止時の揺れを抑える。小さいほど揺れないが遅れる
SMOOTH_BETA = 4.0             # 動かしたときの追従。大きいほど遅れない
SMOOTH_D_CUTOFF = 1.0         # 速度推定の平滑化

# --- 発射(跳ね上げ) ---
# 「上がり幅」は指先が付け根より上に動いた量。手の大きさを1とした比率
FIRE_WINDOW_SEC = 0.2        # この時間内の上がり幅を見る
FIRE_MIN_RISE = 0.5          # 最低の上がり幅
FIRE_MIN_SPEED = 8.0          # 最低の速さ(比率/秒)。ゆっくり上げる狙いの動きと区別する
FIRE_MIN_PEAK = 0.3           # 跳ね上げ後、指先が付け根よりこれ以上高くないと撃たない(下向きからの振り上げを除く)
# カメラが上にあるので、画面の上の方を狙うと最初から指が上向きに映り、上がる余地が少ない。
# 余地(FIRE_CEILING - 跳ね始めの高さ)が少ないときは、必要な幅と速さを縮める
FIRE_CEILING = 1.0            # 指先の高さの上限の目安
FIRE_HEADROOM_RATIO = 0.6     # 余地のうち、これだけ上がれば発射
FIRE_MIN_SCALE = 0.4          # 縮めすぎない(認識のブレで撃たない)ための下限
FIRE_COOLDOWN_SEC = 0.4       # 次に撃てるまでの時間
FIRE_REARM = 0.12             # 発射前の高さ+この値まで戻ったら再発射可
FIRE_REARM_DROP = 0.1         # または、一番高い位置からこれだけ下げれば再発射可
FIRE_REQUIRE_RETURN = False    # True: 跳ね上げて戻したら発射 / False: 跳ね上げた瞬間に発射
FIRE_RETURN_SEC = 0.3         # 跳ね上げを検出してから、この時間内に戻す
FIRE_RETURN_RATIO = 0.5       # 上がった幅のうち、これだけ下がれば戻したとみなす
FIRE_WARMUP_SEC = 0.5         # 手が映り始めてからこの間は撃たない
FIRE_AIM_BACKTRACK_SEC = 0.15 # 跳ね始めからさらに遡って着弾点を決める
# 3次元の角度(度)でも跳ね上げを見る。画面の上の方を狙うと指がカメラを向き、
# 画面上の高さでは跳ね上げが見えなくなるため。どちらかが反応したら発射。
# 角度は1コマだけ大きく飛ぶので、3コマの中央値にしてから判定する。
# 下の値は、カメラ位置や撃つ人を変えた15本の記録に合わせたもの。
# ここに無い項目は上の FIRE_ と同じ値を使う。
PITCH_FIRE_ENABLED = True
PITCH_FIRE_MIN_RISE = 8.0     # 最低の上がり幅(度)。下げると撃ちやすいが、勝手に撃ちやすい
PITCH_FIRE_MIN_SPEED = 100.0  # 最低の速さ(度/秒)
PITCH_FIRE_MIN_PEAK = 35.0    # 跳ね上げ後、指が水平より35度以上上を向いていること(狙いを動かしただけでは撃たないように)
PITCH_FIRE_REARM = 5.0
PITCH_FIRE_REARM_DROP = 5.0
PITCH_FIRE_REQUIRE_RETURN = False
PITCH_FIRE_CEILING = None     # 角度では縮めない

# カメラが画面の下にあるかは、キャリブレーションで中央を狙ったときの指の「上がり幅」で自動判定する。
# 下から見上げると指がはっきり上向きに映る。--below / --above で指定もできる
BELOW_MIN_LIFT = 0.4          # これ以上なら下にあるとみなす
# カメラが下のときに上書きする値。下から見上げると指の傾きが画像に出にくい
BELOW_CAMERA = {
    "AIM_TIP_WEIGHT": 1.0,    # 指先の動きで照準が大きく動くようにする
}

# --- 手の形と移動 ---
# パーを立てて出し、前に倒すと前、左右に倒すと左右の遮蔽物へ向かう
FINGER_STRAIGHT = 0.85        # 指がこれ以上まっすぐなら「伸びている」(1が一直線)
FINGER_BENT = 0.7             # これ以下なら「曲げている」
# グーは親指も畳んでいること。指銃は指がカメラを向くとグーに見えるが、親指は離れている。
# 親指の先と人差し指の第2関節の距離(手首→人差し指の付け根を1とした比)がこれ以下ならグー
FIST_THUMB_MAX = 0.45
# 握っていても指が曲がっていないと推定されることがあるので、4本の指先がすべて手首の近くにあり、
# 親指も畳んでいればグーとする。指先の近さは、手首→指の付け根を1とした比(指銃の人差し指は0.9以上)
FIST_REACH_MAX = 0.85
FIST_REACH_THUMB_MAX = 0.4
# 握ったままでも指が伸びていると推定されることがあるので、一度グーになったら、
# 親指がこれより離れるか、はっきり指さしになるまではグーのままにする
FIST_THUMB_RELEASE = 0.45
POSE_HOLD_SEC = 0.25          # この時間同じ形が続いたら確定(切り替わり途中を拾わない)
OPEN_EXIT_SEC = 0.1           # パーでない形がこの時間続いたら、すぐ射撃に戻る。短いほど速いが、パーが途切れやすい
MOVE_TILT_START = 25.0        # パーを出した角度から、これ以上前に倒すと「前」(度)
MOVE_TILT_STOP = 15.0         # これより起こすと指示なしに戻る(度)
MOVE_SIDE_START = 25.0        # パーを出した角度から、これ以上横に倒すと「左」「右」(度)
MOVE_SIDE_STOP = 15.0         # これより起こすと指示なしに戻る(度)

LOST_RESET_SEC = 0.2          # 手を見失ったら履歴を捨てるまでの時間

# --- キャリブレーション ---
CALIB_SETTLE_SEC = 1.0        # マーカーを狙い直す猶予
CALIB_HOLD_SEC = 1.0          # 記録する時間
CALIB_MARGIN = 0.1            # 四隅マーカーの画面端からの距離(0〜1)
