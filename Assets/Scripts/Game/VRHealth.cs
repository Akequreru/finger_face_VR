using UnityEngine;

/// <summary>
/// VRのHP。手の側の弾が当たると減り、0で手の側の勝ち。
/// だるまの部位ができるまでの仮のもので、どこに当たっても1減る。
/// </summary>
public class VRHealth : MonoBehaviour
{
    [SerializeField] int maxHp = 30;

    public int MaxHp => maxHp;
    public int Hp { get; private set; }

    void Awake() => Hp = maxHp;

    /// <summary>オンラインで、当たったことをホストに知らせる。HPを減らすのはホスト。</summary>
    public System.Action ReportHit { private get; set; }

    public void Hit()
    {
        if (Hp <= 0 || MatchJudge.IsOver) return;
        if (ReportHit != null) ReportHit();
        else Hp--;
    }

    /// <summary>ホストが決めた値に合わせる。</summary>
    public void SetHp(int hp) => Hp = hp;
}
