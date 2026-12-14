using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Error;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

/// <summary>Unity Transportを使った通信。同じネットワークの相手には直接、離れた相手にはUnity Relayを通してつなぐ。</summary>
public class UnityTransportLink : ITransport
{
    public const ushort DefaultPort = 7777;
    const int DisconnectMs = 5000; // この時間、何も届かなければ切れたとみなす
    const int ConnectRetryMs = 500, ConnectAttempts = 10;
    const int MaxMessageSize = 1200; // 分割せずに送れる大きさ

    public event Action<int> Connected;
    public event Action<int> Disconnected;
    public event Action<int, byte[]> Received;

    class Peer
    {
        public NetworkConnection connection;
        public bool ready; // つながっている(つなぎ始めたばかりではない)
        public readonly Queue<byte[]> waiting = new Queue<byte[]>(); // 一度に送れる数を超えた分
    }

    NetworkDriver driver;
    NetworkPipeline reliable, unreliable;
    readonly bool listening;
    readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
    int lastId;

    /// <summary>相手を待ち受ける。ポートが使えなければ例外を投げる。</summary>
    public static UnityTransportLink Host(ushort port = DefaultPort)
    {
        var link = new UnityTransportLink(true, 0);
        link.Listen(NetworkEndpoint.AnyIpv4.WithPort(port), $"ポート{port}を開けません");
        return link;
    }

    /// <summary>中継サーバーに取った場所で、相手を待ち受ける。</summary>
    public static UnityTransportLink HostRelay(RelayServerData relay)
    {
        var link = new UnityTransportLink(true, 0, relay);
        link.Listen(NetworkEndpoint.AnyIpv4, "中継サーバーにつなげません");
        return link;
    }

    void Listen(NetworkEndpoint endpoint, string error)
    {
        if (driver.Bind(endpoint) == 0 && driver.Listen() == 0) return;
        Dispose();
        throw new InvalidOperationException(error);
    }

    /// <summary>中継サーバーの場所を失った。元には戻らないので、取り直す。</summary>
    public bool IsRelayLost => driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;

    /// <summary>
    /// ホストにつなぎ始める。つながればConnected、だめならDisconnectedが起きる。
    /// simulatedRoundTripMsは、遅れたときの動きを試すために、往復の時間をわざと足す。
    /// </summary>
    public static UnityTransportLink Join(string address, ushort port = DefaultPort, int simulatedRoundTripMs = 0)
    {
        if (!NetworkEndpoint.TryParse(address.Trim(), port, out var endpoint))
            throw new ArgumentException($"アドレスが正しくありません: {address}");
        var link = new UnityTransportLink(false, simulatedRoundTripMs);
        link.Add(link.driver.Connect(endpoint));
        return link;
    }

    /// <summary>中継サーバーを通して、ホストにつなぎ始める。</summary>
    public static UnityTransportLink JoinRelay(RelayServerData relay, int simulatedRoundTripMs = 0)
    {
        var link = new UnityTransportLink(false, simulatedRoundTripMs, relay);
        link.Add(link.driver.Connect(relay.Endpoint));
        return link;
    }

