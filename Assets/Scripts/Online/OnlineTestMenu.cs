using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

/// <summary>
/// 通信の動作確認の画面。部屋を作る・入るを試して、往復の時間を見る。
/// 1つの画面で、左でホストを、右で参加する側を同時に動かせる。「試合を始める」で、全員が試合の画面へ移る。
/// </summary>
public class OnlineTestMenu : MonoBehaviour
{
    OnlineSession session;
    OnlineHost host => session.Host;
    List<OnlineClient> clients => session.Clients;
    string address = "127.0.0.1";
    static string code = ""; // 試合から戻ってきても、打ち直さなくてよいように
    bool joining; // 部屋コードの部屋を調べている
    string error = "";
    int delay;
    static readonly int[] Delays = { 0, 100, 200, 300 };

    LanFinder finder;

    void Awake()
    {
        if (PhoneVR.IsDevice) // スマホは、タイトルの見つめて選ぶ画面から入る
        {
            enabled = false;
            GameScenes.Load(GameScenes.Title);
            return;
        }
        session = OnlineSession.Ensure();
        finder = new LanFinder();
    }

    void Update()
    {
        // 再生中にスクリプトを直すと、読み込み直しでfinderが消える(保存されない型なので)。
        // そのままだと毎コマ例外になってログがあふれるので、作り直す
        finder ??= new LanFinder();
        finder.Poll();
    }

    void OnDestroy() => finder?.Dispose();

    void CloseAll()
    {
        OnlineSession.Close();
        session = OnlineSession.Ensure();
    }

