using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// スマホVR(Cardboard)のタイトル。ゴーグルに入れたまま、ボタンを見つめて選ぶ(画面にもキーボードにも触らない)。
/// 「ゲームに参加」→ 同じWi-Fiで見つかったダルマの部屋を選ぶ → PCが試合を始めるのを待つ。
/// 「視界テスト」は、手側なしでダルマのステージに入り、だるまの視界の表示を確かめる(PhoneHudTest)。
/// PCで起動するときに -phonevr を付けると、右ドラッグで見回して確かめられる。
/// </summary>
public class PhoneTitleMenu : MonoBehaviour
{
    const float Distance = 3f; // ボタンまでの距離(m)
    const float StartDelay = 0.5f; // 頭の向きが安定するまで待つ

    enum Page { Top, Rooms, Waiting, Config }

    class GazeButton
    {
        public Transform Root;
        public Vector2 Size;
        public SpriteRenderer Fill;
        public Action Action;
    }

    float gazeSeconds;
    Camera head;
    Transform menu; // ボタンを並べる入れ物。画面を変えるたびに、そのとき向いている方に置く
    Sprite white;
    readonly List<GazeButton> buttons = new List<GazeButton>();
    GazeButton gazed;
    float gazeTime;
    TextMesh status;
    Func<string> statusText;
    Page page;
    string roomsShown; // 部屋の一覧が変わったら作り直す
    string error = "";
    OnlineSession session;
    LanFinder finder;
    Vector2 look; // PCで確かめるときの向き

    /// <summary>gazeSecondsは、何秒見つめたら決定するか。</summary>
    public static void Begin(float gazeSeconds)
    {
        var menu = new GameObject("PhoneTitleMenu").AddComponent<PhoneTitleMenu>();
        menu.gazeSeconds = Mathf.Max(0.1f, gazeSeconds);
    }

    /// <summary>ボタンを見つめている方向。動作確認でカメラを動かさずに選ぶため。</summary>
    public static Vector3? TestGaze { get; set; }

    IEnumerator Start()
    {
        session = OnlineSession.Ensure();
        finder = new LanFinder();
        white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);

        head = Camera.main;
        head.cullingMask = ~0;
        head.nearClipPlane = 0.05f;
        head.stereoTargetEye = StereoTargetEyeMask.Both;
        head.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (Application.isMobilePlatform) PhoneVR.TrackHead(head.gameObject);

        // 視線の先の点
        var dot = MakeSprite(head.transform, new Vector3(0f, 0f, Distance * 0.9f), new Vector2(0.04f, 0.04f), Color.white, 5);
        dot.name = "Reticle";

