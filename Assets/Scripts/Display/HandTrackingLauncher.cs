using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using Debug = UnityEngine.Debug;

/// <summary>
/// 手の認識(Tools/hand_tracking/hand_aim.py)を、まだ動いていなければ起動する。
/// 起動したPythonは、Unity(エディターかビルドしたアプリ)が終わると自分で終わる。
/// エディターでは再生を止めても動き続けるので、次の再生ではすぐ使える。
/// </summary>
public static class HandTrackingLauncher
{
    /// <summary>hand_aim.py が命令を受けるポート。ここが使われていれば、もう動いている。</summary>
    public const int CommandPort = 5006;

    static Process process;

    public static void EnsureRunning()
    {
#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-no-hand-tracking") >= 0) return;
        if (process != null && !process.HasExited) return;
        if (IsPortInUse(CommandPort)) return;

        var folder = FindFolder();
        if (folder == null)
        {
            Debug.LogWarning("手の認識を自動で起動できません: Tools/hand_tracking が見つかりません。hand_aim.py を手で起動してください");
            return;
        }
        var python = Path.Combine(folder, ".venv",
            Environment.OSVersion.Platform == PlatformID.Win32NT ? "Scripts/python.exe" : "bin/python");
        if (!File.Exists(python))
        {
            Debug.LogWarning($"手の認識を自動で起動できません: {python} がありません。メニュー Tools/Hand Tracking/Setup を実行してください(初回のみ。README にも手順があります)");
            return;
        }

        if (UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXEditor
            || UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXPlayer)
        {
            LaunchViaTerminal(folder, python);
            return;
        }

        try
        {
            var info = new ProcessStartInfo
            {
                FileName = python,
                Arguments = $"-X utf8 hand_aim.py --no-window --parent-pid {Process.GetCurrentProcess().Id}",
                WorkingDirectory = folder,
            };
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                // ふつうに起動すると、Unityが開いているソケットをPythonが受け継ぎ、
                // Unityが閉じてもPythonが終わるまでポート(部屋の7777・7778など)が空かない。
                // シェル経由なら受け継がない
                info.UseShellExecute = true;
                info.WindowStyle = ProcessWindowStyle.Hidden;
            }
            else
            {
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
            }
            process = Process.Start(info);
            Debug.Log($"手の認識を起動しました(出力は {Path.Combine(folder, "auto_run.log")})");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"手の認識を起動できません: {e.Message}");
        }
#endif
    }

    static double lastLaunch = double.NegativeInfinity;

    /// <summary>
    /// Macでは、Unityから直接起動したPythonは、Unityにカメラの許可が要る。
    /// UnityはmacOSにカメラの使用を申請しないので、許可の一覧に出ず、許可できない。
    /// ターミナル経由で起動すれば、ターミナルへの許可(初回に聞かれる)で動く。窓は最小化する。
    /// </summary>
    static void LaunchViaTerminal(string folder, string python)
    {
        // osascriptはすぐ終わるので、起動直後に何度も呼ばれても二重に起動しないように、時間で見る
        double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
        if (now - lastLaunch < 20.0) return;
        lastLaunch = now;
        string command = $"cd '{folder}' && '{python}' -X utf8 hand_aim.py --no-window --parent-pid {Process.GetCurrentProcess().Id}; exit";
        string script =
            "tell application \"Terminal\"\n" +
            $"  set t to do script \"{command.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"\n" +
            "  try\n    set miniaturized of (first window whose tabs contains t) to true\n  end try\n" +
            "end tell";
        try
        {
            var info = new ProcessStartInfo("osascript") { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("-e");
            info.ArgumentList.Add(script);
            Process.Start(info);
            Debug.Log($"手の認識を、ターミナル経由で起動しました(初回は、ターミナルのカメラ使用の許可を聞かれます。出力は {Path.Combine(folder, "auto_run.log")})");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"手の認識を起動できません: {e.Message}");
        }
    }

    static bool IsPortInUse(int port)
    {
        try
        {
            using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
            return false;
        }
        catch (SocketException)
        {
            return true;
        }
    }

    /// <summary>エディターならプロジェクトの、ビルドならアプリの置き場所から上へたどって探す。</summary>
    static string FindFolder()
    {
        var dir = new DirectoryInfo(UnityEngine.Application.dataPath);
        for (int i = 0; i < 6 && dir != null; i++, dir = dir.Parent)
        {
            var folder = Path.Combine(dir.FullName, "Tools", "hand_tracking");
            if (File.Exists(Path.Combine(folder, "hand_aim.py"))) return folder;
        }
        return null;
    }
}
