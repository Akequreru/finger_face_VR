using System;

/// <summary>
/// 通信の送り受け。ゲームの処理はこれだけを見るので、通信の方法を変えてもほかを直さなくてよい。
/// 相手は番号(connection)で区別する。参加する側から見たホストも、番号1つ分の相手になる。
/// </summary>
public interface ITransport : IDisposable
{
    event Action<int> Connected;
    event Action<int> Disconnected;
    /// <summary>届いた中身。配列は使い回すことがあるので、呼ばれている間に読み切る。</summary>
    event Action<int, byte[]> Received;

    /// <summary>reliableなら、必ず順番どおりに届く。そうでなければ届かないことがあり、古いものは捨てられる。</summary>
    void Send(int connection, byte[] data, bool reliable);

    void Disconnect(int connection);

    /// <summary>毎フレーム呼ぶ。上のイベントはこの中で起きる。</summary>
    void Poll();
}
