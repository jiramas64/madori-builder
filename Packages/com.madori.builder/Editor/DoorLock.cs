using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>ドアの鍵の、ボタンの場所と「中」にあたる部屋。図とシーンの両方で使う。</summary>
    public static class DoorLock
    {
        private const float C = MadoriPlan.Cell, T = MadoriPlan.WallThickness;
        /// <summary>ドアの端からボタンまでの、いちばん遠い距離。</summary>
        private const float Reach = 1.5f;

        /// <summary>照明スイッチと重ならないよう、その下に付ける。</summary>
        public static float Height(MadoriPlan plan) => plan.SwitchHeight - 0.2f;

        public static int Inner(EdgeInfo e, LockSide side) => side == LockSide.Pos ? e.pos : e.neg;

        /// <summary>鍵をかけたくなる側。トイレや寝室は中、玄関は家の中を選ぶ。</summary>
        public static LockSide Guess(WallTopology topo, Opening o)
        {
            if (!topo.edges.TryGetValue(new Edge(o.x, o.y, o.vertical), out EdgeInfo e)) return LockSide.Pos;
            int pos = Privacy(topo.plan, e.pos), neg = Privacy(topo.plan, e.neg);
            if (pos == neg) return (o.flip & 2) == 0 ? LockSide.Pos : LockSide.Neg;
            return pos > neg ? LockSide.Pos : LockSide.Neg;
        }

        private static int Privacy(MadoriPlan plan, int room)
        {
            if (room < 0) return -1;
            switch (plan.rooms[room].type)
            {
                case RoomType.Toilet: return 9;
                case RoomType.Bath: return 8;
                case RoomType.Washroom: return 7;
                case RoomType.Bedroom:
                case RoomType.Soundproof:
                case RoomType.Muffled: return 6;
                case RoomType.Washitsu: return 5;
                case RoomType.Living: return 4;
                case RoomType.Kitchen: return 3;
                case RoomType.Closet: return 2;
                case RoomType.Balcony:
                case RoomType.Void: return 0;
                default: return 1;
            }
        }

        /// <summary>ボタンを付ける壁の面。取っ手に近く、家具に隠れない所を選ぶ。</summary>
        public static bool FindSpot(WallTopology topo, Opening o, out Vector2 at, out Vector2 normal)
        {
            const float margin = 0.1f;
            (at, normal) = (default, default);
            if (!topo.edges.TryGetValue(new Edge(o.x, o.y, o.vertical), out EdgeInfo e)) return false;
            int room = Inner(e, o.lockSide);
            if (room < 0) return false;
            // 取っ手のある端を優先し、吊元の側は少し遠いとみなす
            var layout = new DoorLayout(topo, o);
            var ends = new List<(Vector2 p, float cost)>();
            foreach (bool end in new[] { false, true })
            {
                bool hinge = layout.leaves.Count == 1 && end == ((o.flip & 1) == 1);
                ends.Add((end ? o.End : o.Start, hinge ? 0.3f : 0f));
            }
            float best = Reach;
            foreach (WallSegment s in topo.segments)
            {
                if (!topo.IsPlainWall(s.info) || (s.info.neg != room && s.info.pos != room)) continue;
                bool positive = s.info.pos == room;
                if ((positive ? s.info.posFoot : s.info.negFoot) != Footing.Floor) continue;
                Vector2 dir = s.start.vertical ? Vector2.up : Vector2.right, n = (s.start.vertical ? Vector2.right : Vector2.up) * (positive ? 1 : -1);
                float a = (s.pillarAtStart ? T / 2 : 0f) + margin, b = s.length * C - (s.pillarAtEnd ? T / 2 : 0f) - margin;
                for (float t = a; t <= b + 0.001f; t += 0.05f)
                {
                    Vector2 p = (Vector2)s.start.Start * C + dir * t + n * (T / 2);
                    float score = ends.Min(k => (k.p - p).magnitude + k.cost);
                    if (score >= best || Blocked(topo.plan, p, topo.level, Height(topo.plan))) continue;
                    (best, at, normal) = (score, p, n);
                }
            }
            return best < Reach;
        }

        /// <summary>壁の前に、その高さまで届く家具があるか。</summary>
        public static bool Blocked(MadoriPlan plan, Vector2 p, int level, float height = 1.05f)
        {
            foreach (Furniture f in plan.furniture)
            {
                if (f.level != level || FurnitureCatalog.OnTop(f) || FurnitureCatalog.Height(f) < height - 0.05f) continue;
                Vector2 half = FurnitureCatalog.Footprint(f) / 2 + Vector2.one * 0.08f;
                if (Mathf.Abs(p.x - f.position.x) < half.x && Mathf.Abs(p.y - f.position.y) < half.y) return true;
            }
            return false;
        }

        /// <summary>
        /// 鍵をかけたときに「中」になる部屋。ドアを通らずに行ける部屋を集める。玄関なら家じゅうになる。
        /// ほかの道で外側へ回れるときは、ボタンのある部屋だけにする。
        /// </summary>
        public static List<int> Inside(WallTopology[] topos, Opening o)
        {
            MadoriPlan plan = topos[0].plan;
            EdgeInfo door = topos[o.level].edges[new Edge(o.x, o.y, o.vertical)];
            int from = Inner(door, o.lockSide), outer = door.pos == from ? door.neg : door.pos;
            var links = new List<(int a, int b)>();
            foreach (WallTopology t in topos)
            foreach (EdgeInfo i in t.edges.Values)
            {
                if (i.neg < 0 || i.pos < 0 || i.Blocked) continue;
                if (i.auto || (i.opening >= 0 && plan.openings[i.opening] != o && OpeningPreset.Get(plan.openings[i.opening].kind).Passable)) links.Add((i.neg, i.pos));
            }
            var found = new List<int> { from };
            for (int k = 0; k < found.Count; k++)
                foreach ((int a, int b) in links)
                {
                    int to = a == found[k] ? b : b == found[k] ? a : -1;
                    if (to >= 0 && !found.Contains(to)) found.Add(to);
                }
            return outer >= 0 && found.Contains(outer) ? new List<int> { from } : found;
        }
    }
}
