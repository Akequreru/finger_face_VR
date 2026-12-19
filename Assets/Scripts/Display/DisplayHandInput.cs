using UnityEngine;

/// <summary>手の入力を、キャラへの命令に変える。通信対戦にするときはここを差し替える。</summary>
public class DisplayHandInput : MonoBehaviour
{
    [SerializeField] HandAimReceiver receiver;
    [SerializeField] DisplayCharacter character;
    [SerializeField] DisplaySpawn spawn;

    void OnEnable() => receiver.Fired += OnFired;
    void OnDisable() => receiver.Fired -= OnFired;

    void OnFired(Vector2 point)
    {
        if (ConfigMenu.IsOpen)
        {
            if (ShotMenu.CanOperate(screen)) ConfigMenu.Fire(point);
            return;
        }
        if (ShotMenu.CanOperate(screen) && ConfigMenu.FireAtButton(OnWholeScreen(point))) return; // 弾は撃たない
        if (MatchJudge.IsOver && ShotMenu.CanOperate(screen)) MatchJudge.Fire(point); // 結果の画面のボタン
        if (MatchJudge.IsOver || receiver.IsCommandMode || receiver.IsHideMode) return;
        // 出る場所を選んでいる間は、撃つ操作が「ここに出る」になる
        if (spawn.IsSelecting && aimView != null && aimView.FireAtButton(point)) return; // 試合前の「照準を合わせる」
        if (spawn.IsSelecting) spawn.Select(point);
        else character.Shoot(point);
    }

    // ダルマの結果の画面では、2人プレイでも1Pが画面全体を狙う
    Vector2 OnWholeScreen(Vector2 point) => MatchJudge.IsShowingResult ? point : ShotMenu.ToScreen(screen, point);

    HandMove lastMove;
    PlayerScreen screen;

    HandAimDebugView aimView;

    void Awake()
    {
        screen = GetComponent<PlayerScreen>();
        aimView = GetComponent<HandAimDebugView>();
    }

    void Update()
    {
        if (ShotMenu.CanOperate(screen))
            ConfigMenu.ButtonAim = receiver.HasHand && !receiver.IsCommandMode && !receiver.IsHideMode
                ? OnWholeScreen(receiver.Aim) : (Vector2?)null;
        if (ConfigMenu.IsOpen) return;
        if (spawn.IsSelecting)
        {
            lastMove = HandMove.Stop;
            if (receiver.HasHand && !receiver.IsCalibrating) spawn.Highlight(receiver.Aim);
            return;
        }
        // 隠れるのはグーのときだけ。手を見失っただけでは隠れない
        character.SetHiding(receiver.IsHideMode);
        if (receiver.IsCalibrating) return;
        var move = receiver.Move;
        if (receiver.IsCommandMode)
        {
            // 手を倒した瞬間に一度だけ指示する。あとはグーを出すまでキャラが歩き続ける
            if (move != HandMove.Stop && move != lastMove)
            {
                if (character.IsDuel) character.RunToCover(Direction(move));
                else if (move != HandMove.Back) character.Walk(Side(move)); // だるまモードは後ろに下がれない
            }
        }
        else if (receiver.HasHand && !receiver.IsHideMode)
        {
            character.Pan(receiver.Aim.x);
            character.AimAt(receiver.Aim);
        }
        lastMove = move;
    }

    void OnGUI()
    {
        if (spawn.IsSelecting || MatchJudge.HidesOverlays) return;
        var area = PlayerScreen.AreaOf(screen);
        GUI.BeginGroup(area);
        if (receiver.IsHideMode && HandHudSettings.Current.showText) DrawHiding(area.size); // ふだんは、左下の自分の人型が半透明になる
        if (receiver.IsCommandMode) CommandModeOverlay.Draw(receiver.Move, character.IsMoving, area.size, character.IsDuel);
        GUI.EndGroup();
    }

    void DrawHiding(Vector2 size)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 18,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(0, size.y * 0.39f, size.x, size.y * 0.1f), // 上の真ん中のHUDと「見られている」の下
            character.IsMoving ? "隠れに移動中" : "隠れています", style);
    }

    static Vector3 Direction(HandMove move) => move switch
    {
        HandMove.Left => Vector3.left,
        HandMove.Right => Vector3.right,
        HandMove.Back => Vector3.back,
        _ => Vector3.forward,
    };

    static int Side(HandMove move) => move == HandMove.Left ? -1 : move == HandMove.Right ? 1 : 0;
}
