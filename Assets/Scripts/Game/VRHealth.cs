using UnityEngine;

/// <summary>
/// VRのHP。手の側の弾が当たると減り、0で手の側の勝ち。
/// どこに当たっても1減る。HPが減るほど、だるま落としの段が下から抜けて低くなる(DarumaStack)。
/// </summary>
public class VRHealth : MonoBehaviour
{
    [SerializeField] int maxHp = 30;

    public int MaxHp => maxHp;
    public int Hp { get; private set; }

    void Awake() => Hp = maxHp;

    /// <summary>オンラインで、当たったことをホストに知らせる。HPを減らすのはホスト。</summary>
    public System.Action ReportHit { private get; set; }

    /// <summary>HPが減ったとき。オンラインでは、ホストから減ったHPが届いたとき(視界の端を赤くするのに使う)。</summary>
    public event System.Action Damaged;

    /// <summary>最後に弾がぶつかった時刻(Time.time)と、その弾の進む向き。撃たれた方向の表示に使う。</summary>
    public float LastStruckTime { get; private set; } = float.NegativeInfinity;
    public Vector3 LastStruckDirection { get; private set; }

    /// <summary>弾がぶつかった。見た目だけの弾でも呼ぶ。HPを減らすのはHit。</summary>
    public void Struck(Vector3 bulletDirection)
    {
        LastStruckTime = Time.time;
        LastStruckDirection = bulletDirection;
    }

    public void Hit()
    {
        if (Hp <= 0 || MatchJudge.IsOver) return;
        if (ReportHit != null) ReportHit();
        else
        {
            Hp--;
            Damaged?.Invoke();
        }
    }

    /// <summary>ホストが決めた値に合わせる。</summary>
    public void SetHp(int hp)
    {
        bool damaged = hp < Hp;
        Hp = hp;
        if (damaged) Damaged?.Invoke();
    }
}
