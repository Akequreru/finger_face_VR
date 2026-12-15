using UnityEngine;

/// <summary>
/// ガンファイトモードのキャラの体力と弾数。弾が当たった場所でダメージが変わる。
/// これが付いているキャラは、ガンファイトのルールで動く(DisplayCharacterを参照)。
/// </summary>
public class Duelist : MonoBehaviour
{
    [SerializeField] int maxHp = 100;
    [SerializeField] int headDamage = 40;
    [Tooltip("体の中心に当たったとき")]
    [SerializeField] int bodyCenterDamage = 30;
    [Tooltip("体の端に当たったとき")]
    [SerializeField] int bodyEdgeDamage = 20;
    [Tooltip("弾の通り道が頭の中心からこの距離以内なら頭")]
    [SerializeField] float headRadius = 0.22f;

    [SerializeField] int maxAmmo = 6;
    // 撃ち切ってから満タンに戻るまでの秒数。
    // リロード音(最後のカシャが3.03秒)と銃の動きに合わせた長さなので、変えるときは両方直す
    const float reloadSeconds = 3.1f;

    public int MaxAmmo => maxAmmo;
    public int Ammo { get; private set; }
    public bool IsReloading => Ammo <= 0;
    /// <summary>リロードが終わるまでの秒数。</summary>
    public float ReloadRemaining => Mathf.Max(0f, reloadEnd - Time.time);
    float reloadEnd;
    /// <summary>リロードを始めてからの秒数。</summary>
    public float ReloadElapsed => reloadSeconds - ReloadRemaining;

    public int MaxHp => maxHp;
    public int Hp { get; private set; }

    /// <summary>オンラインで、相手の端末の人に付けたとき。当たったダメージを審判に知らせるだけで、体力は減らさない。</summary>
    public System.Action<int> ReportHit { private get; set; }
    /// <summary>オンラインで、審判が決めた体力にする。</summary>
    public void SetHp(int hp) => Hp = Mathf.Clamp(hp, 0, maxHp);
    /// <summary>場に出ていて、弾が当たる。</summary>
    public bool IsTargetable => TryGetComponent<Collider>(out var hitbox) && hitbox.enabled;

    Transform head, body;
    AudioSource reloadSound;

    void Awake()
    {
        head = transform.Find("Head");
        body = transform.Find("Body");
        reloadSound = GunSound.AddSource(gameObject, "gun_reload");
        Restore();
    }

    public void Restore()
    {
        Hp = maxHp;
        Ammo = maxAmmo;
        reloadSound.Stop(); // やり直したときに、前の試合の音を残さない
    }

    /// <summary>1発使う。リロード中はfalse。撃ち切ったら自動でリロードが始まる。</summary>
    public bool TryUseAmmo()
    {
        if (IsReloading) return false;
        Ammo--;
        if (IsReloading)
        {
            reloadEnd = Time.time + reloadSeconds;
            reloadSound.Play();
        }
        return true;
    }

    void Update()
    {
        if (IsReloading && Time.time >= reloadEnd) Ammo = maxAmmo;
    }

    /// <summary>originからdirectionへ飛んできた弾が当たった。</summary>
    public void Hit(Vector3 origin, Vector3 direction)
    {
        if (Hp <= 0 || MatchJudge.IsOver) return;
        int damage = Damage(new Ray(origin, direction));
        if (ReportHit != null) ReportHit(damage);
        else Hp = Mathf.Max(0, Hp - damage);
    }

    int Damage(Ray ray)
    {
        if (Vector3.Cross(ray.direction, head.position - ray.origin).magnitude <= headRadius) return headDamage;

        // 体の中心から、横と縦にどれだけ外れたか(端で1)。しゃがむと体が縮むので、今の大きさを使う
        var toBody = body.position - ray.origin;
        var closest = ray.origin + ray.direction * Vector3.Dot(toBody, ray.direction);
        var offset = closest - body.position;
        var half = body.lossyScale; // カプセルは幅が大きさと同じ、高さは大きさの2倍
        float side = new Vector2(offset.x, offset.z).magnitude / (half.x / 2f);
        float away = Mathf.Sqrt(side * side + Mathf.Pow(offset.y / half.y, 2f));
        return Mathf.RoundToInt(Mathf.Lerp(bodyCenterDamage, bodyEdgeDamage, away));
    }
}
