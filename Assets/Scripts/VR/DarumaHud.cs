using System.Collections.Generic;
using UnityEngine;

/// <summary>だるまの弾の種類。HUDの弾の色が変わる。</summary>
public enum BulletKind { Normal, Power }

/// <summary>
/// だるまさんがころんだの、だるまの視界のHUD。どれも黒い縁を付けて、濃い色で描く。
/// ・上の真ん中：だるまの体力のバー。左下に残りの体力の数字
/// ・照準のまわり：見張りの持ち時間(視界ゲージ)。狙える範囲の薄い円のすぐ外の、左半分の青い半円。減ると上から欠けていく。
///   使い切ると灰色(目が疲れて、手側がほとんど見えない)。watchUnderHealthなら、体力のバーの真下に横長で出す
/// ・左下：手側の残機。1人1行で人型を並べ、右端にP1などの名前。減った分は灰色、脱落した人は行ごと暗くする
/// ・照準のすぐ下：残りの弾を横一列に。ある弾は黄色(強化弾を撃てるときはその色)、ない弾は灰色
/// ・その下：次の1発がたまるまでのバー(背中を向けている間にたまる)
/// 照準(GazeReticle)、バレた人の方向の三角(OffscreenTargetIndicator)、視界の端の色(VRVignette)は別の部品。VRVignetteはここで付ける。
///
/// 値は公開のプロパティとメソッドで入れられる。bindGameがオンなら、毎フレームゲームから読んで入れる
/// (残機は、SetPlayerを呼んだ後は呼んだ側が入れる。オンラインではOnlineMatchが入れる)。
/// VRでは画面に重ねるUIが使えないので、頭の子に置いたメッシュと文字で描く。
///
/// 体力・弾・残機の位置と大きさは、頭の子の「HUD Layout」の下にある目印(HUD 体力 / HUD 弾 / HUD 残機)で決める。
/// Sceneビューで目印を動かす・拡大縮小すると、その場でGameビューの表示が変わる(再生していなくても見本を出す)。
/// 目印の位置は、体力と弾は真ん中、残機は表の左上。目印がなければ、下の「配置」の値で作る。
/// </summary>
[ExecuteAlways]
public class DarumaHud : MonoBehaviour
{
    public DarumaTurnController turn;
    public VRAttackController attack;

    [Tooltip("オンなら、体力・視界・弾・残機をゲームから読んで表示する。オフなら、スクリプトから入れた値だけを出す")]
    public bool bindGame = true;

    [Header("最大値（bindGameがオンなら、ゲームの値で上書きされる）")]
    [Min(0)] public int maxAmmo = 5;
    [Min(1)] public int maxLives = 3;
    [Tooltip("残機を出す人数の上限(行の数)")]
    [Min(1)] public int maxRows = 4;

    [Header("配置（頭のローカル座標で、distanceの所に置いたときの位置と大きさ。視界の中央が0）")]
    public float hudDistance = 1f;
    [Tooltip("縁の太さ")]
    public float border = 0.006f;
    public Vector2 healthCenter = new Vector2(0f, 0.40f);
    public Vector2 healthSize = new Vector2(0.56f, 0.04f);
    [Tooltip("体力の数字の高さ(体力の目印の縦の拡大率がかかる)。0なら出さない")]
    public float healthTextHeight = 0.04f;
    [Tooltip("体力の数字の書き方。{0}が残り、{1}が最大")]
    public string healthFormat = "{0}";
    [Tooltip("オンなら視界ゲージを体力のバーの真下に横長で出す。オフなら照準のまわりの左半分の半円")]
    public bool watchUnderHealth = false;
    [Tooltip("turnがないときの、狙える範囲の角度(度)。半円はこの円のすぐ外に出す")]
    public float aimAngle = 5f;
    [Tooltip("横長のときの視界ゲージの高さ")]
    public float watchHeight = 0.02f;
    [Tooltip("半円のときの太さ")]
    public float watchArcThickness = 0.012f;
    [Tooltip("半円と、狙える範囲の円(GazeAimer.aimAngle)とのすき間")]
    public float watchArcGap = 0.008f;
    [Tooltip("弾の列の中心の高さ(照準の下)")]
    public float ammoRowY = -0.17f;
    public Vector2 ammoIconSize = new Vector2(0.03f, 0.05f);
    public float ammoSpacing = 0.05f;
    [Tooltip("次の1発のバーの高さ(弾の列の真下に置く)")]
    public float reloadHeight = 0.014f;
    [Tooltip("残機の表の左上")]
    public Vector2 livesTopLeft = new Vector2(-0.62f, -0.2f);
    [Tooltip("人型1つの高さ。幅はこの0.7倍")]
    public float lifeIconSize = 0.045f;
    public float lifeSpacing = 0.045f;
    public float rowSpacing = 0.062f;

