using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>ベッドの形。枕元が+Z側、原点は床の中央で、倍率1のときの寸法。ベッドキットの位置合わせに使う。</summary>
    public class BedProfile
    {
        /// <summary>操作パネルの中心の、枕の上からの高さ。</summary>
        private const float PanelAbovePillow = 0.19f;
        private const float PanelHalfWidth = 0.5f, PanelHalfHeight = 0.2f, PanelGap = 0.03f, WallGap = 0.08f;

        /// <summary>寝る面の高さと、枕の上の高さ。</summary>
        public float rest, pillow;
        /// <summary>枕元側から見た、奥行きの位置ごとの高さ。ヘッドボードの前面を探すのに使う。</summary>
        private float[] head = new float[0];

        public static readonly BedProfile Bed = new BedProfile { rest = 0.49f, pillow = 0.55f, head = Enumerable.Repeat(0.84f, 2).ToArray() };
        public static readonly BedProfile Futon = new BedProfile { rest = 0.17f, pillow = 0.2f };

        /// <summary>操作パネルの中心の高さ。</summary>
        public float PanelHeight(float scale) => pillow * scale + PanelAbovePillow;

        /// <summary>ベッドの奥の端から操作パネルまでの距離。ヘッドボードがパネルの高さまであれば、その前に出す。</summary>
        public float PanelDepth(float scale)
        {
            float bottom = PanelHeight(scale) - PanelHalfHeight + 0.02f, front = 0f;
            for (int i = 0; i < head.Length; i++)
                if (head[i] * scale > bottom) front = (i + 1) * Step * scale;
            return Mathf.Max(WallGap, front + PanelGap);
        }

        // ---- 形を調べる ----

        /// <summary>高さを調べる間隔。</summary>
        private const float Step = 0.025f;

        /// <summary>
        /// 枕元が+Zを向く回転（90度単位）を探す。長い辺の両端をくらべ、ヘッドボードや枕のある高い側を枕元とみなす。
        /// 差がはっきりしなければ、いまの向きに近いほうを使う。
        /// </summary>
        public static float FindYaw(GameObject prefab, Quaternion rotation, Bounds b)
        {
            float[,] map = HeightMap(prefab, rotation, b);
            bool alongX = b.size.x > b.size.z;
            // 正方形に近いベッドは、横幅のほうが長いこともある
            bool square = Mathf.Max(b.size.x, b.size.z) < Mathf.Min(b.size.x, b.size.z) * 1.12f;
            // 回転を加える前の、背面の候補。奥(+Z)・右(+X)・手前(-Z)・左(-X)
            int[] sides = square ? new[] { 0, 2, 1, 3 } : alongX ? new[] { 1, 3 } : new[] { 0, 2 };
            foreach (float depth in new[] { 0.12f, 0.3f })
            {
                var heights = sides.Select(s => (side: s, height: EdgeHeight(map, s, depth))).OrderByDescending(s => s.height).ToList();
                if (heights[0].height - heights[1].height > 0.04f) return heights[0].side * -90f;
            }
            return sides[0] * -90f;
        }

        /// <summary>枕元を+Zに向けたあとの形。</summary>
        public static BedProfile Of(GameObject prefab, Quaternion rotation, Bounds b)
        {
            float[,] map = HeightMap(prefab, rotation, b);
            int nx = map.GetLength(0), nz = map.GetLength(1);
            float Row(int fromBack, float halfWidth)
            {
                int z = nz - 1 - fromBack, half = Mathf.Max(1, Mathf.RoundToInt(halfWidth / Step));
                float top = 0f;
                for (int x = Mathf.Max(0, nx / 2 - half); x < Mathf.Min(nx, nx / 2 + half); x++) top = Mathf.Max(top, map[x, z]);
                return top;
            }

            // 寝る面は、枕と掛け布団の端をさけた真ん中あたりの高さ
            var middle = new List<float>();
            for (int x = nx / 4; x < nx * 3 / 4; x++)
            for (int z = nz / 5; z < nz * 3 / 5; z++) middle.Add(map[x, z]);
            middle.Sort();
            var p = new BedProfile { rest = middle.Count > 0 ? middle[middle.Count / 2] : b.max.y - b.min.y };

            // ヘッドボードは、奥の端から続く、寝る面よりはっきり高い部分
            float[] rows = Enumerable.Range(0, nz * 2 / 5).Select(i => Row(i, PanelHalfWidth)).ToArray();
            float edge = rows.Take(Mathf.Max(1, Mathf.RoundToInt(0.15f / Step))).DefaultIfEmpty(0f).Max();
            int board = 0;
            if (edge > p.rest + 0.12f)
                while (board < rows.Length && (board * Step < 0.1f || rows[board] > edge - 0.08f)) board++;
            // マスの間のふくらみを見落とすぶん、少し高めにとる
            p.pillow = Mathf.Max(p.rest, rows.Skip(board + 1).Take(Mathf.RoundToInt(0.6f / Step)).DefaultIfEmpty(p.rest).Max() + 0.012f);
            p.head = rows.Take(board + Mathf.RoundToInt(0.3f / Step)).ToArray();
            return p;
        }

        /// <summary>端から奥行きの割合depthまでの、高さの平均。</summary>
        private static float EdgeHeight(float[,] map, int side, float depth)
        {
            int nx = map.GetLength(0), nz = map.GetLength(1);
            bool x = side == 1 || side == 3;
            int length = x ? nx : nz, width = x ? nz : nx, rows = Mathf.Max(1, Mathf.RoundToInt(length * depth));
            float best = 0f, sum = 0f;
            for (int i = 0; i < rows; i++)
            {
                float row = 0f;
                int at = side < 2 ? length - 1 - i : i;
                for (int j = 0; j < width; j++) row += x ? map[at, j] : map[j, at];
                best = Mathf.Max(best, row / width);
                sum += row / width;
            }
            // せまい範囲ではヘッドボードの頂上、広い範囲では枕のふくらみを見る
            return depth < 0.2f ? best : sum / rows;
        }

        /// <summary>真上から見た高さの地図。床をb.min.yとする。</summary>
        private static float[,] HeightMap(GameObject prefab, Quaternion rotation, Bounds b)
        {
            int nx = Mathf.Clamp(Mathf.CeilToInt(b.size.x / Step), 1, 400), nz = Mathf.Clamp(Mathf.CeilToInt(b.size.z / Step), 1, 400);
            var map = new float[nx, nz];
            Transform root = prefab.transform;
            Matrix4x4 m = Matrix4x4.TRS(Vector3.zero, rotation, root.localScale) * root.worldToLocalMatrix;
            foreach ((Mesh mesh, Transform at) in InstalledAssets.VisibleMeshes(prefab))
            {
                Matrix4x4 to = m * at.localToWorldMatrix;
                // 読み取りを許可していないモデルでも調べられるように、エディタ用の方法で読む
                using (Mesh.MeshDataArray data = MeshUtility.AcquireReadOnlyMeshData(mesh))
                using (var points = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp))
                {
                    data[0].GetVertices(points);
                    Vector3[] v = points.Select(p => to.MultiplyPoint3x4(p) - b.min).ToArray();
                    for (int s = 0; s < data[0].subMeshCount; s++)
                    {
                        var sub = data[0].GetSubMesh(s);
                        if (sub.topology != MeshTopology.Triangles) continue;
                        using (var index = new Unity.Collections.NativeArray<int>(sub.indexCount, Unity.Collections.Allocator.Temp))
                        {
                            data[0].GetIndices(index, s);
                            for (int i = 0; i + 2 < index.Length; i += 3) Fill(map, v[index[i]], v[index[i + 1]], v[index[i + 2]]);
                        }
                    }
                }
            }
            return map;
        }

        private static void Fill(float[,] map, Vector3 a, Vector3 b, Vector3 c)
        {
            int nx = map.GetLength(0), nz = map.GetLength(1);
            // 垂直な面や小さな面も逃さないよう、頂点のあるマスは必ず塗る
            foreach (Vector3 p in new[] { a, b, c })
            {
                int x = Mathf.Clamp((int)(p.x / Step), 0, nx - 1), z = Mathf.Clamp((int)(p.z / Step), 0, nz - 1);
                map[x, z] = Mathf.Max(map[x, z], p.y);
            }
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(area) < 1e-9f) return;
            int x0 = Mathf.Clamp((int)(Mathf.Min(a.x, b.x, c.x) / Step), 0, nx - 1), x1 = Mathf.Clamp((int)(Mathf.Max(a.x, b.x, c.x) / Step), 0, nx - 1);
            int z0 = Mathf.Clamp((int)(Mathf.Min(a.z, b.z, c.z) / Step), 0, nz - 1), z1 = Mathf.Clamp((int)(Mathf.Max(a.z, b.z, c.z) / Step), 0, nz - 1);
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                float px = (x + 0.5f) * Step, pz = (z + 0.5f) * Step;
                float u = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / area, w = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / area;
                if (u < 0f || w < 0f || u + w > 1f) continue;
                map[x, z] = Mathf.Max(map[x, z], a.y + u * (b.y - a.y) + w * (c.y - a.y));
            }
        }
    }
}
