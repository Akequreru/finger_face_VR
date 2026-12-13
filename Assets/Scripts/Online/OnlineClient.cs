using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>部屋に入る側。VRと、ホスト以外の手側PCが使う。</summary>
public class OnlineClient : IOnlineRoom
{
    public enum ClientState { Connecting, Joined, Closed }

    readonly ITransport transport;
    readonly OnlineRole role;
    readonly int hands;
    int host;
    const float PingInterval = 0.25f;
    double nextPing;
    float roundTrip = -1f; // 秒。まだ測れていなければ負

    public event Action Started;
    public event Action<HandState> HandReceived;
    public event Action<VRState> VRReceived;

    public bool IsOpen => State != ClientState.Closed;
    public ClientState State { get; private set; } = ClientState.Connecting;
    /// <summary>断られた理由。断られたのでなければnull。</summary>
    public RejectReason? Rejected { get; private set; }
    /// <summary>この端末に割り当てられたプレイヤーID。</summary>
    public byte[] Ids { get; private set; } = Array.Empty<byte>();
    public List<OnlinePlayer> Players { get; private set; } = new List<OnlinePlayer>();
    public int RoundTripMs => Mathf.RoundToInt(Mathf.Max(0f, roundTrip) * 1000f);

    /// <summary>handsは手側の人数。VRなら使わない。</summary>
    public OnlineClient(ITransport transport, OnlineRole role, int hands = 0)
    {
        (this.transport, this.role, this.hands) = (transport, role, hands);
        transport.Connected += OnConnected;
        transport.Received += OnReceived;
        transport.Disconnected += OnDisconnected;
    }

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Update()
    {
        if (State == ClientState.Closed) return;
        transport.Poll();
        double now = Time.realtimeSinceStartupAsDouble;
        if (State != ClientState.Joined || now < nextPing) return;
        nextPing = now + PingInterval;
        transport.Send(host, Messages.Ping(now, (ushort)Mathf.Min(RoundTripMs, ushort.MaxValue)), reliable: false);
    }

    public void SendHand(HandState state) => Send(Messages.HandState(state));
    public void SendVR(VRState state) => Send(Messages.VRState(state));

    void Send(byte[] message)
    {
        if (State == ClientState.Joined) transport.Send(host, message, reliable: false);
    }

    void OnConnected(int connection)
    {
        host = connection;
        transport.Send(host, Messages.Join(Messages.Version, role, hands), reliable: true);
    }

    void OnReceived(int connection, byte[] data) => Messages.TryRead(data, (type, reader) =>
    {
        switch (type)
        {
            case MessageType.Welcome:
                Ids = Messages.ReadIds(reader);
                State = ClientState.Joined;
                break;
            case MessageType.Reject:
                Rejected = (RejectReason)reader.ReadByte();
                transport.Disconnect(host);
                break;
            case MessageType.RoomState:
                Players = Messages.ReadRoomState(reader);
                break;
            case MessageType.Start:
                Started?.Invoke();
                break;
            case MessageType.HandState:
                HandReceived?.Invoke(HandState.Read(reader));
                break;
            case MessageType.VRState:
                VRReceived?.Invoke(VRState.Read(reader));
                break;
            case MessageType.Pong:
                float measured = (float)(Time.realtimeSinceStartupAsDouble - reader.ReadDouble());
                roundTrip = roundTrip < 0f ? measured : Mathf.Lerp(roundTrip, measured, 0.2f); // ばらつきをならす
                break;
        }
    });

    void OnDisconnected(int connection) => State = ClientState.Closed;

    public void Dispose()
    {
        State = ClientState.Closed;
        transport.Connected -= OnConnected;
        transport.Received -= OnReceived;
        transport.Disconnected -= OnDisconnected;
        transport.Dispose();
    }
}
