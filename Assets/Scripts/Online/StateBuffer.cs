using System.Collections.Generic;

/// <summary>
/// 届いた状態をためて、少し前の時点の様子を取り出す。
/// 届く間隔がばらついても、前後の2つの間をつないでなめらかに動かせる。
/// </summary>
public class StateBuffer<T>
{
    public const double Delay = 0.1; // どれだけ前の様子を見せるか(秒)。送る間隔の2回分

    readonly List<(double time, T state)> items = new List<(double, T)>();
    double offset; // この端末の時計 - 送った端末の時計(届くまでの時間を含む)

    public bool IsEmpty => items.Count == 0;
    public T Latest => items[items.Count - 1].state;

    /// <summary>timeは送った端末の時計、nowはこの端末の時計。</summary>
    public void Add(double time, T state, double now)
    {
        double measured = now - time;
        if (IsEmpty) offset = measured;
        else
        {
            if (time <= items[items.Count - 1].time) return;
            // 一番早く届いたものに合わせる。遅れが本当に増えたときは、少しずつ追いかける
            offset = measured < offset ? measured : offset + (measured - offset) * 0.05;
        }
        items.Add((time, state));
    }

    /// <summary>見せる時点の前後の状態と、その間のどこか(0〜1)。空のときは呼ばない。</summary>
    public (T from, T to, float rate) Sample(double now)
    {
        double time = now - offset - Delay;
        while (items.Count >= 2 && items[1].time <= time) items.RemoveAt(0);
        var from = items[0];
        if (items.Count == 1 || time <= from.time) return (from.state, from.state, 0f);
        var to = items[1];
        return (from.state, to.state, (float)((time - from.time) / (to.time - from.time)));
    }
}
