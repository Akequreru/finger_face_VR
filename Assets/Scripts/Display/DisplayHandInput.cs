using UnityEngine;

/// <summary>手の入力を、キャラへの命令に変える。通信対戦にするときはここを差し替える。</summary>
public class DisplayHandInput : MonoBehaviour
{
    [SerializeField] HandAimReceiver receiver;
    [SerializeField] DisplayCharacter character;

    void OnEnable() => receiver.Fired += OnFired;
    void OnDisable() => receiver.Fired -= OnFired;

    void OnFired(Vector2 point)
    {
        if (!receiver.IsCommandMode) character.Shoot(point);
    }

    HandMove lastMove;

    void Update()
    {
        if (receiver.IsCalibrating) return;
        var move = receiver.Move;
        if (receiver.IsCommandMode)
        {
            // 手を倒した瞬間に一度だけ指示する。あとはキャラが自分で歩く
            if (move != HandMove.Stop && move != lastMove) character.MoveToCover(Side(move));
        }
        else if (receiver.HasHand) character.AimAt(receiver.Aim);
        lastMove = move;
    }

    void OnGUI()
    {
        if (!receiver.IsCommandMode) return;
        CommandModeOverlay.Draw(receiver.Move, character.HasCover(-1), character.HasCover(0), character.HasCover(1),
            character.IsMoving);
    }

    static int Side(HandMove move) => move == HandMove.Left ? -1 : move == HandMove.Right ? 1 : 0;
}