    [Header("色は Assets/Resources/VRHudColors にまとめてある(メニュー Tools/VR/HUDの色)")]
    [Tooltip("脱落した人の行の暗さ")]
    [Range(0f, 1f)] public float eliminatedAlpha = 0.35f;

    static VRHudColors C => VRHudColors.Current;

    /// <summary>体力の割合(0〜1)。</summary>
    public float Health { get; set; } = 1f;
    /// <summary>残りの体力の数字。負なら数字を出さない。</summary>
    public int HealthValue { get; set; } = -1;
    /// <summary>体力の最大。healthFormatの{1}に入る。</summary>
    public int MaxHealth { get; set; }
    /// <summary>見張りの持ち時間の残りの割合(0〜1)。負なら視界ゲージを出さない(だるまさんがころんだでないとき)。</summary>
    public float Watch { get; set; } = 1f;
    /// <summary>目が疲れているか。視界ゲージが灰色になる。</summary>
    public bool Tired { get; set; }
    /// <summary>残りの弾の数(0〜maxAmmo)。</summary>
    public int Ammo { get; set; } = 5;
    /// <summary>次の1発がたまるまでの割合(0〜1)。0なら出さない。</summary>
    public float Reload { get; set; }
    /// <summary>次に撃つ弾の種類。</summary>
    public BulletKind Kind { get; set; }

    class Row { public string label; public Color color; public int lives; public TextMesh text; }
    readonly List<Row> rows = new List<Row>();
    bool livesFromScript; // SetPlayerが呼ばれたら、ゲームから残機を読まない

    /// <summary>row行目(0から)の人を決める。labelは右端の名前(P1など)、colorはその色。残機は最大で始まる。</summary>
    public void SetPlayer(int row, string label, Color color)
    {
        livesFromScript = true;
        if (row < 0 || row >= maxRows) return;
        while (rows.Count <= row) rows.Add(new Row { label = "", color = Color.white, lives = maxLives });
        rows[row].label = label;
        rows[row].color = color;
    }

    /// <summary>row行目の人の残機。0で脱落。</summary>
    public void SetLives(int row, int lives)
    {
        if (row >= 0 && row < rows.Count) rows[row].lives = Mathf.Clamp(lives, 0, maxLives);
    }

    /// <summary>残機を出す人を消す。</summary>
    public void ClearPlayers()
    {
        foreach (var row in rows) if (row.text != null) Kill(row.text.gameObject);
        rows.Clear();
    }

    // 目印から求めた、今の配置
    (Vector2 center, Vector2 size) hp;
    (Vector2 center, Vector2 icon, float spacing, float reload) ammo;
    (Vector2 topLeft, float icon, float spacing, float rows) lives;
    Transform layout, healthMark, ammoMark, livesMark;
    const string LayoutName = "HUD Layout", HudName = "Daruma HUD";

    Transform _hud;
    Mesh _mesh;
    Material _textMaterial;
    VRHealth health;
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color32> _c = new List<Color32>();
    readonly List<int> _t = new List<int>();

