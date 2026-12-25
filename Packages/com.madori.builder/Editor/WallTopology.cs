using System;
using System.Collections.Generic;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>グリッド1マス分の壁の位置。縦は(x,y)-(x,y+1)、横は(x,y)-(x+1,y)。</summary>
    public readonly struct Edge : IEquatable<Edge>
    {
        public readonly int x, y;
        public readonly bool vertical;
        public Edge(int x, int y, bool vertical) { this.x = x; this.y = y; this.vertical = vertical; }
        public Edge Along(int i) => vertical ? new Edge(x, y + i, true) : new Edge(x + i, y, false);
        public Vector2Int Start => new Vector2Int(x, y);
        public Vector2Int End => vertical ? new Vector2Int(x, y + 1) : new Vector2Int(x + 1, y);
        public bool Equals(Edge o) => x == o.x && y == o.y && vertical == o.vertical;
        public override bool Equals(object o) => o is Edge e && Equals(e);
        public override int GetHashCode() => (x * 73856093) ^ (y * 19349663) ^ (vertical ? 83492791 : 0);
    }

    public struct EdgeInfo
    {
        /// <summary>負側（左または下）と正側の部屋番号。-1は屋外。</summary>
        public int neg, pos;
        public int opening;
        public Footing negFoot, posFoot;
        /// <summary>階段・吹き抜けと共用の部屋との境目で、初めから壁がない。</summary>
        public bool auto;

        public bool Drops => (negFoot == Footing.Drop) != (posFoot == Footing.Drop);
        public bool Blocked => Impassable(negFoot) || Impassable(posFoot);
        private static bool Impassable(Footing f) => f == Footing.Solid || f == Footing.Passing;
    }

    public class WallSegment
    {
        public Edge start;
        public int length;
        public EdgeInfo info;
        public bool pillarAtStart, pillarAtEnd;
    }

    /// <summary>
    /// 部屋の並びから壁を求める。隣り合う部屋の境界は1マスにつき1枚しか存在しないので、壁は自然に1枚にまとまる。
    /// </summary>
    public class WallTopology
    {
        public readonly MadoriPlan plan;
        public readonly int level;
        public readonly Dictionary<Vector2Int, int> cells = new Dictionary<Vector2Int, int>();
        public readonly Dictionary<Edge, EdgeInfo> edges = new Dictionary<Edge, EdgeInfo>();
        public readonly HashSet<int> validOpenings = new HashSet<int>();
        public readonly HashSet<Vector2Int> pillars = new HashSet<Vector2Int>();
        public readonly List<WallSegment> segments = new List<WallSegment>();

        // 右・上・左・下
        public static readonly Vector2Int[] Dirs = { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };

        public static WallTopology[] All(MadoriPlan plan)
        {
            var all = new WallTopology[plan.LevelCount];
            for (int l = 0; l < all.Length; l++) all[l] = new WallTopology(plan, l);
            return all;
        }

        /// <summary>どれかの階で壁に合っている開口。</summary>
        public static HashSet<Opening> ValidOpenings(MadoriPlan plan)
        {
            var set = new HashSet<Opening>();
            foreach (WallTopology t in All(plan))
                foreach (int i in t.validOpenings) set.Add(plan.openings[i]);
            return set;
        }

        public WallTopology(MadoriPlan plan, int level = 0)
        {
            this.plan = plan;
            this.level = level;
            for (int i = 0; i < plan.rooms.Count; i++)
                if (plan.rooms[i].On(level)) foreach (Vector2Int c in plan.rooms[i].rect.allPositionsWithin)
                    if (!cells.ContainsKey(c)) cells[c] = i;

            foreach (Vector2Int c in cells.Keys)
            {
                AddEdge(new Edge(c.x, c.y, true));
                AddEdge(new Edge(c.x + 1, c.y, true));
                AddEdge(new Edge(c.x, c.y, false));
                AddEdge(new Edge(c.x, c.y + 1, false));
            }

            for (int i = 0; i < plan.openings.Count; i++)
            {
                Opening o = plan.openings[i];
                if (o.level != level || !CanPlace(o)) continue;
                validOpenings.Add(i);
                for (int k = 0; k < o.length; k++)
                {
                    Edge e = new Edge(o.x, o.y, o.vertical).Along(k);
                    EdgeInfo info = edges[e];
                    info.opening = i;
                    edges[e] = info;
                }
            }
            BuildPillars();
            BuildSegments();
        }

        public int RoomAtCell(int x, int y) => cells.TryGetValue(new Vector2Int(x, y), out int r) ? r : -1;

        private void AddEdge(Edge e)
        {
            if (edges.ContainsKey(e)) return;
            int neg = e.vertical ? RoomAtCell(e.x - 1, e.y) : RoomAtCell(e.x, e.y - 1);
            int pos = RoomAtCell(e.x, e.y);
            if (neg == pos) return;
            var info = new EdgeInfo
            {
                neg = neg, pos = pos, opening = -1,
                negFoot = e.vertical ? FootingAt(e.x - 1, e.y) : FootingAt(e.x, e.y - 1),
                posFoot = FootingAt(e.x, e.y)
            };
            info.auto = !info.Blocked && Joined(neg, pos);
            edges[e] = info;
        }

        public Footing FootingAt(int x, int y)
        {
            int r = RoomAtCell(x, y);
            return r < 0 ? Footing.Floor : plan.rooms[r].FootingAt(x, y, level);
        }

        /// <summary>この階の床がなく、下の階が見える場所か。</summary>
        public bool HoleAt(int x, int y) => IsHole(FootingAt(x, y));

        public static bool IsHole(Footing f) => f == Footing.Drop || f == Footing.Passing;

        /// <summary>階段か吹き抜けが、共用の部屋に開いているか。</summary>
        private bool Joined(int a, int b)
        {
            if (a < 0 || b < 0) return false;
            Room p = plan.rooms[a], q = plan.rooms[b];
            bool sp = p.IsStairs || p.IsVoid, sq = q.IsStairs || q.IsVoid;
            return (sp || sq) && (sp ? p.open : Shared(p.type)) && (sq ? q.open : Shared(q.type));
        }

        private static bool Shared(RoomType t) =>
            t == RoomType.Living || t == RoomType.Kitchen || t == RoomType.Corridor || t == RoomType.Entrance;

        /// <summary>種類に合う足元で、すべてのマスが同じ2部屋の境界にあり、ほかの開口と重ならないか。</summary>
        public bool CanPlace(Opening o)
        {
            if (o.length < 1) return false;
            Edge first = new Edge(o.x, o.y, o.vertical);
            if (!edges.TryGetValue(first, out EdgeInfo a) || a.auto) return false;
            if (OpeningPreset.Get(o.kind).Passable)
            {
                // 階段の途中や、上の階の外側には出られない
                if (a.Blocked || (level > 0 && (a.neg < 0 || a.pos < 0))) return false;
                bool drop = a.negFoot == Footing.Drop || a.posFoot == Footing.Drop;
                if (drop && (o.kind != OpeningKind.Open || Outdoorish(a.neg) || Outdoorish(a.pos))) return false;
            }
            for (int k = 0; k < o.length; k++)
            {
                if (!edges.TryGetValue(first.Along(k), out EdgeInfo b)) return false;
                if (!Same(a, b) || b.opening >= 0) return false;
            }
            return true;
        }

        public bool Outdoorish(int room) => room < 0 || plan.rooms[room].Outdoor;

        private bool Passage(EdgeInfo i) => i.auto || (i.opening >= 0 && plan.openings[i.opening].kind == OpeningKind.Open);

        /// <summary>壁がなく、片側だけが下の階へ落ちる場所。手すり壁になる。</summary>
        public bool IsRail(EdgeInfo i) => Passage(i) && i.Drops;

        public bool IsLow(EdgeInfo i) => IsRail(i) || (Outdoorish(i.neg) && Outdoorish(i.pos));

        /// <summary>「壁を抜く」でつながった、ひと続きの部屋。階段や吹き抜けは、別の部屋とみなす。</summary>
        public List<int> Joined(int room)
        {
            var found = new List<int> { room };
            for (int i = 0; i < found.Count; i++)
                foreach (EdgeInfo e in edges.Values)
                {
                    if (e.opening < 0 || plan.openings[e.opening].kind != OpeningKind.Open) continue;
                    int other = e.neg == found[i] ? e.pos : e.pos == found[i] ? e.neg : -1;
                    if (other >= 0 && !found.Contains(other)) found.Add(other);
                }
            return found;
        }

        /// <summary>開口も切れ目もない、天井までの壁か。</summary>
        public bool IsPlainWall(EdgeInfo i) => i.opening < 0 && !i.auto && !IsLow(i);

        public float Height(EdgeInfo i) => IsLow(i) ? plan.Rail : plan.ceilingHeight;

        public bool IsOpen(EdgeInfo i) => Passage(i) && !i.Drops;

        /// <summary>節点から方向dへ伸びる壁。「壁を抜く」の区間は壁として数えない。</summary>
        public bool WallFrom(Vector2Int node, int d, out EdgeInfo info) =>
            edges.TryGetValue(EdgeFrom(node, d), out info) && !IsOpen(info);

        public static Edge EdgeFrom(Vector2Int n, int d)
        {
            switch (d)
            {
                case 0: return new Edge(n.x, n.y, false);
                case 1: return new Edge(n.x, n.y, true);
                case 2: return new Edge(n.x - 1, n.y, false);
                default: return new Edge(n.x, n.y - 1, true);
            }
        }

        private void BuildPillars()
        {
            var nodes = new HashSet<Vector2Int>();
            foreach (Edge e in edges.Keys) { nodes.Add(e.Start); nodes.Add(e.End); }
            foreach (Vector2Int n in nodes)
            {
                var has = new bool[4];
                var infos = new EdgeInfo[4];
                int count = 0;
                for (int d = 0; d < 4; d++)
                    if (has[d] = WallFrom(n, d, out infos[d])) count++;
                if (count == 0) continue;
                bool straight = count == 2 &&
                    ((has[0] && has[2] && Straight(infos[0], infos[2])) || (has[1] && has[3] && Straight(infos[1], infos[3])));
                if (!straight) pillars.Add(n);
            }
        }

        private bool Straight(EdgeInfo a, EdgeInfo b) => Same(a, b) && IsLow(a) == IsLow(b);

        private static bool Same(EdgeInfo a, EdgeInfo b) =>
            a.neg == b.neg && a.pos == b.pos && a.negFoot == b.negFoot && a.posFoot == b.posFoot;

        private void BuildSegments()
        {
            var sorted = new List<Edge>(edges.Keys);
            sorted.Sort((a, b) =>
            {
                if (a.vertical != b.vertical) return a.vertical ? 1 : -1;
                int la = a.vertical ? a.x : a.y, lb = b.vertical ? b.x : b.y;
                if (la != lb) return la.CompareTo(lb);
                return (a.vertical ? a.y : a.x).CompareTo(b.vertical ? b.y : b.x);
            });
            WallSegment cur = null;
            foreach (Edge e in sorted)
            {
                EdgeInfo info = edges[e];
                if (cur != null && cur.start.Along(cur.length).Equals(e) && Same(cur.info, info)
                    && cur.info.opening == info.opening && !pillars.Contains(e.Start))
                {
                    cur.length++;
                }
                else
                {
                    cur = new WallSegment { start = e, length = 1, info = info, pillarAtStart = pillars.Contains(e.Start) };
                    segments.Add(cur);
                }
                cur.pillarAtEnd = pillars.Contains(e.End);
            }
        }

        public List<string> Validate() => PlanChecker.Check(plan);
    }
}
