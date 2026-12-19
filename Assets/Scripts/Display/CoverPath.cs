using System.Collections.Generic;
using UnityEngine;

/// <summary>遮蔽物をよけて歩く道を探す。遮蔽物の角を経由点にして、一番短い道を選ぶ(高さは無視)。</summary>
public static class CoverPath
{
    /// <summary>startの次の点からgoalまでの経由点。道が見つからなければgoalだけ。</summary>
    public static List<Vector3> Find(Vector3 start, Vector3 goal,
        IReadOnlyList<(Vector3 center, Quaternion rotation, Vector3 size)> obstacles, float radius)
    {
        var walls = new List<Wall>();
        var points = new List<Vector3> { start, goal };
        foreach (var o in obstacles)
        {
            // 体の幅の分だけ太らせた範囲には入らない
            var wall = new Wall
            {
                center = Flat(o.center),
                rotation = Quaternion.Euler(0f, o.rotation.eulerAngles.y, 0f),
                local = new Bounds(Vector3.zero, new Vector3(o.size.x + radius * 2, 1f, o.size.z + radius * 2)),
            };
            walls.Add(wall);
        }
        // 角を経由点にする。ほかの遮蔽物の中に入ってしまう角は、通れないので使わない(並んだ幅広の遮蔽物で、角が隣の中に入るため)
        foreach (var wall in walls)
            foreach (var x in new[] { -1f, 1f })
                foreach (var z in new[] { -1f, 1f })
                {
                    var corner = wall.center + wall.rotation * new Vector3(x * (wall.local.extents.x + 0.05f), 0f,
                        z * (wall.local.extents.z + 0.05f));
                    if (!Inside(corner, walls)) points.Add(corner);
                }

        // ダイクストラ法
        var distance = new float[points.Count];
        var previous = new int[points.Count];
        var done = new bool[points.Count];
        for (int i = 0; i < points.Count; i++) (distance[i], previous[i]) = (float.MaxValue, -1);
        distance[0] = 0f;
        while (true)
        {
            int current = -1;
            for (int i = 0; i < points.Count; i++)
                if (!done[i] && distance[i] < float.MaxValue && (current < 0 || distance[i] < distance[current])) current = i;
            if (current < 0 || current == 1) break;
            done[current] = true;
            for (int next = 1; next < points.Count; next++)
            {
                float d = distance[current] + Flat(points[next] - points[current]).magnitude;
                if (done[next] || d >= distance[next] || !Clear(points[current], points[next], walls)) continue;
                (distance[next], previous[next]) = (d, current);
            }
        }

        var path = new List<Vector3> { goal };
        for (int i = previous[1]; i > 0; i = previous[i]) path.Insert(0, points[i]);
        return path;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    struct Wall
    {
        public Vector3 center;
        public Quaternion rotation;
        public Bounds local; // 中心と向きを原点にした範囲
    }

    static bool Inside(Vector3 point, List<Wall> walls)
    {
        foreach (var wall in walls)
        {
            var local = Quaternion.Inverse(wall.rotation) * (point - wall.center);
            if (Mathf.Abs(local.x) < wall.local.extents.x && Mathf.Abs(local.z) < wall.local.extents.z) return true;
        }
        return false;
    }

    static bool Clear(Vector3 from, Vector3 to, List<Wall> walls)
    {
        var step = Flat(to - from);
        foreach (var wall in walls)
        {
            var toLocal = Quaternion.Inverse(wall.rotation);
            var ray = new Ray(toLocal * (Flat(from) - wall.center), toLocal * step);
            if (wall.local.IntersectRay(ray, out var hit) && hit < step.magnitude) return false;
        }
        return true;
    }
}
