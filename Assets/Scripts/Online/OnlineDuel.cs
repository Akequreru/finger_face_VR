using System.Linq;
using UnityEngine;

/// <summary>
/// ガンファイトのオンライン対戦(1対1)。どちらの端末でも、自分は手前(1Pの位置)にいて、相手は向こう側に見える。
/// ステージは180度回しても同じ形なので、相手から届いた位置や向きは、180度回して使う。
/// 当たったかは撃った端末が決め、体力と勝敗はホストの中の審判(DuelJudge)が決める。
/// </summary>
public class OnlineDuel : MonoBehaviour
{
    static readonly Quaternion HalfTurn = Quaternion.Euler(0f, 180f, 0f);
    static readonly Color OpponentColor = new Color(0.2f, 0.75f, 0.35f); // 1台で遊ぶときの2Pと同じ色
    const float SendInterval = 1f / 20f;

    IOnlineRoom room;
    GunfightJudge board;
    byte myId, opponentId;
    DisplayCharacter me;
    Duelist mine, theirs;
    RemoteHand opponent;
    Cover[] covers;   // どの端末でも同じ順番
    int[] mirrored;   // 向こうの端末の遮蔽物の番号 → こちらでの番号
    DuelJudge judge;  // ホストだけ
    double nextSend;
    bool over;

    /// <summary>playersは1P、2Pの順。1Pをこの端末の人にして、2Pの代わりに相手を出す。返すのは自分、相手の順。</summary>
    public Duelist[] Begin(Duelist[] players, GunfightJudge board)
    {
        room = OnlineSession.Room;
        this.board = board;
        myId = room.Ids[0];
        opponentId = (byte)(myId == 0 ? 1 : 0); // ホストが0、入った人が1
        mine = players[0];
        players[1].gameObject.SetActive(false);
        mine.GetComponent<PlayerScreen>().Setup(0, 1);
        me = mine.GetComponent<DisplayCharacter>();
        me.Shot += OnShot;

        covers = FindObjectsByType<Cover>().OrderBy(c => c.name, System.StringComparer.Ordinal).ToArray();
        mirrored = covers.Select(c => Nearest(Flip(c.Bounds.center))).ToArray();

        opponent = RemoteHand.Create(opponentId, mine.gameObject, OpponentColor, hittable: true);
        theirs = opponent.gameObject.AddComponent<Duelist>();
        theirs.ReportHit = damage => Report(new GameEvent(GameEventType.DuelHit, myId, (byte)damage));

        if (room is OnlineHost)
        {
            judge = new DuelJudge(mine.MaxHp, new byte[] { 0, 1 });
            judge.Decided += e =>
            {
                room.SendEvent(e);
                Apply(e);
            };
        }
        room.HandReceived += OnHand;
        room.EventReceived += OnEvent;
        return new[] { mine, theirs };
    }

    /// <summary>ステージの中心で180度回した位置。</summary>
    static Vector3 Flip(Vector3 p) => new Vector3(-p.x, p.y, -p.z);

    int Nearest(Vector3 point)
    {
        int best = 0;
        for (int i = 1; i < covers.Length; i++)
            if (Vector3.Distance(covers[i].Bounds.center, point) < Vector3.Distance(covers[best].Bounds.center, point)) best = i;
        return best;
    }

    void OnShot(Bullet bullet)
    {
        Report(new GameEvent(GameEventType.Shot, myId) { Position = bullet.transform.position, Direction = bullet.transform.forward });
        bullet.Impacted += hit =>
        {
            if (!hit.collider.TryGetComponent<Cover>(out var cover)) return;
            int index = System.Array.IndexOf(covers, cover);
            if (index >= 0) Report(new GameEvent(GameEventType.CoverHit, myId, (byte)index) { Position = hit.point });
        };
    }

    /// <summary>この端末で起きたことを、審判に知らせる。</summary>
    void Report(GameEvent e)
    {
        if (judge != null) judge.Handle(e);
        else room.SendEvent(e);
    }

    /// <summary>ホストには相手からの報告が、ほかの端末にはホストが決めたことが届く。</summary>
    void OnEvent(GameEvent e)
    {
        if (judge == null) Apply(e);
        else if (e.Type == GameEventType.Again) { if (judge.IsOver) RequestAgain(); }
        else judge.Handle(e);
    }

    /// <summary>審判が決めたことを、この端末に反映する。自分が知らせたことは、もう反映してある。</summary>
    void Apply(GameEvent e)
    {
        bool fromOpponent = e.Id != myId;
        switch (e.Type)
        {
            case GameEventType.Shot when fromOpponent:
                opponent.Shoot(Flip(e.Position), HalfTurn * e.Direction, new[] { me });
                break;
            case GameEventType.CoverHit when fromOpponent && e.Value < covers.Length:
                covers[mirrored[e.Value]].TakeHit(Flip(e.Position)); // 裏に隠れていれば、ここでよろける
                break;
            case GameEventType.Damaged:
                (fromOpponent ? theirs : mine).SetHp(e.Value);
                break;
            case GameEventType.Over:
                Finish(e.Id == myId ? "WIN" : "LOSE",
                    (OverReason)e.Value == OverReason.OpponentLeft ? "相手の接続が切れました" : null);
                break;
        }
    }

    void Finish(string result, string note)
    {
        if (over) return;
        over = true;
        (room as OnlineHost)?.EndMatch();
        board.Finish(result, note);
    }

    /// <summary>もう一度。始めるのはホストなので、入った側はホストに頼む。返すのは、結果の下に出す一言。</summary>
    public string RequestAgain()
    {
        if (!room.IsOpen) return "ホストとの接続が切れました";
        if (room is not OnlineHost host)
        {
            room.SendEvent(new GameEvent(GameEventType.Again, myId));
            return "ホストに伝えました";
        }
        if (host.CanStart)
        {
            host.StartMatch();
            return null;
        }
        return "相手を待っています(新しい相手も入れます)";
    }

    void OnHand(HandState state)
    {
        if (state.Id != opponentId) return;
        state.Position = Flip(state.Position);
        state.Yaw += 180f;
        state.Gun = HalfTurn * state.Gun;
        opponent.Receive(state);
    }

    void Update()
    {
        judge?.KeepOnly(room.Players.Select(p => p.Id));
        if (!room.IsOpen) Finish("終了", "ホストとの接続が切れました");
    }

    // キャラが動き終わってから送る
    void LateUpdate()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextSend) return;
        nextSend = now + SendInterval;
        room.SendHand(new HandState
        {
            Id = myId,
            Time = now,
            Position = me.transform.position,
            Yaw = me.transform.eulerAngles.y,
            Gun = me.GunRotation,
            Height = me.Height,
            Alive = me.IsAlive,
            Moving = me.IsMoving,
            Concealed = me.IsConcealed,
        });
    }

    /// <summary>試合中に、相手の体力の下に出す一言。</summary>
    public string Status()
    {
        if (!room.IsOpen) return "ホストとの接続が切れました";
        string delay = $"往復 {room.Players.Max(p => p.RoundTripMs)} ミリ秒";
        if (room.Players.Count < 2) return $"相手を待っています　　{delay}";
        if (!opponent.IsAlive) return $"相手が出る場所を選んでいます　　{delay}";
        return delay;
    }

    void OnDestroy()
    {
        if (room == null) return;
        room.HandReceived -= OnHand;
        room.EventReceived -= OnEvent;
    }
}
