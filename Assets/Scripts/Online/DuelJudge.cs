using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// ガンファイトのオンライン対戦で、ホストだけが持つ審判。体力と勝敗を決める。
/// 当たったか・どこに当たったかは、撃った側の報告を信じる。
/// </summary>
public class DuelJudge
{
    readonly Dictionary<byte, int> hp;

    public bool IsOver { get; private set; }
    /// <summary>全員に知らせる出来事。</summary>
    public event Action<GameEvent> Decided;

    /// <summary>idsは2人のプレイヤーID。</summary>
    public DuelJudge(int maxHp, IEnumerable<byte> ids) => hp = ids.ToDictionary(id => id, _ => maxHp);

    public int Hp(byte id) => hp[id];

    /// <summary>知らされたことを確かめて、正しければ全員に知らせる。</summary>
    public void Handle(GameEvent e)
    {
        if (IsOver || !hp.ContainsKey(e.Id)) return;
        switch (e.Type)
        {
            case GameEventType.Shot:     // 見た目と、壊れた遮蔽物を、相手の画面にも出す
            case GameEventType.CoverHit:
                Decided?.Invoke(e);
                break;
            case GameEventType.DuelHit:
                byte target = Opponent(e.Id);
                hp[target] = Math.Max(0, hp[target] - e.Value);
                Decided?.Invoke(new GameEvent(GameEventType.Damaged, target, (byte)hp[target]));
                if (hp[target] == 0) Finish(e.Id, OverReason.Knockout);
                break;
        }
    }

    byte Opponent(byte id) => hp.Keys.First(other => other != id);

    /// <summary>今いる人を知らせる。相手がいなくなったら、残った方の勝ち。</summary>
    public void KeepOnly(IEnumerable<byte> present)
    {
        if (IsOver) return;
        var stayed = hp.Keys.Intersect(present).ToArray();
        if (stayed.Length < hp.Count) Finish(stayed.FirstOrDefault(), OverReason.OpponentLeft);
    }

    void Finish(byte winner, OverReason reason)
    {
        IsOver = true;
        Decided?.Invoke(new GameEvent(GameEventType.Over, winner, (byte)reason));
    }
}
