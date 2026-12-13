using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Error;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

/// <summary>Unity Transportを使った通信。今は、同じネットワークの相手に直接つなぐ。</summary>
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
        if (link.driver.Bind(NetworkEndpoint.AnyIpv4.WithPort(port)) == 0 && link.driver.Listen() == 0) return link;
        link.Dispose();
        throw new InvalidOperationException($"ポート{port}を開けません");
    }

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

    UnityTransportLink(bool listening, int simulatedRoundTripMs)
    {
        this.listening = listening;
        var settings = new NetworkSettings(Allocator.Temp);
        settings.WithNetworkConfigParameters(connectTimeoutMS: ConnectRetryMs, maxConnectAttempts: ConnectAttempts,
            disconnectTimeoutMS: DisconnectMs);
        settings.WithSimulatorStageParameters(maxPacketCount: 256,
            mode: simulatedRoundTripMs > 0 ? ApplyMode.AllPackets : ApplyMode.Off,
            packetDelayMs: simulatedRoundTripMs / 2);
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
            if (peers.TryGetValue(id, out var rest)) SendWaiting(rest);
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
