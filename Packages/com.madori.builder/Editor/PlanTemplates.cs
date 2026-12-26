using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>はじめの間取り。</summary>
    public static class PlanTemplates
    {
        public static readonly string[] Names = { "ワンルーム", "1LDK", "2LDK＋和室", "2階建て（吹き抜け・防音室）",
            "3階建て（屋上テラス）", "寝落ち部屋（ミラーの前で寝る）", "夜ふかしラウンジ（シアターつき）", "カフェのある家", "縁側のある和の平屋"
        };

        public static void Fill(MadoriPlan p, int index)
        {
            p.rooms.Clear();
            p.openings.Clear();
            p.furniture.Clear();
            p.barriers.Clear();
            (p.levels, p.spawnLevel) = (1, 0);
            if (index == 0) OneRoom(p);
            else if (index == 1) OneLdk(p);
            else if (index == 2) TwoLdk(p);
            else if (index == 3) TwoStorey(p);
            else
            {
                if (index == 4) ThreeStorey(p);
                else if (index == 5) SleepRoom(p);
                else if (index == 6) Lounge(p);
                else if (index == 7) Cafe(p);
                else Hiraya(p);
                FitDoors(p);
            }
            AutoPlacer.PlaceOnWall(p, FurnitureCatalog.Get("board_settings"), out _);
        }

        /// <summary>家具を置き終えてから、ドアの向きと鍵の側を決める。</summary>
        private static void FitDoors(MadoriPlan p)
        {
            for (int l = 0; l < p.LevelCount; l++)
            {
                var topo = new WallTopology(p, l);
                foreach (Opening o in p.openings)
                {
                    if (o.level != l || !o.IsDoor) continue;
                    DoorLayout.Orient(topo, o);
                    if (o.lockSide != LockSide.None) o.lockSide = DoorLock.Guess(topo, o);
                }
            }
        }

        /// <summary>鍵つきのドア。</summary>
        private static void L(MadoriPlan p, OpeningKind k, int x, int y, bool v, int level = 0)
        {
            O(p, k, x, y, v, 0, level);
            p.openings[p.openings.Count - 1].lockSide = LockSide.Pos;
        }

        /// <summary>最後に足した部屋の仕上げを変える。</summary>
        private static void Finish(MadoriPlan p, FloorFinish floor, WallFinish wall) =>
            (p.rooms[p.rooms.Count - 1].floor, p.rooms[p.rooms.Count - 1].wall) = (floor, wall);

        private static void R(MadoriPlan p, RoomType t, int x, int y, int w, int h, string name = null, int level = 0)
        {
            Room r = RoomPreset.Get(t).Create(new RectInt(x, y, w, h), name);
            r.level = level;
            p.rooms.Add(r);
        }

        private static void O(MadoriPlan p, OpeningKind k, int x, int y, bool v, int len = 0, int level = 0) =>
            p.openings.Add(new Opening { kind = k, level = level, x = x, y = y, vertical = v, length = len > 0 ? len : OpeningPreset.Get(k).length });

        /// <summary>指定位置に置き、部屋の壁に合わせる。</summary>
        private static void F(MadoriPlan p, string id, float x, float y, int rot, int level = 0)
        {
            var f = new Furniture { id = id, level = level, rotation = rot };
            FurnitureCatalog.Snap(p, f, new Vector2(x, y), false);
            p.furniture.Add(f);
        }

        private static void OneRoom(MadoriPlan p)
        {
            R(p, RoomType.Living, 0, 5, 12, 10, "ワンルーム");
            R(p, RoomType.Corridor, 5, 0, 3, 5);
            R(p, RoomType.Bath, 0, 0, 5, 5, "ユニットバス");
            R(p, RoomType.Balcony, 0, 15, 12, 3);
            O(p, OpeningKind.Door, 5, 5, false);
            O(p, OpeningKind.Door, 5, 2, true);
            O(p, OpeningKind.Door, 6, 0, false);
            O(p, OpeningKind.Terrace, 6, 15, false);
            O(p, OpeningKind.Window, 0, 9, true);
            F(p, "bed", 0.6f, 6.4f, 0);
            F(p, "sofa", 5.6f, 5.4f, 1);
            F(p, "rug", 4f, 5.4f, 1);
            F(p, "lowtable", 4.1f, 5.4f, 1);
            F(p, "kitchen", 4.7f, 2.8f, 2);
            F(p, "plant", 2f, 7.2f, 0);
            F(p, "bathtub", 0.8f, 2.2f, 0);
            F(p, "toilet", 0.4f, 0.5f, 3);
            F(p, "washstand", 1.7f, 0.2f, 2);
            F(p, "mirror_s", 0.1f, 4f, 3);
            p.spawn = new Vector2(3.25f, 1f);
            p.spawnRotation = 0;
        }

        private static void OneLdk(MadoriPlan p)
        {
            R(p, RoomType.Living, 0, 6, 12, 9, "リビング");
            R(p, RoomType.Kitchen, 0, 0, 6, 6);
            R(p, RoomType.Corridor, 6, 0, 3, 6);
            R(p, RoomType.Entrance, 6, -3, 3, 3);
            R(p, RoomType.Bedroom, 12, 6, 8, 9);
            R(p, RoomType.Washroom, 9, 0, 5, 6);
            R(p, RoomType.Bath, 14, 0, 4, 6);
            R(p, RoomType.Toilet, 3, -3, 3, 3);
            R(p, RoomType.Balcony, 0, 15, 20, 3);
            O(p, OpeningKind.Open, 1, 6, false, 4);
            O(p, OpeningKind.Door, 6, 6, false);
            O(p, OpeningKind.Open, 6, 0, false, 3);
            O(p, OpeningKind.Door, 7, -3, false);
            O(p, OpeningKind.Door, 9, 1, true);
            O(p, OpeningKind.Door, 14, 1, true);
            O(p, OpeningKind.Door, 6, -2, true);
            O(p, OpeningKind.Door, 12, 7, true);
            O(p, OpeningKind.Terrace, 5, 15, false, 5);
            O(p, OpeningKind.Terrace, 14, 15, false);
            O(p, OpeningKind.Window, 20, 9, true);
            O(p, OpeningKind.Window, 0, 6, true);
            O(p, OpeningKind.Window, 0, 2, true, 2);
            F(p, "kitchen", 1.5f, 0.3f, 2);
            F(p, "fridge", 0.4f, 2.45f, 3);
            F(p, "sofa", 3.9f, 5.6f, 1);
            F(p, "rug", 2.7f, 5.6f, 1);
            F(p, "lowtable", 2.7f, 5.6f, 1);
            F(p, "tv", 0.3f, 5.6f, 3);
            F(p, "plant", 5.6f, 7.1f, 0);
            F(p, "dining", 1.5f, 4.35f, 1);
            F(p, "chair", 0.75f, 4.35f, 3);
            F(p, "chair", 2.25f, 4.35f, 1);
            F(p, "doublebed", 9.4f, 5f, 1);
            F(p, "desk", 6.3f, 6.3f, 3);
            F(p, "chair", 7f, 6.3f, 1);
            F(p, "mirror_l", 7.9f, 3.1f, 2);
            F(p, "washstand", 5f, 2.8f, 0);
            F(p, "washer", 6.6f, 2.7f, 0);
            F(p, "bathtub", 8.6f, 2.1f, 1);
            F(p, "toilet", 1.9f, -0.75f, 3);
            p.spawn = new Vector2(3.75f, -0.75f);
            p.spawnRotation = 0;
        }

        private static void TwoLdk(MadoriPlan p)
        {
            OneLdk(p);
            p.rooms.RemoveAll(r => r.type == RoomType.Balcony);
            R(p, RoomType.Washitsu, -8, 7, 8, 8);
            R(p, RoomType.Closet, -8, 5, 8, 2, "押入れ");
            R(p, RoomType.Bedroom, 20, 6, 8, 9, "洋室");
            R(p, RoomType.Corridor, 12, 6, 16, 2, "廊下2");
            Room bed = p.rooms.Find(r => r.name == "寝室");
            bed.rect = new RectInt(12, 8, 8, 7);
            p.rooms.Find(r => r.name == "洋室").rect = new RectInt(20, 8, 8, 7);
            R(p, RoomType.Balcony, -8, 15, 36, 3);
            p.openings.RemoveAll(o => o.vertical && (o.x == 20 || (o.x == 12 && o.y == 7) || (o.x == 0 && o.y == 6)));
            O(p, OpeningKind.Door, 12, 6, true);
            O(p, OpeningKind.Door, 12, 8, false);
            O(p, OpeningKind.Door, 21, 8, false);
            O(p, OpeningKind.Terrace, 22, 15, false);
            O(p, OpeningKind.Window, 28, 10, true);
            O(p, OpeningKind.Open, 0, 7, true, 3);
            O(p, OpeningKind.Terrace, -6, 15, false);
            O(p, OpeningKind.Open, -7, 7, false, 6);
            p.furniture.RemoveAll(f => f.position.x > 6f && f.position.y > 3f);
            // 和室との境に来る椅子は置かない
            p.furniture.RemoveAll(f => f.id == "chair" && f.position.x < 1f);
            p.furniture.RemoveAll(f => f.id == "tv");
            F(p, "tv", 0.3f, 5.95f, 3);
            F(p, "doublebed", 9.4f, 5.8f, 1);
            F(p, "mirror_l", 8.8f, 4.05f, 2);
            F(p, "bed", 13.5f, 6.4f, 0);
            F(p, "desk", 10.3f, 6f, 3);
            F(p, "chair", 11f, 6f, 1);
            F(p, "shelf", 12.5f, 4.1f, 2);
            F(p, "futon", -2f, 5.5f, 0);
            F(p, "lowtable", -0.6f, 5.9f, 1);
        }

        private static void TwoStorey(MadoriPlan p)
        {
            p.levels = 2;
            R(p, RoomType.Living, 0, 5, 14, 10, "リビング");
            R(p, RoomType.Stairs, 14, 5, 4, 8, "階段");
            R(p, RoomType.Entrance, 5, 0, 4, 5);
            R(p, RoomType.Washroom, 9, 0, 5, 5);
            R(p, RoomType.Bath, 14, 0, 4, 5);
            R(p, RoomType.Toilet, 2, 0, 3, 5);
            O(p, OpeningKind.Door, 6, 0, false);
            O(p, OpeningKind.Door, 6, 5, false);
            O(p, OpeningKind.Door, 9, 1, true);
            O(p, OpeningKind.Door, 14, 1, true);
            O(p, OpeningKind.Door, 5, 2, true);
            O(p, OpeningKind.Terrace, 3, 15, false);
            O(p, OpeningKind.Window, 9, 15, false);
            O(p, OpeningKind.Window, 0, 6, true);
            F(p, "kitchen", 1.4f, 2.8f, 2);
            F(p, "tv", 0.3f, 5.9f, 3);
            F(p, "rug", 2.4f, 5.9f, 3);
            F(p, "lowtable", 2.4f, 5.9f, 3);
            F(p, "sofa", 3.8f, 5.9f, 1);
            F(p, "dining", 5.6f, 5.9f, 1);
            F(p, "chair", 4.95f, 5.9f, 3);
            F(p, "chair", 6.35f, 5.9f, 1);
            F(p, "plant", 6.6f, 7.1f, 0);
            F(p, "washstand", 5.2f, 2.2f, 0);
            F(p, "washer", 6.5f, 2.1f, 0);
            F(p, "bathtub", 8.6f, 1.6f, 1);
            F(p, "toilet", 1.7f, 0.4f, 2);

            R(p, RoomType.Corridor, 0, 5, 14, 2, "廊下", 1);
            R(p, RoomType.Void, 0, 7, 8, 8, "吹き抜け", 1);
            R(p, RoomType.Bedroom, 8, 7, 6, 8, "寝室", 1);
            R(p, RoomType.Soundproof, 0, 0, 7, 5, "防音室", 1);
            R(p, RoomType.Muffled, 7, 0, 7, 5, "書斎", 1);
            R(p, RoomType.Balcony, 8, 15, 6, 3, "ベランダ", 1);
            O(p, OpeningKind.Door, 3, 5, false, 0, 1);
            O(p, OpeningKind.Door, 9, 5, false, 0, 1);
            O(p, OpeningKind.Door, 9, 7, false, 0, 1);
            O(p, OpeningKind.Terrace, 9, 15, false, 0, 1);
            O(p, OpeningKind.Window, 0, 9, true, 4, 1);
            O(p, OpeningKind.Window, 2, 15, false, 4, 1);
            O(p, OpeningKind.Window, 10, 0, false, 0, 1);
            O(p, OpeningKind.Window, 15, 13, false, 2, 1);
            F(p, "doublebed", 5.9f, 5.7f, 1, 1);
            F(p, "desk", 0.9f, 0.4f, 2, 1);
            F(p, "chair", 0.9f, 1.05f, 0, 1);
            F(p, "sofa", 2.9f, 0.9f, 1, 1);
            F(p, "desk", 4.4f, 0.4f, 2, 1);
            F(p, "chair", 4.4f, 1.05f, 0, 1);
            F(p, "shelf", 6.7f, 1.2f, 1, 1);
            p.spawn = new Vector2(3.5f, 0.75f);
            p.spawnRotation = 0;
        }

        /// <summary>1階は趣味の部屋と水まわり、2階はLDK、3階は寝室と屋上テラス。</summary>
        private static void ThreeStorey(MadoriPlan p)
        {
            p.levels = 3;
            R(p, RoomType.Living, 0, 5, 14, 10, "趣味の部屋");
            Finish(p, FloorFinish.WoodDark, WallFinish.Gray);
            R(p, RoomType.Stairs, 14, 5, 4, 8, "階段");
            p.rooms[p.rooms.Count - 1].climb = 2;
            R(p, RoomType.Entrance, 5, 0, 4, 5);
            R(p, RoomType.Washroom, 9, 0, 5, 5);
            R(p, RoomType.Bath, 14, 0, 4, 5);
            R(p, RoomType.Toilet, 2, 0, 3, 5);
            L(p, OpeningKind.Hinged, 6, 0, false);
            O(p, OpeningKind.Door, 6, 5, false);
            O(p, OpeningKind.Hinged, 9, 1, true);
            O(p, OpeningKind.Door, 14, 1, true);
            L(p, OpeningKind.Hinged, 5, 2, true);
            O(p, OpeningKind.Window, 2, 15, false);
            O(p, OpeningKind.Window, 9, 15, false);
            F(p, "cc0_sofa_02", 0.6f, 5.5f, 3);
            F(p, "rug", 2.4f, 5.5f, 3);
            F(p, "cc0_modern_coffee_table_01", 2.2f, 5.5f, 3);
            F(p, "mirror_l", 6.9f, 5.4f, 1);
            F(p, "cc0_wooden_display_shelves_01", 3.5f, 7.3f, 0);
            F(p, "plant", 0.4f, 7.1f, 0);
            F(p, "clock_wall", 0.8f, 2.6f, 2);
            F(p, "washstand", 5.2f, 2.2f, 0);
            F(p, "washer", 6.5f, 2.1f, 0);
            F(p, "bathtub", 8.6f, 1.6f, 1);
            F(p, "toilet", 1.7f, 0.4f, 2);

            R(p, RoomType.Living, 0, 5, 14, 10, "リビング", 1);
            R(p, RoomType.Kitchen, 0, 0, 7, 5, null, 1);
            R(p, RoomType.Muffled, 7, 0, 7, 5, "書斎", 1);
            R(p, RoomType.Balcony, 0, 15, 14, 3, null, 1);
            O(p, OpeningKind.Open, 1, 5, false, 5, 1);
            L(p, OpeningKind.Hinged, 9, 5, false, 1);
            O(p, OpeningKind.Terrace, 3, 15, false, 5, 1);
            O(p, OpeningKind.Window, 9, 15, false, 0, 1);
            O(p, OpeningKind.Window, 0, 2, true, 2, 1);
            O(p, OpeningKind.Window, 9, 0, false, 0, 1);
            O(p, OpeningKind.Window, 15, 13, false, 2, 1);
            F(p, "kitchen", 1.3f, 0.4f, 2, 1);
            F(p, "fridge", 3.1f, 0.4f, 2, 1);
            F(p, "tv", 0.3f, 5.8f, 3, 1);
            F(p, "rug", 2.4f, 5.8f, 3, 1);
            F(p, "lowtable", 2.4f, 5.8f, 3, 1);
            F(p, "sofa", 3.8f, 5.8f, 1, 1);
            F(p, "dining", 5.5f, 5.9f, 1, 1);
            F(p, "chair", 4.85f, 5.9f, 3, 1);
            F(p, "chair", 6.25f, 5.9f, 1, 1);
            F(p, "plant", 6.6f, 7.1f, 0, 1);
            F(p, "desk", 6.1f, 0.4f, 2, 1);
            F(p, "chair", 6.1f, 1.05f, 0, 1);
            F(p, "shelf", 3.8f, 1f, 3, 1);

            R(p, RoomType.Corridor, 0, 5, 14, 2, "廊下", 2);
            R(p, RoomType.Bedroom, 0, 7, 7, 8, "寝室", 2);
            R(p, RoomType.Bedroom, 7, 7, 7, 8, "ゲストルーム", 2);
            R(p, RoomType.Soundproof, 0, 0, 7, 5, null, 2);
            R(p, RoomType.Balcony, 7, 0, 7, 5, "屋上テラス", 2);
            L(p, OpeningKind.Hinged, 4, 7, false, 2);
            L(p, OpeningKind.Hinged, 11, 7, false, 2);
            L(p, OpeningKind.Hinged, 2, 5, false, 2);
            O(p, OpeningKind.Terrace, 8, 5, false, 0, 2);
            O(p, OpeningKind.Window, 2, 15, false, 0, 2);
            O(p, OpeningKind.Window, 9, 15, false, 0, 2);
            O(p, OpeningKind.Window, 15, 13, false, 2, 2);
            F(p, "doublebed", 1.1f, 5.9f, 3, 2);
            F(p, "nightstand", 0.3f, 4.85f, 3, 2);
            F(p, "mirror_s", 3.4f, 6.2f, 1, 2);
            F(p, "bed", 6.4f, 6.4f, 0, 2);
            F(p, "bed", 4.1f, 6.4f, 0, 2);
            F(p, "sofa", 1.7f, 0.5f, 2, 2);
            F(p, "cc0_round_wooden_table_02", 5.2f, 1.0f, 0, 2);
            F(p, "cc0_painted_wooden_chair_01", 4.3f, 1.0f, 3, 2);
            F(p, "cc0_painted_wooden_chair_01", 6.1f, 1.0f, 1, 2);
            p.spawn = new Vector2(3.5f, 0.75f);
            p.spawnRotation = 0;
        }

        /// <summary>大きなミラーの横に寝床を並べた、集まってそのまま寝られる部屋。</summary>
        private static void SleepRoom(MadoriPlan p)
        {
            p.time = TimeOfDay.Night;
            R(p, RoomType.Bedroom, 0, 5, 15, 10, "寝落ち部屋");
            Finish(p, FloorFinish.Carpet, WallFinish.Navy);
            R(p, RoomType.Entrance, 5, 0, 4, 5);
            R(p, RoomType.Toilet, 2, 0, 3, 5);
            R(p, RoomType.Bath, 9, 0, 5, 5);
            R(p, RoomType.Balcony, 0, 15, 15, 3);
            L(p, OpeningKind.Hinged, 6, 0, false);
            L(p, OpeningKind.Hinged, 6, 5, false);
            L(p, OpeningKind.Hinged, 5, 2, true);
            L(p, OpeningKind.Hinged, 9, 2, true);
            O(p, OpeningKind.Terrace, 1, 15, false);
            O(p, OpeningKind.Window, 9, 15, false, 4);
            F(p, "doublebed", 6.4f, 6.5f, 1);
            F(p, "nightstand", 7.2f, 5.35f, 1);
            F(p, "doublebed", 6.4f, 4.3f, 1);
            F(p, "clock_digital", 7.4f, 5.4f, 1);
            F(p, "mirror_l", 5.9f, 2.6f, 2);
            F(p, "tv", 0.3f, 5.2f, 3);
            F(p, "rug", 2.4f, 5.2f, 3);
            F(p, "cc0_coffee_table_round_01", 2.4f, 5.2f, 0);
            F(p, "cc0_vintage_day_bed", 1.6f, 2.9f, 2);
            F(p, "plant", 4.4f, 7.1f, 0);
            F(p, "toilet", 1.7f, 0.4f, 2);
            F(p, "bathtub", 6.2f, 0.5f, 2);
            F(p, "washstand", 6.5f, 2.2f, 0);
            p.spawn = new Vector2(3.5f, 0.9f);
            p.spawnRotation = 0;
        }

        /// <summary>話す部屋と、音のもれないシアターを分けた、夜に集まる家。</summary>
        private static void Lounge(MadoriPlan p)
        {
            p.time = TimeOfDay.Night;
            R(p, RoomType.Living, 0, 5, 14, 10, "ラウンジ");
            Finish(p, FloorFinish.WoodDark, WallFinish.Navy);
            R(p, RoomType.Soundproof, 14, 5, 11, 10, "シアター");
            R(p, RoomType.Entrance, 5, 0, 4, 5);
            R(p, RoomType.Toilet, 2, 0, 3, 5);
            R(p, RoomType.Muffled, 9, 0, 9, 5, "仮眠室");
            R(p, RoomType.Balcony, 0, 15, 14, 4, "テラス");
            L(p, OpeningKind.Hinged, 6, 0, false);
            O(p, OpeningKind.Door, 6, 5, false);
            L(p, OpeningKind.Hinged, 5, 2, true);
            L(p, OpeningKind.Hinged, 11, 5, false);
            L(p, OpeningKind.Hinged, 14, 7, true);
            O(p, OpeningKind.Terrace, 1, 15, false, 5);
            O(p, OpeningKind.Window, 9, 0, false);
            F(p, "cc0_sofa_02", 0.6f, 5.2f, 3);
            F(p, "rug", 2.2f, 5.2f, 3);
            F(p, "cc0_modern_coffee_table_01", 2.0f, 5.2f, 3);
            F(p, "cc0_mid_century_lounge_chair", 3.4f, 4.6f, 1);
            F(p, "cc0_mid_century_lounge_chair", 3.4f, 5.9f, 1);
            F(p, "mirror_l", 5.2f, 7.4f, 0);
            F(p, "board_members", 0.8f, 2.6f, 2);
            F(p, "clock_digital", 2.2f, 2.6f, 2);
            F(p, "plant", 6.6f, 2.9f, 2);
            F(p, "tv", 12.2f, 5.2f, 1);
            F(p, "rug", 10.4f, 5.2f, 1);
            F(p, "sofa", 9f, 6.2f, 3);
            F(p, "sofa", 9f, 4.1f, 3);
            F(p, "doublebed", 7.9f, 1.2f, 1);
            F(p, "nightstand", 8.7f, 2.2f, 1);
            F(p, "toilet", 1.7f, 0.4f, 2);
            F(p, "cc0_round_wooden_table_02", 5.2f, 8.4f, 0);
            F(p, "cc0_painted_wooden_chair_01", 4.3f, 8.4f, 3);
            F(p, "cc0_painted_wooden_chair_01", 6.1f, 8.4f, 1);
            p.spawn = new Vector2(3.5f, 0.9f);
            p.spawnRotation = 0;
        }

        /// <summary>前庭のテラス席とカフェの奥に、住むための部屋がある家。</summary>
        private static void Cafe(MadoriPlan p)
        {
            R(p, RoomType.Balcony, 0, 0, 14, 6, "テラス席");
            R(p, RoomType.Living, 0, 6, 14, 11, "カフェ");
            Finish(p, FloorFinish.WoodDark, WallFinish.Green);
            R(p, RoomType.Kitchen, 14, 6, 7, 5);
            R(p, RoomType.Corridor, 14, 11, 12, 2);
            R(p, RoomType.Bedroom, 14, 13, 9, 8);
            R(p, RoomType.Washroom, 21, 6, 5, 5);
            R(p, RoomType.Bath, 26, 6, 4, 5);
            R(p, RoomType.Toilet, 23, 13, 3, 4);
            L(p, OpeningKind.Hinged, 6, 6, false);
            O(p, OpeningKind.Window, 1, 6, false, 4);
            O(p, OpeningKind.Window, 9, 6, false, 4);
            O(p, OpeningKind.Window, 0, 12, true, 4);
            O(p, OpeningKind.Open, 14, 8, true, 3);
            L(p, OpeningKind.Hinged, 14, 11, true);
            O(p, OpeningKind.Hinged, 23, 11, false);
            O(p, OpeningKind.Door, 26, 8, true);
            L(p, OpeningKind.Hinged, 24, 13, false);
            L(p, OpeningKind.Hinged, 16, 13, false);
            O(p, OpeningKind.Window, 17, 21, false, 4);
            foreach (float x in new[] { 1.5f, 5.5f })
            {
                F(p, "cc0_round_wooden_table_02", x, 1.4f, 0);
                F(p, "cc0_painted_wooden_chair_01", x - 0.9f, 1.4f, 3);
                F(p, "cc0_painted_wooden_chair_01", x + 0.9f, 1.4f, 1);
            }
            F(p, "cc0_round_wooden_table_02", 1.6f, 4.5f, 0);
            F(p, "cc0_painted_wooden_chair_01", 0.7f, 4.5f, 3);
            F(p, "cc0_painted_wooden_chair_01", 2.5f, 4.5f, 1);
            F(p, "cc0_round_wooden_table_02", 1.6f, 6.4f, 0);
            F(p, "cc0_painted_wooden_chair_01", 0.7f, 6.4f, 3);
            F(p, "cc0_painted_wooden_chair_01", 2.5f, 6.4f, 1);
            F(p, "counter", 3.2f, 8.2f, 0);
            F(p, "cc0_painted_wooden_cabinet", 5.5f, 8.2f, 0);
            F(p, "plant", 0.4f, 8.1f, 0);
            F(p, "board_notice", 6.9f, 7.4f, 1);
            Furniture menu = p.furniture[p.furniture.Count - 1];
            (menu.title, menu.text) = ("本日のメニュー", "ブレンドコーヒー\nカフェラテ\nチーズケーキ\n\nゆっくりしていってください。");
            F(p, "kitchen", 8.4f, 3.3f, 2);
            F(p, "fridge", 10.1f, 3.3f, 2);
            F(p, "bed", 11f, 9.4f, 0);
            F(p, "desk", 7.6f, 9.2f, 3);
            F(p, "chair", 8.3f, 9.2f, 1);
            F(p, "mirror_s", 11.4f, 7.6f, 1);
            F(p, "washstand", 11f, 3.3f, 2);
            F(p, "washer", 12.4f, 3.3f, 2);
            F(p, "bathtub", 14.6f, 4.2f, 1);
            F(p, "toilet", 12.25f, 8f, 0);
            p.spawn = new Vector2(3.5f, 0.9f);
            p.spawnRotation = 0;
        }

        /// <summary>続き間の和室が縁側に面した平屋。</summary>
        private static void Hiraya(MadoriPlan p)
        {
            R(p, RoomType.Balcony, 0, 0, 17, 3, "縁側");
            R(p, RoomType.Washitsu, 0, 3, 9, 8, "居間");
            R(p, RoomType.Washitsu, 9, 3, 8, 8, "寝間");
            R(p, RoomType.Corridor, 0, 11, 17, 2);
            Finish(p, FloorFinish.WoodDark, WallFinish.Beige);
            R(p, RoomType.Entrance, 17, 8, 5, 5, "土間");
            R(p, RoomType.Kitchen, 0, 13, 8, 7, "台所");
            Finish(p, FloorFinish.WoodDark, WallFinish.Beige);
            R(p, RoomType.Washroom, 8, 13, 5, 5);
            R(p, RoomType.Bath, 13, 13, 5, 5, "ひのき風呂");
            Finish(p, FloorFinish.Tile, WallFinish.Wood);
            R(p, RoomType.Toilet, 18, 13, 3, 4);
            O(p, OpeningKind.Terrace, 2, 3, false, 5);
            O(p, OpeningKind.Terrace, 10, 3, false, 6);
            O(p, OpeningKind.Open, 9, 5, true, 4);
            O(p, OpeningKind.Sliding, 3, 11, false);
            O(p, OpeningKind.Sliding, 10, 11, false);
            O(p, OpeningKind.Door, 17, 11, true);
            L(p, OpeningKind.Sliding, 22, 9, true);
            O(p, OpeningKind.Door, 1, 13, false);
            O(p, OpeningKind.Hinged, 9, 13, false);
            O(p, OpeningKind.Door, 13, 14, true);
            L(p, OpeningKind.Hinged, 19, 13, false);
            O(p, OpeningKind.Window, 0, 15, true);
            O(p, OpeningKind.Window, 14, 18, false);
            F(p, "lowtable", 2.2f, 3.5f, 0);
            F(p, "tv", 0.3f, 3.5f, 3);
            F(p, "clock_wall", 3.6f, 5.4f, 0);
            F(p, "futon", 7.5f, 4.6f, 1);
            F(p, "futon", 7.5f, 3.3f, 1);
            F(p, "mirror_s", 7.7f, 5.4f, 0);
            F(p, "kitchen", 2.5f, 9.7f, 0);
            F(p, "fridge", 0.4f, 9.7f, 0);
            F(p, "dining", 2.6f, 7.7f, 0);
            F(p, "chair", 1.55f, 7.7f, 3);
            F(p, "chair", 3.65f, 7.7f, 1);
            F(p, "washstand", 4.8f, 8.7f, 0);
            F(p, "washer", 6f, 8.6f, 0);
            F(p, "bathtub", 7.8f, 8.5f, 0);
            F(p, "toilet", 9.75f, 8f, 0);
            F(p, "shelf", 9.6f, 4.2f, 2);
            p.spawn = new Vector2(9.75f, 5.4f);
            p.spawnRotation = 3;
        }
    }
}
