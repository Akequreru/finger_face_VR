using System;
using System.Collections.Generic;

/// <summary>部屋にいる1台の端末から見た部屋。ホストでも参加者でも、ゲームの処理は同じように使える。</summary>
public interface IOnlineRoom : IDisposable
{
    /// <summary>falseになったら、もう通信していない。</summary>
    bool IsOpen { get; }
    /// <summary>この端末のプレイヤーID。</summary>
    byte[] Ids { get; }
    /// <summary>部屋にいる全員。この端末の人も含む。</summary>
    List<OnlinePlayer> Players { get; }

    /// <summary>試合が始まった。</summary>
    event Action Started;
    /// <summary>ほかの端末の手側の状態が届いた。</summary>
    event Action<HandState> HandReceived;
    /// <summary>ほかの端末のVRの状態が届いた。</summary>
    event Action<VRState> VRReceived;

    /// <summary>この端末の手側の状態を、ほかの全員に送る。</summary>
    void SendHand(HandState state);
    /// <summary>この端末のVRの状態を、ほかの全員に送る。</summary>
    void SendVR(VRState state);

    /// <summary>毎フレーム呼ぶ。上のイベントはこの中で起きる。</summary>
    void Update();
}
