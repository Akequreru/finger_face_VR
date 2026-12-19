using System.IO;
using UnityEngine;

/// <summary>試合中の出来事の種類。前半は参加者がホストに頼む・知らせるもの、後半はホストが決めて全員に知らせるもの。</summary>
public enum GameEventType : byte
{
    /// <summary>出撃したい。Valueは遮蔽物の番号。</summary>
    SpawnRequest,
    /// <summary>手側が撃った。Positionから、Directionの向きへ。ホストが全員に回す。</summary>
    Shot,
    /// <summary>手側の弾が、だるまに当たった。</summary>
    HitVR,
    /// <summary>だるまが、Idの人を撃った。</summary>
    VRShot,
    /// <summary>使わなくなった(見られただけではやられない。バレたかはVRStateで送る)。後ろの番号を変えないために残す。</summary>
    VRSpotted,

    /// <summary>Idの人が出撃した。Valueは遮蔽物の番号。</summary>
    Spawned,
    /// <summary>Idの人がやられた。Valueは残りの残機。</summary>
    Killed,
    /// <summary>勝敗が決まった。ValueはOverReason。ガンファイトでは、Idが勝った人。</summary>
    Over,

    // ここからはガンファイト。後から足したので、頼むものと決めたものが混ざっている
    /// <summary>撃った弾が相手に当たった。Idは撃った人、Valueはダメージ。</summary>
    DuelHit,
    /// <summary>撃った弾が遮蔽物に当たった。Valueは遮蔽物の番号、Positionは当たった所。ホストが全員に回す。だるまさんがころんだでは、だるまの弾(Idはだるま。1発で壊す強化弾は、壊れるまでの数だけ送る)。</summary>
    CoverHit,
    /// <summary>もう一度遊びたい。</summary>
    Again,
    /// <summary>Idの人の体力が変わった。Valueは残りの体力。ホストが決める。</summary>
    Damaged,

    // ここからは、だるまさんがころんだに後から足したもの
    /// <summary>
    /// だるまが撃った。Positionから、Directionの向きへ。ホストが全員に回す。見た目だけで、当たったかはVRShotで知らせる。
    /// Valueは、0なら通常弾。それ以外は強化弾で、追いかける人のID+1(分からなければ255)。
    /// </summary>
    VRFired,
}

/// <summary>勝敗が決まった理由。</summary>
public enum OverReason : byte { VRDown, Goal, Eliminated, TimeUp, VRLeft, Knockout, OpponentLeft }

/// <summary>試合中の出来事。必ず、順番どおりに届ける。</summary>
public struct GameEvent
{
    public GameEventType Type;
    /// <summary>手側のプレイヤーID。</summary>
    public byte Id;
    public byte Value;
    public Vector3 Position, Direction;

    public GameEvent(GameEventType type, byte id = 0, byte value = 0) : this() => (Type, Id, Value) = (type, id, value);

    /// <summary>だるまだけが送れるものか。</summary>
    public bool IsFromVR => Type == GameEventType.VRShot || Type == GameEventType.VRFired;
    /// <summary>ホストだけが送れるものか。</summary>
    public bool IsFromHost => Type == GameEventType.Spawned || Type == GameEventType.Killed || Type == GameEventType.Over
        || Type == GameEventType.Damaged;

    public void Write(BinaryWriter w)
    {
        w.Write((byte)Type);
        w.Write(Id);
        w.Write(Value);
        StateIO.Write(w, Position);
        StateIO.Write(w, Direction);
    }

    public static GameEvent Read(BinaryReader r) => new GameEvent
    {
        Type = (GameEventType)r.ReadByte(),
        Id = r.ReadByte(),
        Value = r.ReadByte(),
        Position = StateIO.ReadVector(r),
        Direction = StateIO.ReadVector(r),
    };
}

/// <summary>試合の経過。ホストが決めて、変わったときと一定の間隔で送る。</summary>
public struct MatchScore
{
    public float Remaining;
    public bool Started;
    public ushort VRHp;

    public void Write(BinaryWriter w)
    {
        w.Write(Remaining);
        w.Write(Started);
        w.Write(VRHp);
    }

    public static MatchScore Read(BinaryReader r) =>
        new MatchScore { Remaining = r.ReadSingle(), Started = r.ReadBoolean(), VRHp = r.ReadUInt16() };
}
