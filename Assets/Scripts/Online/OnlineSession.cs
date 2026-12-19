using System.Collections.Generic;
using UnityEngine;

/// <summary>通信を持ち続ける役。部屋の画面から試合の画面へ移っても切れないように、シーンをまたいで残る。</summary>
public class OnlineSession : MonoBehaviour
{
    static OnlineSession current;

    /// <summary>なければ作る。</summary>
    public static OnlineSession Ensure()
    {
        if (current == null)
        {
            current = new GameObject("OnlineSession").AddComponent<OnlineSession>();
            DontDestroyOnLoad(current.gameObject);
        }
        return current;
    }

    /// <summary>オンラインの試合中か。falseなら、これまでどおり1台で遊んでいる。</summary>
    public static bool InMatch => current != null && current.room != null;
    /// <summary>試合をしている部屋。InMatchのときだけ使える。</summary>
    public static IOnlineRoom Room => current.room;

    public OnlineHost Host { get; private set; }
    public List<OnlineClient> Clients { get; } = new List<OnlineClient>(); // 動作確認では、1台で何人分も入れる
    IOnlineRoom room;
    LanBeacon beacon;
    /// <summary>離れた場所からの入口。部屋を持っていなければnull。</summary>
    public RelayEntrance Relay { get; private set; }

    /// <summary>
    /// 部屋を作る。localHandsは、このPCの手側の人数。
    /// localOnlyなら、ローカル対戦の部屋(入れるのは同じWi-FiのスマホVRだけで、部屋コードは取らない)。
    /// </summary>
    public void Open(int localHands, OnlineMode mode = OnlineMode.Daruma, bool localOnly = false)
    {
        var transport = new HostTransport(UnityTransportLink.Host());
        var host = Host = new OnlineHost(transport, localHands, mode, localOnly);
        if (!localOnly) Relay = new RelayEntrance(transport);
        beacon = new LanBeacon();
        host.Started += () => Enter(host);
    }

    public void Add(OnlineClient client)
    {
        Clients.Add(client);
        client.Started += () => Enter(client);
    }

    public void Remove(OnlineClient client)
    {
        client.Dispose();
        Clients.Remove(client);
    }

    void Enter(IOnlineRoom started)
    {
        // 1台でホストと参加者を両方動かしているときは、ホストとして遊ぶ
        if (Host != null && started != Host) return;
        room = started; // もう一度遊ぶときも、シーンを読み込み直して始める
        GameScenes.Load(started.Mode == OnlineMode.Gunfight ? GameScenes.Gunfight : GameScenes.Daruma);
    }

    void Update()
    {
        Host?.Update();
        if (Host != null)
        {
            beacon.Poll(Host.Mode == OnlineMode.Daruma && !Host.HasVR, Host.Mode);
            Relay?.Update(Host.AcceptsHands);
        }
        foreach (var client in Clients) client.Update();
    }

    /// <summary>通信をすべて終える。</summary>
    public static void Close()
    {
        if (current == null) return;
        current.Shut();
        Destroy(current.gameObject);
        current = null;
    }

    /// <summary>試合をやめて、タイトルに戻る。</summary>
    public static void Leave()
    {
        Close();
        GameScenes.Load(GameScenes.Title);
    }

    void OnDestroy() => Shut();

    void Shut()
    {
        foreach (var client in Clients) client.Dispose();
        Clients.Clear();
        Relay?.Dispose();
        Relay = null;
        Host?.Dispose();
        Host = null;
        beacon?.Dispose();
        beacon = null;
        room = null;
    }
}
