using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>1つの階の床・壁・天井・屋根・枠・ガラスの形を作る。高さはその階の床が0。</summary>
    public class ShellBuilder
    {
        public class Glass
        {
            public Vector3 center, size;
            public string name;
        }

        /// <summary>部屋番号ごとのメッシュ。-1は外側。</summary>
        public readonly Dictionary<int, MeshBuilder> shells = new Dictionary<int, MeshBuilder>();
        public readonly MeshBuilder fittings = new MeshBuilder();
        public readonly List<Glass> glasses = new List<Glass>();

        /// <summary>枠の中に入れる扉。</summary>
        public class Door
        {
            public DoorLayout layout;
            public EdgeInfo info;
            public float y0, y1;
        }

        public readonly List<Door> doors = new List<Door>();

        private const float C = MadoriPlan.Cell;
        private const float T = MadoriPlan.WallThickness;
        private const float Slab = MadoriPlan.RoofThickness;
        private const float SkirtH = 0.07f, SkirtD = 0.012f;

        private readonly MadoriPlan plan;
        private readonly WallTopology topo, below, above;
        /// <summary>外壁の下端。1階だけ地面にもぐらせる。</summary>
        private readonly float bottom;
        private readonly Material trim, exterior, ceiling;

        public ShellBuilder(WallTopology topo, WallTopology below = null, WallTopology above = null)
        {
            this.topo = topo;
            this.below = below;
            this.above = above;
            bottom = topo.level == 0 ? -0.1f : 0f;
            plan = topo.plan;
            trim = MaterialLibrary.Get("Trim");
            exterior = MaterialLibrary.Get("Exterior");
            ceiling = MaterialLibrary.Get("Ceiling");
            for (int i = 0; i < plan.rooms.Count; i++)
                if (plan.rooms[i].On(topo.level)) Slabs(i);
            Roof();
            if (below != null) Underside();
            foreach (WallSegment s in topo.segments) Segment(s);
            foreach (Vector2Int p in topo.pillars) Pillar(p);
        }

        private MeshBuilder Shell(int room)
        {
            if (!shells.TryGetValue(room, out MeshBuilder b)) shells[room] = b = new MeshBuilder();
            return b;
        }

        private Material WallMaterial(int room) => topo.Outdoorish(room) ? exterior : MaterialLibrary.Wall(plan.rooms[room]);

        private bool HoleAbove(Vector2Int c) => above != null && above.HoleAt(c.x, c.y);

        private void Slabs(int i)
        {
            Room r = plan.rooms[i];
            var cells = new List<Vector2Int>();
            foreach (Vector2Int c in r.rect.allPositionsWithin) cells.Add(c);
            foreach (Rect q in Merge(cells.Where(c => !topo.HoleAt(c.x, c.y))))
                Flat(Shell(i), MaterialLibrary.Floor(r), q, 0f, Vector3.up);
            if (r.Outdoor) return;
            foreach (Rect q in Merge(cells.Where(c => !HoleAbove(c))))
                Flat(Shell(i), ceiling, q, plan.ceilingHeight, Vector3.down);
        }

        /// <summary>上の階が載っていない場所の屋根。</summary>
        private void Roof()
        {
            var cells = topo.cells.Where(c => !plan.rooms[c.Value].Outdoor && (above == null || !above.cells.ContainsKey(c.Key))).Select(c => c.Key);
            foreach (Rect q in Merge(cells, T / 2)) Flat(Shell(-1), exterior, q, plan.ceilingHeight + Slab, Vector3.up);
        }

        /// <summary>下の階からはみ出した床の、裏側と切り口。</summary>
        private void Underside()
        {
            var cells = topo.cells.Keys.Where(c => !topo.HoleAt(c.x, c.y) && below.Outdoorish(below.RoomAtCell(c.x, c.y)));
            foreach (Rect q in Merge(cells, T / 2)) Flat(Shell(-1), exterior, q, -Slab, Vector3.down);

            foreach (KeyValuePair<Edge, EdgeInfo> kv in topo.edges)
            {
                Edge e = kv.Key;
                if (kv.Value.neg >= 0 && kv.Value.pos >= 0) continue;
                bool outNeg = kv.Value.neg < 0;
                // 下の階の外壁が、この階の床まで届いている
                if (below.edges.TryGetValue(e, out EdgeInfo b) && !below.IsLow(b)
                    && below.Outdoorish(outNeg ? b.neg : b.pos) && !below.Outdoorish(outNeg ? b.pos : b.neg)) continue;
                Vector2Int step = e.vertical ? Vector2Int.up : Vector2Int.right, across = e.vertical ? Vector2Int.right : Vector2Int.up;
                Vector2Int outer = outNeg ? e.Start - across : e.Start, inner = outNeg ? e.Start : e.Start - across;
                // 出隅では伸ばし、入隅では縮める
                float Extend(Vector2Int s) => topo.RoomAtCell(outer.x + s.x, outer.y + s.y) >= 0 ? -T / 2
                    : topo.RoomAtCell(inner.x + s.x, inner.y + s.y) >= 0 ? 0f : T / 2;
                Vector2 dir = step, n = (Vector2)across * (outNeg ? -1 : 1), o = n * (T / 2);
                Upright(Shell(-1), exterior, (Vector2)e.Start * C - dir * Extend(-step) + o, (Vector2)e.End * C + dir * Extend(step) + o, -Slab, 0f, n);
            }
        }

        /// <summary>マスの集まりを、重ならない長方形にまとめる。growはまわりへのはみ出し。</summary>
        public static List<Rect> Merge(IEnumerable<Vector2Int> cells, float grow = 0f)
        {
            var left = new HashSet<Vector2Int>();
            // はみ出すときは、マス目の線とその間を別の列として数える
            foreach (Vector2Int c in cells)
                if (grow <= 0f) left.Add(c);
                else
                    for (int x = 0; x < 3; x++)
                    for (int y = 0; y < 3; y++) left.Add(new Vector2Int(c.x * 2 + x, c.y * 2 + y));
            float Low(int u) => grow <= 0f ? u * C : (u >> 1) * C + ((u & 1) == 0 ? -grow : grow);
            var list = new List<Rect>();
            foreach (Vector2Int s in left.OrderBy(c => c.y).ThenBy(c => c.x).ToList())
            {
                if (!left.Contains(s)) continue;
                int w = 1, h = 1;
                while (left.Contains(new Vector2Int(s.x + w, s.y))) w++;
                while (Enumerable.Range(s.x, w).All(x => left.Contains(new Vector2Int(x, s.y + h)))) h++;
                for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++) left.Remove(new Vector2Int(s.x + x, s.y + y));
                list.Add(Rect.MinMaxRect(Low(s.x), Low(s.y), Low(s.x + w), Low(s.y + h)));
            }
            return list;
        }

        private static void Flat(MeshBuilder b, Material m, Rect r, float y, Vector3 n) =>
            b.Quad(m, new Vector3(r.xMin, y, r.yMin), new Vector3(r.xMin, y, r.yMax),
                new Vector3(r.xMax, y, r.yMax), new Vector3(r.xMax, y, r.yMin), n);

        private static Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        private static void Upright(MeshBuilder b, Material m, Vector2 p0, Vector2 p1, float y0, float y1, Vector2 n)
        {
            if (y1 - y0 < 0.001f || (p1 - p0).sqrMagnitude < 1e-6f) return;
            b.Quad(m, V(p0, y0), V(p1, y0), V(p1, y1), V(p0, y1), new Vector3(n.x, 0, n.y));
        }

        /// <summary>壁の片面。屋内側なら足元に巾木をつける。床のない側では、床の厚みの分だけ下へ伸ばす。</summary>
        private void Face(int room, bool hole, Vector2 p0, Vector2 p1, float y0, float y1, Vector2 n)
        {
            if (room < 0 && y0 <= 0f) y0 = bottom;
            if (hole && y0 <= 0f) y0 = -Slab;
            MeshBuilder b = Shell(room);
            Upright(b, WallMaterial(room), p0, p1, y0, y1, n);
            if (y0 != 0f || topo.Outdoorish(room)) return;
            Vector2 o = n * SkirtD;
            Upright(b, trim, p0 + o, p1 + o, 0f, SkirtH, n);
            b.Quad(trim, V(p0, SkirtH), V(p1, SkirtH), V(p1 + o, SkirtH), V(p0 + o, SkirtH), Vector3.up);
            Vector2 along = (p1 - p0).normalized;
            Upright(b, trim, p0, p0 + o, 0f, SkirtH, -along);
            Upright(b, trim, p1, p1 + o, 0f, SkirtH, along);
        }

        private float TopFor(int room, float wallTop, bool low) =>
            !low && topo.Outdoorish(room) ? wallTop + Slab : wallTop;

        private void Segment(WallSegment s)
        {
            Vector2 dir = s.start.vertical ? Vector2.up : Vector2.right;
            Vector2 nPos = s.start.vertical ? Vector2.right : Vector2.up;
            Vector2 a = (Vector2)s.start.Start * C, b = a + dir * (s.length * C);
            bool low = topo.IsLow(s.info);
            float h = topo.Height(s.info);

            if (topo.IsOpen(s.info))
            {
                OpenEdge(s.info, a, b, nPos, low);
                return;
            }
            if (s.pillarAtStart) a += dir * (T / 2);
            if (s.pillarAtEnd) b -= dir * (T / 2);

            float lo = 0f, hi = 0f;
            OpeningPreset op = null;
            if (s.info.opening >= 0 && !topo.IsRail(s.info))
            {
                op = OpeningPreset.Get(plan.openings[s.info.opening].kind);
                lo = Mathf.Min(op.sill, h);
                hi = Mathf.Min(op.Top(plan), h);
            }
            foreach (int side in new[] { -1, 1 })
            {
                int room = side < 0 ? s.info.neg : s.info.pos;
                bool hole = WallTopology.IsHole(side < 0 ? s.info.negFoot : s.info.posFoot);
                Vector2 n = nPos * side, o = n * (T / 2);
                float top = TopFor(room, h, low);
                if (hole) BottomCap(a, b, a + o, b + o);
                if (op == null)
                {
                    Face(room, hole, a + o, b + o, 0f, top, n);
                    continue;
                }
                if (lo > 0f) Face(room, hole, a + o, b + o, 0f, lo, n);
                Face(room, hole, a + o, b + o, hi, top, n);
            }
            Vector2 half = nPos * (T / 2);
            if (low && (op == null || hi < h)) TopCap(a, b, half, h);
            if (!low) CapUnderHole(s, a, b, half, h);
            if (op != null) OpeningTrim(s, op, a, b, dir, nPos, lo, hi, h);
        }

        private void BottomCap(Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
            Shell(-1).Quad(trim, V(a, -Slab), V(b, -Slab), V(d, -Slab), V(c, -Slab), Vector3.down);

        /// <summary>両側が吹き抜けの下にあり、上の階に壁がなければ、壁の上端が見える。</summary>
        private void CapUnderHole(WallSegment s, Vector2 a, Vector2 b, Vector2 half, float h)
        {
            if (above == null) return;
            Vector2 dir = (b - a).normalized;
            for (int i = 0; i < s.length; i++)
            {
                Edge e = s.start.Along(i);
                Vector2Int c = e.Start, d = e.vertical ? new Vector2Int(e.x - 1, e.y) : new Vector2Int(e.x, e.y - 1);
                if (!HoleAbove(c) || !HoleAbove(d) || (above.edges.TryGetValue(e, out EdgeInfo up) && !above.IsOpen(up))) continue;
                TopCap(i == 0 ? a : (Vector2)e.Start * C, i == s.length - 1 ? b : (Vector2)e.End * C, half, h);
            }
        }

        private void TopCap(Vector2 a, Vector2 b, Vector2 half, float y) =>
            Shell(-1).Quad(trim, V(a - half, y), V(b - half, y), V(b + half, y), V(a + half, y), Vector3.up);

        /// <summary>壁を抜いた場所が屋外に面するとき、床と屋根の切り口をふさぐ。</summary>
        private void OpenEdge(EdgeInfo info, Vector2 a, Vector2 b, Vector2 nPos, bool low)
        {
            foreach (int side in new[] { -1, 1 })
            {
                int outer = side < 0 ? info.neg : info.pos;
                if (!topo.Outdoorish(outer)) continue;
                Vector2 n = nPos * side;
                if (outer < 0) Upright(Shell(-1), exterior, a, b, bottom, 0f, n);
                if (!low) Upright(Shell(-1), exterior, a + n * (T / 2), b + n * (T / 2), plan.ceilingHeight, plan.ceilingHeight + Slab, n);
                if (!low) Shell(-1).Quad(exterior, V(a, plan.ceilingHeight), V(b, plan.ceilingHeight),
                    V(b + n * (T / 2), plan.ceilingHeight), V(a + n * (T / 2), plan.ceilingHeight), Vector3.down);
            }
        }

        private void OpeningTrim(WallSegment s, OpeningPreset op, Vector2 a, Vector2 b, Vector2 dir, Vector2 nPos, float lo, float hi, float h)
        {
            Vector2 half = nPos * (T / 2);
            // 開口の内側（左右・上・下）
            Upright(fittings, trim, a - half, a + half, lo, hi, dir);
            Upright(fittings, trim, b - half, b + half, lo, hi, -dir);
            if (hi < h) fittings.Quad(trim, V(a - half, hi), V(b - half, hi), V(b + half, hi), V(a + half, hi), Vector3.down);
            float sillY = lo > 0f ? lo : 0.003f;
            fittings.Quad(trim, V(a - half, sillY), V(b - half, sillY), V(b + half, sillY), V(a + half, sillY), Vector3.up);
            if (lo <= 0f)
            {
                if (s.info.neg < 0) Upright(fittings, trim, a - half, b - half, bottom, sillY, -nPos);
                if (s.info.pos < 0) Upright(fittings, trim, a + half, b + half, bottom, sillY, nPos);
            }

            // 枠
            const float fw = 0.05f, proud = 0.03f;
            Vector3 Size(float along, float y) => s.start.vertical ? new Vector3(T + proud, y, along) : new Vector3(along, y, T + proud);
            fittings.Box(trim, V(a + dir * fw / 2, (lo + hi) / 2), Size(fw, hi - lo), 0.004f);
            fittings.Box(trim, V(b - dir * fw / 2, (lo + hi) / 2), Size(fw, hi - lo), 0.004f);
            if (hi < h) fittings.Box(trim, V((a + b) / 2, hi - fw / 2), Size((b - a).magnitude - fw * 2, fw), 0.004f);
            if (lo > 0f) fittings.Box(trim, V((a + b) / 2, lo + fw / 2), Size((b - a).magnitude - fw * 2, fw), 0.004f);
            if (op.kind == OpeningKind.Door) return;
            Opening opening = plan.openings[s.info.opening];
            if (opening.IsDoor)
            {
                Vector2 c = opening.Center;
                doors.Add(new Door
                {
                    layout = new DoorLayout(topo, opening, Vector2.Dot(a - c, dir) + fw, Vector2.Dot(b - c, dir) - fw),
                    info = s.info, y0 = 0.01f, y1 = hi - fw - 0.004f
                });
                return;
            }

            // ガラス戸。掃き出し窓は片側に寄せて、半分を通れるようにする。
            float y0 = lo > 0f ? lo + fw : 0.01f, y1 = hi - fw;
            Vector2 ia = a + dir * fw, ib = b - dir * fw, mid = (ia + ib) / 2;
            Vector2 track = nPos * 0.022f;
            Pane(s, ia - track, mid + dir * 0.02f - track, y0, y1, dir);
            if (op.kind == OpeningKind.Window) Pane(s, mid - dir * 0.02f + track, ib + track, y0, y1, dir);
            else Pane(s, ia + track + dir * 0.06f, mid + dir * 0.08f + track, y0, y1, dir);
        }

        private void Pane(WallSegment s, Vector2 a, Vector2 b, float y0, float y1, Vector2 dir)
        {
            const float w = 0.035f, d = 0.03f;
            Material m = MaterialLibrary.Get("Black");
            Vector3 Size(float along, float y, float depth) => s.start.vertical ? new Vector3(depth, y, along) : new Vector3(along, y, depth);
            float len = (b - a).magnitude;
            Vector2 c = (a + b) / 2;
            fittings.Box(m, V(a + dir * w / 2, (y0 + y1) / 2), Size(w, y1 - y0, d));
            fittings.Box(m, V(b - dir * w / 2, (y0 + y1) / 2), Size(w, y1 - y0, d));
            fittings.Box(m, V(c, y0 + w / 2), Size(len - w * 2, w, d));
            fittings.Box(m, V(c, y1 - w / 2), Size(len - w * 2, w, d));
            glasses.Add(new Glass
            {
                name = "Glass",
                center = V(c, (y0 + y1) / 2),
                size = Size(len - w * 2, y1 - y0 - w * 2, 0.008f)
            });
        }

        /// <summary>壁の角・端・T字に立つ柱。壁が当たらない面だけを作る。</summary>
        private void Pillar(Vector2Int node)
        {
            var infos = new EdgeInfo[4];
            var has = new bool[4];
            bool allLow = true;
            for (int d = 0; d < 4; d++)
            {
                has[d] = topo.WallFrom(node, d, out infos[d]);
                if (has[d] && !topo.IsLow(infos[d])) allLow = false;
            }
            float h = allLow ? plan.Rail : plan.ceilingHeight;
            Vector2 p = (Vector2)node * C;
            bool capped = !allLow && above != null;
            for (int x = -1; x <= 0; x++)
            for (int y = -1; y <= 0; y++)
            {
                Vector2Int c = node + new Vector2Int(x, y);
                capped = capped && HoleAbove(c);
                if (!topo.HoleAt(c.x, c.y)) continue;
                Vector2 q = new Vector2(x == 0 ? 1 : -1, y == 0 ? 1 : -1) * (T / 2);
                BottomCap(p, p + new Vector2(q.x, 0), p + new Vector2(0, q.y), p + q);
            }
            if (capped && !above.pillars.Contains(node)) TopCap(p - new Vector2(T / 2, 0), p + new Vector2(T / 2, 0), new Vector2(0, T / 2), h);
            for (int d = 0; d < 4; d++)
            {
                Vector2 n = WallTopology.Dirs[d], t = new Vector2(-n.y, n.x);
                float from = has[d] ? topo.Height(infos[d]) : 0f;
                if (has[d] && from >= h) continue;
                Vector2 c = p + n * (T / 2);
                // 同じ向きの両側で部屋が違うことがあるので、面を左右半分ずつ塗り分ける
                foreach (int side in new[] { -1, 1 })
                {
                    Vector2 cell = p + (n + t * side) * (C / 2);
                    int cx = Mathf.FloorToInt(cell.x / C), cy = Mathf.FloorToInt(cell.y / C);
                    int room = topo.RoomAtCell(cx, cy);
                    Face(room, topo.HoleAt(cx, cy), c, c + t * side * (T / 2), from, TopFor(room, h, allLow), n);
                }
            }
            if (allLow) TopCap(p - new Vector2(T / 2, 0), p + new Vector2(T / 2, 0), new Vector2(0, T / 2), h);
        }
    }
}