    void Try(Action action)
    {
        error = "";
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException) { error = e.Message; }
    }

    void OnGUI()
    {
        // 高さ600の画面として描き、大きさを合わせる
        float scale = Screen.height / 600f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Screen.width / scale / 2f;

        GUILayout.BeginArea(new Rect(20, 20, width - 30, 560));
        DrawHost();
        GUILayout.EndArea();
        GUILayout.BeginArea(new Rect(width + 10, 20, width - 30, 560));
        DrawClients();
        GUILayout.EndArea();
    }

    void DrawHost()
    {
        GUILayout.Label("■ 部屋を作る(ホストPC)");
        if (host == null)
        {
            for (int hands = 0; hands <= Messages.MaxHandsPerPC; hands++)
            {
                int count = hands;
                if (GUILayout.Button($"だるま: このPCの手側は{count}人", GUILayout.Height(40)))
                    Try(() => session.Open(count));
            }
            GUILayout.Space(10);
            if (GUILayout.Button("ガンファイト(1対1。このPCに1人)", GUILayout.Height(40)))
                Try(() => session.Open(1, OnlineMode.Gunfight));
        }
        else
        {
            GUILayout.Label(host.Mode == OnlineMode.Gunfight
                ? host.CanStart ? "ガンファイト: 2人そろいました" : "ガンファイト: 相手を待っています"
                : host.HasVR ? "だるま: VRがつながっています。手側PCも入れます" : "だるま: VRを待っています(手側PCはまだ入れません)");
            GUILayout.Label($"アドレス: {LocalAddresses()}");
            if (host.AcceptsHands) DrawCode(session.Relay);
            DrawPlayers(host.Players);
            GUI.enabled = host.CanStart;
            if (GUILayout.Button("試合を始める", GUILayout.Height(50))) host.StartMatch();
            GUI.enabled = true;
        }
        GUILayout.Space(20);
        if (GUILayout.Button("全部やめる", GUILayout.Height(40))) CloseAll();
        if (error != "") GUILayout.Label(error);
    }

    /// <summary>離れた場所の人に伝える部屋コード。</summary>
    static void DrawCode(RelayEntrance relay)
    {
        GUILayout.BeginHorizontal();
        if (relay.Error != null)
        {
            GUILayout.Label($"部屋コードを取れませんでした(同じWi-Fiなら遊べます)\n{relay.Error}");
            if (GUILayout.Button("やり直す", GUILayout.Width(80), GUILayout.Height(30))) relay.Retry();
        }
        else if (relay.Code == null) GUILayout.Label("部屋コードを取っています…");
        else
        {
            GUILayout.Label($"部屋コード: {relay.Code}", new GUIStyle(GUI.skin.label) { fontSize = 24 });
            if (GUILayout.Button("コピー", GUILayout.Width(80), GUILayout.Height(30))) GUIUtility.systemCopyBuffer = relay.Code;
        }
        GUILayout.EndHorizontal();
    }

    void DrawClients()
    {
        GUILayout.Label("■ 部屋に入る");
        GUILayout.Label("離れた場所から: 部屋コード");
        GUI.enabled = !joining;
        code = GUILayout.TextField(code, GUILayout.Height(30));
        GUILayout.BeginHorizontal();
        for (int hands = 1; hands <= Messages.MaxHandsPerPC; hands++)
            if (GUILayout.Button($"コードで入る(手側{hands}人)", GUILayout.Height(40))) JoinByCode(hands);
        GUILayout.EndHorizontal();
        GUI.enabled = true;
        if (joining) GUILayout.Label("部屋を探しています…");
        GUILayout.Space(15);
        GUILayout.Label("同じWi-Fiから: ホストのアドレス");
        address = GUILayout.TextField(address, GUILayout.Height(30));
        foreach (var room in finder?.Rooms ?? Enumerable.Empty<LanRoom>()) // 読み込み直しの直後は、Updateで作り直すまでない
            if (GUILayout.Button($"見つかった部屋: {room.Name} ({room.Address}){(room.Mode == OnlineMode.Gunfight ? " ガンファイト" : "")}",
                GUILayout.Height(25))) address = room.Address;
        GUILayout.Label("わざと足す往復の遅れ(ミリ秒)");
        delay = GUILayout.Toolbar(delay, Delays.Select(d => d.ToString()).ToArray(), GUILayout.Height(30));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("VR", GUILayout.Height(40))) Join(OnlineRole.VR, 0);
        if (GUILayout.Button("手側1人", GUILayout.Height(40))) Join(OnlineRole.Hand, 1);
        if (GUILayout.Button("手側2人", GUILayout.Height(40))) Join(OnlineRole.Hand, 2);
        GUILayout.EndHorizontal();

        OnlineClient leaving = null;
        foreach (var client in clients)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Describe(client));
            if (GUILayout.Button("抜ける", GUILayout.Width(70))) leaving = client;
            GUILayout.EndHorizontal();
        }
        if (leaving != null) session.Remove(leaving);
        var joined = clients.Find(c => c.State == OnlineClient.ClientState.Joined);
        if (host != null || joined == null) return;
        DrawPlayers(joined.Players);
        GUILayout.Label($"{(joined.Mode == OnlineMode.Gunfight ? "ガンファイト" : "だるま")}の部屋です。ホストが始めるのを待っています");
    }

    void Join(OnlineRole role, int hands) => Try(() =>
        session.Add(new OnlineClient(UnityTransportLink.Join(address, simulatedRoundTripMs: Delays[delay]), role, hands)));

    async void JoinByCode(int hands)
    {
        error = "";
        joining = true;
        var room = session;
        try
        {
            var link = await RelayRoom.Join(code, Delays[delay]);
            if (room == null) link.Dispose(); // 待っている間にやめた
            else room.Add(new OnlineClient(link, OnlineRole.Hand, hands));
        }
        catch (InvalidOperationException e) { error = e.Message; }
        finally { joining = false; }
    }

    static void DrawPlayers(List<OnlinePlayer> players)
    {
        GUILayout.Label($"部屋にいる人: {players.Count}人");
        foreach (var player in players) GUILayout.Label($"　{Name(player.Id)}　往復 {player.RoundTripMs} ミリ秒");
    }

    public static string Name(byte id) => id == Messages.VRPlayerId ? "VR" : $"{id + 1}P";

    public static string Describe(OnlineClient client) => client.State switch
    {
        OnlineClient.ClientState.Connecting => "つないでいます…",
        OnlineClient.ClientState.Joined => $"{string.Join("・", client.Ids.Select(Name))}として参加中　往復 {client.RoundTripMs} ミリ秒",
        _ => client.Rejected switch
        {
            null => "切れました(つながらなかったか、ホストが終了)",
            RejectReason.Version => "ゲームの版が違います",
            RejectReason.NoVR => "まだVRがつながっていません",
            RejectReason.VRTaken => "VRはもういます",
            RejectReason.Full => "満員です",
            RejectReason.Playing => "もう試合が始まっています",
            RejectReason.Mode => "ガンファイトの部屋には、手側1人で入ってください",
            _ => "入れませんでした",
        },
    };

    static string localAddresses;
    public static string LocalAddresses() => localAddresses ??= string.Join(", ", NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(a => a.Address.ToString()));
}
