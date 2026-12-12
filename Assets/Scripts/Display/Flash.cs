using UnityEngine;

/// <summary>一瞬だけ光って、縮みながら消える。銃口の光と着弾に使う。</summary>
public class Flash : MonoBehaviour
{
    [SerializeField] float seconds = 0.15f;

    Vector3 size;
    float age;

    void Awake() => size = transform.localScale;

    void Update()
    {
        age += Time.deltaTime;
        if (age >= seconds) Destroy(gameObject);
        else transform.localScale = size * (1f - age / seconds);
    }
}
