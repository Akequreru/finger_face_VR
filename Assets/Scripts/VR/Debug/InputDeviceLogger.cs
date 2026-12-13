using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

/// <summary>
/// 【調査用・一時的】接続された入力デバイスと、押されたボタン・動いたスティックをログに出す。
/// 付属の VR リモコンがどう認識されるか調べるためのもの。調査が終わったら削除する。
/// Android 実機でのみ動く。Mac から次のコマンドで見られる:
///   adb logcat -s Unity | grep InputLog
/// </summary>
public static class InputDeviceLogger
{
    const string Tag = "[InputLog]";
    const float MinInterval = 0.2f; // 同じ入力のログを出す最短間隔（秒）

    static readonly Dictionary<string, float> s_LastLogTime = new Dictionary<string, float>();

#if UNITY_ANDROID && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        foreach (var d in InputSystem.devices)
            LogDevice("接続済み", d);

        InputSystem.onDeviceChange += (d, change) => LogDevice(change.ToString(), d);
        InputSystem.onEvent += OnEvent;
    }
#endif

    static void LogDevice(string what, InputDevice d)
    {
        Debug.Log($"{Tag} デバイス {what}: name={d.name} layout={d.layout} " +
                  $"product={d.description.product} manufacturer={d.description.manufacturer} " +
                  $"interface={d.description.interfaceName}");
    }

    static void OnEvent(InputEventPtr e, InputDevice d)
    {
        if (!e.IsA<StateEvent>() && !e.IsA<DeltaStateEvent>()) return;
        if (IsNoisy(d)) return;

        foreach (var c in e.EnumerateChangedControls(d, 0.1f))
        {
            float now = Time.realtimeSinceStartup;
            if (s_LastLogTime.TryGetValue(c.path, out float last) && now - last < MinInterval)
                continue;
            s_LastLogTime[c.path] = now;

            Debug.Log($"{Tag} 入力: {c.path} = {c.ReadValueFromEventAsObject(e)}");
        }
    }

    // 頭の向き（ジャイロ等）は常に値が変わり続けてログが埋まるので除外
    static bool IsNoisy(InputDevice d)
    {
        return d is Sensor || d is XRHMD || d is TrackedDevice;
    }
}
