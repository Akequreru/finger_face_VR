using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// オンラインの試合の画面。この端末の人の状態と、撃った・当たったなどの出来事を送り、届いたことを表示する。
/// 出撃・残機・HP・勝敗は、ホストの中の審判(OnlineJudge)が決める。ホストの人も、同じように審判に知らせる。
/// </summary>
public class OnlineMatch : MonoBehaviour
{
    static readonly Color[] HandColors = // プレイヤーIDの順。1Pと2Pは1台で遊ぶときと同じ色
    {
        new Color(0.2f, 0.45f, 0.9f), new Color(0.2f, 0.75f, 0.35f), new Color(0.95f, 0.45f, 0.7f), new Color(0.9f, 0.9f, 0.85f),
    };
    const float HandInterval = 1f / 20f, VRInterval = 1f / 30f, ScoreInterval = 1f;

    IOnlineRoom room;
    readonly List<(byte id, DisplayCharacter character)> hands = new List<(byte, DisplayCharacter)>(); // この端末の手側
    readonly Dictionary<byte, RemoteHand> remotes = new Dictionary<byte, RemoteHand>();
    DarumaTurnController vr;  // だるま。この端末がVRでなければ、届いた向きに合わせるだけ
    VRAttackController attack;
    readonly StateBuffer<VRState> vrStates = new StateBuffer<VRState>();
    double nextSend, nextScore;
    OnlineJudge judge; // ホストだけ
    ushort sentHp;
    MatchJudge board;  // 残り時間と結果の表示
    VRHealth health;
    MatchScore shownScore;
    Cover[] covers;    // どの端末でも同じ順番。弾が当たった遮蔽物を番号で伝える
    Cover[] spawns;    // 出撃位置になる遮蔽物。どの端末でも同じ順番で、出撃位置を番号で伝える
    const float PhoneReturnDelay = 3f; // 切れたことを見せてから、スマホVRをタイトルに戻すまで(秒)
    float? closedAt;
    static double Now => Time.realtimeSinceStartupAsDouble;

    public bool IsVR { get; private set; }
    /// <summary>この端末の手側の人数。</summary>
    public int LocalHands => hands.Count;

    /// <summary>playersは手側のキャラ。この端末で使う分だけを、まだ出していないうちに準備する。</summary>
    public void Begin(GameObject[] players, GameObject menuCamera)
    {
        room = OnlineSession.Room;
        IsVR = room.Ids.Contains(Messages.VRPlayerId);
        board = FindAnyObjectByType<MatchJudge>();
        board.BeginOnline(this);
        // 傘の開け閉めなどを、端末ごとのタイマーではなく試合の経過時間で切り替えて、全端末でそろえる
        AlternateObjectVisibility.SharedClock = () => board.Elapsed;
        health = FindAnyObjectByType<VRHealth>();
        health.ReportHit = () => Report(new GameEvent(GameEventType.HitVR, room.Ids[0]));
        covers = AllCovers();
        spawns = SpawnCovers(covers);
        vr = FindAnyObjectByType<DarumaTurnController>();
        attack = vr.GetComponent<VRAttackController>();

        foreach (var player in room.Players)
        {
            byte id = player.Id;
            if (id == Messages.VRPlayerId || room.Ids.Contains(id)) continue;
            var remote = RemoteHand.Create(id, players[0], HandColors[id]);
            if (IsVR) remote.MakeTarget(HandColors[id], () => Report(new GameEvent(GameEventType.VRShot, id)));
            remotes.Add(id, remote);
        }
        if (room is OnlineHost) BeginJudge(players[0]);

        if (IsVR)
        {
            attack.Fired += (origin, direction, chase) => Report(new GameEvent(GameEventType.VRFired, Messages.VRPlayerId, ChaseValue(chase))
            {
                Position = origin,
                Direction = direction,
            });
            attack.CoverStruck += (cover, point, hits) =>
            {
                int index = System.Array.IndexOf(covers, cover);
                if (index < 0) return;
                for (int i = 0; i < hits; i++) // 強化弾は、壊れるまでの分をまとめて送る
                    Report(new GameEvent(GameEventType.CoverHit, Messages.VRPlayerId, (byte)index) { Position = point });
            };
            ShowLivesOn(vr.GetComponent<DarumaHud>(), players[0].GetComponent<DisplayLives>().MaxLives);
            menuCamera.SetActive(false);
            if (PhoneVR.IsDevice) PhoneVR.Begin(vr.gameObject, PhoneTexts);
            else vr.GetComponent<PCVRControl>().UseWholeScreen();
            vr.gameObject.AddComponent<AudioListener>();
        }
        else
        {
            vr.gameObject.SetActive(false); // 画面も操作も要らない。だるまの姿(VRFigure)は、この向きに合わせて回る
            for (int i = 0; i < room.Ids.Length; i++)
                AddHand(room.Ids[i], players[i]);
            ShowOnHandHud(players[0].GetComponent<DisplayLives>().MaxLives);
            // デモの撮影用に、だるまの目に映っているものをDisplay 2に出す(エディタか、-vrviewを付けたとき)
            if (VRMirrorView.Enabled)
            {
                var mirror = VRMirrorView.Create(vr, () => vrStates.IsEmpty ? (VRState?)null : vrStates.Latest,
                    () => remotes.Select(r => (r.Value, HandColors[r.Key])), () => hands.Select(h => h.character));
                ShowLivesOn(mirror.Hud, players[0].GetComponent<DisplayLives>().MaxLives);
            }
            if (hands.Count == 0) Watch(menuCamera.GetComponent<Camera>());
        }
        room.HandReceived += OnHand;
        room.VRReceived += OnVR;
        room.EventReceived += OnEvent;
        room.ScoreReceived += ShowScore;
    }

