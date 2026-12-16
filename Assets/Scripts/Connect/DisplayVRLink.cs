using UnityEngine;

/// <summary>
/// 手の側のキャラと、VR側の仕組み(VRTarget)をつなぐ。オンラインでは、残機はホストが減らす(OnlineMatchを参照)。
/// ・VRに撃たれる・見られると、残機が減る
/// ・撃つと「動いた」扱いになる
/// ・銃声は、だるまには撃った人の位置から、手の側には一定の音量で聞こえる(HandSpeakerを参照)
/// ・場に出ていない間は、VRから狙えない
/// ・遮蔽物の裏に隠れている間は、VRの画面に体が映らず、狙うことも見つけることもできない(手の側どうしは見える)
/// </summary>
[RequireComponent(typeof(VRTarget), typeof(DisplayCharacter), typeof(DisplayLives))]
public class DisplayVRLink : MonoBehaviour
{
    VRTarget target;
    DisplayCharacter character;
    DisplayLives lives;
    Renderer[] body;
    int[] layers; // 隠れる前のレイヤー
    bool concealed;

    void Awake()
    {
        target = GetComponent<VRTarget>();
        character = GetComponent<DisplayCharacter>();
        lives = GetComponent<DisplayLives>();
        target.onHit.AddListener(lives.Hit);
        target.onSpotted.AddListener(lives.Hit);
        character.Shot += OnShot;
        if (!OnlineSession.InMatch) HandSpeaker.Ensure(); // オンラインでは、だるまは別の端末で聞く
        body = GetComponentsInChildren<Renderer>(true);
        layers = System.Array.ConvertAll(body, r => r.gameObject.layer);
    }

    void OnDestroy() => character.Shot -= OnShot;

    void OnShot(Bullet bullet)
    {
        target.ReportAction();
        HandSpeaker.PlayShot();
    }

    void Update()
    {
        character.SetSound3D(HandSpeaker.IsSplit);
        if (concealed != character.IsConcealed) SetConcealed(!concealed);
        // 有効にし直すと速さの記録も消えるので、出撃の瞬間移動は「動いた」にならない
        target.enabled = character.IsAlive && !concealed;
    }

    // VRのカメラだけが映さないレイヤーに移す
    void SetConcealed(bool value)
    {
        concealed = value;
        for (int i = 0; i < body.Length; i++)
            body[i].gameObject.layer = value ? PCVRControl.HandOnlyLayer : layers[i];
    }
}
