using UnityEngine;

/// <summary>
/// スマホVR（Cardboard）向けの実行時設定。シーンに置かなくても起動時に自動で適用される。
/// ・フレームレートを60fpsにする（Unityはスマホだと初期値が30fpsで、VRでは映像がカクついて揺れて見える）
/// ・画面が自動で消えないようにする（ゴーグル内では画面に触れないため）
/// ※ Quest などの VR 専用機では、フレームレートは XR 側が決めるので targetFrameRate は無視される
/// </summary>
public static class MobileVRRuntimeSettings
{
    const int TargetFrameRate = 60;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Apply()
    {
        Application.targetFrameRate = TargetFrameRate;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
    }
#endif
}
