using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// 部屋を持つ側。入室を受け付けて、プレイヤーIDを割り当てる。
/// VRがつながるまで、ほかの手側PCは入れない。このPCの手側は0人でもよい。
/// </summary>
public class OnlineHost : IDisposable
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

    /// <summary>このPCの手側のプレイヤーID。</summary>
    public byte[] LocalIds { get; }
    public bool HasVR => members.Values.Any(m => m.ids.Contains(Messages.VRPlayerId));

    public OnlineHost(ITransport transport, int localHands)
    {
        if (localHands < 0 || localHands > Messages.MaxHandsPerPC) throw new ArgumentOutOfRangeException(nameof(localHands));
        this.transport = transport;
        LocalIds = Enumerable.Range(0, localHands).Select(i => (byte)i).ToArray();
        transport.Received += OnReceived;
        transport.Disconnected += OnDisconnected;
    }

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Update()
    {
        transport.Poll();
        if (Time.realtimeSinceStartupAsDouble >= nextRoomState) SendRoomState();
    }

    public List<OnlinePlayer> Players()
    {
        var players = LocalIds.Select(id => new OnlinePlayer { Id = id }).ToList();
        foreach (var member in members.Values)
            players.AddRange(member.ids.Select(id => new OnlinePlayer { Id = id, RoundTripMs = member.roundTripMs }));
        return players.OrderBy(p => p.Id).ToList();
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
        transport.Send(connection, Messages.Welcome(ids), reliable: true);
        SendRoomState();
    }

    /// <summary>空いているIDを割り当てる。入れなければ理由を返す。</summary>
    RejectReason? Assign(OnlineRole role, int hands, out byte[] ids)
    {
        ids = null;
        if (role == OnlineRole.VR)
        {
            if (HasVR) return RejectReason.VRTaken;
            ids = new[] { Messages.VRPlayerId };
            return null;
        }
        if (role != OnlineRole.Hand || hands < 1 || hands > Messages.MaxHandsPerPC) return RejectReason.BadRequest;
        if (!HasVR) return RejectReason.NoVR;
        var used = Players().Select(p => p.Id).ToArray();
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
        var message = Messages.RoomState(Players());
        foreach (int connection in members.Keys) transport.Send(connection, message, reliable: true);
    }

    public void Dispose()
    {
        transport.Received -= OnReceived;
        transport.Disconnected -= OnDisconnected;
        transport.Dispose();
    }
}
