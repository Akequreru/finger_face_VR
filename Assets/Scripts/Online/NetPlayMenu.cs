using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// タイトルの、ネット対戦の画面(部屋を立てる・部屋に入る)。TitleMenuが描く。
/// 部屋を立てる: (ダルマなら手側の人数を選ぶ) → 人がそろうのを待って試合を始める。
/// 部屋に入る: (ダルマなら手側の人数を選ぶ) → 見つかった部屋か部屋コードで入る → ホストが始めるのを待つ。
/// ローカル対戦のダルマも、スマホVRをつなぐために、ここで部屋を立てる(ほかのPCは入れない)。
/// </summary>
public class NetPlayMenu : IDisposable
{
    enum Step { Hands, Room, Rooms, Waiting }

    readonly ShotMenu menu;
    readonly LanFinder finder = new LanFinder();
    OnlineSession session;
    Step step;
    bool hosting;
    bool local; // ローカル対戦のダルマ。このPCとスマホVRだけ
    OnlineMode mode;
    int hands;
    static string code = ""; // 試合から戻ってきても、打ち直さなくてよいように
    bool joining; // 部屋コードの部屋を調べている
    string error = "";
    bool back; // 部屋を立てるか入るかの画面に戻る

    public NetPlayMenu(ShotMenu menu) => this.menu = menu;

    public void Dispose() => finder.Dispose();

    public void BeginHost(OnlineMode mode) => Begin(mode, true, false);
    public void BeginJoin(OnlineMode mode) => Begin(mode, false, false);
    /// <summary>ローカル対戦のダルマ。手側の人数を選び、スマホVRがつながるのを待って始める。</summary>
    public void BeginLocal() => Begin(OnlineMode.Daruma, true, true);

    void Begin(OnlineMode mode, bool hosting, bool local)
    {
        (this.mode, this.hosting, this.local, error, back) = (mode, hosting, local, "", false);
        OnlineSession.Close();
        session = OnlineSession.Ensure();
        if (mode == OnlineMode.Daruma) step = Step.Hands;
        else Choose(1); // ガンファイトは1台に1人
    }

    void Choose(int count)
    {
        hands = count;
        if (!hosting)
        {
            step = Step.Rooms;
            return;
        }
        try
        {
            session.Open(count, mode, local);
            step = Step.Room;
        }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
        {
            error = e.Message; // ポートが使われているときなど
        }
    }

    void Back()
    {
        OnlineSession.Close();
        back = true;
    }

    public void Update()
    {
        finder.Poll();
        if (step != Step.Waiting || session == null) return;
        var client = session.Clients.LastOrDefault();
        if (client != null && client.State != OnlineClient.ClientState.Closed) return;
        error = client == null ? "" : OnlineTestMenu.Describe(client);
        if (client != null) session.Remove(client);
        step = Step.Rooms;
    }

    /// <summary>OnGUIで呼ぶ。前の画面に戻るときはfalse。</summary>
    public bool Draw()
    {
        if (back) return false;
        string title = local ? "ローカル対戦(ダルマ)" : $"{(hosting ? "部屋を立てる" : "部屋に入る")}({TitleMenu.ModeName(mode)})";
        ShotMenu.Label(new Rect(0f, 0.86f, 1f, 0.12f), title, 0.06f);
        switch (step)
        {
            case Step.Hands: DrawHands(); break;
            case Step.Room: DrawRoom(); break;
            case Step.Rooms: DrawRooms(); break;
            case Step.Waiting: DrawWaiting(); break;
        }
        if (error != "") ShotMenu.Label(new Rect(0f, 0.25f, 1f, 0.06f), error, 0.03f);
        return !back;
    }

    void DrawHands()
    {
        ShotMenu.Label(new Rect(0f, 0.7f, 1f, 0.1f), "このPCで遊ぶ手側の人数", 0.05f);
        int from = hosting && !local ? 0 : 1; // ネット対戦で部屋を立てるPCは、VRをつなぐだけ(0人)でもよい
        float width = 0.24f, gap = 0.04f;
        float left = 0.5f - ((Messages.MaxHandsPerPC - from + 1) * (width + gap) - gap) / 2f;
        for (int count = from; count <= Messages.MaxHandsPerPC; count++)
        {
            int chosen = count;
            string label = count == 0 ? "0人\n(VRだけ)" : $"{count}人";
            menu.Button(new Rect(left + (count - from) * (width + gap), 0.38f, width, 0.24f), label, () => Choose(chosen), 0.05f);
        }
        menu.Button(new Rect(0.375f, 0.1f, 0.25f, 0.11f), "戻る", Back);
    }

