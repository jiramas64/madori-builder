using System;
using System.Collections.Generic;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    public enum RoomType { Living, Bedroom, Washitsu, Kitchen, Bath, Washroom, Toilet, Entrance, Corridor, Closet, Balcony, Stairs, StairsStraight, Void, Soundproof, Muffled }
    public enum FloorFinish { WoodLight, WoodDark, Tatami, Tile, Carpet, Concrete, Deck }
    public enum WallFinish { White, Beige, Gray, Navy, Green, Wood, Tile, Foam }
    /// <summary>部屋の境目での音の聞こえ方。</summary>
    public enum Acoustic { Normal, Muffled, Soundproof }
    /// <summary>マスの足元。Solidは階段の下でふさがった場所、Passingは階段が通り抜ける場所、Dropは下の階へ落ちる場所。</summary>
    public enum Footing { Floor, Solid, Passing, Drop }
    // 番号で保存しているので、足すときは必ず最後に
    public enum OpeningKind { Door, Window, Terrace, Open, Hinged, Sliding }
    public enum DoorStyle { WoodLight, WoodDark, White }
    /// <summary>鍵のボタンを付ける側。Posは壁の正側（右・上）、Negは負側（左・下）。</summary>
    public enum LockSide { None, Pos, Neg }
    public enum TimeOfDay { Day, Evening, Night }
    public enum LightMode { Switchable, Baked }
    public enum TargetPlatform { PC, PCAndQuest }

    [Serializable]
    public class Room
    {
        public string name = "部屋";
        public RoomType type;
        /// <summary>グリッド単位。yは上（ワールドの+Z）が正。</summary>
        public RectInt rect;
        public FloorFinish floor;
        public WallFinish wall;
        public Material floorOverride;
        public Material wallOverride;
        public bool light = true;

        /// <summary>置いた階。0が1階。</summary>
        public int level;
        /// <summary>階段が上る階数。</summary>
        public int climb = 1;
        /// <summary>階段を上る向き。90度単位・時計回りで、0が上（+Z）。</summary>
        public int dir;
        /// <summary>階段・吹き抜けと、廊下やリビングとの間の壁をなくす。</summary>
        public bool open = true;
        public Acoustic acoustic;

        /// <summary>階段の踊り場の奥行（マス）。</summary>
        public const int Landing = 2;

        public bool Outdoor => type == RoomType.Balcony;
        public bool IsVoid => type == RoomType.Void;
        public bool IsStairs => type == RoomType.Stairs || type == RoomType.StairsStraight;
        /// <summary>またがる階のうち、いちばん上。</summary>
        public int Top => level + (type == RoomType.Stairs ? Mathf.Max(1, climb) : IsStairs ? 1 : 0);
        public bool On(int l) => l >= level && l <= Top;
        /// <summary>階段の、上る向きの長さ（マス）。</summary>
        public int Depth => (dir & 1) == 0 ? rect.height : rect.width;

        public Vector2Int MinSize
        {
            get
            {
                if (!IsStairs) return new Vector2Int(2, 2);
                Vector2Int s = type == RoomType.Stairs ? new Vector2Int(3, Landing * 2 + 2) : new Vector2Int(2, Landing * 2 + 3);
                return (dir & 1) == 0 ? s : new Vector2Int(s.y, s.x);
            }
        }

        public Footing FootingAt(int x, int y, int l)
        {
            if (IsVoid) return Footing.Drop;
            if (!IsStairs) return Footing.Floor;
            int v = dir == 0 ? y - rect.yMin : dir == 1 ? x - rect.xMin : dir == 2 ? rect.yMax - 1 - y : rect.xMax - 1 - x;
            bool front = v < Landing, back = v >= Depth - Landing;
            if (l == level) return front ? Footing.Floor : Footing.Solid;
            if (type == RoomType.Stairs ? front : back) return Footing.Floor;
            return l == Top ? Footing.Drop : Footing.Passing;
        }

        /// <summary>階段の傾き（度）。</summary>
        public float Slope(float storey)
        {
            float run = (Depth - Landing * 2) * MadoriPlan.Cell;
            return Mathf.Atan2(type == RoomType.Stairs ? storey / 2 : storey, run) * Mathf.Rad2Deg;
        }
    }

    /// <summary>マス目の線にのる、まっすぐな区間。</summary>
    [Serializable]
    public class EdgeSpan
    {
        public int level;
        public int x;
        public int y;
        public bool vertical;
        public int length = 2;

        public Vector2 Start => new Vector2(x, y) * MadoriPlan.Cell;
        public Vector2 Dir => vertical ? Vector2.up : Vector2.right;
        public Vector2 End => Start + Dir * (length * MadoriPlan.Cell);
        public Vector2 Center => (Start + End) / 2;
        public IEnumerable<Edge> Edges
        {
            get { for (int i = 0; i < length; i++) yield return new Edge(x, y, vertical).Along(i); }
        }
    }

    [Serializable]
    public class Opening : EdgeSpan
    {
        public OpeningKind kind;
        /// <summary>1の位：吊元（引き戸では引き込む側）が終点側。2の位：開き戸が負側（左・下）へ開く。</summary>
        public int flip;
        /// <summary>ワールドに入ったときに開いている。</summary>
        public bool startOpen;
        public DoorStyle style;
        public LockSide lockSide;

        public bool IsDoor => kind == OpeningKind.Hinged || kind == OpeningKind.Sliding;
        public bool HasLock => IsDoor && lockSide != LockSide.None;
    }

    /// <summary>通れなくする見えない壁。部屋の壁とは関係なく、マス目の線ならどこにでも置ける。</summary>
    [Serializable]
    public class Barrier : EdgeSpan
    {
        /// <summary>高さ（メートル）。0なら天井まで。</summary>
        public float height;
        /// <summary>物とレーザーも止める。</summary>
        public bool stopsItems;
        /// <summary>敷地境界。どの階でも効き、上からも下からも越えられない。</summary>
        public bool boundary;

        public bool On(int l) => boundary || l == level;
    }

    [Serializable]
    public class Furniture
    {
        public string id;
        public int level;
        /// <summary>中心位置（メートル）。</summary>
        public Vector2 position;
        /// <summary>90度単位・時計回り。0のとき背面が上（+Z）。</summary>
        public int rotation;
        public GameObject prefab;
        /// <summary>動画プレイヤーと自分のPrefabの大きさ。</summary>
        public float scale = 1f;
        /// <summary>ベッドに取り付けたベッドキット（InstalledAssetsのID）。</summary>
        public string kit;
        /// <summary>キットの高さ。ベッドの形に合わせた高さから、KitHeightとの差だけずらす。</summary>
        public float kitHeight = KitHeight;
        /// <summary>キットを枕元から手前へ出す距離。ベッドの形に合わせた位置から、KitForwardとの差だけずらす。</summary>
        public float kitForward = KitForward;
        public const float KitHeight = 0.74f, KitForward = 0.08f;
        /// <summary>自分のPrefabを、机やカウンターの上に置く。</summary>
        public bool onTop;
        /// <summary>コーヒーセットの色ちがい（InstalledAssetsのID）。空なら元のまま。</summary>
        public string variant;
        /// <summary>壁かけの物の、中心の高さ（メートル）。0なら自動。</summary>
        public float wallHeight;
        /// <summary>お知らせボードの見出しと本文。</summary>
        public string title;
        public string text;
        /// <summary>時計と案内ボードを、見る人の時計ではなく日本時間で動かす。</summary>
        public bool japanTime;
        /// <summary>イメージパッドのボタンから開ける画像。</summary>
        public string[] presetTitles;
        public string[] presetUrls;
        /// <summary>パッドを差していないあいだ、大画面を隠す。</summary>
        public bool hideScreen;
        /// <summary>コーヒーセットを、ボタンを押すまで止めて隠しておく。</summary>
        public bool startHidden;
        /// <summary>ミラーを、部屋を出ても消さない。</summary>
        public bool keepOn;
    }

    /// <summary>間取り図の保存データ。</summary>
    public class MadoriPlan : ScriptableObject
    {
        public const float Cell = 0.5f;
        public const float WallThickness = 0.14f;
        public const float MinCeiling = 2.2f, MaxCeiling = 4f, MinTallCeiling = 3.4f, MaxTallCeiling = 5f;
        public const float RoofThickness = 0.2f;
        public const int MaxLevels = 10;
        public const float MaxSlope = 45f;

        public List<Room> rooms = new List<Room>();
        public List<Opening> openings = new List<Opening>();
        public List<Furniture> furniture = new List<Furniture>();
        public List<Barrier> barriers = new List<Barrier>();
        public int levels = 1;
        public Vector2 spawn = new Vector2(1f, 1f);
        public int spawnLevel;
        public int spawnRotation;

        [Range(MinCeiling, MaxTallCeiling)] public float ceilingHeight = 2.6f;
        /// <summary>デカおねモード。身長3mまでのアバターが、かがまずに暮らせる寸法にする。</summary>
        public bool tall;
        /// <summary>デカおねモードにする前の天井の高さ。</summary>
        public float normalCeiling = 2.6f;
        /// <summary>部屋と家具も、体に合わせて広げてある。</summary>
        public bool enlarged;
        public TimeOfDay time = TimeOfDay.Day;
        public LightMode lightMode = LightMode.Switchable;
        public TargetPlatform platform = TargetPlatform.PC;
        [Range(0f, 1f)] public float nightLight = 0.12f;
        public bool ground = true;
        /// <summary>自分から見えない部屋の、影つきの照明を止める。設定パネルの初期値になる。</summary>
        public bool saveLights = true;

        /// <summary>Quest対応では影つきリアルタイムライトが重いため、必ず焼き込みにする。</summary>
        public LightMode EffectiveLightMode => platform == TargetPlatform.PCAndQuest ? LightMode.Baked : lightMode;

        /// <summary>床から上の階の床までの高さ。</summary>
        public float Storey => ceilingHeight + RoofThickness;

        // ---- 体の大きさで変わる寸法 ----

        /// <summary>手すり壁の高さ。</summary>
        public float Rail => tall ? 1.4f : 1.1f;
        public float SwitchHeight => tall ? 1.45f : 1.15f;
        public float HandleHeight => tall ? 1.3f : 1f;
        /// <summary>壁にかける物の高さの倍率。目の高さに合わせる。</summary>
        public float WallLift => tall ? 1.35f : 1f;

        public int LevelCount
        {
            get
            {
                int n = Mathf.Max(1, levels);
                foreach (Room r in rooms) n = Mathf.Max(n, r.Top + 1);
                return n;
            }
        }

        /// <summary>建物のまわりを、marginマスあけて敷地境界で囲む。</summary>
        public void Enclose(int margin)
        {
            RectInt all = rooms[0].rect;
            foreach (Room r in rooms) all.SetMinMax(Vector2Int.Min(all.min, r.rect.min), Vector2Int.Max(all.max, r.rect.max));
            Vector2Int a = all.min - Vector2Int.one * margin, b = all.max + Vector2Int.one * margin;
            foreach (int y in new[] { a.y, b.y }) barriers.Add(new Barrier { boundary = true, x = a.x, y = y, length = b.x - a.x });
            foreach (int x in new[] { a.x, b.x }) barriers.Add(new Barrier { boundary = true, x = x, y = a.y, vertical = true, length = b.y - a.y });
        }

        /// <summary>「2階の寝室」のような呼び名。平屋では部屋名だけ。</summary>
        public string NameOf(int room) => LevelCount > 1 ? $"{rooms[room].level + 1}階の{rooms[room].name}" : rooms[room].name;

        /// <summary>立てる場所にあるスポーン地点。設定が無効なら、最初の部屋の中央。</summary>
        public bool TrySpawn(out Vector2 at, out int level)
        {
            (at, level) = (spawn, spawnLevel);
            if (Standable(spawn, spawnLevel)) return true;
            Room r = rooms.Find(q => !q.IsVoid && !q.IsStairs) ?? rooms[0];
            (at, level) = (WorldRect(r.rect).center, r.level);
            return false;
        }

        public bool Standable(Vector2 m, int level)
        {
            int i = RoomAt(m, level);
            return i >= 0 && rooms[i].FootingAt(Mathf.FloorToInt(m.x / Cell), Mathf.FloorToInt(m.y / Cell), level) == Footing.Floor;
        }

        /// <summary>階を消し、上の階を下げる。その階を通る階段は短くし、足りなければ消す。</summary>
        public void RemoveLevel(int level)
        {
            if (LevelCount <= 1) return;
            int count = LevelCount;
            furniture.RemoveAll(f => f.level == level);
            openings.RemoveAll(o => o.level == level);
            barriers.RemoveAll(b => b.level == level);
            rooms.RemoveAll(r => r.level == level || (r.IsStairs && r.On(level) && r.Top - r.level < 2));
            foreach (Room r in rooms)
            {
                if (r.level < level && r.Top >= level) r.climb--;
                else if (r.level > level) r.level--;
            }
            foreach (Furniture f in furniture) if (f.level > level) f.level--;
            foreach (Opening o in openings) if (o.level > level) o.level--;
            foreach (Barrier b in barriers) if (b.level > level) b.level--;
            if (spawnLevel > level || spawnLevel == count - 1) spawnLevel = Mathf.Max(0, spawnLevel - 1);
            levels = count - 1;
        }

        public int RoomAt(Vector2 meters, int level)
        {
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].On(level) && WorldRect(rooms[i].rect).Contains(meters)) return i;
            return -1;
        }

        public static Rect WorldRect(RectInt r) => new Rect(r.x * Cell, r.y * Cell, r.width * Cell, r.height * Cell);

        public bool Overlaps(int index) => Blocker(rooms[index].rect, rooms[index].level, rooms[index].Top, index) >= 0;

        /// <summary>その範囲の階で、rectと重なる部屋。なければ-1。</summary>
        public int Blocker(RectInt rect, int from, int to, int ignore = -1)
        {
            for (int i = 0; i < rooms.Count; i++)
                if (i != ignore && rooms[i].level <= to && rooms[i].Top >= from && rooms[i].rect.Overlaps(rect)) return i;
            return -1;
        }
    }

    public class RoomPreset
    {
        public RoomType type;
        public string label;
        public int w, h;
        public FloorFinish floor;
        public WallFinish wall;
        public Color color;
        public Acoustic acoustic;

        public static readonly RoomPreset[] All =
        {
            P(RoomType.Living,   "リビング",   10, 8, FloorFinish.WoodLight, WallFinish.White, 0.98f, 0.86f, 0.62f),
            P(RoomType.Bedroom,  "寝室",       8, 7, FloorFinish.WoodDark,  WallFinish.Beige, 0.73f, 0.80f, 0.95f),
            P(RoomType.Washitsu, "和室",       7, 7, FloorFinish.Tatami,    WallFinish.Beige, 0.76f, 0.86f, 0.62f),
            P(RoomType.Kitchen,  "キッチン",   6, 5, FloorFinish.WoodLight, WallFinish.White, 0.99f, 0.75f, 0.58f),
            P(RoomType.Bath,     "浴室",       4, 4, FloorFinish.Tile,      WallFinish.Tile,  0.62f, 0.86f, 0.93f),
            P(RoomType.Washroom, "洗面所",     4, 4, FloorFinish.Tile,      WallFinish.White, 0.74f, 0.91f, 0.90f),
            P(RoomType.Toilet,   "トイレ",     2, 4, FloorFinish.Tile,      WallFinish.White, 0.82f, 0.89f, 0.92f),
            P(RoomType.Entrance, "玄関",       4, 3, FloorFinish.Concrete,  WallFinish.White, 0.83f, 0.80f, 0.77f),
            P(RoomType.Corridor, "廊下",       3, 8, FloorFinish.WoodLight, WallFinish.White, 0.92f, 0.88f, 0.80f),
            P(RoomType.Closet,   "収納",       4, 2, FloorFinish.WoodLight, WallFinish.White, 0.85f, 0.83f, 0.90f),
            P(RoomType.Balcony,  "ベランダ",   8, 3, FloorFinish.Deck,      WallFinish.White, 0.80f, 0.90f, 0.80f),
            P(RoomType.Stairs,   "階段（折り返し）", 4, 8, FloorFinish.WoodLight, WallFinish.White, 0.90f, 0.82f, 0.70f),
            P(RoomType.StairsStraight, "階段（直線）", 2, 11, FloorFinish.WoodLight, WallFinish.White, 0.90f, 0.82f, 0.70f),
            P(RoomType.Void,     "吹き抜け",   8, 6, FloorFinish.WoodLight, WallFinish.White, 0.93f, 0.95f, 0.98f),
            P(RoomType.Soundproof, "防音室",   7, 6, FloorFinish.Carpet,    WallFinish.Foam,  0.72f, 0.70f, 0.84f, Acoustic.Soundproof),
            P(RoomType.Muffled,  "音がこもる部屋", 7, 6, FloorFinish.Carpet, WallFinish.Gray, 0.82f, 0.78f, 0.86f, Acoustic.Muffled),
        };

        private static RoomPreset P(RoomType t, string l, int w, int h, FloorFinish f, WallFinish wa, float r, float g, float b, Acoustic a = Acoustic.Normal) =>
            new RoomPreset { type = t, label = l, w = w, h = h, floor = f, wall = wa, color = new Color(r, g, b), acoustic = a };

        public static RoomPreset Get(RoomType t) => Array.Find(All, p => p.type == t);

        /// <summary>置くときの大きさ（マス）。</summary>
        public Vector2Int Size(MadoriPlan plan) => plan.tall ? TallMode.Grow(new Vector2Int(w, h)) : new Vector2Int(w, h);

        public Room Create(RectInt rect, string name = null) => new Room
        {
            name = name ?? label, type = type, rect = rect, floor = floor, wall = wall, acoustic = acoustic
        };
    }

    public class OpeningPreset
    {
        public OpeningKind kind;
        public string label;
        public int length;
        public float sill, top;

        public bool Passable => kind != OpeningKind.Window;

        /// <summary>開口の上端。身長3mなら、枠の下でも頭がつかえない高さにする。</summary>
        public float Top(MadoriPlan plan) => plan.tall && kind != OpeningKind.Open ? 3.25f : top;

        /// <summary>置くときの幅（マス）。</summary>
        public int Length(MadoriPlan plan) => plan.tall && length == 2 ? 3 : length;

        public static readonly OpeningPreset[] All =
        {
            new OpeningPreset { kind = OpeningKind.Door,    label = "出入口（ドアなし）", length = 2, sill = 0f, top = 2.1f },
            new OpeningPreset { kind = OpeningKind.Hinged,  label = "開き戸",       length = 2, sill = 0f,   top = 2.1f },
            new OpeningPreset { kind = OpeningKind.Sliding, label = "引き戸",       length = 2, sill = 0f,   top = 2.1f },
            new OpeningPreset { kind = OpeningKind.Window,  label = "窓",           length = 3, sill = 0.9f, top = 2.0f },
            new OpeningPreset { kind = OpeningKind.Terrace, label = "掃き出し窓",   length = 4, sill = 0f,   top = 2.1f },
            new OpeningPreset { kind = OpeningKind.Open,    label = "壁を抜く",     length = 4, sill = 0f,   top = 99f },
        };

        public static OpeningPreset Get(OpeningKind k) => Array.Find(All, p => p.kind == k);
    }
}
