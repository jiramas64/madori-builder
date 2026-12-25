using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MadoriBuilder.EditorTools
{
    public enum ToolKind { Select, Room, Opening, Furniture, Spawn, Barrier }
    public enum PickKind { None, Room, Opening, Furniture, Spawn, Barrier }

    public struct Pick : IEquatable<Pick>
    {
        public PickKind kind;
        public int index;
        public Pick(PickKind kind, int index = 0) { this.kind = kind; this.index = index; }
        public bool Equals(Pick o) => kind == o.kind && index == o.index;
    }

    /// <summary>間取り図を描いて編集するキャンバス。</summary>
    public class PlanCanvas : VisualElement
    {
        private const float C = MadoriPlan.Cell;
        private const float HandlePx = 8f;

        private static readonly Color Paper = new Color(0.965f, 0.96f, 0.945f);
        private static readonly Color GridMinor = new Color(0f, 0f, 0f, 0.05f);
        private static readonly Color GridMajor = new Color(0f, 0f, 0f, 0.12f);
        private static readonly Color Ink = new Color(0.17f, 0.18f, 0.2f);
        private static readonly Color Accent = new Color(0.1f, 0.45f, 0.9f);
        private static readonly Color Bad = new Color(0.87f, 0.2f, 0.18f);
        private static readonly Color BarrierPink = new Color(0.86f, 0.2f, 0.62f);
        private static readonly Color BoundaryOrange = new Color(0.9f, 0.45f, 0.05f);
        private static readonly Color GlassBlue = new Color(0.25f, 0.6f, 0.85f);

        public event Action Changed;
        public event Action SelectionChanged;
        public event Action ToolChanged;
        public event Action LevelChanged;
        public event Action<string> Message;

        public MadoriPlan Plan { get; private set; }
        public WallTopology Topology { get; private set; }
        /// <summary>編集中の階。0が1階。</summary>
        public int Level { get; private set; }
        public Pick Selected { get; private set; }
        public ToolKind Tool { get; private set; }

        private WallTopology below;
        private RoomType toolRoom;
        private OpeningKind toolOpening;
        private bool toolLock;
        private string toolFurniture;
        private int ghostRotation;
        private bool ghostManualRotation;

        private Vector2 origin;
        private float zoom = 60f; // 1メートルあたりのピクセル
        private bool framed;
        private Vector2 mouse;
        private bool hovering;

        private enum Drag { None, Pan, MoveRoom, ResizeRoom, MoveOpening, MoveFurniture, MoveSpawn, DrawBarrier, MoveBarrier, ResizeBarrier }
        private Drag drag;
        private Vector2 dragStartPx, dragStartOrigin, dragStartMeters;
        private bool dragMoved;
        private Vector2Int resizeSide;
        private RectInt startRect;
        private Dictionary<EdgeSpan, Vector2Int> startSpans;
        private Dictionary<int, Vector2> startFurniture;
        private Barrier startBarrier;
        private bool toolBoundary;
        /// <summary>つかんでいるのが見えない壁の終点側か。</summary>
        private bool barrierEnd;
        /// <summary>動かさずに離したら、見えない壁の下にある物を選ぶ。</summary>
        private bool pickBeneath;
        private bool keepDrawing;
        private int undoGroup;

        private readonly VisualElement labelLayer = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly List<Label> labels = new List<Label>();
        private int labelCount;

        public PlanCanvas()
        {
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = Paper;
            focusable = true;
            labelLayer.StretchToParentSize();
            Add(labelLayer);
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => { if (drag != Drag.None) FinishDrag(); });
            RegisterCallback<PointerLeaveEvent>(_ => { hovering = false; Redraw(); });
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKey);
            RegisterCallback<GeometryChangedEvent>(_ => { if (!framed) FrameAll(); else Redraw(); });
        }

        public void SetPlan(MadoriPlan plan)
        {
            Plan = plan;
            Selected = default;
            Level = 0;
            LevelChanged?.Invoke();
            SetSelectTool();
            framed = false;
            Refresh();
            FrameAll();
            SelectionChanged?.Invoke();
        }

        public void SetLevel(int level)
        {
            if (Plan == null || drag != Drag.None) return;
            level = Mathf.Clamp(level, 0, Plan.LevelCount - 1);
            if (level == Level) return;
            Level = level;
            Selected = default;
            Refresh();
            SelectionChanged?.Invoke();
            LevelChanged?.Invoke();
        }

        private bool Here(Furniture f) => f.level == Level;
        private bool SpawnHere => Plan.spawnLevel == Level;

        /// <summary>データが変わったあとに呼ぶ。</summary>
        public void Refresh()
        {
            if (Plan != null && Level >= Plan.LevelCount)
            {
                Level = Plan.LevelCount - 1;
                Selected = default;
                SelectionChanged?.Invoke();
                LevelChanged?.Invoke();
            }
            Topology = Plan != null ? new WallTopology(Plan, Level) : null;
            below = Plan != null && Level > 0 ? new WallTopology(Plan, Level - 1) : null;
            if (!Exists(Selected))
            {
                Selected = default;
                SelectionChanged?.Invoke();
            }
            Redraw();
        }

        private bool Exists(Pick p)
        {
            if (Plan == null) return p.kind == PickKind.None;
            switch (p.kind)
            {
                case PickKind.Room: return p.index < Plan.rooms.Count && Plan.rooms[p.index].On(Level);
                case PickKind.Opening: return p.index < Plan.openings.Count && Plan.openings[p.index].level == Level;
                case PickKind.Furniture: return p.index < Plan.furniture.Count && Here(Plan.furniture[p.index]);
                case PickKind.Barrier: return p.index < Plan.barriers.Count && Plan.barriers[p.index].On(Level);
                default: return true;
            }
        }

        public void Select(Pick p)
        {
            if (Selected.Equals(p)) return;
            Selected = p;
            SelectionChanged?.Invoke();
            Redraw();
        }

        // ---- 道具 ----

        public void SetSelectTool() => SetTool(ToolKind.Select);
        public void SetRoomTool(RoomType t) { toolRoom = t; SetTool(ToolKind.Room); }
        public void SetOpeningTool(OpeningKind k, bool withLock = false) { (toolOpening, toolLock) = (k, withLock); SetTool(ToolKind.Opening); }
        public void SetFurnitureTool(string id) { toolFurniture = id; SetTool(ToolKind.Furniture); }
        public void SetSpawnTool() => SetTool(ToolKind.Spawn);
        public void SetBarrierTool(bool boundary = false) { toolBoundary = boundary; SetTool(ToolKind.Barrier); }

        private void SetTool(ToolKind t)
        {
            Tool = t;
            ghostRotation = 0;
            ghostManualRotation = false;
            if (t != ToolKind.Select) Select(default);
            ToolChanged?.Invoke();
            Redraw();
        }

        public bool IsTool(ToolKind kind, object value) => Tool == kind && (
            kind == ToolKind.Room ? Equals(toolRoom, value) :
            kind == ToolKind.Opening ? Equals((toolOpening, toolLock), value) :
            kind == ToolKind.Barrier ? Equals(toolBoundary, value) :
            kind != ToolKind.Furniture || Equals(toolFurniture, value));

        public string Hint
        {
            get
            {
                switch (Tool)
                {
                    case ToolKind.Room: return "クリックで部屋を配置　R：向きを変える　Shift＋クリック：続けて配置　Esc：やめる";
                    case ToolKind.Opening: return (toolOpening == OpeningKind.Hinged || toolOpening == OpeningKind.Sliding ? "壁の上でクリック　R：開く向きを変える" : "壁の上でクリック") + "　Shift＋クリック：続けて配置　Esc：やめる";
                    case ToolKind.Barrier: return "通れなくしたい線をドラッグ（クリックだけなら1m）　R：縦横を変える　Shift：続けて引く　Esc：やめる";
                    case ToolKind.Furniture: return "クリックで家具を配置　R：回転　Shift＋クリック：続けて配置　Esc：やめる";
                    case ToolKind.Spawn: return "クリックした場所をスポーン地点にします　R：向きを変える　Esc：やめる";
                    default: return "ドラッグ：移動　部屋の端をドラッグ：サイズ変更　R：回転　Delete：削除　ホイール：拡大縮小　右ドラッグ：表示移動　F：全体表示　PageUp／PageDown：階の切り替え";
                }
            }
        }

        // ---- 座標 ----

        private Vector2 ToPx(Vector2 m) => new Vector2(origin.x + m.x * zoom, origin.y - m.y * zoom);
        private Vector2 ToMeters(Vector2 px) => new Vector2((px.x - origin.x) / zoom, (origin.y - px.y) / zoom);

        private Rect ToPx(Rect m)
        {
            Vector2 tl = ToPx(new Vector2(m.xMin, m.yMax));
            return new Rect(tl.x, tl.y, m.width * zoom, m.height * zoom);
        }

        public void FrameAll()
        {
            float w = resolvedStyle.width, h = resolvedStyle.height;
            if (float.IsNaN(w) || w < 10f) return;
            framed = true;
            Rect b = new Rect(0, 0, 6, 5);
            if (Plan != null && Plan.rooms.Count > 0)
            {
                b = MadoriPlan.WorldRect(Plan.rooms[0].rect);
                foreach (Room r in Plan.rooms)
                {
                    Rect q = MadoriPlan.WorldRect(r.rect);
                    b = Rect.MinMaxRect(Mathf.Min(b.xMin, q.xMin), Mathf.Min(b.yMin, q.yMin), Mathf.Max(b.xMax, q.xMax), Mathf.Max(b.yMax, q.yMax));
                }
                foreach (Barrier edge in Plan.barriers.Where(s => s.boundary))
                foreach (Vector2 v in new[] { edge.Start, edge.End })
                    b = Rect.MinMaxRect(Mathf.Min(b.xMin, v.x), Mathf.Min(b.yMin, v.y), Mathf.Max(b.xMax, v.x), Mathf.Max(b.yMax, v.y));
            }
            zoom = Mathf.Clamp(Mathf.Min((w - 80) / b.width, (h - 80) / b.height), 12f, 110f);
            origin = new Vector2(w / 2 - b.center.x * zoom, h / 2 + b.center.y * zoom);
            Redraw();
        }

        // ---- 編集 ----

        /// <summary>Undoに記録して変更する。</summary>
        public void Edit(string name, Action change)
        {
            Undo.RegisterCompleteObjectUndo(Plan, name);
            change();
            EditorUtility.SetDirty(Plan);
            Refresh();
            Changed?.Invoke();
        }

        public void DeleteSelected()
        {
            Pick p = Selected;
            if (p.kind == PickKind.None || p.kind == PickKind.Spawn) return;
            Selected = default;
            Edit("削除", () =>
            {
                if (p.kind == PickKind.Room)
                {
                    // 部屋の中の家具も一緒に消す。壁の開口は、隣の部屋の壁として残るものだけ残す。
                    Plan.furniture.RemoveAll(f => Plan.RoomAt(f.position, f.level) == p.index);
                    var was = WallTopology.ValidOpenings(Plan);
                    Room gone = Plan.rooms[p.index];
                    Plan.barriers.RemoveAll(b => !b.boundary && gone.On(b.level) && MadoriPlan.WorldRect(gone.rect).Contains(b.Center) && !OnBorder(b, gone.rect));
                    Plan.rooms.RemoveAt(p.index);
                    HashSet<Opening> ok = WallTopology.ValidOpenings(Plan);
                    Plan.openings.RemoveAll(o => was.Contains(o) && !ok.Contains(o));
                }
                else if (p.kind == PickKind.Opening) Plan.openings.RemoveAt(p.index);
                else if (p.kind == PickKind.Barrier) Plan.barriers.RemoveAt(p.index);
                else Plan.furniture.RemoveAt(p.index);
            });
            SelectionChanged?.Invoke();
        }

        public void RotateSelected()
        {
            Pick p = Selected;
            if (p.kind == PickKind.Furniture)
                Edit("家具を回転", () =>
                {
                    Furniture f = Plan.furniture[p.index];
                    List<Furniture> riders = Riders(f).Select(i => Plan.furniture[i]).ToList();
                    Vector2 center = f.position;
                    f.rotation = (f.rotation + 1) % 4;
                    FurnitureCatalog.Snap(Plan, f, f.position, false);
                    foreach (Furniture r in riders)
                    {
                        Vector2 v = r.position - center;
                        r.position = f.position + new Vector2(v.y, -v.x);
                        r.rotation = (r.rotation + 1) % 4;
                    }
                });
            else if (p.kind == PickKind.Opening && Plan.openings[p.index].IsDoor)
                Edit("ドアの向き", () => Turn(Plan.openings[p.index], 1));
            else if (p.kind == PickKind.Barrier)
                Edit("見えない壁の向き", () =>
                {
                    Barrier b = Plan.barriers[p.index];
                    int half = b.length / 2;
                    (b.x, b.y) = b.vertical ? (b.x - half, b.y + half) : (b.x + half, b.y - half);
                    b.vertical = !b.vertical;
                });
            else if (p.kind == PickKind.Spawn)
                Edit("スポーンの向き", () => Plan.spawnRotation = (Plan.spawnRotation + 1) % 4);
            else if (p.kind == PickKind.Room)
            {
                Room room = Plan.rooms[p.index];
                RectInt r = room.rect;
                TryResize(p.index, new RectInt(r.x, r.y, r.height, r.width), room.IsStairs ? 1 : 0);
            }
        }

        /// <summary>ドアの開く向きを順に変える。</summary>
        private static void Turn(Opening o, int times)
        {
            int n = o.kind == OpeningKind.Hinged ? 4 : 2;
            o.flip = ((o.flip % n) + times) % n;
        }

        /// <summary>台の上にのっている物。台と一緒に動かす。</summary>
        private List<int> Riders(Furniture table) => Enumerable.Range(0, Plan.furniture.Count)
            .Where(i => Plan.furniture[i] != table && FurnitureCatalog.OnTop(Plan.furniture[i]) && FurnitureCatalog.Under(Plan, Plan.furniture[i]) == table).ToList();

        /// <summary>ドアなしの出入口を、すべて開き戸にする。</summary>
        public int CloseAllDoorways()
        {
            int n = 0;
            Edit("出入口をドアにする", () =>
            {
                foreach (WallTopology t in WallTopology.All(Plan))
                    foreach (int i in t.validOpenings)
                    {
                        if (Plan.openings[i].kind != OpeningKind.Door) continue;
                        Plan.openings[i].kind = OpeningKind.Hinged;
                        DoorLayout.Orient(t, Plan.openings[i]);
                        n++;
                    }
            });
            return n;
        }

        /// <summary>階段の上る階数を変える。上の階の部屋に当たるときは変えない。</summary>
        public bool TryClimb(int index, int climb)
        {
            Room room = Plan.rooms[index];
            int hit = Plan.Blocker(room.rect, room.level, room.level + climb, index);
            if (hit >= 0)
            {
                Message?.Invoke($"「{Plan.NameOf(hit)}」と重なるため、そこまで上れません。");
                return false;
            }
            Edit("階段の階数", () =>
            {
                room.climb = climb;
                Plan.levels = Mathf.Max(Plan.levels, room.Top + 1);
            });
            LevelChanged?.Invoke();
            return true;
        }

        /// <summary>turnは、階段の向きを時計回りに変える回数。</summary>
        public bool TryResize(int index, RectInt rect, int turn = 0)
        {
            Room room = Plan.rooms[index];
            RectInt old = room.rect;
            if (turn == 0)
            {
                rect.width = Mathf.Max(rect.width, room.MinSize.x);
                rect.height = Mathf.Max(rect.height, room.MinSize.y);
            }
            int hit = Plan.Blocker(rect, room.level, room.Top, index);
            if (hit >= 0)
            {
                Message?.Invoke($"「{Plan.NameOf(hit)}」と重なるため、" + (turn > 0 ? "回せません。" : "サイズを変えられません。"));
                return false;
            }
            Edit("部屋のサイズ", () =>
            {
                Dictionary<EdgeSpan, Vector2Int> attached = SpansOn(room, false);
                room.rect = rect;
                room.dir = (room.dir + turn) & 3;
                ShiftSpans(attached, old, rect);
            });
            return true;
        }

        private void Duplicate()
        {
            if (Selected.kind != PickKind.Furniture) return;
            Furniture s = Plan.furniture[Selected.index];
            Edit("家具を複製", () =>
            {
                var f = new Furniture { id = s.id, level = s.level, rotation = s.rotation, prefab = s.prefab, scale = s.scale, onTop = s.onTop, variant = s.variant,
                    wallHeight = s.wallHeight, title = s.title, text = s.text, japanTime = s.japanTime };
                Vector2 size = FurnitureCatalog.Footprint(s);
                FurnitureCatalog.Snap(Plan, f, s.position + new Vector2(size.x + 0.05f, 0), false);
                Plan.furniture.Add(f);
            });
            Select(new Pick(PickKind.Furniture, Plan.furniture.Count - 1));
        }

        private static bool OnBorder(EdgeSpan o, RectInt r) => o.vertical
            ? (o.x == r.xMin || o.x == r.xMax) && o.y >= r.yMin && o.y + o.length <= r.yMax
            : (o.y == r.yMin || o.y == r.yMax) && o.x >= r.xMin && o.x + o.length <= r.xMax;

        private static bool Within(EdgeSpan o, RectInt r) => o.x >= r.xMin && o.y >= r.yMin
            && o.x + (o.vertical ? 0 : o.length) <= r.xMax && o.y + (o.vertical ? o.length : 0) <= r.yMax;

        /// <summary>部屋の外周にのっている開口と見えない壁。insideなら、部屋の中の見えない壁も含める。</summary>
        private Dictionary<EdgeSpan, Vector2Int> SpansOn(Room room, bool inside)
        {
            var d = new Dictionary<EdgeSpan, Vector2Int>();
            foreach (Opening o in Plan.openings)
                if (room.On(o.level) && OnBorder(o, room.rect)) d[o] = new Vector2Int(o.x, o.y);
            foreach (Barrier b in Plan.barriers)
                if (!b.boundary && room.On(b.level) && (inside ? Within(b, room.rect) : OnBorder(b, room.rect))) d[b] = new Vector2Int(b.x, b.y);
            return d;
        }

        /// <summary>壁が動いた分だけ、その壁の開口と見えない壁も動かす。</summary>
        private static void ShiftSpans(Dictionary<EdgeSpan, Vector2Int> attached, RectInt from, RectInt to)
        {
            foreach (KeyValuePair<EdgeSpan, Vector2Int> kv in attached)
            {
                EdgeSpan o = kv.Key;
                o.x = kv.Value.x;
                o.y = kv.Value.y;
                if (o.vertical) o.x += kv.Value.x == from.xMin ? to.xMin - from.xMin : to.xMax - from.xMax;
                else o.y += kv.Value.y == from.yMin ? to.yMin - from.yMin : to.yMax - from.yMax;
            }
        }

        // ---- 配置候補 ----

        private RectInt GhostRoom()
        {
            RoomPreset p = RoomPreset.Get(toolRoom);
            bool swap = (ghostRotation & 1) == 1;
            Vector2Int size = p.Size(Plan);
            int w = swap ? size.y : size.x, h = swap ? size.x : size.y;
            Vector2 m = ToMeters(mouse) / C;
            var r = new RectInt(Mathf.RoundToInt(m.x - w / 2f), Mathf.RoundToInt(m.y - h / 2f), w, h);
            if (GhostBlocker(r) < 0) return r;
            // 重なるときは、近くの空いた場所にずらす
            for (int d = 1; d <= 3; d++)
            foreach (Vector2Int v in WallTopology.Dirs)
            {
                var q = new RectInt(r.x + v.x * d, r.y + v.y * d, w, h);
                if (GhostBlocker(q) < 0) return q;
            }
            return r;
        }

        /// <summary>置こうとしている部屋と重なる部屋。階段は上の階も調べる。</summary>
        private int GhostBlocker(RectInt r) => Plan.Blocker(r, Level, new Room { type = toolRoom, level = Level }.Top);

        /// <summary>カーソルに一番近い、開口を置ける壁。短い壁では長さを縮める。</summary>
        private Opening FindOpening(Vector2 meters, OpeningKind kind, int length, int ignore)
        {
            WallTopology topo = Topology;
            Opening ignored = null;
            if (ignore >= 0)
            {
                ignored = Plan.openings[ignore];
                Plan.openings.RemoveAt(ignore);
                topo = new WallTopology(Plan, Level);
                Plan.openings.Insert(ignore, ignored);
            }
            Vector2 g = meters / C;
            Edge? near = null;
            float best = 1.3f;
            foreach (KeyValuePair<Edge, EdgeInfo> kv in topo.edges)
            {
                if (kv.Value.opening >= 0) continue;
                if (topo.IsLow(kv.Value) && (kind == OpeningKind.Window || kind == OpeningKind.Terrace)) continue;
                if (!topo.CanPlace(new Opening { kind = kind, vertical = kv.Key.vertical, x = kv.Key.x, y = kv.Key.y, length = 1 })) continue;
                Vector2 a = kv.Key.Start, b = kv.Key.End;
                float d = Vector2.Distance(g, a + (b - a) * Mathf.Clamp01(Vector2.Dot(g - a, b - a)));
                if (d < best) { best = d; near = kv.Key; }
            }
            if (near == null) return null;
            Edge e = near.Value;
            int at = e.vertical ? e.y : e.x;
            float cursor = e.vertical ? g.y : g.x;
            for (int len = length; len >= 1; len--)
            {
                Opening found = null;
                float bestOff = float.MaxValue;
                for (int s = at - len + 1; s <= at; s++)
                {
                    var o = new Opening { kind = kind, level = Level, vertical = e.vertical, x = e.vertical ? e.x : s, y = e.vertical ? s : e.y, length = len };
                    float off = Mathf.Abs(s + len / 2f - cursor);
                    if (off >= bestOff || !topo.CanPlace(o)) continue;
                    bestOff = off;
                    found = o;
                }
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>置こうとしているドア・窓。ドアは邪魔にならない向きにしてから、Rで選んだ分だけ変える。</summary>
        private Opening GhostOpening()
        {
            Opening o = FindOpening(ToMeters(mouse), toolOpening, OpeningPreset.Get(toolOpening).Length(Plan), -1);
            if (o == null || !o.IsDoor) return o;
            DoorLayout.Orient(Topology, o);
            Turn(o, ghostRotation);
            if (toolLock) o.lockSide = DoorLock.Guess(Topology, o);
            return o;
        }

        private static Vector2Int Node(Vector2 m) => new Vector2Int(Mathf.RoundToInt(m.x / C), Mathf.RoundToInt(m.y / C));

        /// <summary>引こうとしている見えない壁。ドラッグしていなければ、カーソルに近い線の上に1m。</summary>
        private Barrier GhostBarrier()
        {
            var b = new Barrier { level = toolBoundary ? 0 : Level, boundary = toolBoundary };
            Vector2 m = ToMeters(mouse);
            if (drag == Drag.DrawBarrier && dragMoved)
            {
                Vector2Int a = Node(dragStartMeters), d = Node(m) - a;
                b.vertical = Mathf.Abs(d.y) > Mathf.Abs(d.x);
                b.length = Mathf.Max(1, Mathf.Abs(b.vertical ? d.y : d.x));
                b.x = b.vertical ? a.x : Mathf.Min(a.x, a.x + d.x);
                b.y = b.vertical ? Mathf.Min(a.y, a.y + d.y) : a.y;
                return b;
            }
            Vector2 g = m / C;
            float dx = Mathf.Abs(g.x - Mathf.Round(g.x)), dy = Mathf.Abs(g.y - Mathf.Round(g.y));
            b.vertical = dx < dy != ((ghostRotation & 1) == 1);
            b.x = Mathf.RoundToInt(b.vertical ? g.x : g.x - b.length / 2f);
            b.y = Mathf.RoundToInt(b.vertical ? g.y - b.length / 2f : g.y);
            return b;
        }

        /// <summary>選択中の見えない壁の端に触れているか。</summary>
        private bool BarrierEndAt(Vector2 px, out bool end)
        {
            end = false;
            if (Tool != ToolKind.Select || Selected.kind != PickKind.Barrier) return false;
            Barrier b = Plan.barriers[Selected.index];
            float a = Vector2.Distance(px, ToPx(b.Start)), z = Vector2.Distance(px, ToPx(b.End));
            end = z < a;
            return Mathf.Min(a, z) < HandlePx + 2f;
        }

        private Furniture GhostFurniture()
        {
            var f = new Furniture { id = toolFurniture, level = Level, rotation = ghostRotation };
            if (Plan.tall) f.scale = FurnitureCatalog.TallScale(f);
            FurnitureDef d = FurnitureCatalog.Get(toolFurniture);
            FurnitureCatalog.Snap(Plan, f, ToMeters(mouse), d != null && (d.againstWall || FurnitureCatalog.OnTop(f)) && !ghostManualRotation);
            return f;
        }

        // ---- 入力 ----

        private Pick PickAt(Vector2 px, bool skipBarriers = false)
        {
            Vector2 m = ToMeters(px);
            if (SpawnHere && Vector2.Distance(m, Plan.spawn) < Mathf.Max(0.25f, 9f / zoom)) return new Pick(PickKind.Spawn);
            float tol = Mathf.Max(0.12f, 6f / zoom);
            int barrier = Plan.barriers.FindLastIndex(b => b.On(Level) && SpanRect(b, tol).Contains(m));
            if (barrier >= 0 && !skipBarriers) return new Pick(PickKind.Barrier, barrier);
            for (int i = 0; i < Plan.openings.Count; i++)
            {
                Opening o = Plan.openings[i];
                if (o.level != Level) continue;
                Rect r = SpanRect(o, tol);
                if (r.Contains(m)) return new Pick(PickKind.Opening, i);
            }
            // ラグのような低い物より、上にのった家具を優先
            int hit = -1;
            for (int i = 0; i < Plan.furniture.Count; i++)
            {
                Furniture f = Plan.furniture[i];
                if (!Here(f)) continue;
                Vector2 h = FurnitureCatalog.Footprint(f) / 2;
                h = Vector2.Max(h, Vector2.one * (5f / zoom));
                if (Mathf.Abs(m.x - f.position.x) > h.x || Mathf.Abs(m.y - f.position.y) > h.y) continue;
                if (hit < 0 || FurnitureCatalog.Layer(f) >= FurnitureCatalog.Layer(Plan.furniture[hit])) hit = i;
            }
            if (hit >= 0) return new Pick(PickKind.Furniture, hit);
            int room = Plan.RoomAt(m, Level);
            return room >= 0 ? new Pick(PickKind.Room, room) : default;
        }

        private static Rect SpanRect(EdgeSpan o, float half) => o.vertical
            ? new Rect(o.x * C - half, o.y * C, half * 2, o.length * C)
            : new Rect(o.x * C, o.y * C - half, o.length * C, half * 2);

        /// <summary>選択中の部屋の端に触れているか。</summary>
        private Vector2Int ResizeSideAt(Vector2 px)
        {
            if (Plan == null || Tool != ToolKind.Select || Selected.kind != PickKind.Room) return Vector2Int.zero;
            Rect r = ToPx(MadoriPlan.WorldRect(Plan.rooms[Selected.index].rect));
            var outer = new Rect(r.x - HandlePx, r.y - HandlePx, r.width + HandlePx * 2, r.height + HandlePx * 2);
            if (!outer.Contains(px)) return Vector2Int.zero;
            int x = Mathf.Abs(px.x - r.xMin) < HandlePx ? -1 : Mathf.Abs(px.x - r.xMax) < HandlePx ? 1 : 0;
            int y = Mathf.Abs(px.y - r.yMin) < HandlePx ? 1 : Mathf.Abs(px.y - r.yMax) < HandlePx ? -1 : 0;
            return new Vector2Int(x, y);
        }

        private void OnDown(PointerDownEvent e)
        {
            if (Plan == null) return;
            Focus();
            mouse = e.localPosition;
            if (drag != Drag.None) return;
            if (e.button != 0)
            {
                Begin(Drag.Pan, e);
                return;
            }
            pickBeneath = false;
            if (Tool == ToolKind.Barrier)
            {
                Begin(Drag.DrawBarrier, e);
                return;
            }
            if (BarrierEndAt(mouse, out barrierEnd))
            {
                startBarrier = Copy(Plan.barriers[Selected.index]);
                Begin(Drag.ResizeBarrier, e);
                return;
            }
            if (Tool != ToolKind.Select)
            {
                Place(e.shiftKey);
                e.StopPropagation();
                return;
            }

            Pick p = PickAt(mouse);
            resizeSide = ResizeSideAt(mouse);
            // 壁の上のドア・窓はサイズ変更より優先して選べる
            if (resizeSide != Vector2Int.zero && p.kind != PickKind.Opening && p.kind != PickKind.Furniture && p.kind != PickKind.Barrier)
            {
                StartRoomDrag(Selected.index);
                Begin(Drag.ResizeRoom, e);
                return;
            }
            pickBeneath = p.kind == PickKind.Barrier && Selected.Equals(p);
            Select(p);
            switch (p.kind)
            {
                case PickKind.Barrier:
                    startBarrier = Copy(Plan.barriers[p.index]);
                    Begin(Drag.MoveBarrier, e);
                    break;
                case PickKind.Room: StartRoomDrag(p.index); Begin(Drag.MoveRoom, e); break;
                case PickKind.Opening: Begin(Drag.MoveOpening, e); break;
                case PickKind.Furniture:
                    startFurniture = new Dictionary<int, Vector2> { [p.index] = Plan.furniture[p.index].position };
                    foreach (int i in Riders(Plan.furniture[p.index])) startFurniture[i] = Plan.furniture[i].position;
                    Begin(Drag.MoveFurniture, e);
                    break;
                case PickKind.Spawn: Begin(Drag.MoveSpawn, e); break;
                default: Begin(Drag.Pan, e); break;
            }
        }

        private static Barrier Copy(Barrier b) => new Barrier { level = b.level, x = b.x, y = b.y, vertical = b.vertical, length = b.length };

        private void StartRoomDrag(int i)
        {
            startRect = Plan.rooms[i].rect;
            startSpans = SpansOn(Plan.rooms[i], true);
            startFurniture = new Dictionary<int, Vector2>();
            for (int k = 0; k < Plan.furniture.Count; k++)
                if (Plan.RoomAt(Plan.furniture[k].position, Plan.furniture[k].level) == i) startFurniture[k] = Plan.furniture[k].position;
        }

        private void Begin(Drag d, PointerDownEvent e)
        {
            drag = d;
            dragMoved = false;
            dragStartPx = e.localPosition;
            dragStartOrigin = origin;
            dragStartMeters = ToMeters(dragStartPx);
            this.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (Plan == null) return;
            mouse = e.localPosition;
            hovering = true;
            if (drag == Drag.None)
            {
                if (Tool != ToolKind.Select) Redraw();
                return;
            }
            if (!dragMoved)
            {
                if ((mouse - dragStartPx).magnitude < 4f) return;
                dragMoved = true;
                if (drag != Drag.Pan && drag != Drag.DrawBarrier)
                {
                    Undo.IncrementCurrentGroup();
                    undoGroup = Undo.GetCurrentGroup();
                    Undo.RegisterCompleteObjectUndo(Plan, "間取りの移動");
                }
            }
            Vector2 m = ToMeters(mouse), delta = m - dragStartMeters;
            switch (drag)
            {
                case Drag.Pan:
                    origin = dragStartOrigin + mouse - dragStartPx;
                    Redraw();
                    return;
                case Drag.DrawBarrier:
                    Redraw();
                    return;
                case Drag.MoveBarrier:
                {
                    Barrier b = Plan.barriers[Selected.index];
                    (b.x, b.y) = (startBarrier.x + Mathf.RoundToInt(delta.x / C), startBarrier.y + Mathf.RoundToInt(delta.y / C));
                    break;
                }
                case Drag.ResizeBarrier:
                {
                    Barrier b = Plan.barriers[Selected.index];
                    int d = Mathf.RoundToInt((b.vertical ? delta.y : delta.x) / C);
                    if (!barrierEnd) d = Mathf.Min(d, startBarrier.length - 1);
                    b.length = Mathf.Max(1, startBarrier.length + (barrierEnd ? d : -d));
                    if (barrierEnd) break;
                    if (b.vertical) b.y = startBarrier.y + d; else b.x = startBarrier.x + d;
                    break;
                }
                case Drag.MoveRoom:
                {
                    var d = new Vector2Int(Mathf.RoundToInt(delta.x / C), Mathf.RoundToInt(delta.y / C));
                    Plan.rooms[Selected.index].rect = new RectInt(startRect.position + d, startRect.size);
                    foreach (KeyValuePair<EdgeSpan, Vector2Int> kv in startSpans)
                        (kv.Key.x, kv.Key.y) = (kv.Value.x + d.x, kv.Value.y + d.y);
                    foreach (KeyValuePair<int, Vector2> kv in startFurniture)
                        Plan.furniture[kv.Key].position = kv.Value + (Vector2)d * C;
                    break;
                }
                case Drag.ResizeRoom:
                {
                    int x0 = startRect.xMin, x1 = startRect.xMax, y0 = startRect.yMin, y1 = startRect.yMax;
                    Vector2Int min = Plan.rooms[Selected.index].MinSize;
                    int dx = Mathf.RoundToInt(delta.x / C), dy = Mathf.RoundToInt(delta.y / C);
                    if (resizeSide.x < 0) x0 = Mathf.Min(x0 + dx, x1 - min.x);
                    if (resizeSide.x > 0) x1 = Mathf.Max(x1 + dx, x0 + min.x);
                    if (resizeSide.y < 0) y0 = Mathf.Min(y0 + dy, y1 - min.y);
                    if (resizeSide.y > 0) y1 = Mathf.Max(y1 + dy, y0 + min.y);
                    var to = new RectInt(x0, y0, x1 - x0, y1 - y0);
                    Plan.rooms[Selected.index].rect = to;
                    ShiftSpans(startSpans.Where(kv => OnBorder(new Barrier { x = kv.Value.x, y = kv.Value.y, vertical = kv.Key.vertical, length = kv.Key.length }, startRect))
                        .ToDictionary(kv => kv.Key, kv => kv.Value), startRect, to);
                    break;
                }
                case Drag.MoveOpening:
                {
                    Opening o = Plan.openings[Selected.index];
                    Opening to = FindOpening(m, o.kind, o.length, Selected.index);
                    if (to == null || to.length != o.length) return;
                    EdgeInfo Around() => Topology.edges.TryGetValue(new Edge(o.x, o.y, o.vertical), out EdgeInfo i) ? i : default;
                    EdgeInfo was = Around();
                    (o.x, o.y, o.vertical) = (to.x, to.y, to.vertical);
                    // 別の部屋の壁へ動かしたら、鍵のボタンを付ける側を選び直す
                    if (o.HasLock && (Around().neg != was.neg || Around().pos != was.pos)) o.lockSide = DoorLock.Guess(Topology, o);
                    break;
                }
                case Drag.MoveFurniture:
                {
                    Furniture f = Plan.furniture[Selected.index];
                    FurnitureCatalog.Snap(Plan, f, startFurniture[Selected.index] + delta, false);
                    foreach (KeyValuePair<int, Vector2> kv in startFurniture)
                        if (kv.Key != Selected.index) Plan.furniture[kv.Key].position = kv.Value + f.position - startFurniture[Selected.index];
                    break;
                }
                case Drag.MoveSpawn:
                    Plan.spawn = SnapSpawn(m);
                    break;
            }
            Refresh();
        }

        private static Vector2 SnapSpawn(Vector2 m) => new Vector2(Mathf.Round(m.x / 0.25f) * 0.25f, Mathf.Round(m.y / 0.25f) * 0.25f);

        private void OnUp(PointerUpEvent e)
        {
            keepDrawing = e.shiftKey;
            bool was = drag != Drag.None;
            if (was) FinishDrag();
            if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId);
            if (!was) return;
            e.StopPropagation();
        }

        private void FinishDrag()
        {
            Drag d = drag;
            if (d == Drag.DrawBarrier)
            {
                Barrier made = GhostBarrier();
                drag = Drag.None;
                Edit(made.boundary ? "敷地境界を追加" : "見えない壁を追加", () => Plan.barriers.Add(made));
                if (!keepDrawing) SetSelectTool();
                if (!keepDrawing) Select(new Pick(PickKind.Barrier, Plan.barriers.Count - 1));
                return;
            }
            drag = Drag.None;
            if (!dragMoved && pickBeneath)
            {
                Pick under = PickAt(mouse, true);
                if (under.kind == PickKind.Opening || under.kind == PickKind.Furniture) Select(under);
            }
            if (!dragMoved || d == Drag.Pan) return;
            if ((d == Drag.MoveRoom || d == Drag.ResizeRoom) && Plan.Overlaps(Selected.index))
            {
                Plan.rooms[Selected.index].rect = startRect;
                foreach (KeyValuePair<EdgeSpan, Vector2Int> kv in startSpans) (kv.Key.x, kv.Key.y) = (kv.Value.x, kv.Value.y);
                foreach (KeyValuePair<int, Vector2> kv in startFurniture) Plan.furniture[kv.Key].position = kv.Value;
                Message?.Invoke("ほかの部屋と重なるため、元に戻しました。");
            }
            else if (d == Drag.ResizeRoom)
            {
                foreach (int k in startFurniture.Keys)
                    FurnitureCatalog.Snap(Plan, Plan.furniture[k], ClampInto(Plan.furniture[k].position, Plan.rooms[Selected.index].rect), false);
            }
            Undo.CollapseUndoOperations(undoGroup);
            EditorUtility.SetDirty(Plan);
            Refresh();
            Changed?.Invoke();
            SelectionChanged?.Invoke();
        }

        private static Vector2 ClampInto(Vector2 p, RectInt rect)
        {
            Rect r = MadoriPlan.WorldRect(rect);
            return new Vector2(Mathf.Clamp(p.x, r.xMin + 0.01f, r.xMax - 0.01f), Mathf.Clamp(p.y, r.yMin + 0.01f, r.yMax - 0.01f));
        }

        private void Place(bool keep)
        {
            Pick made = default;
            switch (Tool)
            {
                case ToolKind.Room:
                {
                    RectInt r = GhostRoom();
                    if (GhostBlocker(r) >= 0)
                    {
                        Message?.Invoke($"「{Plan.NameOf(GhostBlocker(r))}」と重なるため、ここには置けません。");
                        return;
                    }
                    if (toolRoom == RoomType.Void && Level == 0)
                    {
                        Message?.Invoke("吹き抜けは、2階より上に置いてください。下の部屋とつながります。");
                        return;
                    }
                    RoomPreset p = RoomPreset.Get(toolRoom);
                    int same = Plan.rooms.Count(q => q.type == toolRoom);
                    Room room = p.Create(r, same > 0 ? p.label + (same + 1) : p.label);
                    room.level = Level;
                    if (room.IsStairs) room.dir = ghostRotation;
                    if (room.Top >= MadoriPlan.MaxLevels)
                    {
                        Message?.Invoke($"{MadoriPlan.MaxLevels}階より上には作れません。");
                        return;
                    }
                    Edit("部屋を追加", () =>
                    {
                        Plan.rooms.Add(room);
                        Plan.levels = Mathf.Max(Plan.levels, room.Top + 1);
                        if (Plan.rooms.Count == 1) (Plan.spawn, Plan.spawnLevel) = (SnapSpawn(MadoriPlan.WorldRect(r).center), Level);
                    });
                    if (room.IsStairs) LevelChanged?.Invoke();
                    made = new Pick(PickKind.Room, Plan.rooms.Count - 1);
                    break;
                }
                case ToolKind.Opening:
                {
                    Opening o = GhostOpening();
                    if (o == null)
                    {
                        Message?.Invoke("壁の近くをクリックしてください。");
                        return;
                    }
                    Edit("ドア・窓を追加", () => Plan.openings.Add(o));
                    made = new Pick(PickKind.Opening, Plan.openings.Count - 1);
                    break;
                }
                case ToolKind.Furniture:
                {
                    Furniture f = GhostFurniture();
                    Edit("家具を追加", () => Plan.furniture.Add(f));
                    made = new Pick(PickKind.Furniture, Plan.furniture.Count - 1);
                    break;
                }
                case ToolKind.Spawn:
                    Edit("スポーン地点", () => { Plan.spawn = SnapSpawn(ToMeters(mouse)); Plan.spawnLevel = Level; Plan.spawnRotation = ghostRotation; });
                    made = new Pick(PickKind.Spawn);
                    break;
            }
            if (keep) return;
            SetSelectTool();
            Select(made);
        }

        private void OnWheel(WheelEvent e)
        {
            Vector2 px = e.localMousePosition, before = ToMeters(px);
            zoom = Mathf.Clamp(zoom * Mathf.Pow(1.08f, -e.delta.y), 10f, 260f);
            origin += px - ToPx(before);
            Redraw();
            e.StopPropagation();
        }

        private void OnKey(KeyDownEvent e)
        {
            if (Plan == null) return;
            switch (e.keyCode)
            {
                case KeyCode.Escape:
                    if (drag == Drag.DrawBarrier) drag = Drag.None;
                    if (Tool != ToolKind.Select) SetSelectTool(); else Select(default);
                    break;
                case KeyCode.Delete:
                case KeyCode.Backspace: DeleteSelected(); break;
                case KeyCode.F: FrameAll(); break;
                case KeyCode.PageUp: SetLevel(Level + 1); break;
                case KeyCode.PageDown: SetLevel(Level - 1); break;
                case KeyCode.D when e.actionKey: Duplicate(); break;
                case KeyCode.R:
                    if (Tool == ToolKind.Select) RotateSelected();
                    else
                    {
                        // 壁に自動で向いた状態から回し始める
                        if (Tool == ToolKind.Furniture) ghostRotation = GhostFurniture().rotation;
                        ghostRotation = (ghostRotation + 1) % 4;
                        ghostManualRotation = true;
                        Redraw();
                    }
                    break;
                default: return;
            }
            e.StopPropagation();
        }

        // ---- 描画 ----

        private void Redraw()
        {
            MarkDirtyRepaint();
            UpdateLabels();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            if (Plan == null) return;
            Painter2D p = ctx.painter2D;
            DrawGrid(p);
            DrawBelow(p);
            for (int i = 0; i < Plan.rooms.Count; i++)
            {
                if (!Plan.rooms[i].On(Level)) continue;
                Rect r = ToPx(MadoriPlan.WorldRect(Plan.rooms[i].rect));
                Color fill = RoomPreset.Get(Plan.rooms[i].type).color;
                Fill(p, r, Plan.rooms[i].IsVoid ? new Color(fill.r, fill.g, fill.b, 0.75f) : fill);
                if (Plan.rooms[i].IsVoid) DrawVoid(p, r);
                if (Plan.rooms[i].IsStairs) DrawStairs(p, Plan.rooms[i]);
                if (Plan.Overlaps(i)) Fill(p, r, new Color(Bad.r, Bad.g, Bad.b, 0.45f));
            }
            for (int pass = 0; pass < 3; pass++) // 低い物（ラグ）を先に、台の上の物を最後に描く
                for (int i = 0; i < Plan.furniture.Count; i++)
                    if (Here(Plan.furniture[i]) && (FurnitureCatalog.OnTop(Plan.furniture[i]) ? 2 : FurnitureCatalog.Height(Plan.furniture[i]) < 0.1f ? 0 : 1) == pass)
                        DrawFurniture(p, Plan.furniture[i], Selected.Equals(new Pick(PickKind.Furniture, i)) ? Accent : Ink, 0.82f);
            DrawWalls(p);
            for (int i = 0; i < Plan.openings.Count; i++)
            {
                if (Plan.openings[i].level != Level) continue;
                bool sel = Selected.Equals(new Pick(PickKind.Opening, i));
                DrawOpening(p, Plan.openings[i], !Topology.validOpenings.Contains(i) ? Bad : sel ? Accent : Ink);
            }
            for (int i = 0; i < Plan.barriers.Count; i++)
                if (Plan.barriers[i].On(Level)) DrawBarrier(p, Plan.barriers[i], Selected.Equals(new Pick(PickKind.Barrier, i)));
            if (SpawnHere) DrawSpawn(p, Plan.spawn, Plan.spawnRotation, Selected.kind == PickKind.Spawn ? Accent : new Color(0.16f, 0.6f, 0.35f));
            if (Selected.kind == PickKind.Room) DrawRoomSelection(p, ToPx(MadoriPlan.WorldRect(Plan.rooms[Selected.index].rect)));
            DrawGhost(p);
        }

        private void DrawGrid(Painter2D p)
        {
            float w = contentRect.width, h = contentRect.height;
            Vector2 a = ToMeters(new Vector2(0, h)), b = ToMeters(new Vector2(w, 0));
            for (int major = 0; major < 2; major++)
            {
                int step = major == 1 ? 2 : 1;
                if (step * C * zoom < 7f) continue;
                p.strokeColor = major == 1 ? GridMajor : GridMinor;
                p.lineWidth = 1f;
                p.BeginPath();
                for (int x = Mathf.CeilToInt(a.x / C / step) * step; x * C < b.x; x += step)
                {
                    float px = Mathf.Round(ToPx(new Vector2(x * C, 0)).x) + 0.5f;
                    p.MoveTo(new Vector2(px, 0)); p.LineTo(new Vector2(px, h));
                }
                for (int y = Mathf.CeilToInt(a.y / C / step) * step; y * C < b.y; y += step)
                {
                    float py = Mathf.Round(ToPx(new Vector2(0, y * C)).y) + 0.5f;
                    p.MoveTo(new Vector2(0, py)); p.LineTo(new Vector2(w, py));
                }
                p.Stroke();
            }
        }

        /// <summary>下の階の壁を薄く重ねて、位置を合わせやすくする。</summary>
        private void DrawBelow(Painter2D p)
        {
            if (below == null) return;
            float t = Mathf.Max(MadoriPlan.WallThickness * zoom, 3f);
            foreach (WallSegment s in below.segments)
                Line(p, ToPx((Vector2)s.start.Start * C), ToPx((Vector2)s.start.Along(s.length - 1).End * C), new Color(0.35f, 0.45f, 0.6f, 0.28f), t);
        }

        private static void DrawVoid(Painter2D p, Rect r)
        {
            var c = new Color(Ink.r, Ink.g, Ink.b, 0.3f);
            Line(p, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMax), c, 1f);
            Line(p, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMin), c, 1f);
        }

        /// <summary>段の線と、上る向きの矢印。踊り場は線のない所。</summary>
        private void DrawStairs(Painter2D p, Room r)
        {
            Rect w = MadoriPlan.WorldRect(r.rect);
            Vector2 f = StairBuilder.Forward(r.dir), side = new Vector2(f.y, -f.x);
            float depth = r.Depth * C, half = w.width * w.height / depth / 2, landing = Room.Landing * C;
            Vector2 start = w.center - f * (depth / 2);
            Vector2 At(float u, float v) => ToPx(start + side * u + f * v);
            var line = new Color(Ink.r, Ink.g, Ink.b, 0.35f);
            for (float v = landing; v <= depth - landing + 0.01f; v += 0.25f) Line(p, At(-half, v), At(half, v), line, 1f);
            bool turn = r.type == RoomType.Stairs;
            if (turn) Line(p, At(0, landing), At(0, depth - landing), line, 2f);
            float u0 = turn ? half / 2 : 0f, end = turn ? landing * 0.6f : depth - landing * 0.6f, u1 = turn ? -u0 : 0f, back = depth - landing / 2;
            Line(p, At(u0, landing * 0.6f), At(u0, turn ? back : end), Accent, 1.5f);
            if (turn)
            {
                Line(p, At(u0, back), At(u1, back), Accent, 1.5f);
                Line(p, At(u1, back), At(u1, end), Accent, 1.5f);
            }
            float a = turn ? 0.14f : -0.14f;
            Line(p, At(u1, end), At(u1 - 0.1f, end + a), Accent, 1.5f);
            Line(p, At(u1, end), At(u1 + 0.1f, end + a), Accent, 1.5f);
        }

        private void DrawWalls(Painter2D p)
        {
            float t = Mathf.Max(MadoriPlan.WallThickness * zoom, 3f);
            foreach (WallSegment s in Topology.segments)
            {
                bool low = Topology.IsLow(s.info);
                Vector2 a = ToPx((Vector2)s.start.Start * C), b = ToPx((Vector2)s.start.Along(s.length - 1).End * C);
                if (Topology.IsOpen(s.info) || (s.info.opening >= 0 && !Topology.IsRail(s.info))) continue;
                Line(p, a, b, Ink, low ? t * 0.45f : t);
            }
            foreach (Vector2Int n in Topology.pillars)
            {
                Vector2 c = ToPx((Vector2)n * C);
                bool full = false;
                for (int d = 0; d < 4; d++) full |= Topology.WallFrom(n, d, out EdgeInfo i) && !Topology.IsLow(i);
                float k = full ? t : t * 0.45f;
                Fill(p, new Rect(c.x - k / 2, c.y - k / 2, k, k), Ink);
            }
        }

        private void DrawOpening(Painter2D p, Opening o, Color color)
        {
            Vector2 dir = o.vertical ? Vector2.up : Vector2.right, n = o.vertical ? Vector2.right : Vector2.up;
            Vector2 a = new Vector2(o.x, o.y) * C, b = a + dir * (o.length * C);
            float half = Mathf.Max(MadoriPlan.WallThickness / 2, 1.5f / zoom);
            bool plain = color == Ink;
            if (o.kind == OpeningKind.Open)
            {
                p.strokeColor = plain ? new Color(Ink.r, Ink.g, Ink.b, 0.35f) : color;
                p.lineWidth = 1.5f;
                p.BeginPath();
                float len = o.length * C;
                for (float s = 0; s < len - 0.01f; s += 0.16f)
                {
                    p.MoveTo(ToPx(a + dir * s)); p.LineTo(ToPx(a + dir * Mathf.Min(s + 0.09f, len)));
                }
                p.Stroke();
                return;
            }
            Vector2 c0 = ToPx(a - n * half), c1 = ToPx(b + n * half);
            var r = Rect.MinMaxRect(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y), Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            Fill(p, r, Color.white);
            Stroke(p, r, color, plain ? 1f : 2f);
            if (o.kind == OpeningKind.Door) return;
            if (o.IsDoor)
            {
                DrawDoor(p, o, plain ? new Color(0.62f, 0.4f, 0.2f) : color);
                if (o.HasLock) DrawLock(p, o);
                return;
            }
            Color g = plain ? GlassBlue : color;
            Vector2 mid = (a + b) / 2, off = n * half * 0.4f, lap = dir * 0.04f;
            Line(p, ToPx(a - off), ToPx(mid + lap - off), g, 2f);
            Line(p, ToPx((o.kind == OpeningKind.Window ? mid - lap : a + dir * 0.06f) + off),
                ToPx((o.kind == OpeningKind.Window ? b : mid + dir * 0.08f) + off), g, 2f);
        }

        /// <summary>開き戸は開く範囲の弧、引き戸は引き込む向きの矢印。</summary>
        private void DrawDoor(Painter2D p, Opening o, Color color)
        {
            var door = new DoorLayout(Topology, o);
            Vector2 d = o.Dir, n = o.vertical ? Vector2.right : Vector2.up;
            foreach (DoorLayout.Leaf l in door.leaves)
            {
                if (o.kind == OpeningKind.Hinged)
                {
                    Vector2 pivot = o.Center + d * l.hinge + n * (door.Side * MadoriPlan.WallThickness / 2);
                    Vector2 At(float t) => pivot + (d * (l.Toward * Mathf.Cos(t)) + n * (door.Side * Mathf.Sin(t))) * l.Width;
                    Line(p, ToPx(pivot), ToPx(At(Mathf.PI / 2)), color, 2.5f);
                    p.strokeColor = new Color(color.r, color.g, color.b, 0.7f);
                    p.lineWidth = 1f;
                    p.BeginPath();
                    p.MoveTo(ToPx(At(0)));
                    for (int i = 1; i <= 10; i++) p.LineTo(ToPx(At(Mathf.PI / 2 * i / 10)));
                    p.Stroke();
                    continue;
                }
                Vector2 a = o.Center + d * l.hinge, b = o.Center + d * l.tip, to = b + d * l.slide, back = d * (l.Toward * 0.09f);
                Line(p, ToPx(a), ToPx(b), color, 3f);
                Vector2 off = n * 0.16f;
                Line(p, ToPx(b + off), ToPx(to + off), color, 1f);
                Line(p, ToPx(to + off), ToPx(to + off + back + n * 0.05f), color, 1f);
                Line(p, ToPx(to + off), ToPx(to + off + back - n * 0.05f), color, 1f);
            }
        }

        /// <summary>鍵のボタンの場所に、錠前の絵を描く。</summary>
        private void DrawLock(Painter2D p, Opening o)
        {
            Vector2 n = (o.vertical ? Vector2.right : Vector2.up) * (o.lockSide == LockSide.Pos ? 1 : -1);
            bool found = DoorLock.FindSpot(Topology, o, out Vector2 at, out Vector2 normal);
            Vector2 c = ToPx(found ? at + normal * 0.12f : o.Center + n * 0.2f);
            Color color = found ? LockRed : Bad;
            var body = new Rect(c.x - 5, c.y - 2, 10, 8);
            p.strokeColor = color;
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(new Vector2(c.x - 3, c.y - 2));
            p.LineTo(new Vector2(c.x - 3, c.y - 6));
            p.LineTo(new Vector2(c.x + 3, c.y - 6));
            p.LineTo(new Vector2(c.x + 3, c.y - 2));
            p.Stroke();
            Fill(p, body, color);
        }

        private static readonly Color LockRed = new Color(0.8f, 0.25f, 0.2f);

        private void DrawBarrier(Painter2D p, Barrier b, bool selected)
        {
            Vector2 a = b.Start, d = b.Dir;
            float len = b.length * C, w = selected ? 5f : 4f, dash = b.boundary ? 0.5f : 0.2f;
            Color color = b.boundary ? BoundaryOrange : BarrierPink;
            Line(p, ToPx(a), ToPx(b.End), new Color(1f, 1f, 1f, 0.75f), w + 3f);
            for (float s = 0; s < len - 0.01f; s += dash) Line(p, ToPx(a + d * s), ToPx(a + d * Mathf.Min(s + dash * 0.6f, len)), color, w);
            if (!selected) return;
            foreach (Vector2 e in new[] { ToPx(a), ToPx(b.End) })
            {
                var h = new Rect(e.x - 5, e.y - 5, 10, 10);
                Fill(p, h, Color.white);
                Stroke(p, h, color, 2f);
            }
        }

        private void DrawFurniture(Painter2D p, Furniture f, Color line, float alpha)
        {
            Vector2 s = FurnitureCatalog.Footprint(f);
            Rect r = ToPx(new Rect(f.position - s / 2, s));
            if (r.width < 3f) { r.x -= 1.5f; r.width += 3f; }
            if (r.height < 3f) { r.y -= 1.5f; r.height += 3f; }
            FurnitureDef d = FurnitureCatalog.Def(f);
            bool mirror = d != null && d.mirror != Vector2.zero, video = d != null && d.role == AssetRole.Video;
            Fill(p, r, d == null ? new Color(Bad.r, Bad.g, Bad.b, 0.5f) : mirror ? new Color(0.55f, 0.8f, 0.95f, 1f) : video ? new Color(0.45f, 0.3f, 0.75f, 1f) : FurnitureCatalog.OnTop(f) ? new Color(0.93f, 0.8f, 0.62f, 1f) : new Color(1f, 1f, 1f, alpha));
            Stroke(p, r, line, line == Accent ? 2f : 1f);
            if (mirror || video) return;
            // 背面側の太線
            Vector2 back = Back(f.rotation), side = new Vector2(back.y, -back.x);
            float depth = Mathf.Abs(Vector2.Dot(s, back)), width = Mathf.Abs(Vector2.Dot(s, side));
            Vector2 c = f.position + back * (depth / 2 - Mathf.Min(0.06f, depth * 0.2f));
            Line(p, ToPx(c - side * width / 2), ToPx(c + side * width / 2), line, 1f);
        }

        private static Vector2 Back(int rotation)
        {
            switch (rotation & 3)
            {
                case 0: return Vector2.up;
                case 1: return Vector2.right;
                case 2: return Vector2.down;
                default: return Vector2.left;
            }
        }

        private void DrawSpawn(Painter2D p, Vector2 at, int rotation, Color color)
        {
            Vector2 c = ToPx(at);
            Vector2 f = Back(rotation);
            f.y = -f.y;
            var s = new Vector2(-f.y, f.x);
            float r = Mathf.Clamp(zoom * 0.17f, 6f, 16f);
            p.fillColor = color;
            p.BeginPath();
            p.Arc(c, r, 0f, 360f);
            p.Fill();
            p.fillColor = Color.white;
            p.BeginPath();
            p.MoveTo(c + f * r * 0.7f);
            p.LineTo(c - f * r * 0.4f + s * r * 0.5f);
            p.LineTo(c - f * r * 0.4f - s * r * 0.5f);
            p.ClosePath();
            p.Fill();
        }

        private void DrawRoomSelection(Painter2D p, Rect r)
        {
            Stroke(p, r, Accent, 2f);
            foreach (float x in new[] { r.xMin, r.center.x, r.xMax })
            foreach (float y in new[] { r.yMin, r.center.y, r.yMax })
            {
                if (x == r.center.x && y == r.center.y) continue;
                var h = new Rect(x - 4, y - 4, 8, 8);
                Fill(p, h, Color.white);
                Stroke(p, h, Accent, 1.5f);
            }
        }

        private void DrawGhost(Painter2D p)
        {
            if (!hovering || Tool == ToolKind.Select) return;
            switch (Tool)
            {
                case ToolKind.Room:
                {
                    RectInt r = GhostRoom();
                    Color c = GhostBlocker(r) >= 0 || (toolRoom == RoomType.Void && Level == 0) ? Bad : Accent;
                    Rect px = ToPx(MadoriPlan.WorldRect(r));
                    Fill(p, px, new Color(c.r, c.g, c.b, 0.25f));
                    var room = new Room { type = toolRoom, rect = r, dir = ghostRotation };
                    if (room.IsStairs) DrawStairs(p, room);
                    Stroke(p, px, c, 2f);
                    break;
                }
                case ToolKind.Opening:
                {
                    Opening o = GhostOpening();
                    if (o != null) DrawOpening(p, o, Accent);
                    break;
                }
                case ToolKind.Furniture: DrawFurniture(p, GhostFurniture(), Accent, 0.6f); break;
                case ToolKind.Barrier: DrawBarrier(p, GhostBarrier(), false); break;
                case ToolKind.Spawn: DrawSpawn(p, SnapSpawn(ToMeters(mouse)), ghostRotation, Accent); break;
            }
        }

        private static void Path(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
        }

        private static void Fill(Painter2D p, Rect r, Color c) { p.fillColor = c; Path(p, r); p.Fill(); }
        private static void Stroke(Painter2D p, Rect r, Color c, float w) { p.strokeColor = c; p.lineWidth = w; Path(p, r); p.Stroke(); }

        private static void Line(Painter2D p, Vector2 a, Vector2 b, Color c, float w)
        {
            p.strokeColor = c;
            p.lineWidth = w;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        private void UpdateLabels()
        {
            labelCount = 0;
            if (Plan != null)
            {
                foreach (Furniture f in Plan.furniture)
                {
                    if (!Here(f)) continue;
                    Vector2 s = FurnitureCatalog.Footprint(f) * zoom;
                    string text = FurnitureCatalog.Label(f);
                    if (Covered(f)) continue;
                    if (s.x < text.Length * 8f + 2f || s.y < 14f) continue;
                    PutLabel(text, ToPx(f.position), 9, new Color(0, 0, 0, 0.6f), false);
                }
                foreach (Room r in Plan.rooms)
                {
                    if (!r.On(Level)) continue;
                    Rect px = ToPx(MadoriPlan.WorldRect(r.rect));
                    if (px.width < 26f || px.height < 18f) continue;
                    string size = $"{r.rect.width * C:0.0}×{r.rect.height * C:0.0}m";
                    bool two = px.height > 46f && px.width > 104f;
                    bool room = px.width > r.name.Length * 11f;
                    PutLabel(two ? r.name + "\n" + size : r.name, LabelSpot(r, two ? 28f : 14f), room ? 12 : 9, Ink, true);
                }
            }
            for (int i = labelCount; i < labels.Count; i++) labels[i].style.display = DisplayStyle.None;
        }

        /// <summary>ラグのように、真ん中に別の家具がのっているか。</summary>
        private bool Covered(Furniture f) => Plan.furniture.Any(o => o != f && o.level == f.level && FurnitureCatalog.Layer(o) > FurnitureCatalog.Layer(f)
            && Mathf.Abs(o.position.x - f.position.x) < FurnitureCatalog.Footprint(o).x / 2
            && Mathf.Abs(o.position.y - f.position.y) < FurnitureCatalog.Footprint(o).y / 2);

        /// <summary>家具と重なりにくい高さに部屋名を置く。</summary>
        private Vector2 LabelSpot(Room r, float height)
        {
            Rect w = MadoriPlan.WorldRect(r.rect);
            float hh = height / 2 / zoom + 0.04f, hw = Mathf.Min(34f / zoom, w.width / 2);
            Vector2 best = w.center;
            float bestCost = float.MaxValue;
            for (int i = 0; i < 27; i++)
            {
                var c = new Vector2(Mathf.Lerp(w.xMin + hw, w.xMax - hw, (i % 3) * 0.5f), Mathf.Lerp(w.yMin + hh + 0.1f, w.yMax - hh - 0.1f, (i / 3) / 8f));
                float cost = Vector2.Distance(c, w.center) * 0.02f;
                foreach (Furniture f in Plan.furniture)
                {
                    if (!Here(f)) continue;
                    Vector2 s = FurnitureCatalog.Footprint(f) / 2 + new Vector2(hw, hh) - new Vector2(Mathf.Abs(c.x - f.position.x), Mathf.Abs(c.y - f.position.y));
                    if (s.x > 0 && s.y > 0) cost += s.x * s.y;
                }
                Vector2 sp = new Vector2(hw + 0.2f, hh + 0.2f) - new Vector2(Mathf.Abs(c.x - Plan.spawn.x), Mathf.Abs(c.y - Plan.spawn.y));
                if (SpawnHere && sp.x > 0 && sp.y > 0) cost += sp.x * sp.y;
                if (cost < bestCost) { bestCost = cost; best = c; }
            }
            return ToPx(best);
        }

        private void PutLabel(string text, Vector2 center, int size, Color color, bool bold)
        {
            if (labelCount == labels.Count)
            {
                var n = new Label { pickingMode = PickingMode.Ignore };
                n.style.position = Position.Absolute;
                n.style.unityTextAlign = TextAnchor.MiddleCenter;
                n.style.width = 160;
                n.style.height = 40;
                n.style.marginLeft = n.style.marginRight = n.style.marginTop = n.style.marginBottom = 0;
                n.style.paddingLeft = n.style.paddingRight = n.style.paddingTop = n.style.paddingBottom = 0;
                labels.Add(n);
                labelLayer.Add(n);
            }
            Label l = labels[labelCount++];
            l.text = text;
            l.style.display = DisplayStyle.Flex;
            l.style.left = center.x - 80;
            l.style.top = center.y - 20;
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
        }
    }
}