    void DrawRoom()
    {
        var host = session.Host;
        if (host == null) { Back(); return; }
        string status = host.Mode == OnlineMode.Gunfight
            ? host.CanStart ? "2人そろいました" : "相手を待っています"
            : host.HasVR ? local ? "スマホVRがつながりました" : "VRがつながりました。手側のPCも入れます"
            : "VRを待っています(同じWi-Fiのスマホで「ゲームに参加」を選ぶ)";
        var lines = new List<string> { status, $"同じWi-Fiのアドレス: {OnlineTestMenu.LocalAddresses()}" };
        lines.Add($"部屋にいる人: {string.Join("・", host.Players.Select(p => $"{OnlineTestMenu.Name(p.Id)}({p.RoundTripMs}ms)"))}");
        ShotMenu.Label(new Rect(0.05f, 0.62f, 0.9f, 0.22f), string.Join("\n", lines), 0.033f);

        var relay = session.Relay;
        if (host.AcceptsHands && relay != null)
        {
            if (relay.Error != null)
            {
                ShotMenu.Label(new Rect(0.05f, 0.47f, 0.6f, 0.12f), $"部屋コードを取れませんでした(同じWi-Fiなら遊べます)\n{relay.Error}", 0.025f);
                menu.Button(new Rect(0.68f, 0.49f, 0.2f, 0.08f), "やり直す", relay.Retry, 0.035f);
            }
            else if (relay.Code == null) ShotMenu.Label(new Rect(0f, 0.47f, 1f, 0.12f), "部屋コードを取っています…", 0.04f);
            else
            {
                ShotMenu.Label(new Rect(0.05f, 0.47f, 0.6f, 0.12f), $"部屋コード: {relay.Code}", 0.06f);
                string copied = relay.Code;
                menu.Button(new Rect(0.68f, 0.49f, 0.2f, 0.08f), "コピー", () => GUIUtility.systemCopyBuffer = copied, 0.035f);
            }
        }

        if (host.CanStart) menu.Button(new Rect(0.15f, 0.1f, 0.32f, 0.13f), "試合を始める", host.StartMatch, 0.045f);
        else ShotMenu.Label(new Rect(0.15f, 0.1f, 0.32f, 0.13f), "そろうと始められます", 0.035f);
        menu.Button(new Rect(0.53f, 0.1f, 0.32f, 0.13f), local ? "やめる" : "部屋を閉じる", Back, 0.045f);
    }

    void DrawRooms()
    {
        ShotMenu.Label(new Rect(0f, 0.76f, 1f, 0.08f), mode == OnlineMode.Daruma ? $"同じWi-Fiの部屋(手側{hands}人で入る)" : "同じWi-Fiの部屋", 0.04f);
        var rooms = finder.Rooms.Where(r => r.Mode == mode).Take(3).ToList();
        if (rooms.Count == 0) ShotMenu.Label(new Rect(0f, 0.62f, 1f, 0.1f), "探しています…", 0.04f);
        for (int i = 0; i < rooms.Count; i++)
        {
            var room = rooms[i];
            var area = new Rect(0.2f, 0.66f - i * 0.1f, 0.6f, 0.085f);
            string note = !room.SameVersion ? "ゲームの版が違います" : room.WantsVR ? "まだVRがいません" : null;
            if (note == null) menu.Button(area, $"{room.Name} に入る", () => JoinLan(room.Address), 0.035f);
            else ShotMenu.Label(area, $"{room.Name}({note})", 0.03f);
        }

        ShotMenu.Label(new Rect(0f, 0.33f, 1f, 0.07f), "離れた場所から: 部屋コードを打って入る", 0.035f);
        GUI.enabled = !joining;
        var field = new GUIStyle(GUI.skin.textField) { fontSize = Mathf.RoundToInt(Screen.height * 0.04f), alignment = TextAnchor.MiddleCenter };
        code = GUI.TextField(OnScreen(new Rect(0.25f, 0.22f, 0.32f, 0.09f)), code, 12, field);
        GUI.enabled = true;
        if (joining) ShotMenu.Label(new Rect(0.6f, 0.22f, 0.2f, 0.09f), "探しています…", 0.03f);
        else menu.Button(new Rect(0.6f, 0.22f, 0.15f, 0.09f), "入る", JoinByCode, 0.04f);
        menu.Button(new Rect(0.375f, 0.06f, 0.25f, 0.1f), "戻る", Back);
    }

    void DrawWaiting()
    {
        var client = session.Clients.LastOrDefault();
        if (client == null) return;
        var lines = new List<string> { OnlineTestMenu.Describe(client) };
        if (client.State == OnlineClient.ClientState.Joined)
        {
            lines.Add($"部屋にいる人: {string.Join("・", client.Players.Select(p => OnlineTestMenu.Name(p.Id)))}");
            lines.Add("ホストが試合を始めるのを待っています");
        }
        ShotMenu.Label(new Rect(0.05f, 0.4f, 0.9f, 0.4f), string.Join("\n", lines), 0.04f);
        menu.Button(new Rect(0.375f, 0.1f, 0.25f, 0.12f), "やめる", () =>
        {
            session.Remove(client);
            error = "";
            step = Step.Rooms;
        });
    }

    void JoinLan(string address)
    {
        error = "";
        try { Add(new OnlineClient(UnityTransportLink.Join(address), OnlineRole.Hand, hands)); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException) { error = e.Message; }
    }

    async void JoinByCode()
    {
        error = "";
        joining = true;
        var room = session;
        try
        {
            var link = await RelayRoom.Join(code.Trim(), 0);
            if (room != session || step != Step.Rooms) link.Dispose(); // 待っている間にやめた
            else Add(new OnlineClient(link, OnlineRole.Hand, hands));
        }
        catch (InvalidOperationException e) { error = e.Message; }
        finally { joining = false; }
    }

    void Add(OnlineClient client)
    {
        session.Add(client);
        step = Step.Waiting;
    }

    static Rect OnScreen(Rect r) => new Rect(r.x * Screen.width, (1f - r.yMax) * Screen.height,
        r.width * Screen.width, r.height * Screen.height);
}
