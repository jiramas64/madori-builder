using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// どの部屋からどの部屋が見えるか。間取り図の上で、部屋の中から全方向へ線を伸ばして調べる。
    /// 窓とベランダの低い壁は、向こうが見えるものとして扱う。ドアは、全部開いているか全部閉まっているかを選ぶ。番号の最後は屋外。
    /// </summary>
    public class Sight
    {
        private const int Rays = 180;
        private readonly WallTopology[] topos;
        private readonly int rooms, width, height;
        private readonly bool doorsOpen;
        private readonly Vector2Int origin;
        // 階・マスごとの部屋と、マスの左と下の壁の向こうが見えるか
        private readonly int[,,] cells;
        private readonly bool[,,] left, bottom;
        private readonly bool[,] sees, near, stacked;

        public int Outside => rooms;

        public Sight(MadoriPlan plan, WallTopology[] topos, bool doorsOpen)
        {
            this.doorsOpen = doorsOpen;
            this.topos = topos;
            rooms = plan.rooms.Count;
            // 外を回り込んで見える分もあるので、まわりに1マス足す
            origin = new Vector2Int(plan.rooms.Min(r => r.rect.xMin) - 1, plan.rooms.Min(r => r.rect.yMin) - 1);
            width = plan.rooms.Max(r => r.rect.xMax) + 1 - origin.x;
            height = plan.rooms.Max(r => r.rect.yMax) + 1 - origin.y;
            cells = new int[topos.Length, width + 1, height + 1];
            left = new bool[topos.Length, width + 1, height + 1];
            bottom = new bool[topos.Length, width + 1, height + 1];
            sees = new bool[rooms + 1, rooms + 1];
            near = new bool[rooms + 1, rooms + 1];
            stacked = new bool[rooms + 1, rooms + 1];
            Read();
            var cast = new bool[rooms + 1, rooms + 1];
            for (int l = 0; l < topos.Length; l++) CastLevel(l, cast);
            Combine(cast);
        }

        public bool Sees(int from, int room) => sees[from, room];

        /// <summary>fromにいる人から、部屋roomの照明が照らす所が見えるか。</summary>
        public bool Lit(int from, int room)
        {
            if (sees[from, room]) return true;
            // 開口から漏れた光が、隣の部屋や上下の階に届く
            for (int n = 0; n < rooms; n++)
                if (near[room, n] && sees[from, n]) return true;
            return false;
        }

        private void Read()
        {
            for (int l = 0; l < topos.Length; l++)
            {
                WallTopology t = topos[l];
                bool Clear(EdgeInfo i) => (i.opening >= 0 && (doorsOpen || !t.plan.openings[i.opening].IsDoor)) || i.auto || t.IsLow(i);
                bool Through(Edge e) => !t.edges.TryGetValue(e, out EdgeInfo i) || Clear(i);
                for (int x = 0; x <= width; x++)
                    for (int y = 0; y <= height; y++)
                    {
                        int cx = x + origin.x, cy = y + origin.y;
                        cells[l, x, y] = t.RoomAtCell(cx, cy);
                        left[l, x, y] = Through(new Edge(cx, cy, true));
                        bottom[l, x, y] = Through(new Edge(cx, cy, false));
                    }
                foreach (EdgeInfo e in t.edges.Values)
                    if (e.neg >= 0 && e.pos >= 0 && Clear(e)) near[e.neg, e.pos] = near[e.pos, e.neg] = true;
                if (l == 0) continue;
                // 床のない所は、下の階とつながっている
                foreach (KeyValuePair<Vector2Int, int> c in t.cells)
                {
                    int below = topos[l - 1].RoomAtCell(c.Key.x, c.Key.y);
                    if (below >= 0 && below != c.Value && t.HoleAt(c.Key.x, c.Key.y))
                        near[below, c.Value] = near[c.Value, below] = stacked[below, c.Value] = stacked[c.Value, below] = true;
                }
            }
        }

        private void CastLevel(int level, bool[,] cast)
        {
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    int room = cells[level, x, y];
                    if (room < 0) continue;
                    // 開口のすぐ向こうに立つ前から、そこで見える部屋も数えておく
                    var viewers = new List<int> { room };
                    void Add(int nx, int ny, bool open)
                    {
                        if (open && nx >= 0 && ny >= 0 && cells[level, nx, ny] is int r && r >= 0 && !viewers.Contains(r)) viewers.Add(r);
                    }
                    Add(x - 1, y, left[level, x, y]);
                    Add(x + 1, y, left[level, x + 1, y]);
                    Add(x, y - 1, bottom[level, x, y]);
                    Add(x, y + 1, bottom[level, x, y + 1]);
                    for (int i = 0; i < Rays; i++)
                    {
                        float a = (i + 0.5f) * Mathf.PI * 2f / Rays;
                        Cast(level, x, y, Mathf.Cos(a), Mathf.Sin(a), viewers, cast);
                    }
                }
        }

        private void Cast(int level, int x, int y, float dx, float dy, List<int> viewers, bool[,] cast)
        {
            int levels = topos.Length, sx = dx > 0 ? 1 : -1, sy = dy > 0 ? 1 : -1;
            float stepX = 1f / Mathf.Abs(dx), stepY = 1f / Mathf.Abs(dy), nextX = stepX / 2, nextY = stepY / 2;
            int active = 1 << level;
            bool outside = false;
            while (true)
            {
                bool alongX = nextX < nextY;
                int px = x, py = y;
                if (alongX) (x, nextX) = (x + sx, nextX + stepX);
                else (y, nextY) = (y + sy, nextY + stepY);
                bool gone = x < 0 || y < 0 || x >= width || y >= height;
                bool wasOutside = outside, roofed = !gone;
                for (int l = 0; l < levels; l++)
                {
                    int to = gone ? -1 : cells[l, x, y];
                    if (to < 0) roofed = false;
                    bool here = (active & (1 << l)) != 0;
                    if (!here && !wasOutside) continue;
                    // 屋外からは、どの階の窓でものぞける
                    if (!here && (gone || cells[l, px, py] >= 0)) continue;
                    bool open = gone || (alongX ? left[l, Mathf.Max(px, x), y] : bottom[l, x, Mathf.Max(py, y)]);
                    if (!open)
                    {
                        active &= ~(1 << l);
                        continue;
                    }
                    if (to < 0)
                    {
                        active &= ~(1 << l);
                        outside = true;
                    }
                    else active |= 1 << l;
                    foreach (int v in viewers) cast[v, to < 0 ? rooms : to] = true;
                }
                if (roofed) outside = false;
                if (gone || (active == 0 && !outside)) return;
            }
        }

        private void Combine(bool[,] cast)
        {
            for (int i = 0; i <= rooms; i++)
                for (int j = 0; j <= rooms; j++)
                    if (cast[i, j]) cast[j, i] = true;
            for (int from = 0; from <= rooms; from++)
            {
                sees[from, from] = true;
                // 吹き抜けでつながった上下の部屋からの見え方も合わせる
                var own = new List<int> { from };
                for (int k = 0; k < own.Count; k++)
                    for (int r = 0; r < rooms; r++)
                        if (stacked[own[k], r] && !own.Contains(r)) own.Add(r);
                foreach (int o in own)
                    for (int r = 0; r <= rooms; r++)
                        if (cast[o, r] || o == r) sees[from, r] = true;
            }
            // 階段や吹き抜けが見えれば、その上下も見える
            for (int from = 0; from <= rooms; from++)
                foreach (int r in Enumerable.Range(0, rooms).Where(r => sees[from, r]).ToList())
                    for (int s = 0; s < rooms; s++)
                        if (stacked[r, s]) sees[from, s] = true;
        }
    }
}
