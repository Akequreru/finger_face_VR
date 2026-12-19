using System;
using System.Linq;
using UnityEngine;

/// <summary>ほかの端末の手側のキャラ。届いた状態のとおりに見せるだけで、自分では動かない。</summary>
public class RemoteHand : MonoBehaviour
{
    const float JumpDistance = 2f; // これ以上離れていたら、歩いたのではなく出直したとみなす
    const float ReportSeconds = 0.5f;

    readonly StateBuffer<HandState> states = new StateBuffer<HandState>();
    DisplayCharacter template;
    BodyPose pose;
    Transform gun, muzzle;
    Renderer[] renderers;
    Collider hitbox; // ガンファイトだけ
    AudioSource sound;
    VRTarget target; // この端末がVRのときだけ
    float untargetableUntil;

    /// <summary>プレイヤーID。</summary>
    public byte Id { get; private set; }

    /// <summary>体などの見た目(だるまの目の映像で、隠れている人を映さないのに使う)。</summary>
    public Renderer[] Renderers => renderers;

    /// <summary>だるまが狙う点。</summary>
    public Vector3 AimPosition
    {
        get
        {
            var aim = transform.Find("AimPoint");
            return aim != null ? aim.position : transform.position;
        }
    }

    /// <summary>だるまの画面に映らないか。隠れきっているか、目が疲れていて姿を見せていない(撃っていない・出ていない)とき。だいたい。</summary>
    public bool HiddenFromVR(bool tired) => !IsAlive || states.Latest.Concealed || (tired && !states.Latest.Exposed);

    /// <summary>場に出ているか。</summary>
    public bool IsAlive => !states.IsEmpty && states.Latest.Alive;

    /// <summary>この端末がVRのとき、バレているか。</summary>
    public bool IsRevealed => target != null && target.IsRevealed;

    /// <summary>この端末がVRのとき、狙う相手としての姿。ほかの端末ではnull。</summary>
    public VRTarget Target => target;

    /// <summary>だるまの強化弾の見た目が追いかける所。隠れきったら、その人の前の遮蔽物。やられたらnull(だるまの端末の弾も、そこで見失う)。</summary>
    public Vector3? HomingPoint()
    {
        if (!IsAlive) return null;
        var aim = transform.Find("AimPoint");
        Vector3 point = aim != null ? aim.position : transform.position;
        return states.Latest.Concealed ? Cover.InFrontOf(transform.position, point) : point;
    }

    /// <summary>見た目をsourceから写して作る。hittableなら、この端末の弾が当たる判定も写す(ガンファイト)。</summary>
    public static RemoteHand Create(byte id, GameObject source, Color color, bool hittable = false)
    {
        var remote = new GameObject($"RemoteHand{id + 1}").AddComponent<RemoteHand>();
        remote.Id = id;
        foreach (var name in new[] { "Body", "Head", "Gun", "AimPoint" })
        {
            var original = source.transform.Find(name);
            if (original == null) continue; // 狙う点(AimPoint)は、だるまのシーンにしかない
            var part = Instantiate(original, remote.transform, false);
            part.name = name;
            if (name == "Body" || name == "Head") part.GetComponent<Renderer>().material.color = color;
        }
        remote.template = source.GetComponent<DisplayCharacter>();
        remote.gun = remote.transform.Find("Gun");
        remote.muzzle = remote.gun.Find("Muzzle");
        if (hittable && source.TryGetComponent<CapsuleCollider>(out var hitbox))
        {
            var copy = remote.gameObject.AddComponent<CapsuleCollider>();
            (copy.center, copy.height, copy.radius, copy.direction) = (hitbox.center, hitbox.height, hitbox.radius, hitbox.direction);
            remote.hitbox = copy;
        }
        remote.pose = new BodyPose(remote.transform); // 当たり判定も、しゃがむと低くなる
        remote.renderers = remote.GetComponentsInChildren<Renderer>();
        // 聞こえる位置を変えられるように、音だけ別の物にする
        var speaker = new GameObject("Speaker");
        speaker.transform.SetParent(remote.transform, false);
        remote.sound = GunSound.AddSource(speaker, "gun_fire");
        GunSound.Set3D(remote.sound, true);
        remote.Show(false);
        return remote;
    }

