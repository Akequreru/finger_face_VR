using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// 部屋を持つ側の通信。同じネットワークの直接接続と、離れた場所からの中継を、1つの通信として扱う。
/// 中継は、後から加えたり外したりできる。
/// </summary>
public class HostTransport : ITransport
{
    class Entrance
    {
        public ITransport link;
        public readonly Dictionary<int, int> ids = new Dictionary<int, int>(); // 入口ごとの番号 → 全体の番号
        public Action<int> connected, disconnected;
        public Action<int, byte[]> received;
    }

    public event Action<int> Connected;
    public event Action<int> Disconnected;
    public event Action<int, byte[]> Received;

    readonly List<Entrance> entrances = new List<Entrance>();
    int lastId;

    public HostTransport(ITransport direct) => Add(direct);

    public void Add(ITransport link)
    {
        var entrance = new Entrance { link = link };
        entrance.connected = local =>
        {
            entrance.ids[local] = ++lastId;
            Connected?.Invoke(entrance.ids[local]);
        };
        entrance.received = (local, data) =>
        {
            if (entrance.ids.TryGetValue(local, out int id)) Received?.Invoke(id, data);
        };
        entrance.disconnected = local =>
        {
            if (entrance.ids.Remove(local, out int id)) Disconnected?.Invoke(id);
        };
        link.Connected += entrance.connected;
        link.Received += entrance.received;
        link.Disconnected += entrance.disconnected;
        entrances.Add(entrance);
    }

    /// <summary>この入口から来ていた人を全員切って、入口を閉じる。</summary>
    public void Remove(ITransport link)
    {
        var entrance = entrances.Find(e => e.link == link);
        if (entrance == null) return;
        entrances.Remove(entrance);
        Close(entrance);
        foreach (int id in entrance.ids.Values.ToArray()) Disconnected?.Invoke(id);
    }

    void Close(Entrance entrance)
    {
        entrance.link.Connected -= entrance.connected;
        entrance.link.Received -= entrance.received;
        entrance.link.Disconnected -= entrance.disconnected;
        entrance.link.Dispose();
    }

    /// <summary>その番号の人が、どの入口の何番か。いなければfalse。</summary>
    bool Find(int connection, out ITransport link, out int local)
    {
        foreach (var entrance in entrances)
            foreach (var pair in entrance.ids)
                if (pair.Value == connection)
                {
                    (link, local) = (entrance.link, pair.Key);
                    return true;
                }
        (link, local) = (null, 0);
        return false;
    }

    public void Send(int connection, byte[] data, bool reliable)
    {
        if (Find(connection, out var link, out int local)) link.Send(local, data, reliable);
    }

    public void Disconnect(int connection)
    {
        if (Find(connection, out var link, out int local)) link.Disconnect(local);
    }

    public void Poll()
    {
        foreach (var entrance in entrances.ToArray()) entrance.link.Poll();
    }

    public void Dispose()
    {
        foreach (var entrance in entrances) Close(entrance);
        entrances.Clear();
    }
}
