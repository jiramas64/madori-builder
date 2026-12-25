using System.Collections.Generic;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>デカおねモード。高さの寸法はMadoriPlanが持ち、ここでは切り替えと、間取りごとの拡大をする。</summary>
    public static class TallMode
    {
        private const float DefaultCeiling = 3.6f, Rooms = 1.5f;

        private static readonly (string normal, string tall)[] Mirrors = { ("mirror_s", "mirror_t"), ("mirror_l", "mirror_xl") };

        public static void Set(MadoriPlan plan, bool on)
        {
            if (plan.tall == on) return;
            plan.tall = on;
            if (on)
            {
                plan.normalCeiling = plan.ceilingHeight;
                plan.ceilingHeight = Mathf.Max(DefaultCeiling, plan.ceilingHeight);
            }
            else plan.ceilingHeight = Mathf.Clamp(plan.normalCeiling, MadoriPlan.MinCeiling, MadoriPlan.MaxCeiling);
            // 全身が映るよう、鏡は背の高いものと入れ替える
            foreach (Furniture f in plan.furniture)
            foreach ((string normal, string tall) in Mirrors)
                if (f.id == (on ? normal : tall))
                {
                    f.id = on ? tall : normal;
                    FurnitureCatalog.Snap(plan, f, f.position, false);
                    break;
                }
        }

        private static int Grow(int v) => Mathf.FloorToInt(v * Rooms + 0.5f);
        public static Vector2Int Grow(Vector2Int v) => new Vector2Int(Grow(v.x), Grow(v.y));

        /// <summary>
        /// 部屋・開口・家具の位置をまとめて広げ、家具も大きくする。
        /// すべての線を同じ式で動かすので、部屋どうしや壁と開口のつながりは変わらない。
        /// </summary>
        public static void Enlarge(MadoriPlan plan)
        {
            HashSet<Opening> valid = WallTopology.ValidOpenings(plan);
            foreach (Room r in plan.rooms)
            {
                Vector2Int a = Grow(r.rect.min), b = Grow(r.rect.max);
                r.rect = new RectInt(a, b - a);
            }
            foreach (Opening o in plan.openings) Grow(o);
            foreach (Barrier b in plan.barriers) Grow(b);
            foreach (Opening o in valid) Fit(plan, o);
            plan.spawn *= Rooms;
            // 台の位置が決まってから、上の物をのせる
            foreach (bool riders in new[] { false, true })
            foreach (Furniture f in plan.furniture)
            {
                if (FurnitureCatalog.OnTop(f) != riders) continue;
                float k = FurnitureCatalog.TallScale(f);
                // デカおねモードにしてから置いた物は、もう大きい
                if (f.scale < k) f.scale = Mathf.Min(f.scale * k, k);
                FurnitureCatalog.Snap(plan, f, f.position * Rooms, false);
            }
            plan.enlarged = true;
        }

        /// <summary>
        /// 階段の踊り場は広がらないので、踊り場に面した出入口がはみ出すことがある。そのときは、広げた範囲の中で縮める。
        /// </summary>
        private static void Fit(MadoriPlan plan, Opening o)
        {
            (int x, int y, int length) = (o.x, o.y, o.length);
            for (int len = length; len > 0; len--)
            for (int i = 0; i <= length - len; i++)
            {
                (o.x, o.y, o.length) = (o.vertical ? x : x + i, o.vertical ? y + i : y, len);
                if (WallTopology.ValidOpenings(plan).Contains(o)) return;
            }
            (o.x, o.y, o.length) = (x, y, length);
        }

        private static void Grow(EdgeSpan s)
        {
            Vector2Int a = new Vector2Int(s.x, s.y), b = Grow(a + (s.vertical ? new Vector2Int(0, s.length) : new Vector2Int(s.length, 0)));
            a = Grow(a);
            (s.x, s.y, s.length) = (a.x, a.y, s.vertical ? b.y - a.y : b.x - a.x);
        }
    }
}
