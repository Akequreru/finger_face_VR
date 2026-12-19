# finger_face_VR

3人チームのハッカソン（2026-12-03〜12-24）で作っている、VR側1人と手側（Webカメラに映した手で操作）が戦う対戦ゲーム。「だるまさんがころんだ」形式のダルマモードと、手側どうしの1対1のガンファイトモードがある。

- Unity 6000.6.12f1。手の認識は Python（MediaPipe）で、UDP で Unity に送る
- 返事は日本語で書く

## 最初に読むもの

- [Docs/online-status.md](Docs/online-status.md): オンライン対戦とタイトル画面がどこまでできたか、残り、確かめ方、つまずきやすい点（`feature/online` の引き継ぎ）
- [Docs/online-design.md](Docs/online-design.md): オンライン対戦の決まったこと（正）
- [Docs/online-implementation.md](Docs/online-implementation.md): オンライン対戦の作り
- [Docs/implementation-status.md](Docs/implementation-status.md): main に入っている内容（2026-12-12 時点）
- [SPEC.md](SPEC.md): ゲームのルール
- [Tools/hand_tracking/README.md](Tools/hand_tracking/README.md): 手の認識

## 作業の決まり

- コミットとプッシュは、頼まれたときだけ
- プッシュしたら、頼まれなくても PR のタイトル・本文・作成リンクを出す。`gh` は使えないので、リンクは `https://github.com/Akequreru/finger_face_VR/pull/new/<ブランチ名>`
- ほかの人が読む文書や PR 文を渡すときは、最初に「想定読者: …」の1行を付ける
- Unity が勝手に書き換えるファイル（シーンや設定の `.asset` など。一覧は online-status.md の5章）はコミットしない。変えたファイルだけを個別に `git add` する
- Python は `Tools/hand_tracking/.venv` の中のものを使う（Windows は `.venv/Scripts/python`）
- 自分で起動したプロセス以外は止めない
