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
            var log = Path.Combine(folder, "auto_run.log");
            process = new Process { StartInfo = info, EnableRaisingEvents = true };
            process.Exited += (sender, _) => ReportExit((Process)sender, log);
            process.Start();
            Debug.Log($"手の認識を起動しました(出力は {log})。初回は、カメラの許可を聞かれたら「許可」を押してください");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"手の認識を起動できません: {e.Message}");
        }
#endif
    }

    /// <summary>カメラを開けないなどで終わったとき、理由をConsoleに出す。別のスレッドから呼ばれる。</summary>
    static void ReportExit(Process ended, string log)
    {
        try
        {
            if (ended.ExitCode == 0) return;
            var text = File.Exists(log) ? File.ReadAllText(log).Trim() : "";
            if (text.Length > 1500) text = "..." + text.Substring(text.Length - 1500);
            Debug.LogError($"手の認識が止まりました(終了コード {ended.ExitCode})。直してから、もう一度再生してください\n{text}");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"手の認識が止まりました。理由は {log} を見てください: {e.Message}");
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
