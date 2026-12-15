using System;
using System.Collections.Generic;

/// <summary>部屋にいる1台の端末から見た部屋。ホストでも参加者でも、ゲームの処理は同じように使える。</summary>
public interface IOnlineRoom : IDisposable
{
    /// <summary>falseになったら、もう通信していない。</summary>
    bool IsOpen { get; }
    /// <summary>遊ぶもの。入る側は、入れてもらうまでだるま。</summary>
    OnlineMode Mode { get; }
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

    /// <summary>試合中の出来事が届いた。ホストには参加者からの報告が、参加者にはホストが決めたことが届く。</summary>
    event Action<GameEvent> EventReceived;
    /// <summary>試合の経過が届いた。ホストでは起きない。</summary>
    event Action<MatchScore> ScoreReceived;

    /// <summary>試合中の出来事を送る。参加者からはホストへ、ホストからは全員へ。</summary>
    void SendEvent(GameEvent e);
    /// <summary>この端末の手側の状態を、ほかの全員に送る。</summary>
    void SendHand(HandState state);
    /// <summary>この端末のVRの状態を、ほかの全員に送る。</summary>
    void SendVR(VRState state);

    /// <summary>毎フレーム呼ぶ。上のイベントはこの中で起きる。</summary>
    void Update();
}
