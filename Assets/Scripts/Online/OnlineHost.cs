using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// 部屋を持つ側。入室を受け付けて、プレイヤーIDを割り当てる。
/// だるま: VRがつながるまで、ほかの手側PCは入れない。このPCの手側は0人でもよい。
/// ガンファイト: このPCと、入ってきたPCが1人ずつで、2人そろったら始められる。
/// </summary>
public class OnlineHost : IOnlineRoom
{
    readonly ITransport transport;
    readonly Dictionary<int, Member> members = new Dictionary<int, Member>(); // 入室した接続だけ
    const float RoomStateInterval = 1f;
    double nextRoomState;

    class Member
    {
        public byte[] ids;
        public ushort roundTripMs;
    }

    public event Action Started;
    public event Action<HandState> HandReceived;
    public event Action<VRState> VRReceived;
    public event Action<GameEvent> EventReceived;
    public event Action<MatchScore> ScoreReceived { add { } remove { } } // 経過は自分で決める

    /// <summary>このPCの手側のプレイヤーID。</summary>
    public byte[] Ids { get; }
    public bool IsOpen => true;
    bool playing; // 試合中は、新しく入れない
    byte match;
    public bool HasVR => members.Values.Any(m => m.ids.Contains(Messages.VRPlayerId));
    public OnlineMode Mode { get; }
    /// <summary>ローカル対戦。このPCの手側とスマホVRだけで遊び、ほかの手側PCは入れない。</summary>
    public bool LocalOnly { get; }
    /// <summary>ほかの手側PCが入れる。</summary>
    public bool AcceptsHands => !LocalOnly && (Mode == OnlineMode.Gunfight || HasVR);
    /// <summary>試合を始められる顔ぶれがそろっている。</summary>
    public bool CanStart => Mode == OnlineMode.Gunfight ? Players.Count == 2 : HasVR;

    public OnlineHost(ITransport transport, int localHands, OnlineMode mode = OnlineMode.Daruma, bool localOnly = false)
    {
        if (localHands < 0 || localHands > Messages.MaxHandsPerPC || (mode == OnlineMode.Gunfight && localHands != 1))
            throw new ArgumentOutOfRangeException(nameof(localHands));
        this.transport = transport;
        Mode = mode;
        LocalOnly = localOnly;
        Ids = Enumerable.Range(0, localHands).Select(i => (byte)i).ToArray();
        transport.Received += OnReceived;
        transport.Disconnected += OnDisconnected;
    }

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Update()
    {
        transport.Poll();
        if (Time.realtimeSinceStartupAsDouble >= nextRoomState) SendRoomState();
    }

    public List<OnlinePlayer> Players
    {
        get
        {
            var players = Ids.Select(id => new OnlinePlayer { Id = id }).ToList();
            foreach (var member in members.Values)
                players.AddRange(member.ids.Select(id => new OnlinePlayer { Id = id, RoundTripMs = member.roundTripMs }));
            return players.OrderBy(p => p.Id).ToList();
        }
    }

    /// <summary>全員で試合を始める。もう一度遊ぶときも使う。顔ぶれがそろっていなければ何もしない。</summary>
    public void StartMatch()
    {
        if (playing || !CanStart) return;
        playing = true;
        match++;
        SendRoomState(); // 始まる時点の顔ぶれを、先に知らせる
        SendToAll(Messages.Start(match), reliable: true);
        Started?.Invoke();
    }

    /// <summary>勝敗が決まった。次の試合までの間は、新しく入れる。</summary>
    public void EndMatch() => playing = false;

    public void SendHand(HandState state) => SendToAll(Messages.HandState(match, state), reliable: false);
    public void SendVR(VRState state) => SendToAll(Messages.VRState(match, state), reliable: false);
    public void SendEvent(GameEvent e) => SendToAll(Messages.GameEvent(match, e), reliable: true);
    public void SendScore(MatchScore score) => SendToAll(Messages.Score(match, score), reliable: true);

