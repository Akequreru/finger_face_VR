using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 同じ位置にある2つのオブジェクトを交互に表示するコンポーネント。
/// SharedClock が設定されていれば(オンラインの試合)、端末ごとのタイマーの代わりに試合の経過時間で切り替え、全端末でそろえる。
/// </summary>
public class AlternateObjectVisibility : MonoBehaviour
{
    public enum IntervalMode
    {
        Fixed,
        Random
    }

    [Header("Targets (Same Position)")]
    [SerializeField] private GameObject objectA;
    [SerializeField] private GameObject objectB;
    [SerializeField] private bool startWithObjectAActive = true;

    [Header("Timing Settings")]
    [SerializeField] private IntervalMode intervalMode = IntervalMode.Fixed;

    [Tooltip("IntervalModeがFixedのときに使うObjectAが消えている時間（秒）")]
    [SerializeField, Min(0.05f)] private float invisibleTime = 2.0f;
    [Tooltip("IntervalModeがFixedのときに使うObjectAが表示されている時間（秒）")]
    [SerializeField, Min(0.05f)] private float visibleTime = 2.0f;

    [Tooltip("IntervalModeがRandomのときの最小間隔（秒）")]
    [SerializeField, Min(0.05f)] private float minRandomInterval = 1.0f;

    [Tooltip("IntervalModeがRandomのときの最大間隔（秒）")]
    [SerializeField, Min(0.05f)] private float maxRandomInterval = 4.0f;

    private Coroutine _toggleCoroutine;
    private bool isAActive;

    private static readonly List<AlternateObjectVisibility> all = new List<AlternateObjectVisibility>();

    /// <summary>シーンで動いているもの全部。</summary>
    public static IReadOnlyList<AlternateObjectVisibility> All => all;

    /// <summary>今表示している方。</summary>
    public GameObject Shown => isAActive ? objectA : objectB;

    /// <summary>
    /// 全端末で同じになる時計(秒)。オンラインの試合が、試合の経過時間を入れる。
    /// nullなら、これまでどおり、この端末で表示が始まってからの時間で切り替える。
    /// </summary>
    public static System.Func<float> SharedClock { get; set; }

    private List<float> randomSwitches; // Randomのとき、切り替える時刻(SharedClockの秒)。どの端末でも同じ並びになる

    /// <summary>今表示している方が、閉じた傘か(名前に closed が入っている)。閉じた傘の裏には隠れられない。</summary>
    public bool ShowsClosed => Shown != null && Shown.name.IndexOf("closed", System.StringComparison.OrdinalIgnoreCase) >= 0;

    private void OnEnable()
    {
        if (objectA == null || objectB == null)
        {
            Debug.LogWarning($"{nameof(AlternateObjectVisibility)}: objectA と objectB を両方設定してください。", this);
            return;
        }

        isAActive = startWithObjectAActive;
        ApplyState(isAActive);
        _toggleCoroutine = StartCoroutine(ToggleLoop());
        all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
        if (_toggleCoroutine != null)
        {
            StopCoroutine(_toggleCoroutine);
            _toggleCoroutine = null;
        }
    }

    private void Update()
    {
        if (SharedClock == null) return;
        if (_toggleCoroutine != null)
        {
            StopCoroutine(_toggleCoroutine); // ここからは共通の時計で切り替える
            _toggleCoroutine = null;
        }
        bool activeA = IsAActiveAt(SharedClock());
        if (activeA == isAActive) return;
        isAActive = activeA;
        ApplyState(isAActive);
    }

    /// <summary>時計がtime秒のとき、objectAを表示しているか。</summary>
    private bool IsAActiveAt(float time)
    {
        bool activeA = startWithObjectAActive;
        if (intervalMode == IntervalMode.Fixed)
        {
            float first = activeA ? visibleTime : invisibleTime;
            float t = Mathf.Repeat(Mathf.Max(0f, time), visibleTime + invisibleTime);
            return t < first ? activeA : !activeA;
        }

        // Randomは、置かれた位置から決まる乱数で切り替える時刻を並べる(端末が違っても同じ)
        if (randomSwitches == null)
        {
            var p = Vector3Int.RoundToInt(transform.position * 100f);
            randomSwitches = new List<float>();
            random = new System.Random(p.x * 73856093 ^ p.y * 19349663 ^ p.z * 83492791);
        }
        float minVal = Mathf.Min(minRandomInterval, maxRandomInterval);
        float maxVal = Mathf.Max(minRandomInterval, maxRandomInterval);
        while (randomSwitches.Count == 0 || randomSwitches[randomSwitches.Count - 1] <= time)
        {
            float last = randomSwitches.Count == 0 ? 0f : randomSwitches[randomSwitches.Count - 1];
            randomSwitches.Add(last + Mathf.Lerp(minVal, maxVal, (float)random.NextDouble()));
        }
        foreach (float at in randomSwitches)
        {
            if (at > time) break;
            activeA = !activeA;
        }
        return activeA;
    }
    private System.Random random;

    private IEnumerator ToggleLoop()
    {
        isAActive = startWithObjectAActive;

        while (true)
        {
            float waitTime = GetNextInterval();
            yield return new WaitForSeconds(waitTime);

            isAActive = !isAActive;
            ApplyState(isAActive);
        }
    }

    private float GetNextInterval()
    {
        if (intervalMode == IntervalMode.Fixed)
        {
            return isAActive ? visibleTime : invisibleTime;
        }

        float minVal = Mathf.Min(minRandomInterval, maxRandomInterval);
        float maxVal = Mathf.Max(minRandomInterval, maxRandomInterval);
        return UnityEngine.Random.Range(minVal, maxVal);
    }

    private void ApplyState(bool activeA)
    {
        if (objectA != null)
        {
            objectA.SetActive(activeA);
        }

        if (objectB != null)
        {
            objectB.SetActive(!activeA);
        }
    }
}
