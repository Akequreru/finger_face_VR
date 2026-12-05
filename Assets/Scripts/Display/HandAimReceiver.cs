using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

/// <summary>
/// Tools/hand_tracking/hand_aim.py からのUDPを受け取る。
/// 座標はビューポート座標(左下が0,0)に直して公開するので、Camera.ViewportPointToRay にそのまま渡せる。
/// </summary>
public class HandAimReceiver : MonoBehaviour
{
    [SerializeField] int port = 5005;
    [SerializeField] float timeoutSeconds = 0.5f;

    public bool HasHand { get; private set; }
    public Vector2 Aim { get; private set; } = new Vector2(0.5f, 0.5f);

    /// <summary>発射されたとき。引数は着弾点(ビューポート座標)。</summary>
    public event Action<Vector2> Fired;

    [Serializable]
    class Packet
    {
        public int session;
        public bool hasHand;
        public float aimX, aimY;
        public int fireCount;
        public float fireX, fireY;
    }

    UdpClient client;
    int session;
    int fireCount;
    float lastReceived;

    void OnEnable()
    {
        session = 0;
        try
        {
            client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        }
        catch (SocketException e)
        {
            Debug.LogError($"HandAimReceiver: ポート{port}を開けません: {e.Message}", this);
        }
    }

    void OnDisable()
    {
        client?.Close();
        client = null;
        HasHand = false;
    }

    void Update()
    {
        if (client == null) return;

        while (client.Available > 0)
        {
            Packet packet;
            try
            {
                var from = new IPEndPoint(IPAddress.Any, 0);
                packet = JsonUtility.FromJson<Packet>(Encoding.UTF8.GetString(client.Receive(ref from)));
            }
            catch (Exception e) when (e is SocketException || e is ArgumentException)
            {
                Debug.LogWarning($"HandAimReceiver: 受信に失敗: {e.Message}", this);
                break;
            }
            if (packet != null) Apply(packet);
        }

        if (Time.unscaledTime - lastReceived > timeoutSeconds) HasHand = false;
    }

    void Apply(Packet p)
    {
        lastReceived = Time.unscaledTime;
        HasHand = p.hasHand;
        Aim = new Vector2(p.aimX, 1f - p.aimY);

        // 接続直後やPython再起動直後は、過去の発射数を取り込むだけにする
        if (p.session != session)
        {
            session = p.session;
            fireCount = p.fireCount;
        }
        else if (p.fireCount > fireCount)
        {
            fireCount = p.fireCount;
            Fired?.Invoke(new Vector2(p.fireX, 1f - p.fireY));
        }
    }
}
