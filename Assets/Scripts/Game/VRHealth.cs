using UnityEngine;

/// <summary>
/// VRのHP。手の側の弾が当たると減り、0で手の側の勝ち。
/// だるまの部位ができるまでの仮のもので、どこに当たっても1減る。
/// </summary>
public class VRHealth : MonoBehaviour
{
    [SerializeField] int maxHp = 10;

    public int MaxHp => maxHp;
    public int Hp { get; private set; }

    void Awake() => Hp = maxHp;

    public void Hit()
    {
        if (Hp > 0 && !MatchJudge.IsOver) Hp--;
    }
}
