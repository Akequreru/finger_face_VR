# オンライン対戦とタイトル画面の進み具合

最終更新: 2026-12-19。ブランチ `feature/online`（最新のコミットは `40d0aca`）。main にはまだマージしていない。

**2026-12-19 追記:** `feature/online` を `feature/stage-play` にマージした。続きは `feature/stage-play` で行う。stage-play の主な変更:
- ダルマ（ローカルもオンラインも）は `Assets/Scenes/Stages/TestStageDaruma.unity`（TestStage を元にメニュー Tools/Connect/Create TestStage Daruma Scene で作る）
- ローカル対戦のダルマも、スマホVRがつながらないと始められない。タイトルのローカル対戦 → ダルマで、手側の人数(1〜2人)を選ぶと部屋を立て(`OnlineSession.Open(..., localOnly: true)`)、入れるのはスマホVRだけ。部屋コードは取らない。試合はネット対戦と同じ `OnlineMatch` で動く
- スマホでステージが映らず空だけになっていたのを直した。URP はビルド対象ではなく今のビルド先（`activeBuildTarget`）の画質設定でシェーダーを削るので、PC のまま Android を作ると Lit などが消える。`OnlineTestSceneBuilder.BuildFor` で、ビルド先を切り替えてから作り、終わったら戻す

決まったことの正は [online-design.md](online-design.md)、作りの説明は [online-implementation.md](online-implementation.md)。この文書は「どこまでできて、何が残っているか」の引き継ぎ用。

## 1. できていること

| 内容 | コミット | 確かめ方 |
|---|---|---|
| 通信の土台、互いの動き、だるまの1試合 | ff24b7c, 129f8ba, aba1e2f | スマホ + Windows + Mac の3台で遊べた |
| スマホVR（Cardboard）が部屋に入る | 52127f5 | 実機 |
| 最大構成（スマホ1台 + PC5台。ホストPCは手側0人）と観戦画面 | ab4e0e6 | 1台のPCで6つ起動 |
| 部屋コード（Unity Relay）でインターネット越しに対戦 | f950867 | 1台のPCで、全員が部屋コードで入る |
| ガンファイト1対1のオンライン（同じWi-Fiと部屋コード） | 9aaa0b0 | 1台のPCで2つ起動、遅れ100〜200msを足して |
| Unityを再生すると手の認識（Python）が自動で起動 | e70b58d, 26e8db3 | エディターで再生して手が効いた |
| 部屋の呼びかけ先をサブネットマスクから求める | 8b100da | — |
| PCとスマホVRのタイトル画面 | 40d0aca | 1台のPCで4つ起動して通し（下の2章） |

## 2. タイトル画面（2026-12-19）

ユーザーの指示: 「UIの見た目は後でよい。まず機能まで」。

### PC（`TitleMenu` + `NetPlayMenu`）
指で撃つかクリックで選ぶ（`ShotMenu`）。画面は次の順に進む。この順番はユーザーの指定。

1. ローカル対戦 / ネット対戦 / 設定 / ゲームを終わる
2. ダルマ / ガンファイト
3. （ネット対戦だけ）部屋を立てる / 部屋に入る。それぞれ別の画面
   - 部屋を立てる: ダルマなら手側の人数 0〜2人 → 部屋の画面（部屋コード、部屋にいる人、試合を始める、部屋を閉じる）
   - 部屋に入る: ダルマなら人数 1〜2人 → 見つかった部屋か部屋コードで入る → 待つ画面

試合から抜けると（`OnlineSession.Leave`）タイトルに戻り、ネット対戦なら3の画面を出す。

### スマホVR（`PhoneTitleMenu`）
- キーボードにも画面にも触らない。ボタンを見つめると決定（既定3秒。Titleシーンの `TitleMenu` の Gaze Seconds で変える）
- ボタンは「ゲームに参加」と「設定」（今は音量だけ）
- 「ゲームに参加」→ 同じWi-Fiで見つかったダルマの部屋を見つめて入る。アドレス入力はなくした（古い `PhoneJoinMenu` は削除）
- PCで `-phonevr` を付けて起動すると、この画面を右ドラッグで見回して確かめられる

### ビルド
- Windows: Tools → Online → Build Online Test (Windows)。Title から始まる（Title, Daruma, Gunfight, OnlineTest）
- スマホ: Tools → Online → Build Phone VR (Android)。Title と Daruma だけ
- **スマホのアプリは、タイトル画面を入れる前の版のまま。作り直して入れる必要がある**

## 3. まだ確かめていないこと

- 実機のスマホで、見つめて選ぶ画面（3Dのボタンと文字）が左右の画面に正しく見えるか
- タイトルからのネット対戦のガンファイト（だるまと同じ処理を通るが、この流れでは試していない）
- 実機2台でのガンファイト対戦。別の回線からの部屋コード接続
- Macでの手の認識の自動起動（`.venv/bin/python` を探す）
- Meta Quest への対応（未着手）

## 4. 確かめ方（1台のPCで何人分も動かす）

これまでは、プロジェクトを別のフォルダーにコピーしてポートを変え、自動で操作するスクリプトを足したexeを何個も起動して確かめていた。このコピーと操作スクリプトはリポジトリに入っていない（前のPCの一時フォルダーにあった）。同じことをするなら、作り直す必要がある。

- ポートを変える所: `UnityTransportLink.DefaultPort`（7777）、`LanMessage.Port`（7778）、`HandAimReceiver` の port / commandPort（5005 / 5006）。**シーンに保存された値**（例: `Title.unity` の `port: 5005`）も書き換える。そうしないと、本物のPythonが起動してしまう
- 操作スクリプトでは、PCのボタンは `TitleMenu` の `menu`（`ShotMenu`）の `Fire(位置)`、スマホのボタンは `PhoneTitleMenu.TestGaze` に方向を入れて押す
- 1台で複数起動すると「ポート6005を開けません」が出るが、これは問題ない

## 5. つまずきやすい点

- **Python は仮想環境のものを使う**: `Tools/hand_tracking/.venv/Scripts/python`（Windows）。そのままの `python` は別物
- **Unity から起動したPythonがポートを受け継ぐ**: Windowsで普通に起動すると、Unityが開いていた部屋のポート（7778など）をPythonが持ったままになる。そのため `HandTrackingLauncher` はシェル経由で起動している。部屋が自動で見つからないときは、古いPythonが残っていないか確かめる
- **メッセージの互換**: `Messages.Version` は3のまま。新しい項目は末尾に足し、古い版は読まずに無視する作りにしている
- **同じPCの部屋が二重に見つかる**: 有線とWi-Fiなど、アドレスが2つあるPC。`LanFinder.Rooms` は名前が同じ部屋を1つにまとめる
- **エディターの設定**: Enter Play Mode で Reload Domain が切ってある。static の値は再生をまたいで残る
- **コミットしないファイル**: Unityが勝手に書き換えるもの（`Assets/Scenes/Test/OnlineTest.unity`、`Assets/Settings/*.asset`、`Assets/XR/Settings/OpenXR Package Settings.asset`、`ProjectSettings/*.asset`、`Assets/Samples/` の中のマテリアル）。変更したファイルだけを個別に `git add` する

## 6. 次の候補

- 実機での確認（3章）
- タイトル画面の見た目（後回しでよいと言われている）
- Meta Quest 対応
