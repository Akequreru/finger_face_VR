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
    public bool Alive, Moving, Concealed;

    [Flags] enum Flag : byte { Alive = 1, Moving = 2, Concealed = 4 }

    public void Write(BinaryWriter w)
    {
        w.Write(Id);
        w.Write(Time);
        StateIO.Write(w, Position);
        w.Write(Yaw);
        StateIO.Write(w, Gun);
        w.Write(Height);
        w.Write((byte)((Alive ? Flag.Alive : 0) | (Moving ? Flag.Moving : 0) | (Concealed ? Flag.Concealed : 0)));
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

    public void Write(BinaryWriter w)
    {
        w.Write(Time);
        StateIO.Write(w, Head);
        w.Write((byte)Turn);
        w.Write(Ammo);
    }

    public static VRState Read(BinaryReader r) => new VRState
    {
        Time = r.ReadDouble(),
        Head = StateIO.ReadQuaternion(r),
        Turn = (DarumaTurnController.TurnState)r.ReadByte(),
        Ammo = r.ReadByte(),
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
