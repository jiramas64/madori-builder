using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>生成前に知らせる問題を、全部の階から探す。</summary>
    public static class PlanChecker
    {
        public static List<string> Check(MadoriPlan plan)
        {
            var list = new List<string>();
            if (plan.rooms.Count == 0)
            {
                list.Add("部屋がありません。左の部屋パーツを置いてください。");
                return list;
            }
            WallTopology[] topos = WallTopology.All(plan);
            for (int i = 0; i < plan.rooms.Count; i++)
                if (plan.Overlaps(i)) list.Add($"「{plan.NameOf(i)}」がほかの部屋と重なっています。");
            int bad = plan.openings.Count - topos.Sum(t => t.validOpenings.Count);
            if (bad > 0) list.Add($"壁に合っていないドア・窓が{bad}個あります（赤色）。生成では無視されます。");
            CheckVertical(plan, topos, list);
            CheckFurniture(plan, list);
            CheckReach(plan, topos, list);
            CheckDoors(plan, topos, list);
            if (plan.tall) CheckTall(plan, topos, list);
            foreach (WallTopology t in topos)
            foreach (int i in t.validOpenings)
            {
                Opening o = plan.openings[i];
                if (!OpeningPreset.Get(o.kind).Passable || !FurnitureBlocks(plan, o)) continue;
                EdgeInfo e = t.edges[new Edge(o.x, o.y, o.vertical)];
                if (t.IsRail(e)) continue;
                string Name(int r) => r < 0 ? "屋外" : plan.NameOf(r);
                list.Add($"「{Name(e.neg)}」と「{Name(e.pos)}」の間が家具でふさがっています。");
            }
            return list;
        }

        private static void CheckVertical(MadoriPlan plan, WallTopology[] topos, List<string> list)
        {
            for (int i = 0; i < plan.rooms.Count; i++)
            {
                Room r = plan.rooms[i];
                if (r.IsVoid)
                {
                    bool empty = r.level == 0;
                    if (!empty)
                        foreach (Vector2Int c in r.rect.allPositionsWithin)
                            empty |= topos[r.level - 1].Outdoorish(topos[r.level - 1].RoomAtCell(c.x, c.y));
                    if (empty) list.Add($"「{plan.NameOf(i)}」の下に、部屋のない場所があります。下の階の部屋の上に収めてください。");
                }
                if (r.IsStairs && r.Slope(plan.Storey) > MadoriPlan.MaxSlope)
                    list.Add($"「{plan.NameOf(i)}」が急すぎて、登れないことがあります。奥行を広げてください。");
            }
        }

        /// <summary>身長3mの体には狭い場所。</summary>
        private static void CheckTall(MadoriPlan plan, WallTopology[] topos, List<string> list)
        {
            int narrow = 0;
            foreach (WallTopology t in topos)
            foreach (int i in t.validOpenings)
            {
                Opening o = plan.openings[i];
                if (!OpeningPreset.Get(o.kind).Passable || o.kind == OpeningKind.Sliding && new DoorLayout(t, o).clear >= 0.8f) continue;
                float clear = o.kind == OpeningKind.Terrace ? o.length * MadoriPlan.Cell / 2 : o.kind == OpeningKind.Sliding ? 0f : o.length * MadoriPlan.Cell - 0.1f;
                if (clear < 0.8f) narrow++;
            }
            if (narrow > 0) list.Add($"デカおねモードには狭い出入口が{narrow}か所あります。幅を1m以上（引き戸と掃き出し窓は2m以上）にしてください。");
            foreach (Room r in plan.rooms)
                if (r.IsStairs && (r.type == RoomType.Stairs ? 0.5f : 1f) * Mathf.Min(MadoriPlan.WorldRect(r.rect).width, MadoriPlan.WorldRect(r.rect).height) < 0.95f)
                    list.Add($"「{plan.NameOf(plan.rooms.IndexOf(r))}」の幅が、デカおねモードには狭いです。{(r.type == RoomType.Stairs ? 2 : 1)}m以上にしてください。");
        }

        private static void CheckDoors(MadoriPlan plan, WallTopology[] topos, List<string> list)
        {
            foreach (WallTopology t in topos)
            foreach (int i in t.validOpenings)
            {
                Opening o = plan.openings[i];
                if (!o.IsDoor) continue;
                EdgeInfo e = t.edges[new Edge(o.x, o.y, o.vertical)];
                string Name(int r) => r < 0 ? "屋外" : plan.NameOf(r);
                string where = $"「{Name(e.neg)}」と「{Name(e.pos)}」の間の{OpeningPreset.Get(o.kind).label}";
                var door = new DoorLayout(t, o);
                Furniture hit = DoorLayout.Hit(plan, door);
                if (hit != null) list.Add($"{where}が、開くと「{FurnitureCatalog.BaseLabel(hit)}」に当たります。ドアを選んでRで開く向きを変えるか、引き戸にしてください。");
                if (o.HasLock && DoorLock.Inner(e, o.lockSide) < 0) list.Add($"{where}の鍵のボタンが、屋外側になっています。ドアを選んで「鍵のボタン」を家の中の側にしてください。いまは鍵が付きません。");
                else if (o.HasLock && !DoorLock.FindSpot(t, o, out _, out _)) list.Add($"{where}の近くに、鍵のボタンを付ける壁がありません。ドアの横を20cm以上あけるか、背の高い家具を動かしてください。いまは鍵が付きません。");
                if (o.kind == OpeningKind.Sliding && door.clear < 0.55f && door.width > 0.55f)
                    list.Add($"{where}は、横に引き込む壁が足りず、{Mathf.Max(0f, door.clear) * 100f:0}cmしか開きません。Rで反対側に引くか、開き戸にしてください。");
            }
        }

        private static void CheckFurniture(MadoriPlan plan, List<string> list)
        {
            int missing = plan.furniture.Count(f => f.id != FurnitureCatalog.PrefabId && FurnitureCatalog.Def(f) == null);
            if (missing > 0) list.Add($"プロジェクトにないアセットが{missing}個置かれています（赤色）。生成では飛ばします。同じアセットを入れ直すと元に戻ります。");
            foreach (Furniture f in plan.furniture)
            {
                string label = FurnitureCatalog.BaseLabel(f);
                if (FurnitureCatalog.OnTop(f) && FurnitureCatalog.Def(f) != null)
                {
                    Furniture table = FurnitureCatalog.Under(plan, f);
                    if (table == null) list.Add($"「{label}」の下に台がないため、床に置かれます。カウンターや机の上へ動かしてください。");
                    else
                    {
                        Rect a = FurnitureCatalog.Area(f), b = FurnitureCatalog.Area(table);
                        const float over = 0.03f;
                        // 大画面は壁ぎわに浮いているので、台より広くてよい
                        if (FurnitureCatalog.Def(f).role == AssetRole.Screen) { }
                        else if (a.xMin < b.xMin - over || a.xMax > b.xMax + over || a.yMin < b.yMin - over || a.yMax > b.yMax + over)
                            list.Add($"「{label}」が「{FurnitureCatalog.BaseLabel(table)}」からはみ出しています。はみ出した物は床に落ちます。");
                    }
                }

                FurnitureDef d = FurnitureCatalog.Def(f);
                if (d?.role == AssetRole.Pad && plan.furniture.Any(o => o.level == f.level && FurnitureCatalog.Def(o)?.role == AssetRole.Screen && Vector2.Distance(o.position, f.position) < ImagePadKit.KeepAway))
                    list.Add($"「{label}」が大画面スタンドに近すぎます。{ImagePadKit.KeepAway * 100f:0}cm以上離してください。最初から差した状態では正しく動きません。");
                if (d != null && d.elevation <= 0f && d.role != AssetRole.Video && !FurnitureCatalog.OnTop(f) && FurnitureCatalog.Height(f) > plan.ceilingHeight)
                    list.Add($"「{label}」が天井（{plan.ceilingHeight:0.##}m）より高いです。小さくするか、天井を上げてください。");
                if (plan.RoomAt(f.position, f.level) >= 0 && !plan.Standable(f.position, f.level))
                    list.Add($"「{label}」が吹き抜けか階段の上にあります。床のある場所へ動かしてください。");
                if (string.IsNullOrEmpty(f.kit)) continue;
                if (FurnitureCatalog.Get(f.kit) == null) list.Add($"「{label}」に付けたベッドキットが見つかりません。生成では無視されます。");
                else if (AutoPlacer.TableSide(plan, f) == 0) list.Add($"「{label}」の左右どちらかの枕元を45cmほどあけてください。ベッドキットのタブレットが壁や家具に埋まります。");
            }
        }

        /// <summary>スポーン地点から歩いて行けない部屋を探す。階段は複数の階にまたがる1部屋なので、そのまま上下がつながる。</summary>
        private static void CheckReach(MadoriPlan plan, WallTopology[] topos, List<string> list)
        {
            if (!plan.TrySpawn(out Vector2 at, out int level)) list.Add("スポーン地点が床の上にありません。最初の部屋の中央を使います。");
            HashSet<int> all = Reached(plan, topos, plan.RoomAt(at, level), false), reached = Reached(plan, topos, plan.RoomAt(at, level), true);
            for (int i = 0; i < plan.rooms.Count; i++)
                if (!reached.Contains(i) && !plan.rooms[i].IsVoid)
                    list.Add(all.Contains(i) ? $"「{plan.NameOf(i)}」へは、見えない壁でふさがれていて行けません。入れないようにする場所なら、このままで大丈夫です。"
                        : $"「{plan.NameOf(i)}」に行けません。{(plan.rooms[i].level > 0 ? "階段か出入口" : "出入口")}をつけてください。");
        }

        private static HashSet<int> Reached(MadoriPlan plan, WallTopology[] topos, int start, bool barriers)
        {
            var links = new List<(int a, int b)>();
            foreach (WallTopology t in topos)
            {
                var closed = new HashSet<Edge>(barriers ? plan.barriers.Where(b => b.level == t.level).SelectMany(b => b.Edges) : Enumerable.Empty<Edge>());
                foreach (KeyValuePair<Edge, EdgeInfo> kv in t.edges)
                {
                    EdgeInfo e = kv.Value;
                    if (closed.Contains(kv.Key)) continue;
                    bool door = e.opening >= 0 && !t.IsRail(e) && OpeningPreset.Get(plan.openings[e.opening].kind).Passable;
                    if (door || (t.IsOpen(e) && e.negFoot == Footing.Floor && e.posFoot == Footing.Floor)) links.Add((e.neg, e.pos));
                }
            }
            links = links.Distinct().ToList();
            var reached = new HashSet<int> { start };
            var queue = new Queue<int>(reached);
            while (queue.Count > 0)
            {
                int r = queue.Dequeue();
                // 屋外(-1)経由の行き来は、地面があるときだけ可能
                if (r == -1 && !plan.ground) continue;
                foreach ((int a, int b) in links)
                {
                    int other = a == r ? b : b == r ? a : r;
                    if (other != r && reached.Add(other)) queue.Enqueue(other);
                }
            }
            return reached;
        }

        /// <summary>人の幅で通れるすき間が、開口のどこにも残っていないか。</summary>
        private static bool FurnitureBlocks(MadoriPlan plan, Opening o)
        {
            float body = plan.tall ? 0.3f : 0.2f;
            const float frame = 0.12f, reach = 0.3f;
            Vector2 dir = o.vertical ? Vector2.up : Vector2.right, normal = o.vertical ? Vector2.right : Vector2.up;
            Vector2 a = new Vector2(o.x, o.y) * MadoriPlan.Cell;
            float len = o.length * MadoriPlan.Cell;
            // 掃き出し窓は片側がガラスで、残り半分だけ通れる
            float from = (o.kind == OpeningKind.Terrace ? len / 2 : 0f) + frame + body, to = len - frame - body;
            for (float t = from; t <= to + 0.01f; t += 0.1f)
            {
                Vector2 p = a + dir * t;
                if (!Occupied(plan, o.level, p + normal * reach, body) && !Occupied(plan, o.level, p - normal * reach, body)) return false;
            }
            return true;
        }

        private static bool Occupied(MadoriPlan plan, int level, Vector2 p, float margin)
        {
            foreach (Furniture f in plan.furniture)
            {
                if (f.level != level || FurnitureCatalog.Def(f)?.solid != true || FurnitureCatalog.OnTop(f)) continue;
                Vector2 h = FurnitureCatalog.Footprint(f) / 2 + Vector2.one * margin;
                if (Mathf.Abs(p.x - f.position.x) < h.x && Mathf.Abs(p.y - f.position.y) < h.y) return true;
            }
            return false;
        }
    }
}
