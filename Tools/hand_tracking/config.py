"""調整用の定数。実機で触りながらここを変える。"""

# --- カメラ / 通信 ---
CAMERA_INDEX = 0
FRAME_WIDTH = 640
FRAME_HEIGHT = 480
UDP_HOST = "127.0.0.1"
UDP_PORT = 5005

# --- 手の認識(MediaPipe) ---
# 下げると見失いにくいが、手でないものを拾いやすい。指が正面を向くと信頼度が下がる
DETECT_CONFIDENCE = 0.3
TRACK_CONFIDENCE = 0.3

# --- 手の選択 ---
MAX_HANDS = 2                 # 検出する手の数。この中から1つを追う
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
FIRE_COOLDOWN_SEC = 0.3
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
# ここに無い項目は上の FIRE_ と同じ値を使う。
PITCH_FIRE_ENABLED = True
PITCH_FIRE_MIN_RISE = 45.0    # 最低の上がり幅(度)。撃たない記録では最大37度
PITCH_FIRE_MIN_SPEED = 450.0  # 最低の速さ(度/秒)
PITCH_FIRE_MIN_PEAK = 0.0     # 跳ね上げ後、指が水平より上を向いていること
PITCH_FIRE_REARM = 15.0
PITCH_FIRE_REARM_DROP = 15.0
PITCH_FIRE_REQUIRE_RETURN = False

LOST_RESET_SEC = 0.2          # 手を見失ったら履歴を捨てるまでの時間

# --- キャリブレーション ---
CALIB_SETTLE_SEC = 1.0        # マーカーを狙い直す猶予
CALIB_HOLD_SEC = 1.0          # 記録する時間
CALIB_MARGIN = 0.1            # 四隅マーカーの画面端からの距離(0〜1)
