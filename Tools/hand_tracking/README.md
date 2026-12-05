# 手の認識(Display側の照準・発射)

## セットアップ(初回のみ、Python 3.11)

```powershell
cd Tools\hand_tracking
py -3.11 -m venv .venv
.venv\Scripts\python -m pip install -r requirements.txt
```

## 実行

```powershell
.venv\Scripts\python hand_aim.py              # 人差し指の付け根と指先の中点で狙う(mid)
.venv\Scripts\python hand_aim.py --mode tip   # 付け根だけ。他に mix / dir
```

初回はモデルファイルをダウンロードします。

- `F`で全画面にしてから`C`でキャリブレーション(結果はモードごとに保存)
- 人差し指を素早く跳ね上げると発射(戻さなくてよい。ゆっくり上げると狙いが動くだけ)
- `V`でカメラ映像の表示/非表示を切り替え
- 閾値は`config.py`で調整
- `--log`を付けると手の座標を`lift_log_日時.csv`に記録(発射の調整用)。撃ったつもりの瞬間にもう片方の手でスペースキーを押すと印が付く
- テスト: `.venv\Scripts\python -m unittest`

## Unityで確認

1. 自分のテストシーンに空のGameObjectを作り、`HandAimReceiver`と`HandAimDebugView`を追加する
2. `hand_aim.py --no-window`を起動してから再生する

ゲーム画面とキャリブレーション画面の縦横比が違っても、座標は0〜1なので画面全体に引き伸ばして対応します。

## 送信データ(UDP 127.0.0.1:5005、JSON)

`session`, `hasHand`, `aimX`, `aimY`, `fireCount`, `fireX`, `fireY`(座標は左上が0,0)。
発射は`fireCount`の増加で判定します。