    /// <summary>この端末がVRのとき、狙える相手にする。</summary>
    public void MakeTarget(Color color, Action onHit)
    {
        gameObject.SetActive(false); // 設定し終わってから動き出すように
        target = gameObject.AddComponent<VRTarget>();
        target.aimPoint = transform.Find("AimPoint");
        target.renderers = new[] { transform.Find("Body").GetComponent<Renderer>(), transform.Find("Head").GetComponent<Renderer>() };
        target.normalColor = color;
        target.onHit.AddListener(() => Report(onHit));
        target.enabled = false;
        gameObject.SetActive(true);
    }

    void Report(Action action)
    {
        untargetableUntil = Time.time + ReportSeconds; // ホストの返事が届くまでに、何度も知らせない
        action();
    }

    /// <summary>通信の遅れ(秒)の分だけ、振り向いてから見つかるまでの猶予を延ばす。</summary>
    public void SetDelay(float seconds) => target.ExtraGrace = Mathf.Min(seconds, MaxExtraGrace);
    const float MaxExtraGrace = 0.4f;

    public void Receive(HandState state) => states.Add(state.Time, state, Time.realtimeSinceStartupAsDouble);

    /// <summary>撃った。弾は見た目だけで、当たったかは撃った端末が決める。</summary>
    public void Shoot(Vector3 origin, Vector3 direction, DisplayCharacter[] listeners)
    {
        template.ShowShot(origin, direction, muzzle.position);
        sound.transform.position = HeardFrom(origin, listeners);
        sound.PlayOneShot(sound.clip);
        if (target != null) target.ReportAction();
    }

    /// <summary>
    /// 音を鳴らす位置。1台に2人いても耳は1つなので、近い方の人に聞こえる向きと距離になるように、耳の周りに置き直す。
    /// </summary>
    static Vector3 HeardFrom(Vector3 origin, DisplayCharacter[] listeners)
    {
        var ear = FindAnyObjectByType<AudioListener>();
        if (listeners.Length == 0 || ear == null) return origin;
        var nearest = listeners.OrderBy(l => Vector3.Distance(l.transform.position, origin)).First().transform;
        return ear.transform.position + ear.transform.rotation * (Quaternion.Inverse(nearest.rotation) * (origin - nearest.position));
    }

    void Update()
    {
        if (states.IsEmpty) return;
        var latest = states.Latest;
        if (target != null)
        {
            target.ReportedMoving = latest.Moving;
            target.IsHiding = latest.Hiding;
            target.IsConcealed = latest.Alive && latest.Concealed;
            target.enabled = latest.Alive && !latest.Concealed && Time.time >= untargetableUntil;
            var turn = DarumaTurnController.Current;
            target.IsUnseen = turn != null && turn.IsTired && !target.IsSeenWhileTired(latest.Exposed);
            if (!latest.Alive) target.SetRevealed(false); // やられたら、バレていたのも消える
        }

        var (from, to, rate) = states.Sample(Time.realtimeSinceStartupAsDouble);
        // 出撃の瞬間移動は、間をつながない
        if (!from.Alive || !to.Alive || Vector3.Distance(from.Position, to.Position) > JumpDistance) to = from;

        transform.SetPositionAndRotation(Vector3.Lerp(from.Position, to.Position, rate),
            Quaternion.Euler(0f, Mathf.LerpAngle(from.Yaw, to.Yaw, rate), 0f));
        pose.Apply(Mathf.Lerp(from.Height, to.Height, rate));
        gun.rotation = Quaternion.Slerp(from.Gun, to.Gun, rate);
        // 隠れている相手と、目が疲れて見えていない相手は、VRにだけ映さない
        Show(from.Alive && !(target != null && (from.Concealed || target.IsUnseen)));
    }

    void Show(bool shown)
    {
        foreach (var r in renderers) r.enabled = shown;
        if (hitbox != null) hitbox.enabled = shown;
    }
}