    /// <summary>
    /// すべての遮蔽物を、どの端末でも同じ順番で返す。閉じた傘など、今は見えない物も入れる。
    /// 同じ名前の遮蔽物があるステージでは、名前だけだと順番が端末ごとに変わりうるので、位置でも並べる。
    /// </summary>
    static Cover[] AllCovers() => FindObjectsByType<Cover>(FindObjectsInactive.Include)
        .OrderBy(c => c.name, System.StringComparer.Ordinal)
        .ThenBy(c => c.transform.position.x).ThenBy(c => c.transform.position.z).ToArray();

    /// <summary>出撃位置になる遮蔽物(StartCoverの印がある物)。印がなければ、見えている遮蔽物すべて。</summary>
    static Cover[] SpawnCovers(Cover[] all)
    {
        var starts = all.Where(c => c.GetComponent<StartCover>() != null).ToArray();
        return starts.Length > 0 ? starts : all.Where(c => c.gameObject.activeInHierarchy).ToArray();
    }

    void AddHand(byte id, GameObject player)
    {
        player.GetComponent<VRTarget>().normalColor = HandColors[id];
        player.GetComponent<DisplaySpawn>().Request = cover =>
            Report(new GameEvent(GameEventType.SpawnRequest, id, (byte)System.Array.IndexOf(spawns, cover)));
        var character = player.GetComponent<DisplayCharacter>();
        character.Shot += bullet => Report(new GameEvent(GameEventType.Shot, id)
        {
            Position = bullet.transform.position,
            Direction = bullet.transform.forward,
        });
        hands.Add((id, character));
    }

    void BeginJudge(GameObject player)
    {
        var spawn = player.GetComponent<DisplaySpawn>();
        var goal = FindAnyObjectByType<Goal>();
        judge = new OnlineJudge(new OnlineJudge.Rules
        {
            Lives = player.GetComponent<DisplayLives>().MaxLives,
            VRHp = health.MaxHp,
            TimeLimit = board.TimeLimit,
            Spots = spawns.Select(spawn.PointBehind).ToArray(),
            TakenRadius = spawn.TakenRadius,
            IsGoal = goal.Contains,
        }, HandIds());
        judge.Decided += e =>
        {
            room.SendEvent(e);
            Apply(e);
        };
    }

    /// <summary>だるまの弾の知らせのValue。0は通常弾、それ以外は強化弾で、追いかける人のID+1。追う人が分からなければ255。</summary>
    byte ChaseValue(VRTarget chase)
    {
        if (chase == null) return 0;
        foreach (var remote in remotes)
            if (remote.Value.Target == chase) return (byte)(remote.Key + 1);
        return byte.MaxValue;
    }

    /// <summary>強化弾の見た目が追いかける所。この端末の人はその人の狙う点、ほかの端末の人は届いた位置。</summary>
    System.Func<Vector3?> HomingTo(int id)
    {
        var mine = hands.Find(h => h.id == id).character;
        if (mine != null) return VRAttackController.Chase(mine.GetComponent<VRTarget>());
        if (remotes.TryGetValue((byte)Mathf.Clamp(id, 0, 255), out var remote)) return remote.HomingPoint;
        return null; // 追う人が分からないときは、まっすぐ飛ばす
    }

    IEnumerable<byte> HandIds() => room.Players.Select(p => p.Id).Where(id => id != Messages.VRPlayerId);

