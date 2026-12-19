using System;
using System.IO;
using UnityEngine;

/// <summary>手側の1人の状態。一定の間隔で送る。届かなくても、次ので上書きされる。</summary>
public struct HandState
{
    public byte Id;
    /// <summary>送った端末の時計(秒)。</summary>
    public double Time;
    public Vector3 Position;
    public float Yaw;
    public Quaternion Gun;
    /// <summary>背の高さ。立っているときを1とした比率。</summary>
    public float Height;
    /// <summary>
    /// Hidingは、グー（隠れる動作）を出しているか。Concealedは、遮蔽物の裏で隠れきっているか。
    /// Exposedは、遮蔽物を壊されて、隠れきれずVRから必ず見える間か（だるまの目が疲れていても見える）。
    /// </summary>
    public bool Alive, Moving, Concealed, Hiding, Exposed;

    [Flags] enum Flag : byte { Alive = 1, Moving = 2, Concealed = 4, Hiding = 8, Exposed = 16 }

    public void Write(BinaryWriter w)
    {
        w.Write(Id);
        w.Write(Time);
        StateIO.Write(w, Position);
        w.Write(Yaw);
        StateIO.Write(w, Gun);
        w.Write(Height);
        w.Write((byte)((Alive ? Flag.Alive : 0) | (Moving ? Flag.Moving : 0) | (Concealed ? Flag.Concealed : 0)
            | (Hiding ? Flag.Hiding : 0) | (Exposed ? Flag.Exposed : 0)));
    }

    public static HandState Read(BinaryReader r)
    {
        var state = new HandState
        {
            Id = r.ReadByte(),
            Time = r.ReadDouble(),
            Position = StateIO.ReadVector(r),
            Yaw = r.ReadSingle(),
            Gun = StateIO.ReadQuaternion(r),
            Height = r.ReadSingle(),
        };
        var flags = (Flag)r.ReadByte();
        state.Alive = (flags & Flag.Alive) != 0;
        state.Moving = (flags & Flag.Moving) != 0;
        state.Concealed = (flags & Flag.Concealed) != 0;
        state.Hiding = (flags & Flag.Hiding) != 0;
        state.Exposed = (flags & Flag.Exposed) != 0;
        return state;
    }
}

/// <summary>だるま(VR)の状態。一定の間隔で送る。</summary>
public struct VRState
{
    /// <summary>送った端末の時計(秒)。</summary>
    public double Time;
    public Quaternion Head;
    public DarumaTurnController.TurnState Turn;
    public byte Ammo;
    /// <summary>バレている手側の人。プレイヤーIDの番号のビットが立つ。決めるのはVRの端末。</summary>
    public byte Revealed;
    /// <summary>見張りの持ち時間を使い切って、目が疲れているか（手側がほとんど見えない）。</summary>
    public bool Tired;
    /// <summary>
    /// だるまの視界(HUD)に出している値。0〜255で0〜1。ほかのPCで、だるまの目の映像(VRMirrorView)を出すのに使う。
    /// Watchは見張りの持ち時間の残り、Reloadは次の1発、Aimは撃てるようになるまで、Powerは強化弾。
    /// </summary>
    public byte Watch, Reload, Aim, Power;

    public static byte ToByte(float value01) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value01) * 255f);
    public static float FromByte(byte value) => value / 255f;

    public bool IsRevealed(byte id) => (Revealed & (1 << id)) != 0;

    public void Write(BinaryWriter w)
    {
        w.Write(Time);
        StateIO.Write(w, Head);
        w.Write((byte)Turn);
        w.Write(Ammo);
        w.Write(Revealed);
        w.Write(Tired);
        w.Write(Watch);
        w.Write(Reload);
        w.Write(Aim);
        w.Write(Power);
    }

    public static VRState Read(BinaryReader r) => new VRState
    {
        Time = r.ReadDouble(),
        Head = StateIO.ReadQuaternion(r),
        Turn = (DarumaTurnController.TurnState)r.ReadByte(),
        Ammo = r.ReadByte(),
        Revealed = r.ReadByte(),
        Tired = r.ReadBoolean(),
        Watch = r.ReadByte(),
        Reload = r.ReadByte(),
        Aim = r.ReadByte(),
        Power = r.ReadByte(),
    };
}

static class StateIO
{
    public static void Write(BinaryWriter w, Vector3 v)
    {
        w.Write(v.x);
        w.Write(v.y);
        w.Write(v.z);
    }

    public static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    public static void Write(BinaryWriter w, Quaternion q)
    {
        w.Write(q.x);
        w.Write(q.y);
        w.Write(q.z);
        w.Write(q.w);
    }

    public static Quaternion ReadQuaternion(BinaryReader r) =>
        new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
}