    void Reset()
    {
        turn = GetComponent<DarumaTurnController>();
        attack = GetComponent<VRAttackController>();
    }

    void Start()
    {
        if (!Application.isPlaying) return;
        if (GetComponent<VRVignette>() == null) gameObject.AddComponent<VRVignette>().turn = turn;
    }

    void LateUpdate()
    {
        if (_hud == null && !CreateHud()) return;
        if (!Application.isPlaying) Preview();
        else if (bindGame) ReadGame();
        ReadLayout();

        _v.Clear(); _c.Clear(); _t.Clear();
        DrawHealth();
        DrawWatchArc();
        DrawAmmo();
        DrawLives();
        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    /// <summary>再生していないときの見本の値。</summary>
    void Preview()
    {
        Health = 0.65f; HealthValue = 20; MaxHealth = 30; Watch = 0.6f; Tired = false; Ammo = Mathf.Min(3, maxAmmo); Reload = 0.5f; Kind = BulletKind.Normal;
        if (attack != null) maxAmmo = attack.maxAmmo > 0 ? attack.maxAmmo : maxAmmo;
        if (rows.Count == 0)
        {
            var colors = new[] { new Color(0.2f, 0.5f, 1f), new Color(0.2f, 0.85f, 0.3f), new Color(1f, 0.55f, 0.1f) };
            for (int i = 0; i < Mathf.Min(3, maxRows); i++) rows.Add(new Row { label = $"P{i + 1}", color = colors[i], lives = maxLives - i });
        }
    }

    /// <summary>目印(HUD Layoutの子)の位置と拡大率から、配置を決める。目印がなければ作る。</summary>
    void ReadLayout()
    {
        if (layout == null || healthMark == null || ammoMark == null || livesMark == null) MakeLayout();
        if (healthMark == null || ammoMark == null || livesMark == null)
        {
            hp = (healthCenter, healthSize);
            ammo = (new Vector2(0f, ammoRowY), ammoIconSize, ammoSpacing, reloadHeight);
            lives = (livesTopLeft, lifeIconSize, lifeSpacing, rowSpacing);
            return;
        }
        Vector2 Pos(Transform t) => t.localPosition;
        float Scale(Transform t) => Mathf.Abs(t.localScale.x);
        hp = (Pos(healthMark), new Vector2(healthSize.x * Mathf.Abs(healthMark.localScale.x), healthSize.y * Mathf.Abs(healthMark.localScale.y)));
        float a = Scale(ammoMark);
        ammo = (Pos(ammoMark), ammoIconSize * a, ammoSpacing * a, reloadHeight * a);
        float l = Scale(livesMark);
        lives = (Pos(livesMark), lifeIconSize * l, lifeSpacing * l, rowSpacing * l);
    }

    void MakeLayout()
    {
        var head = Head();
        if (head == null) return;
        layout = head.Find(LayoutName);
        if (layout == null)
        {
            layout = new GameObject(LayoutName).transform;
            layout.SetParent(head, false);
            layout.localPosition = new Vector3(0f, 0f, hudDistance);
            MarkDirty();
        }
        healthMark = Mark("HUD 体力", healthCenter);
        ammoMark = Mark("HUD 弾", new Vector2(0f, ammoRowY));
        livesMark = Mark("HUD 残機", livesTopLeft);
    }

    Transform Mark(string name, Vector2 position)
    {
        var mark = layout.Find(name);
        if (mark != null) return mark;
        mark = new GameObject(name).transform;
        mark.SetParent(layout, false);
        mark.localPosition = position;
        MarkDirty();
        return mark;
    }

    static void MarkDirty()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
#endif
    }

    Transform Head()
    {
        Transform head = turn != null && turn.aimer != null ? turn.aimer.Head : null;
        if (head == null && TryGetComponent<Camera>(out _)) head = transform;
        if (head == null && Camera.main != null) head = Camera.main.transform;
        return head;
    }