    /// <summary>この端末で起きたことを、審判に知らせる。</summary>
    void Report(GameEvent e)
    {
        if (judge != null) judge.Handle(e, Now);
        else room.SendEvent(e);
    }

    /// <summary>ホストには報告が、ほかの端末には決まったことが届く。</summary>
    void OnEvent(GameEvent e)
    {
        if (judge != null) judge.Handle(e, Now);
        else Apply(e);
    }

    /// <summary>だるまのHUD(または、だるまの目の映像のHUD)の左下に、手側の人を1人1行で出す。残機はKilledが届くたびに入れる。</summary>
    void ShowLivesOn(DarumaHud hud, int maxLives)
    {
        if (hud == null) return;
        hud.maxLives = maxLives;
        hudRows = HandIds().OrderBy(id => id).ToList();
        for (int i = 0; i < hudRows.Count; i++)
            hud.SetPlayer(i, $"P{hudRows[i] + 1}", HandColors[hudRows[i]]);
        huds.Add(hud);
    }
    readonly List<DarumaHud> huds = new List<DarumaHud>();
    List<byte> hudRows;

    /// <summary>手側の画面のHUD(HandHud)に、届いただるまの状態と、全員の残機を出す。</summary>
    void ShowOnHandHud(int maxLives)
    {
        HandHud.DarumaSource = () =>
        {
            if (vrStates.IsEmpty) return null;
            var s = vrStates.Latest; // 振り向きの文字と同じく、遅らせずに出す
            return new HandHud.Daruma
            {
                Facing = s.Turn != DarumaTurnController.TurnState.Back,
                Tired = s.Tired,
                Watch = VRState.FromByte(s.Watch),
                Ammo = s.Ammo,
                MaxAmmo = attack.UsesAmmo ? attack.maxAmmo : 0,
                Hp = health.Hp,
                MaxHp = health.MaxHp,
            };
        };
        HandHud.MembersSource = () => HandIds().OrderBy(id => id).Select(id => new HandHud.Member
        {
            Character = hands.Find(h => h.id == id).character,
            Label = $"P{id + 1}",
            Color = HandColors[id],
            Lives = handLives.TryGetValue(id, out int lives) ? lives : maxLives,
            MaxLives = maxLives,
        });
    }
    readonly Dictionary<byte, int> handLives = new Dictionary<byte, int>(); // Killedで届いた残機
    byte? lastOut;

    /// <summary>審判が決めたことを、この端末に反映する。</summary>
    void Apply(GameEvent e)
    {
        if (e.Type == GameEventType.Killed)
        {
            handLives[e.Id] = e.Value;
            if (e.Value == 0) lastOut = e.Id; // 全員脱落の演出で、最後に脱落した人を映す
            foreach (var hud in huds) hud.SetLives(hudRows.IndexOf(e.Id), e.Value);
        }
        var mine = hands.Find(h => h.id == e.Id).character; // この端末の人でなければnull
        switch (e.Type)
        {
            case GameEventType.Spawned when mine != null && e.Value < spawns.Length:
                mine.GetComponent<DisplaySpawn>().SpawnAt(spawns[e.Value]);
                break;
            case GameEventType.Shot when mine == null && remotes.TryGetValue(e.Id, out var remote):
                remote.Shoot(e.Position, e.Direction, hands.Select(h => h.character).ToArray());
                break;
            case GameEventType.VRFired when !IsVR:
                bool power = e.Value != 0;
                attack.ShowBullet(e.Position, e.Direction, power, power ? HomingTo(e.Value - 1) : null);
                break;
            case GameEventType.CoverHit when !IsVR && e.Value < covers.Length: // だるまの端末では、もう傷を付けてある
                covers[e.Value].TakeHit(e.Position); // 壊れたら、この端末の人で裏に隠れていた人がよろける
                break;
            case GameEventType.Killed when mine != null:
                mine.GetComponent<DisplayLives>().SetLives(e.Value);
                break;
            case GameEventType.Over:
                Finish((OverReason)e.Value, e.Id);
                break;
        }
    }

    void Finish(OverReason reason, byte id)
    {
        (room as OnlineHost)?.EndMatch();
        var (winner, text) = reason switch
        {
            OverReason.VRDown => (MatchJudge.HandSide, "VRを倒した！"),
            OverReason.Goal => (MatchJudge.HandSide, HandIds().Count() > 1 ? $"{id + 1}Pがゴール！" : "ゴール！"),
            OverReason.Eliminated => (MatchJudge.VRSide, "全員脱落"),
            OverReason.TimeUp => (MatchJudge.VRSide, "時間切れ"),
            _ => ("試合終了", "だるまの接続が切れました"),
        };
        if (reason == OverReason.VRDown) health.SetHp(0);
        var shot = reason switch
        {
            OverReason.VRDown => MatchJudge.DarumaShot(),
            OverReason.Goal => ShotOf(FinishShot.Kind.Goal, id),
            OverReason.Eliminated when lastOut != null => ShotOf(FinishShot.Kind.Eliminated, lastOut.Value),
            _ => default,
        };
        board.Finish(winner, text, shot);
    }

