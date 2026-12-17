# 手の認識(Display側の照準・発射)

## セットアップ(初回のみ、Python 3.11)

Unityのメニュー `Tools > Hand Tracking > Setup` を実行すると、下と同じことを自動でやる(Windows・Mac共通。数分かかる)。手でやる場合:

```powershell
cd Tools\hand_tracking
py -3.11 -m venv .venv
.venv\Scripts\python -m pip install -r requirements.txt
```

## 実行

**Macでの注意**: Unityから直接起動したPythonは、カメラの許可が要るが、Unityは許可の一覧に出ない。そのためMacでは、自動起動はターミナル経由になる(初回は、ターミナルのカメラ使用を聞かれるので許可する。窓は最小化される)。それでも「cameraを開けません」と出るときは、ターミナルで `cd Tools/hand_tracking && .venv/bin/python hand_aim.py --no-window` を先に起動しておけば、Unityはそれを使う。

Unityで`HandAimReceiver`のあるシーンを再生すると、`hand_aim.py --no-window`が動いていなければ自動で起動する(ビルドしたアプリでも同じ。アプリの置き場所かその上のフォルダーに`Tools/hand_tracking`があるときだけ)。出力は`auto_run.log`に書かれる。エディターでは再生を止めても動き続けるので、次の再生ではすぐ使える。Unityを閉じると終わる。自動で起動させたくないときは、`HandAimReceiver`の`Launch Python`を外すか、アプリを`-no-hand-tracking`付きで起動する。すでに手で起動していれば、二重には起動しない。

手で起動する場合:

```powershell
.venv\Scripts\python hand_aim.py              # 人差し指の付け根と指先の中点で狙う(mid)
.venv\Scripts\python hand_aim.py --mode tip   # 付け根だけ。他に mix / dir
```

初回はモデルファイルをダウンロードします。

### 2人プレイ

```powershell
.venv\Scripts\python hand_aim.py --players 2
```

1台のカメラに2人が並んで映り、左の人が1P、右の人が2P。手は自分の側からはみ出さないようにする。`C`で2人同時にキャリブレーション(それぞれ自分の側の丸を狙う)。`1`は1Pだけ、`2`は2Pだけをやり直す(もう1人はそのまま撃てる)。結果は1人プレイとは別に保存する。1Pは5005番、2Pは5007番に送る(Unityからの命令は5006番と5008番)。Unityの`DisplayPlayerTest.unity`は、再生すると1人か2人かを選べる。2人を選ぶと画面が左右に分かれ、`hand_aim.py`も自動で2人の認識に切り替わる(`--players`は付けなくてよい)。Unityの画面でも`1`で1Pだけ、`2`で2Pだけキャリブレーションできる。`H`で1P、`J`で2Pが倒された扱いになる。

- `F`で全画面にしてから`C`でキャリブレーション(結果はモードごとに保存)
- 人差し指を素早く跳ね上げると発射(戻さなくてよい。ゆっくり上げると狙いが動くだけ)
- `V`でカメラ映像の表示/非表示を切り替え
- カメラが画面の上か下かはキャリブレーションで自動判定する(間違うときは`--above` / `--below`で指定)。カメラを動かしたらキャリブレーションし直す
- macOSでは左手デバイス(ELECOM VR Remote)の曲送り・曲戻しボタンでも発射できる。ボタンは`config.py`の`REMOTE_FIRE_BUTTONS`で変更(`key_check.py`で調べる)
- パーは指を上に向けて立てて出すと認識が始まる(下向きや横向きでは始まらない)
- パーを立てて出し、前に倒すと前、左右に倒すと真横に、グーを出すまで歩き続ける(遮蔽物は横にずれてよける。左右はその方向の最後の遮蔽物の裏で、前は床の端で止まる)。指さしにすると歩きながら撃てる。グーの間は、移動をやめて一番近い遮蔽物(後ろは除く)の裏へ行き、しゃがんで隠れる。Unityではパーの間は移動指示モードの画面になり、キャラが歩く。パーとグーの間は指の跳ね上げで撃たない
- 閾値は`config.py`で調整
- `L`で手の座標の記録を開始・保存(`lift_log_日時.csv`、発射の調整用)。`R`で今の記録を捨てて取り直す。撃ったつもりの瞬間にもう片方の手でスペースキー(か左手デバイスの発射ボタン)を押すと印が付く。記録中はボタンで発射しない。`--log`を付けると起動と同時に記録する
- テスト: `.venv\Scripts\python -m unittest`

## ガンファイトモード(1対1)

Unityのメニューで Tools → Gunfight → Create Gunfight Test Scene を実行し、`GunfightTest.unity`を再生する(認識は自動で2人になる)。パーを裏返して手の甲を見せると後ろへ下がる。

## Unityで確認

キャラの目線で撃つ場合は、`hand_aim.py --no-window`を起動して`Assets/Scenes/Test/DisplayPlayerTest.unity`を再生する。キャラは`Assets/Prefabs/DisplayPlayer.prefab`。

再生すると、上から見た画面で出る場所を選ぶ(一番後ろの遮蔽物の裏)。指で狙って撃つと、そこに出て一人称になる。`K`で選び直せる。

残機は3(`DisplayLives`で変更)。撃たれると1つ減り、3秒後に出撃位置を選べる(5秒以内に選ばなければランダムな位置に出る)。0で脱落する。VR側の攻撃が当たったら`DisplayLives.Hit()`を呼ぶ。VR側がまだ無いので、`H`キーで撃たれた扱いにできる。

扇形のフィールドでは、VRがいる場所に空のGameObjectを置いて`FieldCenter`を付ける。出撃位置はそこから一番遠い列になり、キャラはいつもそこを向いて、左右の移動は弧を描く。

自分のシーンで照準だけ確認する場合:

1. 自分のテストシーンに空のGameObjectを作り、`HandAimReceiver`と`HandAimDebugView`を追加する
2. `hand_aim.py --no-window`を起動してから再生する
3. ゲーム画面で`C`を押すとキャリブレーション(`Esc`で中止)。丸を順に指で狙う

ゲーム画面で`R`を押すと記録を開始し、もう一度押すと保存する(`Tools/hand_tracking/lift_log_日時.csv`)。記録中にスペースキーを押すと印が付くので、認識がおかしかった瞬間に押す。

ゲーム画面とキャリブレーション画面の縦横比が違っても、座標は0〜1なので画面全体に引き伸ばして対応します。

## 送信データ(UDP 127.0.0.1:5005、JSON)

`session`, `hasHand`, `aimX`, `aimY`, `fireCount`, `fireX`, `fireY`(座標は左上が0,0)、`pose`(`open`/`fist`/`point`/`other`)、`move`(`stop`/`forward`/`left`/`right`)。
発射は`fireCount`の増加で判定します。
キャリブレーション中は`calibStep`が1〜5になり、`calibX`, `calibY`の位置に丸を表示します(`calibRecording`は記録中)。

記録中は`recording`がtrueになり、`marks`は付けた印の数です。

Unity → Python は UDP 127.0.0.1:5006 に`calibrate`、`cancel`、`record`(記録の開始・保存)、`mark`、`players1`・`players2`(認識の人数の切り替え)の文字列を送ります。送信データの`players`は今の人数です。
