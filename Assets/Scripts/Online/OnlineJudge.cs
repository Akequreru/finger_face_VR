using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// ホストだけが持つ審判。届いた知らせを確かめて、出撃・残機・だるまのHP・勝敗を決める。
/// 当たったかどうかは、撃った側の報告を信じる。
/// </summary>
public class OnlineJudge
{
    /// <summary>隠れきってからこの秒数を過ぎていたら、撃たれても無効にする。短いと隠れる側が有利になる。</summary>
    const double HiddenGrace = 0.2;

    public struct Rules
    {
        public int Lives, VRHp;
        public float TimeLimit;
        /// <summary>出撃位置。遮蔽物の番号の順。</summary>
        public Vector3[] Spots;
        /// <summary>出撃位置からこの距離以内にほかの人がいたら、そこには出られない。</summary>
        public float TakenRadius;
        public Func<Vector3, bool> IsGoal;
    }

    class Player
    {
        public int lives;
        public bool alive;
        public Vector3 position;
        public double? hiddenSince;
    }

    readonly Rules rules;
    readonly Dictionary<byte, Player> players;
    MatchScore score;

    public MatchScore Score => score;
    public bool IsOver { get; private set; }

    /// <summary>全員に知らせる出来事。</summary>
    public event Action<GameEvent> Decided;

    public OnlineJudge(Rules rules, IEnumerable<byte> hands)
    {
        this.rules = rules;
        players = hands.ToDictionary(id => id, id => new Player { lives = rules.Lives });
        score = new MatchScore { Remaining = rules.TimeLimit, VRHp = (ushort)rules.VRHp };
    }

    /// <summary>手側の今の状態を知らせる。nowは秒。</summary>
    public void Observe(HandState state, double now)
    {
        if (IsOver || !state.Alive || !players.TryGetValue(state.Id, out var player) || !player.alive) return;
        player.position = state.Position;
        if (!state.Concealed) player.hiddenSince = null;
        else if (player.hiddenSince == null) player.hiddenSince = now;
        if (rules.IsGoal(state.Position)) Finish(OverReason.Goal, state.Id);
    }

    /// <summary>頼まれたこと・知らされたことを確かめて、正しければ全員に知らせる。</summary>
    public void Handle(GameEvent e, double now)
    {
        if (IsOver) return;
        // だるまが撃った弾と、だるまの弾が遮蔽物に当たったこと。確かめずに回す。Idは手側の人ではない
        if (e.Type == GameEventType.VRFired || e.Type == GameEventType.CoverHit)
        {
            Decided?.Invoke(e);
            return;
        }
        if (!players.TryGetValue(e.Id, out var player)) return;
        switch (e.Type)
        {
            case GameEventType.SpawnRequest:
                if (player.alive || player.lives <= 0 || e.Value >= rules.Spots.Length || IsTaken(e.Id, rules.Spots[e.Value])) return;
                player.alive = true;
                player.position = rules.Spots[e.Value];
                player.hiddenSince = null;
                score.Started = true;
                Decided?.Invoke(new GameEvent(GameEventType.Spawned, e.Id, e.Value));
                break;
            case GameEventType.Shot:
                if (player.alive) Decided?.Invoke(e);
                break;
            case GameEventType.HitVR: // 撃った後にやられても、飛んでいた弾は有効
                if (--score.VRHp == 0) Finish(OverReason.VRDown);
                break;
            case GameEventType.VRShot:
                if (!player.alive || now - player.hiddenSince > HiddenGrace) return;
                player.alive = false;
                player.lives--;
                Decided?.Invoke(new GameEvent(GameEventType.Killed, e.Id, (byte)player.lives));
                FinishIfEliminated();
                break;
        }
    }

    bool IsTaken(byte id, Vector3 spot) => players.Any(p =>
    {
        var offset = p.Value.position - spot;
        offset.y = 0f;
        return p.Key != id && p.Value.alive && offset.magnitude < rules.TakenRadius;
    });

    /// <summary>時間を進める。残り時間は、最初の1人が出撃してから減る。</summary>
    public void Tick(float seconds)
    {
        if (IsOver || !score.Started) return;
        score.Remaining = Mathf.Max(0f, score.Remaining - seconds);
        if (score.Remaining <= 0f) Finish(OverReason.TimeUp);
    }

    /// <summary>今いる手側の人を知らせる。いなくなった人は外す。</summary>
    public void KeepOnly(IEnumerable<byte> present)
    {
        var gone = players.Keys.Except(present).ToArray();
        if (IsOver || gone.Length == 0) return;
        foreach (byte id in gone) players.Remove(id);
        FinishIfEliminated();
    }

    public void VRLeft()
    {
        if (!IsOver) Finish(OverReason.VRLeft);
    }

    void FinishIfEliminated()
    {
        if (players.Values.All(p => p.lives <= 0)) Finish(OverReason.Eliminated);
    }

    void Finish(OverReason reason, byte id = 0)
    {
        IsOver = true;
        Decided?.Invoke(new GameEvent(GameEventType.Over, id, (byte)reason));
    }
}
