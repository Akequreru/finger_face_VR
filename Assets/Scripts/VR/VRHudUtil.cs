using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 頭（カメラ）に追従するHUD表示用の共通処理。
/// VRでは Screen Space の UI が使えないため、カメラの子に置いたメッシュで描く。
/// </summary>
public static class VRHudUtil
{
    /// <summary>壁などに隠れず常に手前に描画されるマテリアル</summary>
    public static Material CreateOverlayMaterial()
    {
        // UI/Default はビルドに常に含まれるシェーダー（GraphicsSettingsのAlways Included）
        var mat = new Material(Shader.Find("UI/Default"));
        mat.SetFloat("unity_GUIZTestMode", (float)CompareFunction.Always);
        mat.renderQueue = (int)RenderQueue.Overlay;
        return mat;
    }

    /// <summary>head の子にHUD用オブジェクトを作る</summary>
    public static MeshFilter CreateHudObject(string name, Transform head, Material mat, out Mesh mesh)
    {
        var go = new GameObject(name);
        go.transform.SetParent(head, false);

        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        mf.sharedMesh = mesh;
        return mf;
    }

    /// <summary>四角形（中心・幅・高さ）を追加</summary>
    public static void AddQuad(List<Vector3> v, List<Color32> c, List<int> t, Vector2 center, Vector2 size, Color32 color)
    {
        Vector2 h = size * 0.5f;
        AddQuad(v, c, t,
            new Vector3(center.x - h.x, center.y - h.y), new Vector3(center.x - h.x, center.y + h.y),
            new Vector3(center.x + h.x, center.y + h.y), new Vector3(center.x + h.x, center.y - h.y), color);
    }

    /// <summary>四角形（4頂点、時計回り）を追加</summary>
    public static void AddQuad(List<Vector3> v, List<Color32> c, List<int> t,
        Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color32 color)
    {
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(d); v.Add(e);
        c.Add(color); c.Add(color); c.Add(color); c.Add(color);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
        t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }

    /// <summary>円弧（12時から時計回りに fill 割合）を追加</summary>
    public static void AddArc(List<Vector3> v, List<Color32> c, List<int> t,
        float radius, float thickness, float fill, int fullSegments, Color32 color)
    {
        fill = Mathf.Clamp01(fill);
        int segs = Mathf.Max(1, Mathf.CeilToInt(fullSegments * fill));
        float inner = radius - thickness * 0.5f;
        float outer = radius + thickness * 0.5f;
        float total = fill * Mathf.PI * 2f;

        for (int s = 0; s < segs; s++)
        {
            float a0 = Mathf.PI * 0.5f - total * s / segs;
            float a1 = Mathf.PI * 0.5f - total * (s + 1) / segs;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector3 d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1));
            AddQuad(v, c, t, d0 * inner, d0 * outer, d1 * outer, d1 * inner, color);
        }
    }

    /// <summary>
    /// 再生していないときの見本(シーンに保存しない)にする。headの下の同じ名前の古いもの(前の見本など)は先に消しておくこと(RemoveOld)。
    /// </summary>
    public static void MarkPreview(GameObject hud, Mesh mesh, Material material)
    {
        if (Application.isPlaying) return;
        hud.hideFlags = HideFlags.HideAndDontSave;
        mesh.hideFlags = HideFlags.DontSave;
        material.hideFlags = HideFlags.DontSave;
    }

    /// <summary>headの子で、nameという名前のものを消す(再生前の見本や、スクリプトを読み直す前に作ったもの)。</summary>
    public static void RemoveOld(Transform head, string name)
    {
        for (int i = head.childCount - 1; i >= 0; i--)
        {
            var child = head.GetChild(i).gameObject;
            if (child.name != name) continue;
            if (Application.isPlaying) Object.Destroy(child);
            else Object.DestroyImmediate(child);
        }
    }

    /// <summary>HUDを片付ける。再生していないときは、親を非アクティブにしている途中でも消せるように、少し後で消す。</summary>
    public static void Dispose(Transform hud, Mesh mesh, Material material = null)
    {
        if (Application.isPlaying)
        {
            if (hud != null) Object.Destroy(hud.gameObject);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            return;
        }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (hud != null) Object.DestroyImmediate(hud.gameObject);
            if (mesh != null) Object.DestroyImmediate(mesh);
            if (material != null) Object.DestroyImmediate(material);
        };
#endif
    }

    public static void Apply(Mesh mesh, List<Vector3> v, List<Color32> c, List<int> t)
    {
        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetColors(c);
        mesh.SetTriangles(t, 0);
        // カメラに貼り付いているのでカリングされないよう大きめに
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
    }
}