    /// <summary>その人を映す。この端末の人ならそのキャラ、ほかの端末の人なら届いた姿。</summary>
    FinishShot ShotOf(FinishShot.Kind kind, byte id)
    {
        var mine = hands.Find(h => h.id == id).character;
        if (mine != null) return new FinishShot(kind, mine.transform);
        return remotes.TryGetValue(id, out var remote) ? new FinishShot(kind, remote.transform, remote.Renderers) : default;
    }

    void ShowScore(MatchScore score)
    {
        shownScore = score;
        board.SetTime(score.Remaining, score.Started);
        health.SetHp(score.VRHp);
    }

    /// <summary>結果の画面のボタン。次の試合を始められるのはホストだけ。</summary>
    public void DrawResultButtons(ShotMenu menu, Rect left, Rect right)
    {
        if (room is OnlineHost host && host.HasVR) menu.Button(left, "もう一度", host.StartMatch);
        else ShotMenu.Label(left, !room.IsOpen ? "ホストとの接続が切れました"
            : room is OnlineHost ? "VRを待っています" : "ホストが次を始めるのを\n待っています", 0.03f);
        menu.Button(right, "部屋を出る", OnlineSession.Leave);
    }

    /// <summary>このPCに手側がいないときは、手側の後ろの上から全体を映す。</summary>
    static void Watch(Camera camera)
    {
        var center = FindAnyObjectByType<FieldCenter>().transform.position;
        camera.cullingMask = ~(1 << PCVRControl.VROnlyLayer);

        // 手の側のいる向きと、中心から一番遠い遮蔽物までの距離から、だるまから出撃位置までがちょうど入る位置を決める。
        // 出撃位置の印(StartCover)があれば、その方向。なければ-Z(扇形のフィールド)
        var toHand = Vector3.back;
        var starts = FindObjectsByType<StartCover>(FindObjectsInactive.Include);
        if (starts.Length > 0)
        {
            var mean = Vector3.zero;
            foreach (var start in starts) mean += start.transform.position;
            var flat = Vector3.ProjectOnPlane(mean / starts.Length - center, Vector3.up);
            if (flat.sqrMagnitude > 1f) toHand = flat.normalized;
        }
        float reach = 1f;
        foreach (var cover in FindObjectsByType<Cover>(FindObjectsInactive.Include))
            reach = Mathf.Max(reach, Vector3.ProjectOnPlane(cover.transform.position - center, Vector3.up).magnitude);
        reach = Mathf.Max(reach, 10f);
        // 扇形(奥行き45m)で、これまでの 高さ30m・後ろ58m・見る先28m と同じ比率になる
        camera.transform.position = center + toHand * (reach * 1.29f) + Vector3.up * (reach * 0.67f);
        camera.transform.LookAt(center + toHand * (reach * 0.62f));
    }

    void OnDestroy()
    {
        AlternateObjectVisibility.SharedClock = null;
        HandHud.DarumaSource = null;
        HandHud.MembersSource = null;
        if (room == null) return;
        room.HandReceived -= OnHand;
        room.VRReceived -= OnVR;
        room.EventReceived -= OnEvent;
        room.ScoreReceived -= ShowScore;
    }

    void OnHand(HandState state)
    {
        if (remotes.TryGetValue(state.Id, out var remote)) remote.Receive(state);
        judge?.Observe(state, Now);
    }

    void OnVR(VRState state) => vrStates.Add(state.Time, state, Time.realtimeSinceStartupAsDouble);

