using UnityEngine;

/// <summary>
/// このキャラが画面のどこを使うか。2人プレイでは左右に分けて、0番が左、1番が右。
/// カメラと画面の文字は、すべてこの範囲に出す。
/// </summary>
public class PlayerScreen : MonoBehaviour
{
    [SerializeField] Camera eyeCamera;
    [Tooltip("何人目か(0=1P、1=2P)")]
    [SerializeField] int index;
    [Tooltip("画面を分ける数。1なら全画面")]
    [SerializeField] int count = 1;

    public int Index => index;

    /// <summary>カメラに設定する範囲(画面全体を1とした比率)。</summary>
    public Rect Viewport => new Rect((float)index / count, 0f, 1f / count, 1f);

    void Awake() => eyeCamera.rect = Viewport;

    /// <summary>何人中の何人目かを決める。</summary>
    public void Setup(int index, int count)
    {
        this.index = index;
        this.count = count;
        eyeCamera.rect = Viewport;
    }

    /// <summary>OnGUIで使う範囲(ピクセル)。PlayerScreenがなければ画面全体。</summary>
    public static Rect AreaOf(PlayerScreen screen)
    {
        var v = screen != null ? screen.Viewport : new Rect(0f, 0f, 1f, 1f);
        return new Rect(v.x * Screen.width, 0f, v.width * Screen.width, Screen.height);
    }
}
