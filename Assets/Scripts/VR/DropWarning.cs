using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// だるま落としの段が壊れてから落ちるまで、VRの画面の照準の上に警告を出す(DarumaStack.DropIn)。点滅して、落ちるまでの秒数を出す。
/// 壁などに隠れず手前に描き、VR本人の画面にだけ映す。
/// DarumaTurnControllerと同じ物(VRの頭)に付ける(なければDarumaTurnControllerが付ける)。
/// </summary>
public class DropWarning : MonoBehaviour
{
    [Tooltip("頭から文字までの距離(頭のローカル座標。スマホでは巨人目線の拡大率が掛かる)")]
    public float distance = 1f;
    [Tooltip("文字の高さ(視界の中央から。プラスで上)")]
    public float height = 0.18f;
    [Tooltip("文字の大きさ(1行の高さ)")]
    public float size = 0.06f;
    public Color color = new Color(1f, 0.3f, 0.15f, 1f);

    DarumaStack stack; // 段のないステージでは無効
    TextMesh text;

    void Start() => stack = FindAnyObjectByType<DarumaStack>();

    void LateUpdate()
    {
        float dropIn = stack != null && stack.isActiveAndEnabled ? stack.DropIn : -1f;
        bool shown = dropIn > 0f;
        if (text == null)
        {
            if (!shown) return;
            text = Create();
        }
        if (text.gameObject.activeSelf != shown) text.gameObject.SetActive(shown);
        if (!shown) return;
        text.text = $"段が壊れた！ あと{dropIn:0.0}秒で落ちる";
        var shownColor = color;
        shownColor.a *= Mathf.Lerp(0.45f, 1f, 0.5f + 0.5f * Mathf.Cos(Time.time * 2f * Mathf.PI * 3f)); // 点滅
        text.color = shownColor;
    }

    TextMesh Create()
    {
        var turn = GetComponent<DarumaTurnController>();
        Transform head = turn != null && turn.aimer != null && turn.aimer.Head != null ? turn.aimer.Head : transform;
        var made = new GameObject("Daruma Drop Warning").AddComponent<TextMesh>();
        made.gameObject.layer = PCVRControl.VROnlyLayer;
        made.transform.SetParent(head, false);
        made.transform.localPosition = new Vector3(0f, height, distance);
        made.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var material = new Material(made.font.material);
        material.SetFloat("unity_GUIZTestMode", (float)CompareFunction.Always); // 壁などに隠れない
        material.renderQueue = (int)RenderQueue.Overlay;
        var renderer = made.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        made.fontSize = 64;
        made.fontStyle = FontStyle.Bold;
        made.characterSize = size * 10f / 64f;
        made.anchor = TextAnchor.MiddleCenter;
        made.alignment = TextAlignment.Center;
        return made;
    }

    void OnDestroy()
    {
        if (text == null) return;
        Destroy(text.GetComponent<MeshRenderer>().sharedMaterial);
        Destroy(text.gameObject);
    }
}