    UnityTransportLink(bool listening, int simulatedRoundTripMs, RelayServerData? relay = null)
    {
        this.listening = listening;
        var settings = new NetworkSettings(Allocator.Temp);
        settings.WithNetworkConfigParameters(connectTimeoutMS: ConnectRetryMs, maxConnectAttempts: ConnectAttempts,
            disconnectTimeoutMS: DisconnectMs);
        settings.WithSimulatorStageParameters(maxPacketCount: 256,
            mode: simulatedRoundTripMs > 0 ? ApplyMode.AllPackets : ApplyMode.Off,
            packetDelayMs: simulatedRoundTripMs / 2);
        if (relay is { } data) settings.WithRelayParameters(ref data);
        driver = NetworkDriver.Create(settings);
        // 組み合わせと順番は、ホストと参加する側で同じでなければならない
        reliable = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage), typeof(SimulatorPipelineStage));
        unreliable = driver.CreatePipeline(typeof(UnreliableSequencedPipelineStage), typeof(SimulatorPipelineStage));
    }

    int Add(NetworkConnection connection)
    {
        peers.Add(++lastId, new Peer { connection = connection });
        return lastId;
    }

    public void Send(int connection, byte[] data, bool reliable)
    {
        if (data.Length > MaxMessageSize) throw new ArgumentException($"大きすぎて送れません: {data.Length}");
        if (!peers.TryGetValue(connection, out var peer) || !peer.ready) return;
        if (!reliable) TrySend(peer, data, unreliable);
        else
        {
            peer.waiting.Enqueue(data);
            SendWaiting(peer);
        }
    }

    void SendWaiting(Peer peer)
    {
        while (peer.waiting.Count > 0 && TrySend(peer, peer.waiting.Peek(), reliable)) peer.waiting.Dequeue();
    }

    /// <summary>送信待ちがいっぱいで送れなければfalse。</summary>
    bool TrySend(Peer peer, byte[] data, NetworkPipeline pipeline)
    {
        int result = driver.BeginSend(pipeline, peer.connection, out var writer, data.Length);
        if (result == 0)
        {
            using (var bytes = new NativeArray<byte>(data, Allocator.Temp)) writer.WriteBytes(bytes);
            result = driver.EndSend(writer);
        }
        if (result >= 0) return true;
        if (result == (int)StatusCode.NetworkSendQueueFull) return false;
        Debug.LogWarning($"送信に失敗しました: {(StatusCode)result}");
        return true; // 待っても送れないので捨てる
    }

    public void Disconnect(int connection)
    {
        if (!peers.TryGetValue(connection, out var peer)) return;
        peers.Remove(connection);
        driver.Disconnect(peer.connection);
        Disconnected?.Invoke(connection);
    }

    public void Poll()
    {
        if (!driver.IsCreated) return;
        driver.ScheduleUpdate().Complete();
        if (listening)
        {
            NetworkConnection accepted;
            while ((accepted = driver.Accept()) != default)
            {
                int id = Add(accepted);
                peers[id].ready = true;
                Connected?.Invoke(id);
                if (!driver.IsCreated) return;
            }
        }
        foreach (int id in peers.Keys.ToArray())
        {
            // イベントの中で、切断や終了をされることがある
            while (driver.IsCreated && peers.TryGetValue(id, out var peer) && Handle(id, peer)) { }
            if (!driver.IsCreated) return;
            if (!peers.TryGetValue(id, out var rest)) continue;
            // 長く止まった後は、切れた知らせが届かないまま、その場所が次の人に使われることがある
            if (driver.GetConnectionState(rest.connection) != NetworkConnection.State.Disconnected) SendWaiting(rest);
            else
            {
                peers.Remove(id);
                Disconnected?.Invoke(id);
                if (!driver.IsCreated) return;
            }
        }
        driver.ScheduleFlushSend().Complete();
    }

    /// <summary>届いたことを1つ処理する。もう何もなければfalse。</summary>
    bool Handle(int id, Peer peer)
    {
        switch (driver.PopEventForConnection(peer.connection, out var reader))
        {
            case NetworkEvent.Type.Connect:
                peer.ready = true;
                Connected?.Invoke(id);
                return true;
            case NetworkEvent.Type.Data:
                var data = new byte[reader.Length];
                using (var bytes = new NativeArray<byte>(reader.Length, Allocator.Temp))
                {
                    reader.ReadBytes(bytes);
                    bytes.CopyTo(data);
                }
                Received?.Invoke(id, data);
                return true;
            case NetworkEvent.Type.Disconnect:
                peers.Remove(id);
                Disconnected?.Invoke(id);
                return false;
            default:
                return false;
        }
    }

    public void Dispose()
    {
        if (!driver.IsCreated) return;
        foreach (var peer in peers.Values) driver.Disconnect(peer.connection);
        peers.Clear();
        driver.ScheduleUpdate().Complete(); // 切ったことを相手に知らせてから閉じる
        driver.Dispose();
    }
}
