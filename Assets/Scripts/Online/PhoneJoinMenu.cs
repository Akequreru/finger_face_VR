using System;
using System.Linq;
using UnityEngine;

/// <summary>スマホVRの、部屋に入る画面。指で触って選び、始まる前にゴーグルに入れる。部屋は作れない。</summary>
public class PhoneJoinMenu : MonoBehaviour
{
    const string AddressKey = "PhoneVR.Address"; // 前に入った部屋

    OnlineSession session;
    LanFinder finder;
    string address, error = "";

    void Awake()
    {
        PhoneVR.ShowFlat();
        session = OnlineSession.Ensure();
        finder = new LanFinder();
        address = PlayerPrefs.GetString(AddressKey, "");
    }

    void OnDestroy() => finder.Dispose();

    void Update() => finder.Poll();

    void Join(string to)
    {
        error = "";
        foreach (var old in session.Clients.ToArray()) session.Remove(old);
        try { session.Add(new OnlineClient(UnityTransportLink.Join(to), OnlineRole.VR)); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
        {
            error = e.Message;
            return;
        }
        address = to;
        PlayerPrefs.SetString(AddressKey, to);
        PlayerPrefs.Save();
    }

    void OnGUI()
    {
        // 高さ600の画面として描く。指で押せるように、ボタンも文字も大きくする
        float scale = Screen.height / 600f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var safe = Screen.safeArea; // 画面の切り欠きをよける
        GUI.skin.label.fontSize = GUI.skin.button.fontSize = GUI.skin.textField.fontSize = 30;
        GUILayout.BeginArea(new Rect(safe.x / scale + 30f, 20f, safe.width / scale - 60f, 560f));
        var client = session.Clients.LastOrDefault();
        if (client == null || client.State == OnlineClient.ClientState.Closed) DrawRooms(client);
        else DrawWaiting(client);
        GUILayout.EndArea();
    }

    void DrawRooms(OnlineClient failed)
    {
        GUILayout.Label("PCの部屋に入る(だるま役)");
        if (failed != null) GUILayout.Label(OnlineTestMenu.Describe(failed));
        if (error != "") GUILayout.Label(error);

        var rooms = finder.Rooms.Where(r => r.Mode == OnlineMode.Daruma).ToList();
        if (rooms.Count == 0) GUILayout.Label("同じWi-Fiの部屋を探しています…");
        foreach (var room in rooms.Take(3))
        {
            string note = !room.SameVersion ? "(ゲームの版が違います)" : !room.WantsVR ? "(だるまはもういます)" : "";
            GUI.enabled = note == "";
            if (GUILayout.Button($"{room.Name} に入る{note}", GUILayout.Height(90))) Join(room.Address);
            GUI.enabled = true;
        }

        GUILayout.FlexibleSpace();
        GUILayout.Label("見つからないときは、PCの画面に出ているアドレスを打つ");
        GUILayout.BeginHorizontal();
        address = GUILayout.TextField(address, GUILayout.Height(70));
        if (GUILayout.Button("入る", GUILayout.Width(160), GUILayout.Height(70))) Join(address);
        GUILayout.EndHorizontal();
    }

    void DrawWaiting(OnlineClient client)
    {
        bool joined = client.State == OnlineClient.ClientState.Joined;
        GUILayout.Label(joined ? $"部屋に入りました　往復 {client.RoundTripMs} ミリ秒" : "つないでいます…");
        if (joined)
        {
            GUILayout.Space(30);
            GUILayout.Label("PCが試合を始めると、左右2つの画面に変わります。\nスマホをゴーグルに入れて、まっすぐ前を向いて待ってください。\nその向きが、フィールドに背中を向けた向きになります。");
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("やめる", GUILayout.Height(80))) session.Remove(client);
    }
}
