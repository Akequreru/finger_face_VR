using System;
using System.Collections.Generic;
using System.IO;

/// <summary>参加するときの役。</summary>
public enum OnlineRole : byte { Hand, VR }

/// <summary>部屋で遊ぶもの。</summary>
public enum OnlineMode : byte { Daruma, Gunfight }

/// <summary>入室を断った理由。Modeは、ガンファイトの部屋に手側1人以外で入ろうとした。</summary>
public enum RejectReason : byte { Version, NoVR, VRTaken, Full, BadRequest, Playing, Mode }

public enum MessageType : byte { Join, Welcome, Reject, RoomState, Ping, Pong, Start, HandState, VRState, GameEvent, Score }

/// <summary>部屋にいる1人。</summary>
public struct OnlinePlayer
{
    public byte Id;
    /// <summary>その人の端末とホストの間の往復の時間。ホスト本人は0。</summary>
    public ushort RoundTripMs;
}

/// <summary>メッセージの書き込みと読み取り。先頭の1バイトが種類。</summary>
public static class Messages
{
    /// <summary>メッセージの形を変えたら1増やす。違う版どうしはつながらない。</summary>
    public const int Version = 4;

    public const int MaxHands = 4;       // 手側のプレイヤーIDは0〜3
    public const byte VRPlayerId = 4;
    public const int MaxHandsPerPC = 2;

    public static byte[] Join(int version, OnlineRole role, int hands) => Write(MessageType.Join, w =>
    {
        w.Write(version);
        w.Write((byte)role);
        w.Write((byte)hands);
    });

    /// <summary>idsは、この端末に割り当てたプレイヤーID。modeは最後に足したので、前の版の端末は読まずに無視する。</summary>
    public static byte[] Welcome(byte[] ids, OnlineMode mode) => Write(MessageType.Welcome, w =>
    {
        w.Write((byte)ids.Length);
        w.Write(ids);
        w.Write((byte)mode);
    });

    public static (byte[] ids, OnlineMode mode) ReadWelcome(BinaryReader reader)
    {
        var ids = reader.ReadBytes(reader.ReadByte());
        var stream = reader.BaseStream;
        return (ids, stream.Position < stream.Length ? (OnlineMode)reader.ReadByte() : OnlineMode.Daruma);
    }

    public static byte[] Reject(RejectReason reason) => Write(MessageType.Reject, w => w.Write((byte)reason));

    public static byte[] RoomState(List<OnlinePlayer> players) => Write(MessageType.RoomState, w =>
    {
        w.Write((byte)players.Count);
        foreach (var player in players)
        {
            w.Write(player.Id);
            w.Write(player.RoundTripMs);
        }
    });

    public static List<OnlinePlayer> ReadRoomState(BinaryReader reader)
    {
        var players = new List<OnlinePlayer>();
        for (int count = reader.ReadByte(); count > 0; count--)
            players.Add(new OnlinePlayer { Id = reader.ReadByte(), RoundTripMs = reader.ReadUInt16() });
        return players;
    }

    /// <summary>timeは送った側の時計。そのまま返してもらう。roundTripMsは、これまでに測った値。</summary>
    public static byte[] Ping(double time, ushort roundTripMs) => Write(MessageType.Ping, w =>
    {
        w.Write(time);
        w.Write(roundTripMs);
    });

    public static byte[] Pong(double time) => Write(MessageType.Pong, w => w.Write(time));

    // 試合中のものには試合の番号(match)を付ける。前の試合のものが遅れて届いたら捨てる
    /// <summary>試合を始める。</summary>
    public static byte[] Start(byte match) => Write(MessageType.Start, w => w.Write(match));
    public static byte[] HandState(byte match, HandState state) => Write(MessageType.HandState, match, state.Write);
    public static byte[] VRState(byte match, VRState state) => Write(MessageType.VRState, match, state.Write);
    public static byte[] GameEvent(byte match, GameEvent e) => Write(MessageType.GameEvent, match, e.Write);
    public static byte[] Score(byte match, MatchScore score) => Write(MessageType.Score, match, score.Write);

    static byte[] Write(MessageType type, byte match, Action<BinaryWriter> body) => Write(type, w =>
    {
        w.Write(match);
        body(w);
    });

    static byte[] Write(MessageType type, Action<BinaryWriter> body)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)type);
        body(writer);
        return stream.ToArray();
    }

    /// <summary>読み取る。途中で切れているなど、読めないものはfalseにして捨てる。</summary>
    public static bool TryRead(byte[] data, Action<MessageType, BinaryReader> body)
    {
        using var reader = new BinaryReader(new MemoryStream(data));
        try
        {
            body((MessageType)reader.ReadByte(), reader);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }
}
