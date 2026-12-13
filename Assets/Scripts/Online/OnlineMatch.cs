using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// オンラインの試合の画面。この端末の人の状態を送り、ほかの端末の人を表示する。
/// 今は動きと振り向きが見えるところまで。撃たれる・残機・勝敗はまだ通信していない。
/// </summary>
public class OnlineMatch : MonoBehaviour
{
    static readonly Color[] HandColors = // プレイヤーIDの順。1Pと2Pは1台で遊ぶときと同じ色
    {
        new Color(0.2f, 0.45f, 0.9f), new Color(0.2f, 0.75f, 0.35f), new Color(0.95f, 0.45f, 0.7f), new Color(0.9f, 0.9f, 0.85f),
    };
    const float HandInterval = 1f / 20f, VRInterval = 1f / 30f;

    IOnlineRoom room;
    readonly List<(byte id, DisplayCharacter character)> hands = new List<(byte, DisplayCharacter)>(); // この端末の手側
    readonly Dictionary<byte, RemoteHand> remotes = new Dictionary<byte, RemoteHand>();
    DarumaTurnController vr;  // だるま。この端末がVRでなければ、届いた向きに合わせるだけ
    VRAttackController attack;
    readonly StateBuffer<VRState> vrStates = new StateBuffer<VRState>();
    double nextSend;

    public bool IsVR { get; private set; }
    /// <summary>この端末の手側の人数。</summary>
    public int LocalHands => hands.Count;

    /// <summary>playersは手側のキャラ。この端末で使う分だけを、まだ出していないうちに準備する。</summary>
    public void Begin(GameObject[] players, GameObject menuCamera)
    {
        room = OnlineSession.Room;
        IsVR = room.Ids.Contains(Messages.VRPlayerId);
        FindAnyObjectByType<MatchJudge>().enabled = false; // 1台の中だけで勝敗を決めてしまわないように
        vr = FindAnyObjectByType<DarumaTurnController>();
        attack = vr.GetComponent<VRAttackController>();

        foreach (var player in room.Players)
            if (player.Id != Messages.VRPlayerId && !room.Ids.Contains(player.Id))
                remotes.Add(player.Id, RemoteHand.Create(player.Id, players[0], HandColors[player.Id], IsVR));

        if (IsVR)
        {
            menuCamera.SetActive(false);
            vr.GetComponent<PCVRControl>().UseWholeScreen();
            vr.gameObject.AddComponent<AudioListener>();
        }
        else
        {
            vr.gameObject.SetActive(false); // 画面も操作も要らない。だるまの姿(VRFigure)は、この向きに合わせて回る
            for (int i = 0; i < room.Ids.Length; i++)
            {
                players[i].GetComponent<VRTarget>().normalColor = HandColors[room.Ids[i]];
                hands.Add((room.Ids[i], players[i].GetComponent<DisplayCharacter>()));
            }
            if (hands.Count == 0) Watch(menuCamera.GetComponent<Camera>());
        }
        room.HandReceived += OnHand;
        room.VRReceived += OnVR;
    }

    /// <summary>このPCに手側がいないときは、手側の後ろの上から全体を映す。</summary>
    static void Watch(Camera camera)
    {
        var center = FindAnyObjectByType<FieldCenter>().transform.position;
        camera.cullingMask = ~(1 << PCVRControl.VROnlyLayer);
        camera.transform.position = center + new Vector3(0f, 30f, -55f);
        camera.transform.LookAt(center);
    }

    void OnDestroy()
    {
        if (room == null) return;
        room.HandReceived -= OnHand;
        room.VRReceived -= OnVR;
    }

    void OnHand(HandState state)
    {
        if (remotes.TryGetValue(state.Id, out var remote)) remote.Receive(state);
    }

    void OnVR(VRState state) => vrStates.Add(state.Time, state, Time.realtimeSinceStartupAsDouble);

    void Update()
    {
        foreach (byte id in remotes.Keys.Where(id => room.Players.All(p => p.Id != id)).ToArray())
        {
            Destroy(remotes[id].gameObject);
            remotes.Remove(id);
        }
        if (IsVR || vrStates.IsEmpty) return;
        var (from, to, rate) = vrStates.Sample(Time.realtimeSinceStartupAsDouble);
        vr.transform.rotation = Quaternion.Slerp(from.Head, to.Head, rate);
    }

    // キャラが動き終わってから送る
    void LateUpdate()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextSend) return;
        nextSend = now + (IsVR ? VRInterval : HandInterval);
        if (IsVR)
        {
            room.SendVR(new VRState { Time = now, Head = vr.transform.rotation, Turn = vr.State, Ammo = (byte)attack.Ammo });
            return;
        }
        foreach (var (id, character) in hands)
            room.SendHand(new HandState
            {
                Id = id,
                Time = now,
                Position = character.transform.position,
                Yaw = character.transform.eulerAngles.y,
                Gun = character.GunRotation,
                Height = character.Height,
                Alive = character.IsAlive,
                Moving = character.IsMoving,
                Concealed = character.IsConcealed,
            });
    }

    void OnGUI()
    {
        if (ConfigMenu.IsOpen) return;
        GUI.depth = -3;
        // VR役は下に弾の表示が、手側は上にボタンや見出しがあるので、空いている方に出す
        ShotMenu.Label(new Rect(0.15f, IsVR ? 0.94f : 0f, 0.7f, 0.05f), Status(), 0.03f);
    }

    string Status()
    {
        if (!room.IsOpen) return "ホストとの接続が切れました";
        // ホストから見た自分は0なので、自分以外で一番遅い人を出す
        int slowest = room.Players.Count == 0 ? 0 : room.Players.Max(p => p.RoundTripMs);
        string delay = $"往復 {slowest} ミリ秒";
        if (IsVR) return delay;
        if (room.Players.All(p => p.Id != Messages.VRPlayerId)) return "だるまの接続が切れました";
        if (vrStates.IsEmpty) return $"だるまを待っています　　{delay}";
        // 止まるのが間に合うように、振り向きの文字は遅らせずに出す
        string turn = vrStates.Latest.Turn switch
        {
            DarumaTurnController.TurnState.Back => "背中を向けている",
            DarumaTurnController.TurnState.Grace => "振り向いた！",
            _ => "見張り中",
        };
        return $"だるま: {turn}　　{delay}";
    }
}
