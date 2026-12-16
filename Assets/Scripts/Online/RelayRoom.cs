using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

/// <summary>
/// Unity Relay(インターネット越しの中継)のサービスとのやり取り。部屋コードの発行と、コードからの接続をする。
/// うまくいかなければ、画面に出せる文のInvalidOperationExceptionを投げる。
/// </summary>
public static class RelayRoom
{
    const int MaxConnections = 8; // 手側PCは4台まで。断る相手が少しの間つながる分の余裕を持たせる
    const string Protocol = "dtls"; // 暗号化したUDP

    static Task signingIn;

    /// <summary>中継サーバーに場所を取って、部屋コードをもらう。</summary>
    public static Task<(UnityTransportLink link, string code)> Host() => Run(async () =>
    {
        var allocation = await RelayService.Instance.CreateAllocationAsync(MaxConnections); // 一番近い地域が選ばれる
        string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
        Debug.Log($"中継サーバーの地域: {allocation.Region}");
        return (UnityTransportLink.HostRelay(allocation.ToRelayServerData(Protocol)), code);
    });

    /// <summary>部屋コードの部屋につなぎ始める。</summary>
    public static Task<UnityTransportLink> Join(string code, int simulatedRoundTripMs = 0) => Run(async () =>
    {
        code = code.Trim().ToUpperInvariant();
        if (code == "") throw new InvalidOperationException("部屋コードを入れてください");
        var allocation = await RelayService.Instance.JoinAllocationAsync(code);
        return UnityTransportLink.JoinRelay(allocation.ToRelayServerData(Protocol), simulatedRoundTripMs);
    });

    static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try
        {
            // 前に失敗していたら、やり直す
            if (signingIn == null || signingIn.IsFaulted || signingIn.IsCanceled) signingIn = SignIn();
            await signingIn;
            return await action();
        }
        catch (Exception e) when (e is RequestFailedException || e is ServicesInitializationException)
        {
            Debug.LogWarning(e);
            throw new InvalidOperationException(Describe(e), e);
        }
    }

    /// <summary>名前もパスワードも使わない、その場かぎりの参加者として入る。</summary>
    static async Task SignIn()
    {
        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    static string Describe(Exception e)
    {
        if (e is RelayServiceException relay)
            switch (relay.Reason)
            {
                case RelayExceptionReason.JoinCodeNotFound:
                case RelayExceptionReason.InvalidRequest:
                case RelayExceptionReason.InvalidArgument:
                    return "その部屋コードの部屋は見つかりません";
                case RelayExceptionReason.NetworkError:
                    return "インターネットにつながりません";
            }
        if (e is RequestFailedException { ErrorCode: CommonErrorCodes.TransportError }) return "インターネットにつながりません";
        return $"中継サービスを使えません: {e.Message}";
    }
}

/// <summary>部屋を持つ側の、離れた場所からの入口。VRがつながったら部屋コードを取り、使えなくなったら取り直す。</summary>
public class RelayEntrance : IDisposable
{
    readonly HostTransport transport;
    UnityTransportLink link;
    bool busy, disposed;

    /// <summary>まだなければnull。</summary>
    public string Code { get; private set; }
    /// <summary>取れなかった理由。うまくいっていればnull。</summary>
    public string Error { get; private set; }

    public RelayEntrance(HostTransport transport) => this.transport = transport;

    /// <summary>毎フレーム呼ぶ。</summary>
    public void Update(bool hasVR)
    {
        if (link != null && link.IsRelayLost) // 回線が切れていた間に、中継サーバーの場所を失った
        {
            transport.Remove(link);
            (link, Code) = (null, null);
        }
        if (hasVR && link == null && !busy && Error == null) Open();
    }

    /// <summary>取れなかったとき、もう一度試す。</summary>
    public void Retry() => Error = null;

    async void Open()
    {
        busy = true;
        try
        {
            var (opened, code) = await RelayRoom.Host();
            if (disposed) // 待っている間に部屋を閉じた
            {
                opened.Dispose();
                return;
            }
            (link, Code) = (opened, code);
            transport.Add(opened);
        }
        catch (InvalidOperationException e) { Error = e.Message; }
        finally { busy = false; }
    }

    /// <summary>通信そのものは、HostTransportが閉じる。</summary>
    public void Dispose() => disposed = true;
}
