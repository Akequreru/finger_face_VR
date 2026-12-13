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
    /// <summary>だるまが、動いているIdの人を見つけた。</summary>
    VRSpotted,

    /// <summary>Idの人が出撃した。Valueは遮蔽物の番号。</summary>
    Spawned,
    /// <summary>Idの人がやられた。Valueは残りの残機。</summary>
    Killed,
    /// <summary>勝敗が決まった。ValueはOverReason。</summary>
    Over,
}

/// <summary>勝敗が決まった理由。</summary>
public enum OverReason : byte { VRDown, Goal, Eliminated, TimeUp, VRLeft }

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
    public bool IsFromVR => Type == GameEventType.VRShot || Type == GameEventType.VRSpotted;
    /// <summary>ホストだけが送れるものか。</summary>
    public bool IsFromHost => Type >= GameEventType.Spawned;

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
