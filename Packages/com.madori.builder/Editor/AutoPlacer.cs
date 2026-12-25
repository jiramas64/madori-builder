using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>見つけた動画プレイヤーとベッドキットに合う場所を、間取りから探して置く。</summary>
    public static class AutoPlacer
    {
        public const float TableFromBack = 0.42f;
        private const float TableHalf = 0.18f, TableGap = 0.25f;

        // ---- 動画プレイヤー ----

        /// <summary>ソファの正面の壁に置く。テレビがあれば置き換える。置けなければ間取りを変えずに-1を返す。</summary>
        public static int PlaceVideo(MadoriPlan plan, FurnitureDef def, out string message)
        {
            foreach (int room in RoomsByUse(plan, RoomType.Living))
            {
                bool InRoom(Furniture f) => plan.RoomAt(f.position, f.level) == room;
                bool Replaced(Furniture f) => InRoom(f) && (f.id == "tv" || FurnitureCatalog.Def(f)?.role == AssetRole.Video);
                Furniture sofa = plan.furniture.FirstOrDefault(f => InRoom(f) && FurnitureCatalog.Def(f)?.sofa == true);
                Furniture tv = plan.furniture.FirstOrDefault(f => InRoom(f) && f.id == "tv");
                Furniture made = null;
                float best = float.MaxValue;
                foreach (float scale in new[] { 1f, 0.85f, 0.7f, 0.55f })
                {
                    var f = new Furniture { id = def.id, scale = scale, level = plan.rooms[room].level };
                    // 画面が小さくなるぶんだけ不利にするが、ソファの正面なら小さくても優先する
                    float score = FindWall(plan, room, f, o => Replaced(o) || FurnitureCatalog.Height(o) < 0.55f, 0f, c => VideoScore(plan, room, c, sofa, tv)) + (1f - scale) * 6f;
                    if (score < best) (best, made) = (score, f);
                }
                if (made == null) continue;
                plan.furniture.RemoveAll(Replaced);
                if (tv != null)
                {
                    var board = new Furniture { id = "tvboard", rotation = made.rotation, level = made.level, scale = tv.scale };
                    FurnitureCatalog.Snap(plan, board, made.position, false);
                    if (!plan.furniture.Any(f => f.level == board.level && !Flat(f) && Overlap(f, board))) plan.furniture.Add(board);
                }
                plan.furniture.Add(made);
                message = $"「{plan.rooms[room].name}」に{def.label}を置きました。";
                return plan.furniture.Count - 1;
            }
            message = "画面を置ける壁が見つかりませんでした。窓や出入口のない壁を1.4m以上あけてください。";
            return -1;
        }

        private static float VideoScore(MadoriPlan plan, int room, Furniture c, Furniture sofa, Furniture tv)
        {
            Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
            Vector2 back = Dir(c.rotation), side = new Vector2(back.y, -back.x);
            if (sofa != null)
            {
                Vector2 v = c.position - sofa.position, front = -Dir(sofa.rotation);
                float score = Mathf.Abs(Vector2.Dot(v, new Vector2(front.y, -front.x))) * 2f + Mathf.Abs(Vector2.Dot(v, front) - 2.5f) * 0.5f;
                return score + (Vector2.Dot(v, front) <= 0f ? 100f : 0f) + (c.rotation != ((sofa.rotation + 2) & 3) ? 20f : 0f);
            }
            if (tv != null && c.rotation == tv.rotation) return Vector2.Distance(c.position, tv.position) - 100f;
            float depth = Mathf.Abs(Vector2.Dot(r.size, back));
            return Mathf.Abs(Vector2.Dot(c.position - r.center, side)) * 0.5f - depth;
        }

        // ---- ペン・時計・案内ボード ----

        private static readonly RoomType[] Hidden = { RoomType.Bath, RoomType.Washroom, RoomType.Toilet, RoomType.Closet, RoomType.Balcony, RoomType.Stairs, RoomType.StairsStraight, RoomType.Void };

        /// <summary>壁にかける。ペンは手が届くよう、前があいた壁を選ぶ。</summary>
        public static int PlaceOnWall(MadoriPlan plan, FurnitureDef def, out string message)
        {
            bool board = def.role == AssetRole.Board || def.category == FurnitureCatalog.Boards;
            if (def.role == AssetRole.Pen)
            {
                int placed = plan.furniture.FindIndex(f => FurnitureCatalog.Def(f)?.role == AssetRole.Pen);
                if (placed >= 0)
                {
                    message = "ペンは、もう置いてあります。モデルは右の欄で変えられます。";
                    return placed;
                }
            }
            if (plan.rooms.Count > 0)
            {
                plan.TrySpawn(out Vector2 spawn, out int level);
                // 案内ボードは入ってすぐ見える所、ほかは人の集まる部屋
                IEnumerable<int> rooms = Enumerable.Range(0, plan.rooms.Count).Where(i => !Hidden.Contains(plan.rooms[i].type));
                rooms = board
                    ? rooms.OrderBy(i => plan.rooms[i].level == level ? 0 : 1).ThenBy(i => i == plan.RoomAt(spawn, level) ? 0f : Vector2.Distance(MadoriPlan.WorldRect(plan.rooms[i].rect).center, spawn))
                    : RoomsByUse(plan, RoomType.Living);
                foreach (int room in rooms.ToList())
                {
                    var f = new Furniture { id = def.id, level = plan.rooms[room].level };
                    if (plan.tall) f.scale = FurnitureCatalog.TallScale(f);
                    float bottom = FurnitureCatalog.WallCenter(plan, f) - def.size.y * FurnitureCatalog.Scale(f) / 2;
                    Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
                    float score = FindWall(plan, room, f, o => Flat(o) || (!def.needsReach && FurnitureCatalog.Height(o) < bottom - 0.05f), 0.3f, c =>
                    {
                        Vector2 half = FurnitureCatalog.Footprint(c) / 2, front = -Dir(c.rotation);
                        if (def.needsReach)
                        {
                            const float stand = 0.6f;
                            Vector2 size = (c.rotation & 1) == 0 ? new Vector2(half.x * 2, stand) : new Vector2(stand, half.y * 2);
                            var area = new Rect(c.position + front * (stand / 2 + 0.05f) - size / 2, size);
                            if (plan.furniture.Any(o => o.level == c.level && !Flat(o) && Overlap(o, area))) return float.NaN;
                        }
                        // 開いた扉の裏には隠さない
                        if (plan.openings.Any(o => o.level == c.level && o.kind == OpeningKind.Hinged && new DoorLayout(new WallTopology(plan, c.level), o).Swept().Any(s => Overlap(c, s)))) return float.NaN;
                        Vector2 to = (board && plan.rooms[room].level == level ? spawn : r.center) - c.position;
                        // 見る人の正面に近い壁を優先する
                        return to.magnitude + Vector2.Angle(front, to) / 45f;
                    });
                    if (score > float.MaxValue) continue;
                    plan.furniture.Add(f);
                    message = $"「{plan.rooms[room].name}」の壁に{def.label}をかけました。";
                    return plan.furniture.Count - 1;
                }
            }
            message = $"{def.label}をかけられる、あいた壁が見つかりませんでした。";
            return -1;
        }

        // ---- コーヒーセット ----

        /// <summary>空いている長い台の上に置く。なければ、キッチンやリビングの壁ぎわにカウンターごと置く。</summary>
        public static int PlaceCoffee(MadoriPlan plan, FurnitureDef set, out string message)
        {
            int placed = plan.furniture.FindIndex(f => f.id == set.id);
            if (placed >= 0)
            {
                message = $"{set.label}は、もう置いてあります。";
                return placed;
            }
            const float low = 0.6f, stand = 0.6f;
            float high = plan.tall ? 1.3f : 1.1f;
            var made = new Furniture { id = set.id };
            Vector2 need = new Vector2(set.size.x, set.size.z);
            Furniture table = plan.furniture.FirstOrDefault(t =>
            {
                float h = FurnitureCatalog.Surface(t);
                // キッチンは流しとコンロがあり、デスクはモニターがあるので使わない
                if (h < low || h > high || t.id == "kitchen" || t.id == "desk" || plan.RoomAt(t.position, t.level) < 0) return false;
                Vector2 s = FurnitureCatalog.Footprint(t);
                if ((t.rotation & 1) == 1) s = new Vector2(s.y, s.x);
                return s.x >= need.x && s.y >= need.y && !plan.furniture.Any(o => FurnitureCatalog.OnTop(o) && FurnitureCatalog.Under(plan, o) == t);
            });
            string with = "";
            if (table == null)
            {
                RoomType[] order = { RoomType.Kitchen, RoomType.Living, RoomType.Washitsu, RoomType.Bedroom, RoomType.Soundproof, RoomType.Muffled };
                foreach (int room in Enumerable.Range(0, plan.rooms.Count).Where(i => order.Contains(plan.rooms[i].type)).OrderBy(i => Array.IndexOf(order, plan.rooms[i].type)))
                {
                    var counter = new Furniture { id = "counter", level = plan.rooms[room].level };
                    if (plan.tall) counter.scale = FurnitureCatalog.TallScale(counter);
                    Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
                    Furniture near = plan.furniture.FirstOrDefault(f => f.id == "kitchen" && plan.RoomAt(f.position, f.level) == room)
                        ?? plan.furniture.FirstOrDefault(f => f.id == "dining" && plan.RoomAt(f.position, f.level) == room);
                    Vector2 goal = near?.position ?? r.center;
                    float score = FindWall(plan, room, counter, Flat, 0.8f, c =>
                    {
                        // 前に人が立てる場所だけ
                        Vector2 half = FurnitureCatalog.Footprint(c) / 2, front = -Dir(c.rotation);
                        Vector2 at = c.position + front * (Mathf.Abs(Vector2.Dot(half, front)) + stand / 2);
                        Vector2 size = (c.rotation & 1) == 0 ? new Vector2(half.x * 2, stand) : new Vector2(stand, half.y * 2);
                        var area = new Rect(at - size / 2, size);
                        if (plan.furniture.Any(f => f.level == c.level && !Flat(f) && Overlap(f, area))) return float.NaN;
                        return Vector2.Distance(c.position, goal);
                    }, windowOk: true);
                    if (score > float.MaxValue) continue;
                    plan.furniture.Add(counter);
                    table = counter;
                    with = "カウンターと";
                    break;
                }
            }
            if (table == null)
            {
                message = "置ける場所が見つかりませんでした。壁ぎわを幅2m・手前1.1mほどあけるか、長い台を置いてください。";
                return -1;
            }
            made.level = table.level;
            FurnitureCatalog.Snap(plan, made, table.position, true);
            plan.furniture.Add(made);
            message = $"「{plan.rooms[plan.RoomAt(table.position, table.level)].name}」に{with}{set.label}を置きました。";
            return plan.furniture.Count - 1;
        }

        // ---- イメージパッド ----

        /// <summary>机の空いている所に、座る人から読める向きで置く。机がなければナイトテーブルごと置く。</summary>
        public static int PlacePad(MadoriPlan plan, FurnitureDef pad, out string message)
        {
            int placed = plan.furniture.FindIndex(f => FurnitureCatalog.Def(f)?.role == AssetRole.Pad);
            if (placed >= 0)
            {
                message = $"{pad.label}は、もう置いてあります。増やすときは、下のボタンで選んで机に置いてください。";
                return placed;
            }
            var made = new Furniture { id = pad.id };
            foreach (int room in RoomsByUse(plan, RoomType.Living))
            {
                bool InRoom(Furniture f) => plan.RoomAt(f.position, f.level) == room;
                // デスクはモニター、キッチンは流しとコンロがある。テレビ台は画面の前になる
                foreach (Furniture table in plan.furniture.Where(t => InRoom(t) && FurnitureCatalog.Surface(t) > 0.2f && t.id != "kitchen" && t.id != "desk" && t.id != "tvboard").ToList())
                {
                    Furniture seat = plan.furniture.Where(f => InRoom(f) && (FurnitureCatalog.Def(f)?.sofa == true || FurnitureCatalog.Def(f)?.id.Contains("chair") == true))
                        .OrderBy(f => Vector2.Distance(f.position, table.position)).FirstOrDefault();
                    made.level = table.level;
                    made.rotation = table.rotation;
                    if (seat != null && Vector2.Distance(seat.position, table.position) < 2f)
                    {
                        Vector2 v = table.position - seat.position;
                        made.rotation = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? (v.x > 0 ? 1 : 3) : (v.y > 0 ? 0 : 2);
                    }
                    if (!FreeSpot(plan, table, made)) continue;
                    plan.furniture.Add(made);
                    message = $"「{plan.rooms[room].name}」の{FurnitureCatalog.BaseLabel(table)}に{pad.label}を置きました。";
                    return plan.furniture.Count - 1;
                }
            }
            foreach (int room in RoomsByUse(plan, RoomType.Living))
            {
                var table = new Furniture { id = "nightstand", level = plan.rooms[room].level };
                if (plan.tall) table.scale = FurnitureCatalog.TallScale(table);
                Vector2 center = MadoriPlan.WorldRect(plan.rooms[room].rect).center;
                if (FindWall(plan, room, table, Flat, 0.8f, c => Vector2.Distance(c.position, center), windowOk: true) > float.MaxValue) continue;
                (made.level, made.rotation) = (table.level, table.rotation);
                plan.furniture.Add(table);
                FurnitureCatalog.Snap(plan, made, table.position, true);
                plan.furniture.Add(made);
                message = $"「{plan.rooms[room].name}」にナイトテーブルと{pad.label}を置きました。";
                return plan.furniture.Count - 1;
            }
            message = $"{pad.label}を置ける場所が見つかりませんでした。先に机を置いてください。";
            return -1;
        }

        /// <summary>台の上の、ほかの物と重ならない所へ動かす。まん中と手前を優先する。</summary>
        private static bool FreeSpot(MadoriPlan plan, Furniture table, Furniture f)
        {
            Rect top = FurnitureCatalog.Area(table);
            Vector2 size = FurnitureCatalog.Footprint(f);
            if (size.x > top.width || size.y > top.height) return false;
            var on = plan.furniture.Where(o => FurnitureCatalog.OnTop(o) && FurnitureCatalog.Under(plan, o) == table).ToList();
            float best = float.MaxValue;
            Vector2 at = default, goal = top.center - Dir(f.rotation) * 0.1f;
            for (float x = top.xMin + size.x / 2; x <= top.xMax - size.x / 2 + 0.001f; x += 0.05f)
            for (float y = top.yMin + size.y / 2; y <= top.yMax - size.y / 2 + 0.001f; y += 0.05f)
            {
                var p = new Vector2(x, y);
                float d = Vector2.Distance(p, goal);
                if (d >= best || on.Any(o => Overlap(o, new Rect(p - size / 2, size)) || (FurnitureCatalog.Def(o).role == AssetRole.Screen && Vector2.Distance(o.position, p) < ImagePadKit.KeepAway))) continue;
                (best, at) = (d, p);
            }
            if (best == float.MaxValue) return false;
            f.position = at;
            return true;
        }

        /// <summary>あいた壁ぎわに、テレビボードと一緒に置く。画面は後ろの壁に寄る。</summary>
        public static int PlaceScreen(MadoriPlan plan, FurnitureDef stand, out string message)
        {
            int placed = plan.furniture.FindIndex(f => FurnitureCatalog.Def(f)?.role == AssetRole.Screen);
            if (placed >= 0)
            {
                message = $"{stand.label}は、もう置いてあります。";
                return placed;
            }
            foreach (float k in new[] { 1f, 0.8f, 0.65f })
            foreach (int room in RoomsByUse(plan, RoomType.Living))
            {
                var board = new Furniture { id = "tvboard", level = plan.rooms[room].level };
                board.scale = k * (plan.tall ? FurnitureCatalog.TallScale(board) : 1f);
                Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
                float score = FindWall(plan, room, board, Flat, 0.6f, c =>
                {
                    // 前に立ってパッドを差せる所だけ。離れて見られる向きを優先する
                    const float reach = 0.6f;
                    Vector2 back = Dir(c.rotation), half = FurnitureCatalog.Footprint(c) / 2;
                    Vector2 size = (c.rotation & 1) == 0 ? new Vector2(half.x * 2, reach) : new Vector2(reach, half.y * 2);
                    Vector2 at = c.position - back * (Mathf.Abs(Vector2.Dot(half, back)) + reach / 2);
                    var area = new Rect(at - size / 2, size);
                    if (plan.furniture.Any(f => f.level == c.level && !Flat(f) && Overlap(f, area))) return float.NaN;
                    return Mathf.Abs(Vector2.Dot(c.position - r.center, new Vector2(back.y, -back.x))) * 0.5f - Mathf.Abs(Vector2.Dot(r.size, back));
                });
                if (score > float.MaxValue) continue;
                var made = new Furniture { id = stand.id, level = board.level, scale = Mathf.Min(1f, k) };
                plan.furniture.Add(board);
                FurnitureCatalog.Snap(plan, made, board.position, true);
                plan.furniture.Add(made);
                message = $"「{plan.rooms[room].name}」にテレビボードと{stand.label}を置きました。";
                return plan.furniture.Count - 1;
            }
            message = "大画面を置ける壁が見つかりませんでした。窓や出入口のない壁を1.2m以上、手前を1mほどあけてください。";
            return -1;
        }

        // ---- ベッドキット ----

        /// <summary>寝室のベッドに取り付ける。ベッドがなければ置く。</summary>
        public static int PlaceBedKit(MadoriPlan plan, FurnitureDef kit, out string message)
        {
            int[] rooms = RoomsByUse(plan, RoomType.Bedroom).ToArray();
            int bed = Enumerable.Range(0, plan.furniture.Count).Where(i => IsBed(plan.furniture[i]) && plan.RoomAt(plan.furniture[i].position, plan.furniture[i].level) >= 0)
                .OrderBy(i => string.IsNullOrEmpty(plan.furniture[i].kit) ? 1 : 0)
                .ThenBy(i => plan.rooms[plan.RoomAt(plan.furniture[i].position, plan.furniture[i].level)].type == RoomType.Bedroom ? 0 : 1)
                .ThenByDescending(i => FurnitureCatalog.Footprint(plan.furniture[i]).magnitude)
                .DefaultIfEmpty(-1).First();
            if (bed >= 0)
            {
                Furniture f = plan.furniture[bed];
                f.kit = kit.id;
                bool moved = false;
                if (TableSide(plan, f) == 0)
                {
                    // 枕元の操作パネルとタブレットを置けるすき間を、同じ壁沿いにずらして作る
                    Vector2 at = f.position;
                    int rotation = f.rotation;
                    moved = FindWall(plan, plan.RoomAt(at, f.level), f, o => o == f || Flat(o), 0.8f,
                        c => c.rotation != rotation || TableSide(plan, c, f) == 0 ? float.NaN : Vector2.Distance(c.position, at), anyOpening: true) < float.MaxValue;
                }
                message = $"「{FurnitureCatalog.BaseLabel(f)}」に{kit.label}を付けました。" + (moved ? "枕元をあけるため、ベッドを少し動かしました。" : "");
                return bed;
            }
            // 別の部屋に広いベッドを置くより、寝室に収まるベッドを選ぶ。窓の前は、ほかに場所がないときだけ使う
            foreach (int room in rooms)
            foreach (string id in new[] { "doublebed", "bed" })
            foreach (bool anyOpening in new[] { false, true })
            {
                Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
                var f = new Furniture { id = id, kit = kit.id, level = plan.rooms[room].level };
                if (plan.tall) f.scale = FurnitureCatalog.TallScale(f);
                if (FindWall(plan, room, f, Flat, 0.8f, c => TableSide(plan, c) == 0 ? float.NaN : Vector2.Distance(c.position, r.center), anyOpening) > float.MaxValue) continue;
                plan.furniture.Add(f);
                message = $"「{plan.rooms[room].name}」にベッドと{kit.label}を置きました。";
                return plan.furniture.Count - 1;
            }
            message = "ベッドを置ける場所が見つかりませんでした。先にベッドを置いてください。";
            return -1;
        }

        /// <summary>
        /// 壁にめり込んだベッドを、部屋の中へ寄せる。ベッドを入れ替えたときや、向きの見分け方が変わる前の間取りを開いたときに要る。
        /// </summary>
        public static bool FitBeds(MadoriPlan plan)
        {
            bool moved = false;
            foreach (Furniture f in plan.furniture)
            {
                if (FurnitureCatalog.Def(f)?.role != AssetRole.Bed) continue;
                int room = plan.RoomAt(f.position, f.level);
                if (room < 0) continue;
                Rect r = Inner(plan, room);
                Vector2 half = FurnitureCatalog.Footprint(f) / 2, at = f.position;
                if (half.x * 2 <= r.width) at.x = Mathf.Clamp(at.x, r.xMin + half.x, r.xMax - half.x);
                if (half.y * 2 <= r.height) at.y = Mathf.Clamp(at.y, r.yMin + half.y, r.yMax - half.y);
                if (Vector2.Distance(at, f.position) < 0.02f) continue;
                f.position = at;
                moved = true;
            }
            return moved;
        }

        public static bool IsBed(Furniture f)
        {
            FurnitureDef d = FurnitureCatalog.Def(f);
            return d != null && (d.role == AssetRole.Bed || d.bed);
        }

        /// <summary>枕元のナイトテーブルを置ける側。-1か1。どちらも無理なら0。</summary>
        public static int TableSide(MadoriPlan plan, Furniture bed, Furniture self = null)
        {
            int room = plan.RoomAt(bed.position, bed.level);
            foreach (int side in new[] { -1, 1 })
            {
                Vector2 p = TablePosition(bed, side);
                if (room < 0) return side;
                Rect r = Inner(plan, room);
                if (p.x - TableHalf < r.xMin || p.x + TableHalf > r.xMax || p.y - TableHalf < r.yMin || p.y + TableHalf > r.yMax) continue;
                if (!plan.furniture.Any(f => f != bed && f.level == bed.level && f != self && !Flat(f) && f.id != "nightstand" && Overlap(f, new Rect(p - Vector2.one * TableHalf, Vector2.one * TableHalf * 2)))) return side;
            }
            return 0;
        }

        public static Vector2 TablePosition(Furniture bed, int side)
        {
            Vector2 local = TableLocal(bed, side), back = Dir(bed.rotation);
            return bed.position + new Vector2(back.y, -back.x) * local.x + back * local.y;
        }

        /// <summary>ベッドの中心から見たナイトテーブルの位置（右・背面が正）。</summary>
        public static Vector2 TableLocal(Furniture bed, int side)
        {
            Vector2 s = FurnitureCatalog.Footprint(bed);
            if ((bed.rotation & 1) == 1) s = new Vector2(s.y, s.x);
            return new Vector2(side * (s.x / 2 + TableGap), s.y / 2 - TableFromBack);
        }

        // ---- 壁さがし ----

        /// <summary>
        /// 壁に背をつけて置ける場所のうち、scoreが最小のところへfを動かす。scoreがNaNの場所は使わない。
        /// 戻り値は選んだ場所のscoreで、置けなければ正の無限大。
        /// doorClearは出入口の前にあける距離。
        /// </summary>
        private static float FindWall(MadoriPlan plan, int room, Furniture f, Func<Furniture, bool> ignore, float doorClear, Func<Furniture, float> score, bool anyOpening = false, bool windowOk = false)
        {
            if (room < 0) return float.PositiveInfinity;
            var topo = new WallTopology(plan, f.level);
            RectInt cells = plan.rooms[room].rect;
            Rect r = Inner(plan, room);
            var others = plan.furniture.Where(o => o != f && o.level == f.level && !ignore(o)).ToList();
            List<Rect> doors = doorClear > 0f ? DoorZones(plan, topo, room, doorClear) : new List<Rect>();
            var c = new Furniture { id = f.id, prefab = f.prefab, scale = f.scale, kit = f.kit, level = f.level };
            float best = float.MaxValue;
            Vector2 position = default;
            int rotation = 0;
            for (c.rotation = 0; c.rotation < 4; c.rotation++)
            {
                Vector2 size = FurnitureCatalog.Footprint(c), half = size / 2;
                bool alongX = (c.rotation & 1) == 0;
                if (size.x > r.width || size.y > r.height) continue;
                float from = alongX ? r.xMin + half.x : r.yMin + half.y, to = alongX ? r.xMax - half.x : r.yMax - half.y;
                float h = alongX ? half.x : half.y;
                int steps = Mathf.CeilToInt((to - from) / 0.125f);
                for (int i = 0; i <= steps; i++)
                {
                    float t = Mathf.Min(from + i * 0.125f, to);
                    switch (c.rotation)
                    {
                        case 0: c.position = new Vector2(t, r.yMax - half.y); break;
                        case 1: c.position = new Vector2(r.xMax - half.x, t); break;
                        case 2: c.position = new Vector2(t, r.yMin + half.y); break;
                        default: c.position = new Vector2(r.xMin + half.x, t); break;
                    }
                    if (!anyOpening && !SolidWall(topo, cells, c.rotation, t - h, t + h, windowOk)) continue;
                    var area = new Rect(c.position - half, size);
                    if (doors.Any(d => d.Overlaps(area)) || others.Any(o => Overlap(o, area))) continue;
                    float s = score(c);
                    if (float.IsNaN(s) || s >= best) continue;
                    (best, position, rotation) = (s, c.position, c.rotation);
                }
            }
            if (best == float.MaxValue) return float.PositiveInfinity;
            (f.position, f.rotation) = (position, rotation);
            return best;
        }

        private static bool SolidWall(WallTopology topo, RectInt cells, int rotation, float a, float b, bool windowOk)
        {
            const float e = 0.01f;
            for (int k = Mathf.FloorToInt((a + e) / MadoriPlan.Cell); k <= Mathf.FloorToInt((b - e) / MadoriPlan.Cell); k++)
            {
                Edge edge = rotation == 0 ? new Edge(k, cells.yMax, false) : rotation == 1 ? new Edge(cells.xMax, k, true)
                    : rotation == 2 ? new Edge(k, cells.yMin, false) : new Edge(cells.xMin, k, true);
                if (!topo.edges.TryGetValue(edge, out EdgeInfo i)) return false;
                bool window = windowOk && i.opening >= 0 && topo.plan.openings[i.opening].kind == OpeningKind.Window;
                if (!window && !topo.IsPlainWall(i)) return false;
            }
            return true;
        }

        private static List<Rect> DoorZones(MadoriPlan plan, WallTopology topo, int room, float clear)
        {
            var list = new List<Rect>();
            foreach (int i in topo.validOpenings)
            {
                Opening o = plan.openings[i];
                EdgeInfo e = topo.edges[new Edge(o.x, o.y, o.vertical)];
                if (!OpeningPreset.Get(o.kind).Passable || (e.neg != room && e.pos != room)) continue;
                Vector2 a = new Vector2(o.x, o.y) * MadoriPlan.Cell;
                float len = o.length * MadoriPlan.Cell;
                list.Add(o.vertical ? new Rect(a.x - clear, a.y, clear * 2, len) : new Rect(a.x, a.y - clear, len, clear * 2));
            }
            return list;
        }

        private static IEnumerable<int> RoomsByUse(MadoriPlan plan, RoomType first)
        {
            var usable = new[] { RoomType.Living, RoomType.Bedroom, RoomType.Washitsu, RoomType.Soundproof, RoomType.Muffled };
            return Enumerable.Range(0, plan.rooms.Count).Where(i => usable.Contains(plan.rooms[i].type))
                .OrderBy(i => plan.rooms[i].type == first ? 0 : 1).ThenByDescending(i => plan.rooms[i].rect.width * plan.rooms[i].rect.height);
        }

        private static Rect Inner(MadoriPlan plan, int room)
        {
            const float inset = MadoriPlan.WallThickness / 2 + 0.015f;
            Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
            return new Rect(r.x + inset, r.y + inset, r.width - inset * 2, r.height - inset * 2);
        }

        private static bool Flat(Furniture f) => FurnitureCatalog.Height(f) < 0.1f || FurnitureCatalog.OnTop(f);

        private static bool Overlap(Furniture a, Furniture b)
        {
            Vector2 s = FurnitureCatalog.Footprint(b);
            return Overlap(a, new Rect(b.position - s / 2, s));
        }

        private static bool Overlap(Furniture f, Rect area)
        {
            const float touch = 0.01f;
            Vector2 s = FurnitureCatalog.Footprint(f) - Vector2.one * touch;
            return new Rect(f.position - s / 2, s).Overlaps(area);
        }

        /// <summary>背面の向き。</summary>
        private static Vector2 Dir(int rotation)
        {
            switch (rotation & 3)
            {
                case 0: return Vector2.up;
                case 1: return Vector2.right;
                case 2: return Vector2.down;
                default: return Vector2.left;
            }
        }
    }
}
