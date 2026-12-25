using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// ライトマップ用の展開図（uv2）を作る。面の切り分けはUnityに任せ、並べ方だけを画素に合わせてやり直す。
    /// Unityの並べ方では、小物や部品の多いメッシュですき間が1画素を切り、隣の面の影がにじむため。
    /// </summary>
    public static class LightmapUv
    {
        /// <summary>まとまりどうしの間に空ける画素数。</summary>
        public static int Margin = 3;

        private class Chart
        {
            public readonly List<int> verts = new List<int>();
            public Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            public bool turned;
            public int w, h, x, y;
        }

        /// <param name="texels">ライトマップの1mあたりの画素数。</param>
        public static void Generate(Mesh mesh, float texels)
        {
            Unwrapping.GenerateSecondaryUVSet(mesh);
            Vector2[] uv = mesh.uv2;
            Vector3[] pos = mesh.vertices;
            int[] tris = mesh.triangles;
            float world = 0f, flat = 0f;
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                world += Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).magnitude;
                Vector2 p = uv[b] - uv[a], q = uv[c] - uv[a];
                flat += Mathf.Abs(p.x * q.y - p.y * q.x);
            }
            if (world <= 0f || flat <= 0f) return;

            // ここでの1が、ライトマップの1画素。FitScaleと合わせて使うと実際の画素と一致する
            float scale = Mathf.Sqrt(world / flat) * texels;
            List<Chart> charts = Split(uv, tris);
            foreach (Chart c in charts)
            {
                Vector2 size = (c.max - c.min) * scale;
                c.turned = size.y > size.x;
                c.w = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(size.x, size.y) - 0.001f)) + Margin;
                c.h = Mathf.Max(1, Mathf.CeilToInt(Mathf.Min(size.x, size.y) - 0.001f)) + Margin;
            }
            charts = charts.OrderByDescending(c => c.h).ThenByDescending(c => c.w).ToList();
            int side = Mathf.Max(charts.Max(c => c.w), Mathf.CeilToInt(Mathf.Sqrt(charts.Sum(c => (float)c.w * c.h))));
            while (!Pack(charts, side)) side += Mathf.Max(1, side / 40);

            foreach (Chart c in charts)
                foreach (int v in c.verts)
                {
                    Vector2 p = (uv[v] - c.min) * scale;
                    // 裏返しにならないよう、入れ替えではなく90度回す
                    if (c.turned) p = new Vector2(p.y, (c.max.x - c.min.x) * scale - p.x);
                    uv[v] = (p + new Vector2(c.x, c.y)) / side;
                }
            mesh.uv2 = uv;
        }

        /// <summary>
        /// Unityは表面積だけからライトマップ上の枠の大きさを決め、展開図のすき間を数えない。
        /// そのままでは中身が縮んですき間もつぶれるので、すき間の分だけ枠を広げる。
        /// </summary>
        public static float FitScale(Mesh mesh)
        {
            Vector2[] uv = mesh.uv2;
            if (uv.Length == 0) return 1f;
            int[] tris = mesh.triangles;
            float area = 0f;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector2 p = uv[tris[i + 1]] - uv[tris[i]], q = uv[tris[i + 2]] - uv[tris[i]];
                area += Mathf.Abs(p.x * q.y - p.y * q.x) / 2;
            }
            Vector2 min = uv[0], max = uv[0];
            foreach (Vector2 u in uv) (min, max) = (Vector2.Min(min, u), Vector2.Max(max, u));
            return area <= 0f ? 1f : Mathf.Max(max.x - min.x, max.y - min.y) / Mathf.Sqrt(area);
        }

        /// <summary>つながっている面のまとまりに分ける。</summary>
        private static List<Chart> Split(Vector2[] uv, int[] tris)
        {
            int[] parent = Enumerable.Range(0, uv.Length).ToArray();
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            // 同じ場所の頂点は、番号が違っても同じまとまり
            var at = new Dictionary<Vector2, int>();
            for (int i = 0; i < uv.Length; i++)
            {
                if (at.TryGetValue(uv[i], out int first)) parent[Find(i)] = Find(first);
                else at[uv[i]] = i;
            }
            for (int i = 0; i < tris.Length; i += 3)
            {
                parent[Find(tris[i + 1])] = Find(tris[i]);
                parent[Find(tris[i + 2])] = Find(tris[i]);
            }
            var charts = new Dictionary<int, Chart>();
            for (int i = 0; i < uv.Length; i++)
            {
                int r = Find(i);
                if (!charts.TryGetValue(r, out Chart c)) charts[r] = c = new Chart();
                c.verts.Add(i);
                c.min = Vector2.Min(c.min, uv[i]);
                c.max = Vector2.Max(c.max, uv[i]);
            }
            return charts.Values.ToList();
        }

        /// <summary>一辺sideの正方形に、低い所から順に詰める。入りきらなければfalse。</summary>
        private static bool Pack(List<Chart> charts, int side)
        {
            // 右端と上端のすき間は要らない
            int limit = side + Margin;
            var line = new List<(int x, int y, int w)> { (0, 0, limit) };
            foreach (Chart c in charts)
            {
                int best = -1, bestY = int.MaxValue;
                for (int i = 0; i < line.Count && line[i].x + c.w <= limit; i++)
                {
                    int y = 0;
                    for (int k = i; k < line.Count && line[k].x < line[i].x + c.w; k++) y = Mathf.Max(y, line[k].y);
                    if (y + c.h > limit || y >= bestY) continue;
                    (best, bestY) = (i, y);
                }
                if (best < 0) return false;
                (c.x, c.y) = (line[best].x, bestY);
                int end = c.x + c.w;
                line.Insert(best, (c.x, bestY + c.h, c.w));
                for (int k = best + 1; k < line.Count;)
                {
                    (int x, int y, int w) s = line[k];
                    if (s.x >= end) break;
                    line.RemoveAt(k);
                    if (s.x + s.w <= end) continue;
                    line.Insert(k, (end, s.y, s.x + s.w - end));
                    break;
                }
            }
            return true;
        }
    }
}
