using System.Collections.Generic;
using UnityEngine;

/// <summary>遮蔽物をよけて歩く道を探す。遮蔽物の角を経由点にして、一番短い道を選ぶ(高さは無視)。</summary>
public static class CoverPath
{
    /// <summary>startの次の点からgoalまでの経由点。道が見つからなければgoalだけ。</summary>
    public static List<Vector3> Find(Vector3 start, Vector3 goal, IReadOnlyList<Bounds> obstacles, float radius)
    {
        var walls = new List<Bounds>();
        var points = new List<Vector3> { start, goal };
        foreach (var o in obstacles)
        {
            // 体の幅の分だけ太らせた範囲には入らない
            var wall = new Bounds(new Vector3(o.center.x, 0f, o.center.z),
                new Vector3(o.size.x + radius * 2, 1f, o.size.z + radius * 2));
            walls.Add(wall);
            foreach (var x in new[] { -1f, 1f })
                foreach (var z in new[] { -1f, 1f })
                    points.Add(new Vector3(wall.center.x + x * (wall.extents.x + 0.05f), 0f,
                        wall.center.z + z * (wall.extents.z + 0.05f)));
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

    static bool Clear(Vector3 from, Vector3 to, List<Bounds> walls)
    {
        var step = Flat(to - from);
        var ray = new Ray(Flat(from), step);
        foreach (var wall in walls)
            if (wall.IntersectRay(ray, out var hit) && hit < step.magnitude) return false;
        return true;
    }
}
