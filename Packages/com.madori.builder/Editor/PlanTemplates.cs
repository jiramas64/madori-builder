using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>はじめの間取り。</summary>
    public static class PlanTemplates
    {
        public static readonly string[] Names = { "ワンルーム", "1LDK", "2LDK＋和室", "2階建て（吹き抜け・防音室）" };

        public static void Fill(MadoriPlan p, int index)
        {
            p.rooms.Clear();
            p.openings.Clear();
            p.furniture.Clear();
            (p.levels, p.spawnLevel) = (1, 0);
            if (index == 0) OneRoom(p);
            else if (index == 1) OneLdk(p);
            else if (index == 2) TwoLdk(p);
            else TwoStorey(p);
        }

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
    }
}
