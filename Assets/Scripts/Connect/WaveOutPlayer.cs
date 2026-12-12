#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>
/// 指定した出力先(ヘッドホンなど)に音を鳴らす。Unityの音は出力先を1つしか選べないので、Windowsの機能(winmm)を直接使う。
/// 鳴らす処理は数ミリ秒かかるので、ゲームが止まらないように別スレッドで行う。使い終わったら必ずDisposeする。
/// </summary>
public sealed class WaveOutPlayer : IDisposable
{
    const int Voices = 6; // 同時に鳴らせる数。超えたら一番古い音を止めて使う

    readonly IntPtr[] handles = new IntPtr[Voices];
    readonly IntPtr[] headers = new IntPtr[Voices];
    readonly IntPtr[] buffers = new IntPtr[Voices];
    readonly int capacity; // 1つの音の最大の長さ(shortの数)
    int next;
    readonly BlockingCollection<short[]> queue = new BlockingCollection<short[]>();
    Thread worker;
    volatile bool failed;

    /// <summary>今つながっている出力先の名前。Windowsの制限で、31文字より後ろは切れる。</summary>
    public static List<string> DeviceNames()
    {
        var names = new List<string>();
        uint count = waveOutGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            bool ok = waveOutGetDevCaps((UIntPtr)i, out var caps, (uint)Marshal.SizeOf<WaveOutCaps>()) == 0;
            names.Add(ok ? caps.name : "");
        }
        return names;
    }

    /// <summary>ステレオ16bitで開く。maxSamplesは、鳴らす音のshortの数(左右の合計)の最大。</summary>
    public WaveOutPlayer(int device, int sampleRate, int maxSamples)
    {
        capacity = maxSamples;
        var format = new WaveFormat
        {
            tag = 1, channels = 2, samplesPerSec = (uint)sampleRate, avgBytesPerSec = (uint)sampleRate * 4,
            blockAlign = 4, bitsPerSample = 16,
        };
        for (int i = 0; i < Voices; i++)
        {
            uint error = waveOutOpen(out handles[i], (uint)device, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            if (error != 0)
            {
                handles[i] = IntPtr.Zero;
                Dispose();
                throw new InvalidOperationException($"出力先を開けません(waveOutOpen: {error})");
            }
            headers[i] = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
            Marshal.StructureToPtr(new WaveHeader(), headers[i], false);
            buffers[i] = Marshal.AllocHGlobal(maxSamples * sizeof(short));
        }
        worker = new Thread(Work) { IsBackground = true, Name = "WaveOutPlayer" };
        worker.Start();
    }

    /// <summary>鳴らせなくなったか(抜かれたときなど)。開き直しが必要。</summary>
    public bool Failed => failed;

    /// <summary>左右交互に並んだ音を鳴らす。渡した配列は、後から書き換えないこと。</summary>
    public void Play(short[] samples) => queue.Add(samples);

    void Work()
    {
        foreach (var samples in queue.GetConsumingEnumerable())
            if (!Write(samples)) failed = true;
    }

    bool Write(short[] samples)
    {
        int count = Math.Min(samples.Length, capacity);
        int i = next;
        next = (next + 1) % Voices;
        uint size = (uint)Marshal.SizeOf<WaveHeader>();

        Release(i);
        Marshal.Copy(samples, 0, buffers[i], count);
        var header = new WaveHeader { data = buffers[i], bufferLength = (uint)count * sizeof(short) };
        Marshal.StructureToPtr(header, headers[i], false);
        return waveOutPrepareHeader(handles[i], headers[i], size) == 0
            && waveOutWrite(handles[i], headers[i], size) == 0;
    }

    /// <summary>前の音を止めて、バッファを書き換えられるようにする。</summary>
    void Release(int i)
    {
        waveOutReset(handles[i]);
        waveOutUnprepareHeader(handles[i], headers[i], (uint)Marshal.SizeOf<WaveHeader>());
    }

    public void Dispose()
    {
        queue.CompleteAdding();
        worker?.Join(); // 鳴らしている途中のメモリを解放しないように待つ
        for (int i = 0; i < Voices; i++)
        {
            if (handles[i] != IntPtr.Zero)
            {
                if (headers[i] != IntPtr.Zero) Release(i);
                waveOutClose(handles[i]);
            }
            Marshal.FreeHGlobal(headers[i]); // IntPtr.Zeroなら何もしない
            Marshal.FreeHGlobal(buffers[i]);
            handles[i] = headers[i] = buffers[i] = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort tag, channels;
        public uint samplesPerSec, avgBytesPerSec;
        public ushort blockAlign, bitsPerSample, extraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr data;
        public uint bufferLength, bytesRecorded;
        public IntPtr user;
        public uint flags, loops;
        public IntPtr next, reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    struct WaveOutCaps
    {
        public ushort manufacturer, product;
        public uint driverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
        public uint formats;
        public ushort channels, reserved;
        public uint support;
    }

    [DllImport("winmm.dll")] static extern uint waveOutGetNumDevs();
    [DllImport("winmm.dll", EntryPoint = "waveOutGetDevCapsW")] static extern uint waveOutGetDevCaps(UIntPtr device, out WaveOutCaps caps, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);
}
#endif
