using System;
using System.Collections.Generic;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>開き戸と引き戸の、扉の枚数・大きさ・動く範囲。図とシーンの両方で使う。</summary>
    public class DoorLayout
    {
        public class Leaf
        {
            /// <summary>壁沿いの、扉の両端。開口の中央が0。hingeは吊元（引き戸では先に引き込まれる側）。</summary>
            public float hinge, tip;
            /// <summary>引き戸が動く距離。向きつき。</summary>
            public float slide;
            public float Width => Mathf.Abs(tip - hinge);
            /// <summary>吊元から先端への向き。</summary>
            public int Toward => tip > hinge ? 1 : -1;
        }

        public const float Thickness = 0.036f;
        public const float Frame = 0.05f;
        private const float C = MadoriPlan.Cell, T = MadoriPlan.WallThickness;
        /// <summary>引き込んだあとも、手をかけられるように残す幅。</summary>
        private const float Grip = 0.08f;

        public readonly Opening opening;
        public readonly List<Leaf> leaves = new List<Leaf>();
        /// <summary>扉が開く側。正側なら1、負側なら-1。</summary>
        public int Side => (opening.flip & 2) == 0 ? 1 : -1;
        public readonly float width;
        /// <summary>開けたときに通れる幅。</summary>
        public readonly float clear;

        /// <summary>from・toは枠の内側の両端。開口の中央が0。</summary>
        public DoorLayout(WallTopology topo, Opening o, float from, float to)
        {
            opening = o;
            width = to - from;
            bool hinged = o.kind == OpeningKind.Hinged, end = (o.flip & 1) == 1;
            const float gap = 0.001f;
            if (width > (hinged ? 1.2f : 1.7f))
            {
                float mid = (from + to) / 2;
                leaves.Add(new Leaf { hinge = from + gap, tip = mid });
                leaves.Add(new Leaf { hinge = to - gap, tip = mid });
            }
            else leaves.Add(end ? new Leaf { hinge = to - gap, tip = from + gap } : new Leaf { hinge = from + gap, tip = to - gap });
            clear = width;
            foreach (Leaf l in leaves)
            {
                if (hinged)
                {
                    clear -= Thickness;
                    continue;
                }
                bool e = l.Toward < 0;
                float room = o.length * C / 2 - Mathf.Abs(l.hinge) + Run(topo, o, e) * C - 0.02f;
                float move = Mathf.Clamp(Mathf.Min(l.Width - Grip, room), 0f, l.Width);
                l.slide = e ? move : -move;
                clear -= l.Width - move;
            }
        }

        /// <summary>図に描くときの、おおよその寸法。</summary>
        public DoorLayout(WallTopology topo, Opening o) : this(topo, o, -o.length * C / 2 + Frame, o.length * C / 2 - Frame) { }

        /// <summary>開口の横に続く、扉を引き込める壁の長さ（マス）。</summary>
        private static int Run(WallTopology topo, Opening o, bool end)
        {
            var first = new Edge(o.x, o.y, o.vertical);
            int n = 0;
            while (n < o.length && topo.edges.TryGetValue(first.Along(end ? o.length + n : -1 - n), out EdgeInfo i) && topo.IsPlainWall(i)) n++;
            return n;
        }

        /// <summary>開いた扉が通る範囲（メートル、上から見た長方形）。</summary>
        public IEnumerable<Rect> Swept()
        {
            if (opening.kind != OpeningKind.Hinged) yield break;
            Vector2 d = opening.Dir, n = opening.vertical ? Vector2.right : Vector2.up;
            foreach (Leaf l in leaves)
            {
                Vector2 a = opening.Center + d * l.hinge + n * (Side * T / 2), b = opening.Center + d * l.tip + n * (Side * (T / 2 + l.Width));
                yield return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
        }

        /// <summary>扉が当たる家具。なければnull。</summary>
        public static Furniture Hit(MadoriPlan plan, DoorLayout door)
        {
            foreach (Rect r in door.Swept())
                foreach (Furniture f in plan.furniture)
                {
                    if (f.level != door.opening.level || FurnitureCatalog.Height(f) < 0.1f) continue;
                    FurnitureDef d = FurnitureCatalog.Def(f);
                    if (d == null || d.elevation > 0f || FurnitureCatalog.OnTop(f)) continue;
                    // かすめる程度は見逃す
                    Vector2 s = FurnitureCatalog.Footprint(f) - Vector2.one * 0.1f;
                    if (s.x > 0 && s.y > 0 && r.Overlaps(new Rect(f.position - s / 2, s))) return f;
                }
            return null;
        }

        /// <summary>家具や壁に当たらず、人の通る場所をふさがない向きを選ぶ。</summary>
        public static void Orient(WallTopology topo, Opening o)
        {
            if (!o.IsDoor || !topo.edges.TryGetValue(new Edge(o.x, o.y, o.vertical), out EdgeInfo info)) return;
            int bestFlip = 0;
            float best = float.MaxValue;
            for (int flip = 0; flip < (o.kind == OpeningKind.Hinged ? 4 : 2); flip++)
            {
                o.flip = flip;
                var door = new DoorLayout(topo, o);
                float score = flip * 0.01f;
                if (o.kind == OpeningKind.Sliding) score -= door.clear * 10f;
                else
                {
                    int into = door.Side > 0 ? info.pos : info.neg;
                    if (Hit(topo.plan, door) != null) score += 20f;
                    foreach (Rect r in door.Swept())
                        foreach (Vector2 p in new[] { r.center, r.min + r.size * 0.1f, r.max - r.size * 0.1f, new Vector2(r.xMin + 0.05f, r.yMax - 0.05f), new Vector2(r.xMax - 0.05f, r.yMin + 0.05f) })
                        {
                            int x = Mathf.FloorToInt(p.x / C), y = Mathf.FloorToInt(p.y / C);
                            if (topo.RoomAtCell(x, y) != into) score += 5f;
                            else if (topo.FootingAt(x, y) != Footing.Floor) score += 5f;
                        }
                    // 部屋の中へ開く。玄関ドアは外へ開く
                    if (into >= 0 && !topo.Outdoorish(into))
                    {
                        RoomType t = topo.plan.rooms[into].type;
                        if (topo.Outdoorish(info.neg) || topo.Outdoorish(info.pos)) score += 2f;
                        else if (t == RoomType.Corridor || t == RoomType.Entrance || topo.plan.rooms[into].IsStairs) score += 3f;
                        else if (t == RoomType.Living || t == RoomType.Kitchen) score += 1f;
                    }
                    // 吊元は、部屋の角に近い側
                    if (door.leaves.Count == 1) score += Mathf.Min(6, Run(topo, o, (flip & 1) == 1)) * 0.1f;
                }
                if (score < best) (best, bestFlip) = (score, flip);
            }
            o.flip = bestFlip;
        }
    }
}
