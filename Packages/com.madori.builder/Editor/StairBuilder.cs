using System;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// 階段の形。見た目の段と、つまずかずに登れる坂の当たり判定を別々に作る。
    /// 部屋の中では、uが横（登る向きの右が正）、vが登る向きの奥行。高さは階段を置いた階の床が0。
    /// </summary>
    public class StairBuilder
    {
        public readonly MeshBuilder steps = new MeshBuilder();
        public readonly MeshBuilder ramp = new MeshBuilder();

        private const float Slab = MadoriPlan.RoofThickness;
        private const float Landing = Room.Landing * MadoriPlan.Cell;
        private const float MaxRise = 0.19f, Core = 0.05f;

        private readonly Vector2 origin, forward, right;
        private readonly float half, depth;
        private readonly Material tread, riser, side;

        public StairBuilder(MadoriPlan plan, Room room)
        {
            Rect r = MadoriPlan.WorldRect(room.rect);
            forward = Forward(room.dir);
            right = new Vector2(forward.y, -forward.x);
            depth = room.Depth * MadoriPlan.Cell;
            half = r.width * r.height / depth / 2;
            origin = r.center - forward * (depth / 2);
            tread = MaterialLibrary.Floor(room);
            riser = MaterialLibrary.Get("Trim");
            side = MaterialLibrary.Wall(room);

            float storey = plan.Storey;
            int climb = room.Top - room.level;
            if (room.type == RoomType.StairsStraight) Straight(storey);
            else Turn(storey, climb, plan.Rail);
        }

        public static Vector2 Forward(int dir)
        {
            switch (dir & 3)
            {
                case 0: return Vector2.up;
                case 1: return Vector2.right;
                case 2: return Vector2.down;
                default: return Vector2.left;
            }
        }

        /// <summary>階段の上の、人の足元の高さ。光の計算点を置くのに使う。</summary>
        public static float HeightAt(MadoriPlan plan, Room room, Vector2 at)
        {
            Rect r = MadoriPlan.WorldRect(room.rect);
            Vector2 f = Forward(room.dir);
            float run = room.Depth * MadoriPlan.Cell - Landing * 2;
            float v = Vector2.Dot(at - r.center, f) + room.Depth * MadoriPlan.Cell / 2;
            float t = Mathf.Clamp01((v - Landing) / run);
            if (room.type == RoomType.StairsStraight) return plan.Storey * t;
            if (v < Landing) return 0f;
            return plan.Storey * (Vector2.Dot(at - r.center, new Vector2(f.y, -f.x)) > 0f ? t / 2 : 1f - t / 2);
        }

        private Vector3 P(float u, float v, float y)
        {
            Vector2 p = origin + right * u + forward * v;
            return new Vector3(p.x, y, p.y);
        }

        private Vector3 U(float sign) => new Vector3(right.x, 0, right.y) * sign;
        private Vector3 F(float sign) => new Vector3(forward.x, 0, forward.y) * sign;

        private void Both(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            steps.Quad(m, a, b, c, d, n);
            ramp.Quad(m, a, b, c, d, n);
        }

        private void Straight(float storey)
        {
            Flight(-half, half, Landing, depth - Landing, 0f, storey, true);
            Across(-half, half, depth - Landing, 0f, storey, 1);
        }

        private void Turn(float storey, int climb, float railHeight)
        {
            float back = depth - Landing;
            for (int s = 0; s < climb; s++)
            {
                float y0 = s * storey, mid = y0 + storey / 2, y1 = y0 + storey;
                bool solid = s == 0;
                Flight(0f, half, Landing, back, y0, mid, solid);
                Both(tread, P(-half, back, mid), P(half, back, mid), P(half, depth, mid), P(-half, depth, mid), Vector3.up);
                if (!solid)
                {
                    Both(side, P(-half, back, mid - Slab), P(half, back, mid - Slab), P(half, depth, mid - Slab), P(-half, depth, mid - Slab), Vector3.down);
                    Across(-half, half, back, mid - Slab, mid, -1);
                }
                Flight(-half, 0f, back, Landing, mid, y1, solid);
                Across(-half, 0f, Landing, solid ? 0f : y1 - Slab, y1, -1);
                // 上の階の踊り場の切り口
                Across(-half, half, Landing, y1 - Slab, y1, 1);
            }
            float top = climb * storey, rail = top + railHeight;
            Block(-Core, Core, Landing, back, 0f, rail);
            // いちばん上では、下りの階段がない側から落ちないようにする
            Block(Core, half, Landing, Landing + Core * 2, top - Slab, rail);
        }

        /// <summary>登る向きに垂直な面。</summary>
        private void Across(float u0, float u1, float v, float y0, float y1, int facing) =>
            Both(side, P(u0, v, y0), P(u1, v, y0), P(u1, v, y1), P(u0, v, y1), F(facing));

        private void Block(float u0, float u1, float v0, float v1, float y0, float y1)
        {
            Vector3 a = P(u0, v0, y0), b = P(u1, v1, y1);
            var size = new Vector3(Mathf.Abs(b.x - a.x), y1 - y0, Mathf.Abs(b.z - a.z));
            steps.Box(side, (a + b) / 2, size, 0.004f);
            ramp.Box(side, (a + b) / 2, size);
        }

        /// <summary>v0からv1へ登る段。solidなら床まで詰まった形、そうでなければ裏が斜めの板。</summary>
        private void Flight(float u0, float u1, float v0, float v1, float y0, float y1, bool solid)
        {
            int n = Mathf.CeilToInt((y1 - y0) / MaxRise);
            float dv = (v1 - v0) / n, dy = (y1 - y0) / n;
            float Under(float i) => solid ? 0f : y0 + dy * i - Slab;
            int way = Math.Sign(dv);
            for (int i = 0; i < n; i++)
            {
                float a = v0 + dv * i, b = a + dv, y = y0 + dy * (i + 1);
                steps.Quad(tread, P(u0, a, y), P(u1, a, y), P(u1, b, y), P(u0, b, y), Vector3.up);
                steps.Quad(riser, P(u0, a, y - dy), P(u1, a, y - dy), P(u1, a, y), P(u0, a, y), F(-way));
                foreach (float u in new[] { u0, u1 })
                    steps.Quad(side, P(u, a, Under(i)), P(u, b, Under(i + 1)), P(u, b, y), P(u, a, y), U(u == u0 ? -1 : 1));
            }
            Vector3 up = Vector3.up * Mathf.Abs(v1 - v0) - F(way) * (y1 - y0);
            // 段の角を結ぶ坂。1段ぶん手前から始まる
            ramp.Quad(tread, P(u0, v0 - dv, y0), P(u1, v0 - dv, y0), P(u1, v1 - dv, y1), P(u0, v1 - dv, y1), up.normalized);
            ramp.Quad(tread, P(u0, v1 - dv, y1), P(u1, v1 - dv, y1), P(u1, v1, y1), P(u0, v1, y1), Vector3.up);
            if (!solid) Both(side, P(u0, v0, y0 - Slab), P(u1, v0, y0 - Slab), P(u1, v1, y1 - Slab), P(u0, v1, y1 - Slab), -up.normalized);
        }
    }
}
