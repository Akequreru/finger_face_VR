using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 手側の画面のHUD(だるまさんがころんだのとき)。その人の画面(2人プレイなら左右の半分)に描く。
/// ・上の真ん中: ダルマの体力のバー
/// ・その真下: ダルマのアイコン(丸く切り取る)。こちらを向いている間は前の顔、後ろを向いている間は後ろ姿。
///   アイコン自体が視界ゲージ(見張りの持ち時間)で、減った分だけ上から暗くなり、無くなると灰色になる
/// ・その真下: ダルマの弾の残り。ない弾は灰色
/// ・左下: 自分の残機(人型)。その上に、少し小さく味方の残機
/// ・画面の端: だるまの視界に入っている間は赤く点滅(バレる直前ほど速く太く)。だるまから見えてしまう間は赤いままで、
///   残り時間に合わせて細く薄くなり、終わると消える(DisplayVRLink.State)
/// ・画面の真ん中: グーを出せば助かるときに、グーのマークが点滅する
/// ・照準: 遮蔽物を壊されて動けない間は灰色になり、まわりに減っていく点の円が出る(灰色の照準はHandAimDebugViewが描く)
/// ・左下の自分の人型: だるまから見えてしまう間は赤い縁、遮蔽物の裏で隠れきっている間は半透明
/// 左上のメニュー(ConfigMenu)と右上の照準合わせ(HandAimDebugView)は別の部品。
///
/// 配置・大きさ・色・アイコンは HandHudSettings(Assets/Resources/HandHudSettings.asset)で変える。
/// DisplayLives が自分で付ける。シーンにだるま(DarumaTurnController)がいなければ(ガンファイト)、何もしない。
/// 値は、この端末のだるまと残機から読む。オンラインでは OnlineMatch が DarumaSource と MembersSource を入れる。
/// </summary>
[RequireComponent(typeof(DisplayLives))]
public class HandHud : MonoBehaviour
{
    /// <summary>HUDに出すダルマの状態。</summary>
    public struct Daruma
    {
        /// <summary>こちら(フィールド)を向いているか。</summary>
        public bool Facing;
        /// <summary>目が疲れているか(視界ゲージを使い切った)。</summary>
        public bool Tired;
        /// <summary>視界ゲージ(見張りの持ち時間)の残り 0〜1。</summary>
        public float Watch;
        public int Ammo, MaxAmmo, Hp, MaxHp;
    }

    /// <summary>残機を出す手側の1人。</summary>
    public struct Member
    {
        /// <summary>この端末のキャラなら、そのキャラ。ほかの端末の人ならnull。</summary>
        public DisplayCharacter Character;
        public string Label;
        public Color Color;
        public int Lives, MaxLives;
    }

    /// <summary>この画面の人の状態(端の赤・グーのマーク・動けない間・自分の人型に使う)。</summary>
    public struct Self
    {
        public DisplayVRLink.Sight Sight;
        /// <summary>Watchedのとき、バレるまでの猶予のうち過ぎた割合(0〜1)。</summary>
        public float Progress;
        /// <summary>Seenのとき、見えてしまう時間の残りの割合(0〜1)。</summary>
        public float SeenLeft;
        /// <summary>グーを出して、見逃してもらえる状態か。</summary>
        public bool Hiding;
        /// <summary>グーのマークを出すか。</summary>
        public bool NeedsHide;
        /// <summary>動けない時間の残りの割合(0〜1)。0なら動ける。</summary>
        public float Stagger;
        /// <summary>遮蔽物の裏で隠れきっているか。</summary>
        public bool Concealed;
        /// <summary>照準の位置(画面の左下が0,0、右上が1,1)。手が映っていなければnull。</summary>
        public Vector2? Aim;
    }

    /// <summary>ダルマの状態を読む所。nullなら、このシーンのだるまから読む。オンラインではOnlineMatchが入れる。</summary>
    public static System.Func<Daruma?> DarumaSource;
    /// <summary>手側の全員(自分も入れる)。nullなら、この端末のキャラだけ。オンラインではOnlineMatchが入れる。</summary>
    public static System.Func<IEnumerable<Member>> MembersSource;

    /// <summary>画面に出ているHUDの数。MatchJudgeが、上の文字から体力を外すのに使う。</summary>
    public static int ShownCount => shown.Count;
    static readonly List<HandHud> shown = new List<HandHud>();