    // Sceneビューで、目印の場所に枠を出す(つかんで動かす目安)
    void OnDrawGizmos()
    {
        if (layout == null || healthMark == null) return;
        Gizmos.matrix = layout.localToWorldMatrix;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(hp.center, hp.size);
        float ammoWidth = Mathf.Max(0, maxAmmo - 1) * ammo.spacing + ammo.icon.x;
        Gizmos.DrawWireCube(ammo.center, new Vector3(ammoWidth, ammo.icon.y, 0f));
        var livesSize = new Vector2(maxLives * lives.spacing + lives.icon * 1.6f, Mathf.Max(1, rows.Count) * lives.rows);
        Gizmos.DrawWireCube(lives.topLeft + new Vector2(livesSize.x * 0.5f, -livesSize.y * 0.5f), livesSize);
    }

    /// <summary>ゲームの今の値を、表示の値に入れる。</summary>
    void ReadGame()
    {
        if (health == null) health = FindAnyObjectByType<VRHealth>();
        if (health != null)
        {
            Health = health.MaxHp > 0 ? (float)health.Hp / health.MaxHp : 0f;
            (HealthValue, MaxHealth) = (health.Hp, health.MaxHp);
        }

        bool turnActive = turn != null && turn.isActiveAndEnabled;
        Watch = turnActive && turn.watchAllowance > 0f ? turn.WatchTimeLeft01 : -1f;
        Tired = turnActive && turn.IsTired;

        if (attack != null)
        {
            maxAmmo = attack.maxAmmo;
            Ammo = attack.Ammo;
            Kind = attack.IsPowerReady ? BulletKind.Power : BulletKind.Normal;
        }
        Reload = turnActive && turn.State == DarumaTurnController.TurnState.Back && attack != null && !attack.IsAmmoFull
            ? turn.ChargeProgress : 0f;

        if (!livesFromScript) ReadLives();
    }

    /// <summary>PC1台で遊ぶとき。この端末のキャラの残機を、1Pから順に出す。</summary>
    void ReadLives()
    {
        var all = FindObjectsByType<DisplayLives>();
        System.Array.Sort(all, (a, b) => Index(a).CompareTo(Index(b)));
        int count = Mathf.Min(all.Length, maxRows);
        while (rows.Count > count)
        {
            if (rows[rows.Count - 1].text != null) Kill(rows[rows.Count - 1].text.gameObject);
            rows.RemoveAt(rows.Count - 1);
        }
        for (int i = 0; i < count; i++)
        {
            if (rows.Count <= i) rows.Add(new Row());
            maxLives = Mathf.Max(1, all[i].MaxLives);
            rows[i].label = $"P{i + 1}";
            // 矢印(OffscreenTargetIndicator)と同じ、その人のプレイヤーの色
            if (all[i].TryGetComponent<VRTarget>(out var target)) rows[i].color = new Color(target.normalColor.r, target.normalColor.g, target.normalColor.b, 1f);
            else rows[i].color = C.life;
            rows[i].lives = all[i].Lives;
        }
    }

    static int Index(DisplayLives lives) => lives.TryGetComponent<PlayerScreen>(out var screen) ? screen.Index : 0;

    void DrawHealth()
    {
        Bar(hp.center, hp.size, Health, C.health);
        DrawHealthText();
        if (Watch < 0f || !watchUnderHealth) return;
        var center = new Vector2(hp.center.x, hp.center.y - hp.size.y * 0.5f - border - watchHeight * 0.5f);
        var size = new Vector2(hp.size.x, watchHeight);
        if (Tired) Bar(center, size, 1f, C.viewTired);
        else Bar(center, size, Watch, C.view);
    }