        menu = new GameObject("PhoneTitleItems").transform;
        yield return PhoneVR.StartXR();
        yield return new WaitForSecondsRealtime(StartDelay);
        Show(Page.Top);
    }

    void OnDestroy() => finder?.Dispose();

    void Show(Page next)
    {
        page = next;
        foreach (Transform child in menu) Destroy(child.gameObject);
        buttons.Clear();
        gazed = null;
        status = null;
        statusText = null;
        roomsShown = null;
        var forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up);
        menu.SetPositionAndRotation(head.transform.position,
            forward.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.LookRotation(forward));

        switch (page)
        {
            case Page.Top:
                Text("finger face VR", 1.15f, 0.32f);
                Text("ダルマ(スマホVR)", 0.8f, 0.16f);
                Button("ゲームに参加", 0.3f, () => Show(Page.Rooms));
                Button("視界テスト", -0.2f, StartHudTest, -0.55f, 1f);
                Button("設定", -0.2f, () => Show(Page.Config), 0.55f, 1f);
                Text($"ボタンを{gazeSeconds:0.#}秒見つめると決まります", -0.85f, 0.12f);
                break;
            case Page.Rooms:
                Text("部屋を選ぶ", 1.15f, 0.26f);
                BuildRooms();
                break;
            case Page.Waiting:
                Text("部屋に入りました", 1.15f, 0.26f);
                Status(0.35f, 0.14f, () =>
                {
                    var client = session.Clients.LastOrDefault();
                    return client == null ? "" : $"{OnlineTestMenu.Describe(client)}\n\nPCが試合を始めるのを待っています。\nまっすぐ前を向いて待ってください。\nその向きが、フィールドに背中を向けた向きになります。";
                });
                Button("やめる", -0.75f, LeaveRoom);
                break;
            case Page.Config:
                Text("設定", 1.15f, 0.26f);
                Status(0.45f, 0.18f, () => $"{Config.Volume.Label}: {Config.Volume.Percent}%");
                Button("−", 0f, () => Config.Volume.Change(-1), -0.55f, 0.7f);
                Button("＋", 0f, () => Config.Volume.Change(1), 0.55f, 0.7f);
                Button("戻る", -0.6f, () => Show(Page.Top));
                break;
        }
    }

    static void StartHudTest()
    {
        PhoneHudTest.Requested = true;
        GameScenes.Load(GameScenes.Daruma);
    }

    /// <summary>見つかった部屋のボタン。入れない部屋は文字だけ出す。</summary>
    void BuildRooms()
    {
        var rooms = finder.Rooms.Where(r => r.Mode == OnlineMode.Daruma).Take(3).ToList();
        roomsShown = string.Join("|", rooms.Select(r => $"{r.Address}{r.Name}{r.SameVersion}{r.WantsVR}"));
        float y = 0.6f;
        if (rooms.Count == 0)
            Text("同じWi-Fiの部屋を探しています…\nPCで「ネット対戦 → ダルマ → 部屋を立てる」を\n選んでください", 0.35f, 0.13f);
        foreach (var room in rooms)
        {
            string note = !room.SameVersion ? "ゲームの版が違います" : !room.WantsVR ? "だるまはもういます" : null;
            string address = room.Address;
            if (note == null) Button($"{room.Name} に入る", y, () => Join(address), 0f, 2.8f);
            else Text($"{room.Name}({note})", y, 0.13f);
            y -= 0.5f;
        }
        if (error != "") Text(error, -0.45f, 0.11f);
        Button("戻る", -0.85f, () => Show(Page.Top));
    }

    void Join(string address)
    {
        error = "";
        foreach (var old in session.Clients.ToArray()) session.Remove(old);
        try { session.Add(new OnlineClient(UnityTransportLink.Join(address), OnlineRole.VR)); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
        {
            error = e.Message;
            Show(Page.Rooms);
            return;
        }
        Show(Page.Waiting);
    }

    void LeaveRoom()
    {
        foreach (var client in session.Clients.ToArray()) session.Remove(client);
        Show(Page.Rooms);
    }

    void Update()
    {
        if (finder == null) return;
        finder.Poll();
        if (PhoneVR.UpdateCardboard()) Back();
        if (menu == null) return;

        if (!Application.isMobilePlatform) LookWithMouse();
        if (status != null) status.text = statusText();

        if (page == Page.Rooms && roomsShown != null)
        {
            var rooms = finder.Rooms.Where(r => r.Mode == OnlineMode.Daruma).Take(3);
            if (string.Join("|", rooms.Select(r => $"{r.Address}{r.Name}{r.SameVersion}{r.WantsVR}")) != roomsShown) Show(Page.Rooms);
        }
        if (page == Page.Waiting)
        {
            var client = session.Clients.LastOrDefault();
            if (client == null || client.State == OnlineClient.ClientState.Closed)
            {
                error = client == null ? "" : OnlineTestMenu.Describe(client);
                if (client != null) session.Remove(client);
                Show(Page.Rooms);
                return;
            }
        }
        Gaze();
    }

    /// <summary>見つめているボタンのゲージを伸ばし、満ちたら押す。</summary>
    void Gaze()
    {
        var ray = new Ray(head.transform.position, TestGaze ?? head.transform.forward);
        GazeButton hit = null;
        foreach (var button in buttons)
        {
            var plane = new Plane(button.Root.forward, button.Root.position);
            if (!plane.Raycast(ray, out float distance)) continue;
            var local = button.Root.InverseTransformPoint(ray.GetPoint(distance));
            if (Mathf.Abs(local.x) <= button.Size.x / 2f && Mathf.Abs(local.y) <= button.Size.y / 2f) hit = button;
        }
        if (hit != gazed)
        {
            if (gazed != null) SetFill(gazed, 0f);
            gazed = hit;
            gazeTime = 0f;
        }
        if (gazed == null) return;
        gazeTime += Time.unscaledDeltaTime;
        SetFill(gazed, gazeTime / gazeSeconds);
        if (gazeTime < gazeSeconds) return;
        var chosen = gazed;
        SetFill(chosen, 0f);
        gazeTime = 0f; // 見つめ続ければ、もう一度押される(音量など)
        chosen.Action();
    }

    /// <summary>左上の×かAndroidの「戻る」。</summary>
    void Back()
    {
        switch (page)
        {
            case Page.Top:
                Application.Quit();
                break;
            case Page.Waiting:
                LeaveRoom();
                break;
            default:
                Show(Page.Top);
                break;
        }
    }

    void LookWithMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null || !mouse.rightButton.isPressed) return;
        look += mouse.delta.ReadValue() * 0.15f;
        look.y = Mathf.Clamp(look.y, -80f, 80f);
        head.transform.rotation = Quaternion.Euler(-look.y, look.x, 0f);
    }

    // ---- 部品 ----

    void Button(string label, float y, Action action, float x = 0f, float width = 1.8f)
    {
        var root = new GameObject($"Button {label}").transform;
        root.SetParent(menu, false);
        root.localPosition = new Vector3(x, y, Distance);
        var size = new Vector2(width, 0.4f);
        MakeSprite(root, Vector3.zero, size, new Color(0.2f, 0.25f, 0.35f), 0);
        var fill = MakeSprite(root, new Vector3(0f, 0f, -0.002f), size, new Color(0.3f, 0.6f, 1f), 1);
        var text = PhoneVR.MakeText(root, 0f, 0.17f);
        text.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        text.GetComponent<MeshRenderer>().sortingOrder = 2;
        text.text = label;
        var button = new GazeButton { Root = root, Size = size, Fill = fill, Action = action };
        SetFill(button, 0f);
        buttons.Add(button);
    }

    static void SetFill(GazeButton button, float rate)
    {
        rate = Mathf.Clamp01(rate);
        var fill = button.Fill.transform;
        fill.localScale = new Vector3(button.Size.x * rate, button.Size.y, 1f);
        fill.localPosition = new Vector3((rate - 1f) * button.Size.x / 2f, 0f, fill.localPosition.z);
        button.Fill.enabled = rate > 0f;
    }

    TextMesh Text(string content, float y, float size)
    {
        var text = PhoneVR.MakeText(menu, y, size);
        text.transform.localPosition = new Vector3(0f, y, Distance);
        text.GetComponent<MeshRenderer>().sortingOrder = 2;
        text.text = content;
        return text;
    }

    void Status(float y, float size, Func<string> content)
    {
        statusText = content;
        status = Text(content(), y, size);
    }

    SpriteRenderer MakeSprite(Transform parent, Vector3 position, Vector2 size, Color color, int order)
    {
        var sprite = new GameObject("Sprite").AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(parent, false);
        sprite.transform.localPosition = position;
        sprite.transform.localScale = new Vector3(size.x, size.y, 1f);
        sprite.sprite = white;
        sprite.color = color;
        sprite.sortingOrder = order;
        return sprite;
    }
}
