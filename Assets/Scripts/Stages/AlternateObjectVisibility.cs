using System.Collections;
using UnityEngine;

/// <summary>
/// 同じ位置にある2つのオブジェクトを交互に表示するコンポーネント。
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

    [Tooltip("IntervalModeがFixedのときに使う切り替え間隔（秒）")]
    [SerializeField, Min(0.05f)] private float fixedInterval = 2.0f;

    [Tooltip("IntervalModeがRandomのときの最小間隔（秒）")]
    [SerializeField, Min(0.05f)] private float minRandomInterval = 1.0f;

    [Tooltip("IntervalModeがRandomのときの最大間隔（秒）")]
    [SerializeField, Min(0.05f)] private float maxRandomInterval = 4.0f;

    private Coroutine _toggleCoroutine;

    private void OnEnable()
    {
        if (objectA == null || objectB == null)
        {
            Debug.LogWarning($"{nameof(AlternateObjectVisibility)}: objectA と objectB を両方設定してください。", this);
            return;
        }

        ApplyState(startWithObjectAActive);
        _toggleCoroutine = StartCoroutine(ToggleLoop());
    }

    private void OnDisable()
    {
        if (_toggleCoroutine != null)
        {
            StopCoroutine(_toggleCoroutine);
            _toggleCoroutine = null;
        }
    }

    private IEnumerator ToggleLoop()
    {
        bool isAActive = startWithObjectAActive;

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
            return fixedInterval;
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
