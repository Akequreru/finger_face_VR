using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

/// <summary>同じネットワークの部屋。</summary>
public struct LanRoom
{
    public string Address, Name;
    /// <summary>まだVRがいない。</summary>
    public bool WantsVR;
    public bool SameVersion;
    public OnlineMode Mode;
}

/// <summary>
/// 同じネットワークの部屋を、アドレスを打たずに見つける仕組み。
/// 探す側(LanFinder)が全体に呼びかけ、部屋を持つ側(LanBeacon)がその相手にだけ返事をする。
/// </summary>
static class LanMessage
{
    public const int Port = 7778;
    public static readonly byte[] Query = Encoding.ASCII.GetBytes("FFVR?");
    static readonly byte[] Reply = Encoding.ASCII.GetBytes("FFVR!");

    /// <summary>modeは最後に足したので、前の版の端末は読まずに無視する。</summary>
    public static byte[] WriteReply(string name, bool wantsVR, OnlineMode mode)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Reply);
        writer.Write(Messages.Version);
        writer.Write(wantsVR);
        writer.Write(name);
        writer.Write((byte)mode);
        return stream.ToArray();
    }

    public static bool TryReadReply(byte[] data, out LanRoom room)
    {
        room = default;
        if (!data.Take(Reply.Length).SequenceEqual(Reply)) return false;
        using var reader = new BinaryReader(new MemoryStream(data, Reply.Length, data.Length - Reply.Length));
        try
        {
            room.SameVersion = reader.ReadInt32() == Messages.Version;
            room.WantsVR = reader.ReadBoolean();
            room.Name = reader.ReadString();
            var rest = reader.BaseStream;
            room.Mode = rest.Position < rest.Length ? (OnlineMode)reader.ReadByte() : OnlineMode.Daruma;
            return true;
        }
        catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
        {
            return false;
        }
    }

    /// <summary>届いたものを全部取り出す。</summary>
    public static IEnumerable<(IPEndPoint from, byte[] data)> ReceiveAll(UdpClient socket)
    {
        while (true)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            byte[] data;
            try
            {
                if (socket.Available == 0) yield break;
                data = socket.Receive(ref from);
            }
            catch (SocketException)
            {
                yield break; // 前に送った相手がもういないときなど。次のコマでまた読む
            }
            yield return (from, data);
        }
    }
}

/// <summary>部屋を持つ側。探している人に返事をする。</summary>
public class LanBeacon : IDisposable
{
    readonly UdpClient socket;

    public LanBeacon()
    {
        try { socket = new UdpClient(LanMessage.Port); }
        catch (SocketException e)
        {
            Debug.LogWarning($"部屋を自動で見つけてもらえません(アドレスを打てば入れます): {e.Message}");
        }
    }

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Poll(bool wantsVR, OnlineMode mode)
    {
        if (socket == null) return;
        foreach (var (from, data) in LanMessage.ReceiveAll(socket))
        {
            if (!data.SequenceEqual(LanMessage.Query)) continue;
            var reply = LanMessage.WriteReply(SystemInfo.deviceName, wantsVR, mode);
            try { socket.Send(reply, reply.Length, from); }
            catch (SocketException) { } // 次の呼びかけに返せばよい
        }
    }

    public void Dispose() => socket?.Dispose();
}

/// <summary>部屋を探す側。</summary>
public class LanFinder : IDisposable
{
    const double Interval = 1, Lifetime = 3.5; // 秒

    readonly UdpClient socket = new UdpClient(0) { EnableBroadcast = true };
    readonly Dictionary<string, (LanRoom room, double time)> found = new Dictionary<string, (LanRoom, double)>();
    double nextQuery;

    /// <summary>
    /// 今見つかっている部屋。有線とWi-Fiの両方につないだPCなどは、別のアドレスから同じ部屋の返事が来るので、名前が同じなら1つにまとめる。
    /// </summary>
    public List<LanRoom> Rooms => found.Values.Select(f => f.room).OrderBy(r => r.Address)
        .GroupBy(r => r.Name).Select(g => g.First()).ToList();

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Poll()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextQuery)
        {
            nextQuery = now + Interval;
            foreach (var target in Targets())
            {
                try { socket.Send(LanMessage.Query, LanMessage.Query.Length, new IPEndPoint(target, LanMessage.Port)); }
                catch (SocketException) { } // つながっていないネットワーク
            }
        }
        foreach (var (from, data) in LanMessage.ReceiveAll(socket))
        {
            if (!LanMessage.TryReadReply(data, out var room)) continue;
            room.Address = from.Address.ToString();
            found[room.Address] = (room, now);
        }
        foreach (var address in found.Where(f => now - f.Value.time > Lifetime).Select(f => f.Key).ToArray()) found.Remove(address);
    }

    /// <summary>
    /// 呼びかける先。スマホがテザリングの親のときなど、255.255.255.255だけでは届かないことがあるので、
    /// それぞれのネットワークの全員あてにも送る。マスクが/24とは限らないので、実際のマスクから求める。
    /// 同じ宛先には1回だけ送る。
    /// </summary>
    static IEnumerable<IPAddress> Targets()
    {
        var sent = new HashSet<IPAddress> { IPAddress.Broadcast };
        yield return IPAddress.Broadcast;
        foreach (var (address, mask) in LocalAddresses())
        {
            var a = address.GetAddressBytes();
            var m = mask?.GetAddressBytes();
            var bytes = (byte[])a.Clone();
            for (int i = 0; i < 4; i++) bytes[i] = m == null ? (i == 3 ? (byte)255 : a[i]) : (byte)(a[i] | ~m[i]);
            var target = new IPAddress(bytes);
            if (sent.Add(target)) yield return target;
            // マスクが取れた場合も、昔ながらの末尾255にも念のため送る
            bytes = (byte[])a.Clone();
            bytes[3] = 255;
            var legacy = new IPAddress(bytes);
            if (sent.Add(legacy)) yield return legacy;
        }
    }

    /// <summary>この端末のアドレスとマスク。調べられない端末では空。</summary>
    static List<(IPAddress address, IPAddress mask)> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => (a.Address, MaskOf(a)))
                .ToList();
        }
        catch (Exception e) when (e is NetworkInformationException || e is NotSupportedException || e is NotImplementedException)
        {
            return new List<(IPAddress, IPAddress)>();
        }
    }

    static IPAddress MaskOf(UnicastIPAddressInformation info)
    {
        try { return info.IPv4Mask; }
        catch (Exception e) when (e is NotSupportedException || e is NotImplementedException) { return null; }
    }

    public void Dispose() => socket.Dispose();
}