    void SendToAll(byte[] message, bool reliable, int except = 0)
    {
        foreach (int connection in members.Keys)
            if (connection != except) transport.Send(connection, message, reliable);
    }

    void OnReceived(int connection, byte[] data) => Messages.TryRead(data, (type, reader) =>
    {
        bool joined = members.TryGetValue(connection, out var member);
        if (type == MessageType.Join && !joined) OnJoin(connection, reader);
        else if (type == MessageType.Ping && joined)
        {
            double time = reader.ReadDouble();
            member.roundTripMs = reader.ReadUInt16();
            transport.Send(connection, Messages.Pong(time), reliable: false);
        }
        else if (!joined || reader.ReadByte() != match) return; // ここから先は試合中のもの
        else if (type == MessageType.HandState)
        {
            var state = HandState.Read(reader);
            if (state.Id == Messages.VRPlayerId || !member.ids.Contains(state.Id)) return; // ほかの人のふりはできない
            SendToAll(data, reliable: false, except: connection);
            HandReceived?.Invoke(state);
        }
        else if (type == MessageType.VRState)
        {
            var state = VRState.Read(reader);
            if (!member.ids.Contains(Messages.VRPlayerId)) return;
            SendToAll(data, reliable: false, except: connection);
            VRReceived?.Invoke(state);
        }
        else if (type == MessageType.GameEvent)
        {
            var e = GameEvent.Read(reader);
            if (e.IsFromHost || !member.ids.Contains(e.IsFromVR ? Messages.VRPlayerId : e.Id)) return;
            EventReceived?.Invoke(e);
        }
    });

    void OnJoin(int connection, BinaryReader reader)
    {
        // 版が違うと、この後ろの形も違うかもしれないので、先に確かめる
        if (reader.ReadInt32() != Messages.Version)
        {
            transport.Send(connection, Messages.Reject(RejectReason.Version), reliable: true);
            return;
        }
        var role = (OnlineRole)reader.ReadByte();
        var reason = Assign(role, reader.ReadByte(), out var ids);
        if (reason.HasValue)
        {
            transport.Send(connection, Messages.Reject(reason.Value), reliable: true); // 受け取った側が切る
            return;
        }
        members.Add(connection, new Member { ids = ids });
        transport.Send(connection, Messages.Welcome(ids, Mode), reliable: true);
        SendRoomState();
    }

    /// <summary>空いているIDを割り当てる。入れなければ理由を返す。</summary>
    RejectReason? Assign(OnlineRole role, int hands, out byte[] ids)
    {
        ids = null;
        if (playing) return RejectReason.Playing;
        if (Mode == OnlineMode.Gunfight && (role != OnlineRole.Hand || hands != 1)) return RejectReason.Mode;
        if (role == OnlineRole.VR)
        {
            if (HasVR) return RejectReason.VRTaken;
            ids = new[] { Messages.VRPlayerId };
            return null;
        }
        if (role != OnlineRole.Hand || hands < 1 || hands > Messages.MaxHandsPerPC) return RejectReason.BadRequest;
        if (LocalOnly) return RejectReason.Full; // ローカル対戦の部屋
        if (!AcceptsHands) return RejectReason.NoVR;
        if (Mode == OnlineMode.Gunfight && Players.Count >= 2) return RejectReason.Full;
        var used = Players.Select(p => p.Id).ToArray();
        var free = Enumerable.Range(0, Messages.MaxHands).Select(i => (byte)i).Except(used).Take(hands).ToArray();
        if (free.Length < hands) return RejectReason.Full;
        ids = free;
        return null;
    }

    void OnDisconnected(int connection)
    {
        if (members.Remove(connection)) SendRoomState();
    }

    void SendRoomState()
    {
        nextRoomState = Time.realtimeSinceStartupAsDouble + RoomStateInterval;
        SendToAll(Messages.RoomState(Players), reliable: true);
    }

    public void Dispose()
    {
        transport.Received -= OnReceived;
        transport.Disconnected -= OnDisconnected;
        transport.Dispose();
    }
}