    DisplayCharacter character;
    DisplayLives lives;
    DisplaySpawn spawn;
    PlayerScreen screen;
    VRTarget target;
    DisplayVRLink link;
    HandAimReceiver receiver;
    DarumaTurnController turn;
    VRAttackController attack;
    VRHealth health;
    readonly List<Member> allies = new List<Member>();

    void Awake()
    {
        character = GetComponent<DisplayCharacter>();
        lives = GetComponent<DisplayLives>();
        spawn = GetComponent<DisplaySpawn>();
        screen = GetComponent<PlayerScreen>();
        target = GetComponent<VRTarget>();
        link = GetComponent<DisplayVRLink>();
        receiver = GetComponent<HandAimReceiver>();
        // オンラインでは、だるまを非アクティブにしてあるので、それも探す
        turn = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);
        if (turn == null)
        {
            enabled = false; // ガンファイトなど
            return;
        }
        attack = turn.GetComponent<VRAttackController>();
        health = FindAnyObjectByType<VRHealth>(FindObjectsInactive.Include);
        Prepare(HandHudSettings.Current);
    }

    /// <summary>灰色のアイコンを、描く前に作っておく(描いている途中に作ると、描く先がずれることがある)。</summary>
    public static void Prepare(HandHudSettings settings)
    {
        foreach (var texture in new[] { settings.Front, settings.Back })
        {
            Icon(texture, false, settings.iconCrop);
            Icon(texture, true, settings.iconCrop);
        }
    }

    void OnEnable() { if (turn != null && !shown.Contains(this)) shown.Add(this); }
    void OnDisable() => shown.Remove(this);

    void OnGUI()
    {
        if (Event.current.type == EventType.Layout) Prepare(HandHudSettings.Current); // アイコンを差し替えたとき
        if (ConfigMenu.IsOpen || MatchJudge.IsOver || Event.current.type != EventType.Repaint) return;
        GUI.depth = 1; // ほかの表示より奥
        var settings = HandHudSettings.Current;
        var area = PlayerScreen.AreaOf(screen);
        GUI.BeginGroup(area);
        var me = ReadSelf();
        DrawEdge(area.size, me, settings, screen != null ? screen.Index : 0);
        // 出撃位置を選ぶ間は、上に見出しが出るので、ダルマの表示は出さない
        var daruma = spawn != null && spawn.IsSelecting ? null : ReadDaruma();
        if (daruma != null) DrawDaruma(area.size, daruma.Value, settings);
        DrawLives(area.size, ReadMembers(out var self), self, settings, me);
        DrawFist(area.size, me, settings);
        DrawStagger(area.size, me, settings);
        GUI.EndGroup();
    }

    Self ReadSelf()
    {
        bool aiming = receiver != null && receiver.HasHand && !receiver.IsCalibrating && !receiver.IsCommandMode && !receiver.IsHideMode;
        var me = new Self
        {
            Stagger = character.IsAlive && !character.IsDuel && character.StaggerSeconds > 0f ? character.StaggerLeft / character.StaggerSeconds : 0f,
            Concealed = character.IsConcealed,
            Aim = aiming ? receiver.Aim : (Vector2?)null,
        };
        if (link == null) return me;
        me.Sight = link.State;
        me.Progress = link.WatchProgress;
        me.SeenLeft = link.SeenLeft;
        me.Hiding = link.IsHiding;
        me.NeedsHide = link.NeedsHide;
        return me;
    }

    Daruma? ReadDaruma()
    {
        if (DarumaSource != null) return DarumaSource();
        return new Daruma
        {
            Facing = turn.IsFacingField,
            Tired = turn.IsTired,
            Watch = turn.watchAllowance > 0f ? turn.WatchTimeLeft01 : 1f,
            Ammo = attack != null ? attack.Ammo : 0,
            MaxAmmo = attack != null && attack.UsesAmmo ? attack.maxAmmo : 0,
            Hp = health != null ? health.Hp : 0,
            MaxHp = health != null ? health.MaxHp : 0,
        };
    }

    /// <summary>味方を返し、自分をselfに入れる。</summary>
    List<Member> ReadMembers(out Member self)
    {
        self = new Member { Character = character, Color = ColorOf(this), Lives = lives.Lives, MaxLives = lives.MaxLives };
        allies.Clear();
        if (MembersSource != null)
        {
            foreach (var m in MembersSource())
                if (m.Character == character) self = m;
                else allies.Add(m);
            return allies;
        }
        foreach (var hud in shown)
        {
            int index = hud.screen != null ? hud.screen.Index : 0;
            var member = new Member
            {
                Character = hud.character, Label = $"P{index + 1}", Color = ColorOf(hud),
                Lives = hud.lives.Lives, MaxLives = hud.lives.MaxLives,
            };
            if (hud == this) self = member;
            else allies.Add(member);
        }
        return allies;
    }

    static Color ColorOf(HandHud hud) => hud.target != null ? hud.target.normalColor : HandHudSettings.Current.life;

    // ---------------------------------------------------------------- 描く(エディタの見本からも使う)

    /// <summary>体力のバー、アイコン、弾。sizeはその人の画面の大きさ(ピクセル)。</summary>
    public static void DrawDaruma(Vector2 size, Daruma d, HandHudSettings s)
    {
        float h = size.y, b = h * s.border;

        // 体力
        var bar = new Rect((size.x - size.x * s.healthWidth) / 2f, h * s.healthTop, size.x * s.healthWidth, h * s.healthHeight);
        Box(Grow(bar, b), s.outline, 0f);
        Box(bar, s.healthBack, 0f);
        float rate = d.MaxHp > 0 ? Mathf.Clamp01((float)d.Hp / d.MaxHp) : 0f;
        Box(new Rect(bar.x, bar.y, bar.width * rate, bar.height), s.health, 0f);
        if (!string.IsNullOrEmpty(s.healthFormat) && d.MaxHp > 0)
            Text(bar, string.Format(s.healthFormat, d.Hp, d.MaxHp), bar.height * 0.8f, s.healthText, TextAnchor.MiddleCenter);

        // アイコン(視界ゲージ)
        float side = h * s.iconSize;
        var icon = new Rect((size.x - side) / 2f, bar.yMax + b + h * s.iconGap, side, side);
        var source = d.Facing ? s.Front : s.Back;
        float watch = Mathf.Clamp01(d.Watch);
        bool empty = d.Tired || watch <= 0f;
        var texture = Icon(source, empty, s.iconCrop);
        if (texture != null)
        {
            Box(Grow(icon, b), s.outline, side / 2f + b); // 丸い縁
            var previous = GUI.color;
            if (empty)
            {
                GUI.color = s.iconEmpty;
                GUI.DrawTexture(icon, texture);
            }
            else
            {
                float drained = 1f - watch; // 上から減る
                GUI.color = s.iconDrained;
                GUI.DrawTextureWithTexCoords(new Rect(icon.x, icon.y, side, side * drained), texture, new Rect(0f, watch, 1f, drained));
                GUI.color = Color.white;
                GUI.DrawTextureWithTexCoords(new Rect(icon.x, icon.y + side * drained, side, side * watch), texture, new Rect(0f, 0f, 1f, watch));
                if (drained > 0f && s.iconDrainLine.a > 0f)
                {
                    // 境目の線は、円の中の幅だけ
                    float r = side / 2f, dy = side * drained - r, half = Mathf.Sqrt(Mathf.Max(0f, r * r - dy * dy));
                    Box(new Rect(icon.center.x - half, icon.y + side * drained - b * 0.5f, half * 2f, Mathf.Max(1f, b)), s.iconDrainLine, 0f);
                }
            }
            GUI.color = previous;
        }

        // 弾
        if (d.MaxAmmo <= 0) return;
        float markH = h * s.ammoSize, markW = markH * s.ammoAspect, step = markW + h * s.ammoSpacing;
        float x = (size.x - (step * d.MaxAmmo - h * s.ammoSpacing)) / 2f, y = icon.yMax + h * s.ammoGap;
        for (int i = 0; i < d.MaxAmmo; i++)
        {
            var mark = new Rect(x + step * i, y, markW, markH);
            var radius = new Vector4(markW * 0.5f, markW * 0.5f, markW * 0.15f, markW * 0.15f); // 弾の形(上が丸い)
            Box(Grow(mark, b), s.outline, radius + Vector4.one * b);
            Box(mark, i < d.Ammo ? s.ammo : s.ammoEmpty, radius);
        }
    }

    /// <summary>
    /// 画面の端の赤。Watchedは点滅(猶予が過ぎるほど速く太く、グー中はゆっくり細いまま)。
    /// Seenは赤いままで、見えてしまう時間の残りに合わせて細く薄くなる。
    /// </summary>
    /// <param name="player">何人目か。点滅の速さは人ごとに違うので、人ごとに数える</param>
    public static void DrawEdge(Vector2 size, Self me, HandHudSettings s, int player = 0)
    {
        if (me.Sight == DisplayVRLink.Sight.None) return;
        Color color;
        float width;
        if (me.Sight == DisplayVRLink.Sight.Seen)
        {
            float fade = Mathf.Lerp(s.edgeFadeTo, 1f, Mathf.Clamp01(me.SeenLeft));
            color = s.seenEdge;
            color.a *= fade;
            width = s.edgeWidth * fade;
        }
        else
        {
            float danger = me.Hiding ? 0f : Mathf.Clamp01(me.Progress);
            width = Mathf.Lerp(s.edgeWidth, s.edgeWidthMax, danger);
            // 速さを変えても点滅が飛ばないように、位相を積み上げる
            float hz = Mathf.Lerp(s.blinkSlow, s.blinkFast, danger);
            int i = Mathf.Clamp(player, 0, blinkPhase.Length - 1);
            float now = Time.realtimeSinceStartup;
            blinkPhase[i] += Mathf.Clamp(now - blinkTime[i], 0f, 0.1f) * hz;
            blinkTime[i] = now;
            color = s.watchedEdge;
            color.a *= 0.5f - 0.5f * Mathf.Cos(blinkPhase[i] * Mathf.PI * 2f);
        }
        if (edgeX == null) (edgeX, edgeY) = (Gradient(true), Gradient(false));
        float w = size.y * width;
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, w, size.y), edgeX, new Rect(0f, 0f, 1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(size.x - w, 0f, w, size.y), edgeX, new Rect(1f, 0f, -1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, size.x, w), edgeY, new Rect(0f, 0f, 1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(0f, size.y - w, size.x, w), edgeY, new Rect(0f, 1f, 1f, -1f));
        GUI.color = previous;
    }
    static readonly float[] blinkPhase = new float[4], blinkTime = new float[4];
    static Texture2D edgeX, edgeY;

    /// <summary>端が濃く、内側へ薄くなる帯。horizontalなら左端(u=0)が濃い。でなければ上端(v=1)が濃い。</summary>
    static Texture2D Gradient(bool horizontal)
    {
        const int n = 64;
        var texture = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n];
        for (int i = 0; i < n; i++)
        {
            float t = horizontal ? 1f - i / (n - 1f) : i / (n - 1f);
            pixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(t * t * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    /// <summary>左下の残機。いちばん下が自分、その上に味方を1人1行。</summary>
    public static void DrawLives(Vector2 size, IList<Member> allies, Member self, HandHudSettings s, Self me = default)
    {
        float h = size.y, x = h * s.livesLeft, bottom = size.y - h * s.livesBottom;
        float selfH = h * s.selfLifeSize;
        LifeRow(x, bottom - selfH, selfH, self, s, me.Sight == DisplayVRLink.Sight.Seen, me.Concealed);
        float y = bottom - selfH - h * (s.allyGap - s.rowGap), allyH = selfH * s.allyScale;
        foreach (var ally in allies)
        {
            y -= h * s.rowGap + allyH;
            LifeRow(x, y, allyH, ally, s);
        }
    }

    /// <param name="seen">だるまから見えてしまう間か(赤い縁)。自分の行だけ</param>
    /// <param name="concealed">隠れきっているか(半透明)。自分の行だけ</param>
    static void LifeRow(float x, float y, float height, Member m, HandHudSettings s, bool seen = false, bool concealed = false)
    {
        var previous = GUI.color;
        float alpha = (m.Lives <= 0 ? s.eliminatedAlpha : 1f) * (concealed ? s.concealedAlpha : 1f);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        float width = height * 0.7f, step = width + height * s.lifeSpacing;
        var outline = seen ? s.selfSeenOutline : s.outline;
        float border = height * (seen ? s.selfSeenBorder : 0.06f);
        for (int i = 0; i < m.MaxLives; i++)
            Person(new Rect(x + step * i, y, width, height), i < m.Lives ? m.Color : s.lifeEmpty, outline, border);
        if (s.showLabels && !string.IsNullOrEmpty(m.Label))
            Text(new Rect(x + step * m.MaxLives, y, height * 2f, height), m.Label, height * 0.5f, m.Color, TextAnchor.MiddleLeft);
        GUI.color = previous;
    }

    /// <summary>グーを出せば助かるときに、画面の真ん中でグーのマークを点滅させる。</summary>
    public static void DrawFist(Vector2 size, Self me, HandHudSettings s)
    {
        if (!me.NeedsHide) return;
        float side = size.y * s.fistSize;
        var r = new Rect((size.x - side) / 2f, size.y * s.fistY - side / 2f, side, side);
        var previous = GUI.color;
        float blink = 0.5f + 0.5f * Mathf.Cos(Time.realtimeSinceStartup * s.fistBlink * Mathf.PI * 2f);
        GUI.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.35f, 1f, blink));
        if (s.fistIcon != null)
        {
            GUI.color *= s.fist;
            GUI.DrawTexture(r, s.fistIcon, ScaleMode.ScaleToFit);
        }
        else Fist(r, s.fist, s.outline, side * 0.035f);
        GUI.color = previous;
    }

    /// <summary>
    /// 絵がないときのグー。正面から見た握りこぶし: 上に指4本の丸い節、その下に手の甲、手前を横切る親指。
    /// </summary>
    static void Fist(Rect r, Color color, Color outline, float border)
    {
        Rect Part(float x, float y, float w, float h) => new Rect(r.x + r.width * x, r.y + r.height * y, r.width * w, r.height * h);
        var palm = Part(0.14f, 0.3f, 0.72f, 0.6f);
        var thumb = Part(0.1f, 0.5f, 0.52f, 0.17f);
        float palmRadius = r.width * 0.16f, thumbRadius = thumb.height / 2f;
        var fingers = new Rect[4];
        for (int i = 0; i < 4; i++) fingers[i] = Part(0.14f + i * 0.18f, 0.12f, 0.18f, 0.32f);
        float fingerRadius = fingers[0].width / 2f;

        // 先に縁をまとめて描いてから、中を塗る。指どうしの境目と親指の縁は、あとから描いて線にする
        Box(Grow(palm, border), outline, palmRadius + border);
        foreach (var finger in fingers) Box(Grow(finger, border), outline, fingerRadius + border);
        Box(palm, color, palmRadius);
        foreach (var finger in fingers)
        {
            Box(Grow(finger, border * 0.5f), outline, fingerRadius + border * 0.5f);
            Box(finger, color, fingerRadius);
        }
        Box(new Rect(palm.x, fingers[0].center.y, palm.width, palm.yMax - fingers[0].center.y - palmRadius), color, 0f); // 指の下半分を手の甲につなぐ
        Box(Grow(thumb, border), outline, thumbRadius + border);
        Box(thumb, color, thumbRadius);
    }

    /// <summary>動けない間、照準のまわりに点を円に並べる。残りの時間の分だけ点が残り、時計回りに消えていく。</summary>
    public static void DrawStagger(Vector2 size, Self me, HandHudSettings s)
    {
        if (me.Stagger <= 0f || me.Aim == null || s.staggerRingDots <= 0) return;
        var aim = me.Aim.Value;
        var center = new Vector2(aim.x * size.x, (1f - aim.y) * size.y);
        float radius = size.y * s.staggerRingRadius, dot = size.y * s.staggerRingDotSize;
        int shown = Mathf.CeilToInt(s.staggerRingDots * Mathf.Clamp01(me.Stagger));
        for (int i = 0; i < shown; i++)
        {
            // 真上から時計回りに並べ、最後の方(真上の左)から消える
            float angle = Mathf.PI * 2f * i / s.staggerRingDots;
            var p = center + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * radius;
            var r = new Rect(p.x - dot / 2f, p.y - dot / 2f, dot, dot);
            Box(Grow(r, dot * 0.25f), s.outline, dot * 0.75f);
            Box(r, s.staggerRing, dot / 2f);
        }
    }

    /// <summary>
    /// HUDと同じ見た目のボタン(左上のメニューと、右上の照準合わせ)。rはピクセル。クリックされたらtrue。
    /// aimedなら縁が黄色になる。progress(0〜1)は、狙い続けて押すまでの下のバー。textは&lt;size&gt;が使える。
    /// </summary>
    public static bool Button(Rect r, string text, bool aimed, float progress, float fontSize, HandHudSettings s)
    {
        bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
        float b = Mathf.Max(1f, r.height * 0.06f), radius = r.height * s.buttonRadius;
        Box(Grow(r, b), aimed ? s.buttonAimedOutline : s.outline, radius + b);
        Box(r, aimed ? s.buttonAimed : s.buttonBack, radius);
        if (progress > 0f)
        {
            float bar = r.height * 0.16f, inset = radius * 0.5f;
            Box(new Rect(r.x + inset, r.yMax - bar - b, (r.width - inset * 2f) * Mathf.Clamp01(progress), bar), s.buttonHold, bar / 2f);
        }
        Text(r, text, fontSize, s.buttonText, TextAnchor.MiddleCenter);
        return clicked;
    }

    /// <summary>人型。丸い頭と、上の角が丸い胴。</summary>
    static void Person(Rect r, Color color, Color outline, float border)
    {
        float d = r.height * 0.42f;
        var head = new Rect(r.center.x - d / 2f, r.y, d, d);
        var body = new Rect(r.x, r.y + r.height * 0.47f, r.width, r.height * 0.53f);
        var bodyRadius = new Vector4(r.width * 0.45f, r.width * 0.45f, r.width * 0.1f, r.width * 0.1f);
        Box(Grow(head, border), outline, d / 2f + border);
        Box(Grow(body, border), outline, bodyRadius + Vector4.one * border);
        Box(head, color, d / 2f);
        Box(body, color, bodyRadius);
    }

    static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

    static void Box(Rect r, Color color, float radius) => Box(r, color, Vector4.one * radius);

    // 色を渡すDrawTextureは、GUI.colorをかけないので、ここでかける(脱落した人の行を薄くする)
    static void Box(Rect r, Color color, Vector4 radius) =>
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color * GUI.color, Vector4.zero, radius);

    static void Text(Rect r, string text, float fontSize, Color color, TextAnchor anchor)
    {
        var style = new GUIStyle(GUI.skin.label) { alignment = anchor, fontSize = Mathf.Max(1, Mathf.RoundToInt(fontSize)), fontStyle = FontStyle.Bold, richText = true };
        float shadow = Mathf.Max(1f, fontSize * 0.08f);
        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f * color.a); // GUI.Labelは、GUI.colorを自分でかける
        GUI.Label(new Rect(r.x + shadow, r.y + shadow, r.width, r.height), text, style);
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }

    // ---------------------------------------------------------------- 丸く切り取ったアイコン

    static readonly Dictionary<(Texture2D, bool), (float crop, Texture2D image)> icons = new Dictionary<(Texture2D, bool), (float, Texture2D)>();
    const int IconPixels = 512;

    /// <summary>
    /// textureの真ん中を丸く切り取った物。grayなら灰色にする。cropは円の直径(元の画像の幅に対する比率)。
    /// 画像の読み書きを許していなくても作れるように、一度描いてから読む。
    /// </summary>
    public static Texture2D Icon(Texture2D texture, bool gray, float crop)
    {
        if (texture == null) return null;
        crop = Mathf.Clamp(crop, 0.1f, 1f);
        if (icons.TryGetValue((texture, gray), out var made) && made.image != null)
        {
            if (Mathf.Approximately(made.crop, crop)) return made.image;
            DestroyImmediate(made.image);
        }
        var rt = RenderTexture.GetTemporary(IconPixels, IconPixels, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var active = RenderTexture.active;
        Graphics.Blit(texture, rt, new Vector2(crop, crop), new Vector2((1f - crop) / 2f, (1f - crop) / 2f));
        RenderTexture.active = rt;
        var image = new Texture2D(IconPixels, IconPixels, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        image.ReadPixels(new Rect(0, 0, IconPixels, IconPixels), 0, 0);
        RenderTexture.active = active;
        RenderTexture.ReleaseTemporary(rt);
        var pixels = image.GetPixels32();
        float radius = IconPixels / 2f;
        for (int y = 0; y < IconPixels; y++)
            for (int x = 0; x < IconPixels; x++)
            {
                int i = y * IconPixels + x;
                var p = pixels[i];
                if (gray)
                {
                    byte l = (byte)Mathf.Clamp(Mathf.RoundToInt(p.r * 0.299f + p.g * 0.587f + p.b * 0.114f), 0, 255);
                    p = new Color32(l, l, l, p.a);
                }
                float distance = new Vector2(x + 0.5f - radius, y + 0.5f - radius).magnitude;
                p.a = (byte)(p.a * Mathf.Clamp01(radius - distance)); // 円の外は透明。縁は1ピクセルでなめらかに
                pixels[i] = p;
            }
        image.SetPixels32(pixels);
        image.Apply(false, true);
        icons[(texture, gray)] = (crop, image);
        return image;
    }
}