    /// <summary>照準のまわりの左半分の半円。下を始まりにして、残りの割合だけ上へ塗る(減ると上から欠ける)。</summary>
    void DrawWatchArc()
    {
        if (Watch < 0f || watchUnderHealth) return;
        float angle = turn != null && turn.aimer != null ? turn.aimer.aimAngle : aimAngle;
        float radius = Mathf.Tan(angle * Mathf.Deg2Rad) * hudDistance + watchArcGap + watchArcThickness * 0.5f + border;
        const float Bottom = 270f, Top = 90f; // 左半分は、真下(270度)から時計回りに真上(90度)まで
        Arc(radius, watchArcThickness + border * 2f, Bottom + 1.5f, Top - 1.5f, C.outline); // 縁(両端も少しはみ出す)
        Arc(radius, watchArcThickness, Bottom, Top, C.barBack);
        if (Tired) Arc(radius, watchArcThickness, Bottom, Top, C.viewTired);
        else if (Watch > 0f) Arc(radius, watchArcThickness, Bottom, Mathf.Lerp(Bottom, Top, Mathf.Clamp01(Watch)), C.view);
    }

    /// <summary>円弧。角度は度で、右が0、上が90。fromからtoへ、角度が減る向き(左半分なら真下から左を通って真上)に描く。</summary>
    void Arc(float radius, float thickness, float from, float to, Color color)
    {
        if (from < to) (from, to) = (to, from);
        int segments = Mathf.Max(1, Mathf.CeilToInt((from - to) / 6f));
        float inner = radius - thickness * 0.5f, outer = radius + thickness * 0.5f;
        var col = Shown(color);
        for (int s = 0; s < segments; s++)
        {
            float a0 = Mathf.Lerp(from, to, (float)s / segments) * Mathf.Deg2Rad;
            float a1 = Mathf.Lerp(from, to, (float)(s + 1) / segments) * Mathf.Deg2Rad;
            var d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0));
            var d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1));
            VRHudUtil.AddQuad(_v, _c, _t, d0 * inner, d0 * outer, d1 * outer, d1 * inner, col);
        }
    }

    void DrawAmmo()
    {
        if (maxAmmo <= 0) return;
        float width = (maxAmmo - 1) * ammo.spacing;
        var filled = Kind == BulletKind.Power ? C.power : C.ammo;
        for (int i = 0; i < maxAmmo; i++)
            BulletIcon(new Vector2(ammo.center.x - width * 0.5f + i * ammo.spacing, ammo.center.y), i < Ammo ? filled : C.empty);

        if (Reload <= 0f) return;
        var center = new Vector2(ammo.center.x, ammo.center.y - ammo.icon.y * 0.5f - border * 2f - ammo.reload * 0.5f);
        Bar(center, new Vector2(width + ammo.icon.x, ammo.reload), Reload, C.reload);
    }

    void DrawLives()
    {
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            float alpha = row.lives > 0 ? 1f : eliminatedAlpha;
            float y = lives.topLeft.y - r * lives.rows;
            for (int i = 0; i < maxLives; i++)
            {
                var color = i < row.lives ? row.color : C.empty;
                color.a *= alpha;
                PersonIcon(new Vector2(lives.topLeft.x + lives.icon * 0.35f + i * lives.spacing, y - lives.icon * 0.5f), color, alpha);
            }
            var labelColor = row.color;
            labelColor.a *= alpha;
            ShowLabel(row, new Vector2(lives.topLeft.x + maxLives * lives.spacing + lives.icon * 0.2f, y - lives.icon * 0.5f), labelColor);
        }
    }

    // ---- 形 ----

    /// <summary>黒い縁の付いた横長のバー。左からfillの割合だけ塗る。</summary>
    void Bar(Vector2 center, Vector2 size, float fill, Color color)
    {
        Quad(center, size + Vector2.one * (border * 2f), C.outline);
        Quad(center, size, C.barBack);
        fill = Mathf.Clamp01(fill);
        if (fill <= 0f) return;
        Quad(new Vector2(center.x - size.x * 0.5f + size.x * fill * 0.5f, center.y), new Vector2(size.x * fill, size.y), color);
    }

    /// <summary>弾の形(四角の上に三角)。黒い縁付き。</summary>
    void BulletIcon(Vector2 center, Color color)
    {
        float w = ammo.icon.x, h = ammo.icon.y, tip = w * 0.6f;
        float body = h - tip;
        float b = border;
        var bodyCenter = new Vector2(center.x, center.y - h * 0.5f + body * 0.5f);
        float top = center.y + h * 0.5f, shoulder = center.y - h * 0.5f + body;
        // 縁
        Quad(bodyCenter, new Vector2(w + b * 2f, body + b * 2f), C.outline);
        Tri(new Vector2(center.x - w * 0.5f - b * 1.6f, shoulder - b * 0.01f), new Vector2(center.x, top + b * 1.8f),
            new Vector2(center.x + w * 0.5f + b * 1.6f, shoulder - b * 0.01f), C.outline);
        // 中
        Quad(bodyCenter, new Vector2(w, body), color);
        Tri(new Vector2(center.x - w * 0.5f, shoulder - 0.0001f), new Vector2(center.x, top), new Vector2(center.x + w * 0.5f, shoulder - 0.0001f), color);
    }

    /// <summary>人型(丸い頭と、胴)。黒い縁付き。centerは全体の中心。</summary>
    void PersonIcon(Vector2 center, Color color, float alpha)
    {
        float h = lives.icon, b = border;
        float headR = h * 0.2f;
        var head = new Vector2(center.x, center.y + h * 0.5f - headR);
        var body = new Vector2(center.x, center.y - h * 0.5f + h * 0.27f);
        var bodySize = new Vector2(h * 0.6f, h * 0.54f);
        var outline = C.outline;
        outline.a *= alpha;
        Disc(head, headR + b, outline);
        Quad(body, bodySize + Vector2.one * (b * 2f), outline);
        Disc(head, headR, color);
        Quad(body, bodySize, color);
    }

    // 色はインスペクターで見たままの濃さで出す(リニアの色空間では、そのまま頂点に入れると薄く見える)
    static Color32 Shown(Color color) => QualitySettings.activeColorSpace == ColorSpace.Linear ? (Color32)color.linear : (Color32)color;

    void Quad(Vector2 center, Vector2 size, Color color) => VRHudUtil.AddQuad(_v, _c, _t, center, size, Shown(color));

    void Disc(Vector2 center, float radius, Color color)
    {
        int start = _v.Count;
        VRHudUtil.AddArc(_v, _c, _t, radius * 0.5f, radius, 1f, 20, Shown(color));
        for (int i = start; i < _v.Count; i++) _v[i] += (Vector3)center;
    }

    void Tri(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        int i = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        Color32 col = Shown(color);
        _c.Add(col); _c.Add(col); _c.Add(col);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
    }

    TextMesh healthText;

    /// <summary>体力のバーの左下に、残りの数字。黒い板の上に出す。</summary>
    void DrawHealthText()
    {
        float height = healthTextHeight * (healthMark != null ? Mathf.Abs(healthMark.localScale.y) : 1f);
        bool show = HealthValue >= 0 && height > 0f;
        if (healthText == null)
        {
            if (!show) return;
            healthText = NewText("Daruma HUD Health", TextAnchor.UpperLeft);
        }
        healthText.gameObject.SetActive(show);
        if (!show) return;
        string text;
        try { text = string.Format(healthFormat, HealthValue, MaxHealth); }
        catch (System.FormatException) { text = HealthValue.ToString(); }
        var topLeft = new Vector2(hp.center.x - hp.size.x * 0.5f - border, hp.center.y - hp.size.y * 0.5f - border * 2f);
        healthText.characterSize = height * 10f / 64f;
        healthText.transform.localPosition = new Vector3(topLeft.x + border * 2f, topLeft.y - border, 0f);
        healthText.text = text;
        healthText.color = C.healthText;
        float width = Mathf.Max(1, text.Length) * height * 0.6f + border * 4f;
        Quad(new Vector2(topLeft.x + width * 0.5f, topLeft.y - height * 0.5f - border), new Vector2(width, height + border * 2f), C.outline);
    }

    /// <summary>HUDの上に出す文字。壁に隠れず、板より手前に描く。</summary>
    TextMesh NewText(string name, TextAnchor anchor)
    {
        var text = new GameObject(name).AddComponent<TextMesh>();
        if (!Application.isPlaying) text.gameObject.hideFlags = HideFlags.HideAndDontSave; // 見本はシーンに保存しない
        text.transform.SetParent(_hud, false);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (_textMaterial == null)
        {
            _textMaterial = new Material(text.font.material) { hideFlags = HideFlags.DontSave };
            _textMaterial.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always); // 壁に隠れない
            _textMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay + 1; // 板より手前
        }
        text.GetComponent<MeshRenderer>().sharedMaterial = _textMaterial;
        text.fontSize = 64;
        text.fontStyle = FontStyle.Bold;
        text.anchor = anchor;
        return text;
    }

    /// <summary>行の名前(P1など)。黒い板の上に、その人の色の文字で出す。</summary>
    void ShowLabel(Row row, Vector2 left, Color color)
    {
        if (row.text == null) row.text = NewText("Daruma HUD Label", TextAnchor.MiddleLeft);
        float height = lives.icon * 0.8f;
        row.text.characterSize = height * 10f / 64f / 1.0f;
        row.text.transform.localPosition = new Vector3(left.x + border * 2f, left.y, 0f);
        row.text.text = row.label;
        row.text.color = color;
        // 文字の後ろの黒い板(文字の幅は、だいたい1文字あたり高さの0.6)
        float width = Mathf.Max(1, row.label.Length) * height * 0.62f + border * 4f;
        var plate = C.outline;
        plate.a *= color.a;
        Quad(new Vector2(left.x + width * 0.5f, left.y), new Vector2(width, height + border * 2f), plate);
    }

    bool CreateHud()
    {
        var head = Head();
        if (head == null) return false;
        // 前に作ったもの(再生前の見本や、スクリプトを読み直す前のもの)が残っていれば消す
        for (int i = head.childCount - 1; i >= 0; i--)
            if (head.GetChild(i).name == HudName) Kill(head.GetChild(i).gameObject);
        foreach (var row in rows) row.text = null;
        healthText = null;

        var material = VRHudUtil.CreateOverlayMaterial();
        var mf = VRHudUtil.CreateHudObject(HudName, head, material, out _mesh);
        _hud = mf.transform;
        _hud.localPosition = new Vector3(0f, 0f, hudDistance);
        if (!Application.isPlaying)
        {
            _hud.gameObject.hideFlags = HideFlags.HideAndDontSave; // 見本はシーンに保存しない
            _mesh.hideFlags = HideFlags.DontSave;
            material.hideFlags = HideFlags.DontSave;
        }
        return true;
    }

    // 再生していないときは、見本を片付ける(オフにしたときや、スクリプトを読み直す前)
    void OnDisable()
    {
        if (!Application.isPlaying) Cleanup();
    }

    void OnDestroy() => Cleanup();

    void Cleanup()
    {
        if (Application.isPlaying)
        {
            ClearPlayers();
            if (_hud != null) Destroy(_hud.gameObject);
            if (_mesh != null) Destroy(_mesh);
            if (_textMaterial != null) Destroy(_textMaterial);
        }
        else
        {
            rows.Clear(); // 文字は_hudの子なので、一緒に消える
#if UNITY_EDITOR
            // 親を非アクティブにしている途中などは、すぐには消せないので、少し後で消す
            var (hud, mesh, material) = (_hud, _mesh, _textMaterial);
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (hud != null) DestroyImmediate(hud.gameObject);
                if (mesh != null) DestroyImmediate(mesh);
                if (material != null) DestroyImmediate(material);
            };
#endif
        }
        _hud = null;
        _mesh = null;
        _textMaterial = null;
    }

    static void Kill(Object obj)
    {
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }
}