    void Update()
    {
        if (IsVR && PhoneVR.IsDevice && !room.IsOpen)
        {
            // スマホVRは画面に触らずに遊ぶので、切れたら少し知らせてから、自分でタイトルに戻る
            closedAt ??= Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - closedAt < PhoneReturnDelay) return;
            enabled = false; // 読み込みが終わるまでの間に、何度も戻らないように
            OnlineSession.Leave();
            return;
        }
        foreach (byte id in remotes.Keys.Where(id => room.Players.All(p => p.Id != id)).ToArray())
        {
            Destroy(remotes[id].gameObject);
            remotes.Remove(id);
        }
        if (judge != null) Judge();
        else if (!MatchJudge.IsOver && shownScore.Started) // 次が届くまでの間も、表示の残り時間を減らす
        {
            shownScore.Remaining = Mathf.Max(0f, shownScore.Remaining - Time.deltaTime);
            board.SetTime(shownScore.Remaining, true);
        }
        if (IsVR)
            foreach (var (id, remote) in remotes) remote.SetDelay((RoundTrip(id) + RoundTrip(Messages.VRPlayerId)) / 1000f);
        if (IsVR || vrStates.IsEmpty) return;
        var (from, to, rate) = vrStates.Sample(Time.realtimeSinceStartupAsDouble);
        vr.transform.rotation = Quaternion.Slerp(from.Head, to.Head, rate);
        vr.Mirror(vrStates.Latest.Turn, vrStates.Latest.Tired); // 「だるまに見られている」の表示と、だるまの顔に使う。振り向きの文字と同じく遅らせない
        // バレたかは遅らせずに出す
        foreach (var (id, character) in hands)
            character.GetComponent<VRTarget>().SetRevealed(character.IsAlive && vrStates.Latest.IsRevealed(id));
    }

    /// <summary>その人とホストの間の往復の時間(ミリ秒)。</summary>
    int RoundTrip(byte id) => room.Players.Find(p => p.Id == id).RoundTripMs;

    void Judge()
    {
        if (room is OnlineHost host && !judge.IsOver)
        {
            judge.KeepOnly(HandIds());
            if (!host.HasVR) judge.VRLeft();
            judge.Tick(Time.deltaTime);
            ShowScore(judge.Score);
            if (Now < nextScore && judge.Score.VRHp == sentHp) return;
            nextScore = Now + ScoreInterval;
            sentHp = judge.Score.VRHp;
            host.SendScore(judge.Score);
        }
    }

    // キャラが動き終わってから送る
    void LateUpdate()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextSend) return;
        nextSend = now + (IsVR ? VRInterval : HandInterval);
        if (IsVR)
        {
            byte revealed = 0;
            foreach (var (id, remote) in remotes)
                if (remote.IsRevealed) revealed |= (byte)(1 << id);
            room.SendVR(new VRState
            {
                Time = now, Head = vr.transform.rotation, Turn = vr.State, Ammo = (byte)attack.Ammo, Revealed = revealed, Tired = vr.IsTired,
                Watch = VRState.ToByte(vr.watchAllowance > 0f ? vr.WatchTimeLeft01 : 1f),
                Reload = VRState.ToByte(vr.State == DarumaTurnController.TurnState.Back && !attack.IsAmmoFull ? vr.ChargeProgress : 0f),
                Aim = VRState.ToByte(attack.ChargeProgress),
                Power = VRState.ToByte(attack.PowerProgress),
            });
            return;
        }
        foreach (var (id, character) in hands)
        {
            var state = new HandState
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
                Hiding = character.IsHidingFromVR, // 閉じた傘の裏では、グーを出していても見つかる
                Exposed = character.IsExposed,
            };
            room.SendHand(state);
            judge?.Observe(state, now);
        }
    }

    /// <summary>スマホVRでは画面に直接描けないので、視界の中に出す文字を渡す。</summary>
    (string info, string notice) PhoneTexts() => (board.Summary, board.ResultText + (room.IsOpen ? "" : "\nホストとの接続が切れました\nメニューに戻ります"));

    void OnGUI()
    {
        if (ConfigMenu.IsOpen || (IsVR && PhoneVR.IsDevice)) return;
        GUI.depth = -3;
        if (MatchJudge.IsOver) return;
        // VR役は下に弾の表示が、手側は上にボタンや見出しがあるので、空いている方に出す
        ShotMenu.Label(new Rect(0.15f, IsVR ? 0.89f : 0f, 0.7f, 0.05f), Status(), 0.03f);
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
        if (HandHud.ShownCount > 0) return delay; // だるまの向き・目・弾は、HUDのアイコンと弾で分かる
        var vrState = vrStates.Latest;
        // 止まるのが間に合うように、振り向きの文字は遅らせずに出す
        string turn = vrState.Turn == DarumaTurnController.TurnState.Back ? "背中を向けている"
            : vrState.Tired ? "目が疲れた"
            : vrState.Turn == DarumaTurnController.TurnState.Grace ? "振り向いた！" : "見張り中";
        int ammo = Mathf.Min(vrState.Ammo, attack.maxAmmo);
        string ammoText = attack.UsesAmmo ? $"　弾 {new string('●', ammo)}{new string('○', attack.maxAmmo - ammo)}" : "";
        return $"だるま: {turn}{ammoText}　　{delay}";
    }
}
