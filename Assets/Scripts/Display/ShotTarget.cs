using UnityEngine;

/// <summary>動作確認用の的。撃たれると少しの間、色が変わる。</summary>
[RequireComponent(typeof(Renderer))]
public class ShotTarget : MonoBehaviour
{
    [SerializeField] Color hitColor = Color.yellow;
    [SerializeField] float seconds = 0.5f;

    Renderer body;
    Color original;
    float until;

    public int HitCount { get; private set; }

    void Awake()
    {
        body = GetComponent<Renderer>();
        original = body.material.color;
    }

    public void Hit()
    {
        HitCount++;
        body.material.color = hitColor;
        until = Time.time + seconds;
        Debug.Log($"Hit {name} ({HitCount})");
    }

    void Update()
    {
        if (until > 0 && Time.time > until)
        {
            body.material.color = original;
            until = 0;
        }
    }
}
