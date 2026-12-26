using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MadoriBuilder.EditorTools
{
    /// <summary>間取りビルダーのウィンドウ。左にパーツ、中央に間取り図、右に設定。</summary>
    public class MadoriWindow : EditorWindow
    {
        private static readonly string[] FloorNames = { "明るい木", "濃い木", "畳", "タイル", "カーペット", "コンクリート", "ウッドデッキ" };
        private static readonly string[] WallNames = { "白", "ベージュ", "グレー", "ネイビー", "グリーン", "木", "タイル", "吸音材" };
        private static readonly string[] AcousticNames = { "ふつう", "こもる", "防音" };
        private static readonly string[] DoorNames = { "明るい木", "濃い木", "白" };
        private static readonly string[] BarrierNames = { "人だけ", "人と物（レーザーも遮る）" };
        private static readonly string[] TimeNames = { "昼", "夕方", "夜" };
        private static readonly string[] LightNames = { "スイッチで切り替え", "焼き込みのみ（軽い）" };
        private static readonly string[] PlatformNames = { "PC", "PC＋Quest（軽量）" };

        [SerializeField] private MadoriPlan plan;

        private PlanCanvas canvas;
        private VisualElement inspector, issues, start, main, palette, levelBar;
        private ObjectField planField;
        private Button doctor;
        private Label hint;
        private readonly List<(VisualElement button, ToolKind kind, object value)> tools = new List<(VisualElement, ToolKind, object)>();

        [MenuItem("Tools/間取りビルダー")]
        public static void Open()
        {
            var w = GetWindow<MadoriWindow>("間取りビルダー");
            w.minSize = new Vector2(820, 480);
        }

        private void OnEnable() => Undo.undoRedoPerformed += OnUndo;
        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndo;
            SavePlan();
        }

        private void OnLostFocus() => SavePlan();

        private void SavePlan()
        {
            if (plan != null) AssetDatabase.SaveAssetIfDirty(plan);
        }

        private void OnUndo()
        {
            if (canvas == null || plan == null) return;
            canvas.Refresh();
            RebuildLevels();
            RebuildInspector();
            RebuildIssues();
        }

        public void SetPlan(MadoriPlan p)
        {
            plan = p;
            if (p != null && AutoPlacer.FitBeds(p)) EditorUtility.SetDirty(p);
            planField.SetValueWithoutNotify(p);
            canvas.SetPlan(p);
            start.style.display = p == null ? DisplayStyle.Flex : DisplayStyle.None;
            main.style.display = p == null ? DisplayStyle.None : DisplayStyle.Flex;
            RebuildInspector();
            RebuildIssues();
        }

        public void CreateGUI()
        {
            tools.Clear();
            rootVisualElement.Clear();
            rootVisualElement.Add(BuildToolbar());
            rootVisualElement.Add(start = BuildStart());

            main = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };
            rootVisualElement.Add(main);
            main.Add(palette = new VisualElement { style = { flexShrink = 0 } });

            var center = new VisualElement { style = { flexGrow = 1, flexShrink = 1, flexBasis = 0 } };
            center.Add(levelBar = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, flexShrink = 0, paddingLeft = 6, paddingTop = 4, paddingBottom = 4 } });
            canvas = new PlanCanvas();
            center.Add(canvas);
            hint = new Label { style = { paddingLeft = 8, paddingTop = 4, paddingBottom = 4, whiteSpace = WhiteSpace.Normal, flexShrink = 0 } };
            center.Add(hint);
            main.Add(center);

            var right = new VisualElement { style = { width = 270, flexShrink = 0, borderLeftWidth = 1, borderLeftColor = new Color(0, 0, 0, 0.3f) } };
            var scroll = new ScrollView { style = { flexGrow = 1 } };
            inspector = scroll.contentContainer;
            inspector.style.paddingLeft = inspector.style.paddingRight = 8;
            inspector.style.paddingBottom = 12;
            right.Add(scroll);
            right.Add(BuildActions());
            main.Add(right);

            InstalledAssets.Scan();
            RebuildPalette();
            canvas.SelectionChanged += RebuildInspector;
            canvas.Changed += RebuildIssues;
            canvas.ToolChanged += UpdateTools;
            canvas.LevelChanged += RebuildLevels;
            canvas.Message += m => ShowNotification(new GUIContent(m), 1.5);
            SetPlan(plan);
            UpdateTools();
        }

        // ---- 上 ----

        private VisualElement BuildToolbar()
        {
            var bar = new Toolbar();
            var create = new ToolbarMenu { text = "新しい間取り" };
            for (int i = 0; i < PlanTemplates.Names.Length; i++)
            {
                int n = i;
                create.menu.AppendAction(PlanTemplates.Names[i] + "から始める", _ => CreatePlan(n));
            }
            create.menu.AppendAction("空の間取り", _ => CreatePlan(-1));
            bar.Add(create);
            planField = new ObjectField { objectType = typeof(MadoriPlan), allowSceneObjects = false, style = { width = 230 } };
            planField.RegisterValueChangedCallback(e => SetPlan(e.newValue as MadoriPlan));
            bar.Add(planField);
            bar.Add(new ToolbarSpacer { style = { flexGrow = 1 } });
            bar.Add(new ToolbarButton(() => canvas.FrameAll()) { text = "全体表示" });
            return bar;
        }

        private VisualElement BuildStart()
        {
            var v = new VisualElement { style = { flexGrow = 1, alignItems = Align.Center, justifyContent = Justify.Center } };
            v.Add(new Label("どの間取りから始めますか？") { style = { fontSize = 18, marginBottom = 14 } });
            for (int i = 0; i < PlanTemplates.Names.Length; i++)
            {
                int n = i;
                v.Add(new Button(() => CreatePlan(n)) { text = PlanTemplates.Names[i], style = { width = 240, height = 32, marginBottom = 4 } });
            }
            v.Add(new Button(() => CreatePlan(-1)) { text = "空の間取り", style = { width = 240, height = 32 } });
            return v;
        }

        public void CreatePlan(int template)
        {
            const string folder = MaterialLibrary.Root + "/Plans";
            MaterialLibrary.EnsureFolder(folder);
            var p = CreateInstance<MadoriPlan>();
            if (template >= 0) PlanTemplates.Fill(p, template);
            string name = template >= 0 ? PlanTemplates.Names[template] : "間取り";
            AssetDatabase.CreateAsset(p, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.asset"));
            SetPlan(p);
        }

        // ---- 階 ----

        private void RebuildLevels()
        {
            levelBar.Clear();
            if (plan == null) return;
            int count = plan.LevelCount;
            for (int i = 0; i < count; i++)
            {
                int n = i;
                var b = new Button(() => canvas.SetLevel(n)) { text = $"{i + 1}階", style = { width = 52, height = 24, marginLeft = 0, marginRight = 2 } };
                if (i == canvas.Level)
                {
                    b.style.backgroundColor = new Color(0.17f, 0.42f, 0.75f);
                    b.style.color = Color.white;
                }
                levelBar.Add(b);
            }
            if (count < MadoriPlan.MaxLevels) levelBar.Add(new Button(AddLevel) { text = "＋ 階を追加", style = { height = 24 } });
            if (count > 1) levelBar.Add(new Button(RemoveLevel) { text = $"{canvas.Level + 1}階を削除", style = { height = 24 } });
        }

        private void AddLevel()
        {
            canvas.Edit("階を追加", () => plan.levels = plan.LevelCount + 1);
            canvas.SetLevel(plan.LevelCount - 1);
        }

        private void RemoveLevel()
        {
            int n = canvas.Level;
            canvas.Select(default);
            canvas.Edit("階を削除", () => plan.RemoveLevel(n));
            RebuildLevels();
            ShowNotification(new GUIContent($"{n + 1}階を削除しました。Ctrl+Zで戻せます"), 2);
        }

        // ---- 左 ----

        private void RebuildPalette()
        {
            tools.Clear();
            palette.Clear();
            palette.Add(BuildPalette());
            UpdateTools();
        }

        /// <summary>プロジェクトに入っている動画プレイヤー・ベッドキット・ベッド。</summary>
        private void BuildInstalled(VisualElement c)
        {
            Header(c, "動画プレイヤー");
            if (InstalledAssets.Players.Count == 0) Note(c, "見つかりません。VizVidやiwaSync3などを入れると、ここに出ます。");
            else c.Add(AutoButton("自動で置く", InstalledAssets.Players, AutoPlacer.PlaceVideo));
            foreach (FurnitureDef d in InstalledAssets.Players) ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));

            Header(c, "ベッドキット");
            if (InstalledAssets.BedKits.Count == 0) Note(c, "見つかりません。RBS SleepKit2を入れると、ここに出ます。");
            foreach (FurnitureDef d in InstalledAssets.BedKits) c.Add(AutoButton(d.label + "を付ける", new[] { d }, AutoPlacer.PlaceBedKit));

            Header(c, "コーヒー");
            if (InstalledAssets.Coffees.Count == 0) Note(c, "見つかりません。SamenoLabのコーヒーセットを入れると、ここに出ます。");
            List<FurnitureDef> sets = InstalledAssets.Coffees.Where(d => d.role == AssetRole.Coffee).ToList();
            if (sets.Count > 0) c.Add(AutoButton("台ごと自動で置く", sets, AutoPlacer.PlaceCoffee));
            foreach (FurnitureDef d in InstalledAssets.Coffees) ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            int byHand = sets.Count > 0 ? CoffeeKit.PlacedByHand() : 0;
            if (byHand > 0) Note(c, $"シーンに直接置いたセットが{byHand}つあります。ここから置くと、別に増えます。");

            Header(c, "ペン（QvPen）");
            if (InstalledAssets.Pens.Count == 0) Note(c, "見つかりません。QvPenを入れると、ここに出ます。");
            else c.Add(AutoButton("ペンを自動で置く", InstalledAssets.Pens, AutoPlacer.PlaceOnWall));
            foreach (FurnitureDef d in InstalledAssets.Pens) ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            HandNote(c, "ペン", InstalledAssets.Pens);

            WallSection(c, "時計", FurnitureCatalog.Clocks, "clock_wall", InstalledAssets.Clocks);
            WallSection(c, "案内ボード", FurnitureCatalog.Boards, "board_notice", InstalledAssets.Boards);
            c.Add(AutoButton("設定パネルを自動で置く", new[] { FurnitureCatalog.Get("board_settings") }, AutoPlacer.PlaceOnWall));

            Header(c, "イメージパッド");
            if (InstalledAssets.Pads.Count + InstalledAssets.Screens.Count == 0) Note(c, "見つかりません。bironistのimagePadを入れると、ここに出ます。");
            if (InstalledAssets.Pads.Count > 0) c.Add(AutoButton("パッドを自動で置く", InstalledAssets.Pads, AutoPlacer.PlacePad));
            if (InstalledAssets.Screens.Count > 0) c.Add(AutoButton("大画面を自動で置く", InstalledAssets.Screens, AutoPlacer.PlaceScreen));
            foreach (FurnitureDef d in InstalledAssets.Pads.Concat(InstalledAssets.Screens)) ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            HandNote(c, "パッド", InstalledAssets.Pads);
            HandNote(c, "大画面スタンド", InstalledAssets.Screens);

            if (InstalledAssets.Beds.Count > 0) Header(c, "見つかったベッド");
            foreach (FurnitureDef d in InstalledAssets.Beds) ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            c.Add(new Button(() =>
            {
                InstalledAssets.Scan();
                RebuildPalette();
                canvas.Refresh();
                RebuildIssues();
            }) { text = "アセットを探し直す", style = { marginLeft = 0, marginRight = 0, marginTop = 6 } });
        }

        /// <summary>同梱のものと、見つかったアセットを並べる。</summary>
        private void WallSection(VisualElement c, string title, string category, string first, IReadOnlyList<FurnitureDef> found)
        {
            Header(c, title);
            c.Add(AutoButton(title + "を自動で置く", new[] { FurnitureCatalog.Get(first) }, AutoPlacer.PlaceOnWall));
            foreach (FurnitureDef d in FurnitureCatalog.All.Where(d => d.category == category).Concat(found))
                ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            HandNote(c, title, found);
        }

        private static void HandNote(VisualElement c, string what, IReadOnlyList<FurnitureDef> defs)
        {
            int n = InstalledAssets.PlacedByHand(defs);
            if (n > 0) Note(c, $"シーンに直接置いた{what}が{n}つあります。ここから置くと、別に増えます。");
        }

        private static void Note(VisualElement parent, string text) =>
            parent.Add(new Label(text) { style = { whiteSpace = WhiteSpace.Normal, opacity = 0.7f, fontSize = 11, maxWidth = 145 } });

        private delegate int Placer(MadoriPlan plan, FurnitureDef def, out string message);

        private Button AutoButton(string text, IReadOnlyList<FurnitureDef> defs, Placer place)
        {
            void Run(FurnitureDef d)
            {
                int index = -1;
                string message = null;
                canvas.Edit(text, () => index = place(plan, d, out message));
                canvas.SetSelectTool();
                if (index >= 0)
                {
                    canvas.SetLevel(plan.furniture[index].level);
                    canvas.Select(new Pick(PickKind.Furniture, index));
                }
                ShowNotification(new GUIContent(message), 2.5);
            }
            // 優先順に並んでいるので、先頭を使う
            return new Button(() => Run(defs[0])) { text = text, tooltip = defs[0].label + "を使います", style = { height = 26, marginLeft = 0, marginRight = 0, unityFontStyleAndWeight = FontStyle.Bold } };
        }

        private VisualElement BuildPalette()
        {
            var scroll = new ScrollView { style = { width = 176, flexGrow = 1, borderRightWidth = 1, borderRightColor = new Color(0, 0, 0, 0.3f) } };
            VisualElement c = scroll.contentContainer;
            c.style.paddingLeft = c.style.paddingRight = 6;
            c.style.paddingBottom = 12;

            Header(c, "部屋");
            foreach (RoomPreset p in RoomPreset.All)
                ToolButton(c, p.label, ToolKind.Room, p.type, () => canvas.SetRoomTool(p.type), p.color);
            Header(c, "ドア・窓");
            foreach (OpeningPreset p in OpeningPreset.All)
            {
                ToolButton(c, p.label, ToolKind.Opening, (p.kind, false), () => canvas.SetOpeningTool(p.kind));
                if (p.kind == OpeningKind.Hinged || p.kind == OpeningKind.Sliding)
                    ToolButton(c, "鍵つき" + p.label, ToolKind.Opening, (p.kind, true), () => canvas.SetOpeningTool(p.kind, true));
            }
            Header(c, "見えない壁");
            ToolButton(c, "線を引いて置く", ToolKind.Barrier, false, () => canvas.SetBarrierTool());
            ToolButton(c, "敷地境界を引く", ToolKind.Barrier, true, () => canvas.SetBarrierTool(true));
            c.Add(new Button(EnclosePlan) { text = "敷地境界で囲む" });
            Header(c, "スポーン");
            ToolButton(c, "スポーン地点", ToolKind.Spawn, null, () => canvas.SetSpawnTool());
            BuildInstalled(c);
            foreach (string cat in FurnitureCatalog.Categories.Where(cat => cat != FurnitureCatalog.Clocks && cat != FurnitureCatalog.Boards))
            {
                Header(c, "家具：" + cat);
                foreach (FurnitureDef d in FurnitureCatalog.All.Where(d => d.category == cat))
                    ToolButton(c, d.label, ToolKind.Furniture, d.id, () => canvas.SetFurnitureTool(d.id));
            }
            Header(c, "家具：自分のPrefab");
            ToolButton(c, "Prefabを置く", ToolKind.Furniture, FurnitureCatalog.PrefabId, () => canvas.SetFurnitureTool(FurnitureCatalog.PrefabId));
            return scroll;
        }

        private static void Header(VisualElement parent, string text) =>
            parent.Add(new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 3 } });

        private void ToolButton(VisualElement parent, string label, ToolKind kind, object value, Action select, Color? swatch = null)
        {
            var b = new Button { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = 24, marginLeft = 0, marginRight = 0 } };
            b.clicked += () =>
            {
                // もう一度押したら選択に戻る
                if (canvas.IsTool(kind, value)) canvas.SetSelectTool(); else select();
                canvas.Focus();
            };
            if (swatch != null)
                b.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { width = 12, height = 12, marginRight = 6, backgroundColor = swatch.Value } });
            b.Add(new Label(label) { pickingMode = PickingMode.Ignore });
            parent.Add(b);
            tools.Add((b, kind, value));
        }

        private void UpdateTools()
        {
            foreach ((VisualElement b, ToolKind kind, object value) in tools)
            {
                bool on = canvas.IsTool(kind, value);
                b.style.backgroundColor = on ? new StyleColor(new Color(0.17f, 0.42f, 0.75f)) : new StyleColor(StyleKeyword.Null);
                b.style.color = on ? new StyleColor(Color.white) : new StyleColor(StyleKeyword.Null);
            }
            hint.text = canvas.Hint;
        }

        // ---- 右 ----

        private void RebuildInspector()
        {
            if (inspector == null) return;
            inspector.Clear();
            if (plan == null) return;
            Pick s = canvas.Selected;
            switch (s.kind)
            {
                case PickKind.Room: RoomInspector(s.index); break;
                case PickKind.Opening: OpeningInspector(s.index); break;
                case PickKind.Furniture: FurnitureInspector(s.index); break;
                case PickKind.Barrier: BarrierInspector(s.index); break;
                case PickKind.Spawn:
                    Header(inspector, "スポーン地点");
                    Row(("90°回転", canvas.RotateSelected));
                    break;
                default: PlanInspector(); break;
            }
        }

        private void RoomInspector(int i)
        {
            Room r = plan.rooms[i];
            Header(inspector, "部屋");
            var name = new TextField("名前") { value = r.name, isDelayed = true };
            name.RegisterValueChangedCallback(e => canvas.Edit("部屋の名前", () => r.name = string.IsNullOrWhiteSpace(e.newValue) ? "部屋" : e.newValue));
            AddField(name);
            // 階段と吹き抜けは階のつながりが変わるので、ほかの種類と入れ替えない
            bool special = r.IsStairs || r.IsVoid;
            RoomPreset[] types = RoomPreset.All.Where(p => p.type != RoomType.Stairs && p.type != RoomType.StairsStraight && p.type != RoomType.Void).ToArray();
            if (!special) Choice("種類", types.Select(p => p.label).ToArray(), Array.FindIndex(types, p => p.type == r.type), n =>
            {
                RoomPreset old = RoomPreset.Get(r.type), now = types[n];
                if (r.name == old.label) r.name = now.label;
                (r.type, r.floor, r.wall, r.acoustic) = (now.type, now.floor, now.wall, now.acoustic);
            }, true);
            SizeField("幅（m）", r.rect.width, w => canvas.TryResize(i, new RectInt(r.rect.x, r.rect.y, w, r.rect.height)));
            SizeField("奥行（m）", r.rect.height, h => canvas.TryResize(i, new RectInt(r.rect.x, r.rect.y, r.rect.width, h)));
            float area = r.rect.width * r.rect.height * MadoriPlan.Cell * MadoriPlan.Cell;
            inspector.Add(new Label($"{area:0.0}㎡（約{area / 1.62f:0.0}畳）") { style = { opacity = 0.7f, marginBottom = 6 } });

            if (r.type == RoomType.Stairs)
            {
                int max = Mathf.Max(r.Top - r.level, MadoriPlan.MaxLevels - 1 - r.level);
                var f = new PopupField<string>("上る階数", Enumerable.Range(1, max).Select(n => $"{n}階ぶん（{r.level + n + 1}階まで）").ToList(), r.Top - r.level - 1);
                f.RegisterValueChangedCallback(_ =>
                {
                    canvas.TryClimb(i, f.index + 1);
                    RebuildInspector();
                });
                AddField(f);
            }
            if (r.IsStairs) inspector.Add(new Label($"傾き 約{r.Slope(plan.Storey):0}度") { style = { opacity = 0.7f, marginBottom = 6 } });
            if (special) Check("廊下・リビング・キッチン・玄関との間の壁をなくす", r.open, v => r.open = v);
            if (special) inspector.Add(new HelpBox(r.IsVoid
                ? "床がなく、下の部屋とつながります。落ちる場所には手すり壁がつきます。照明は下の部屋のスイッチでつきます。"
                : "矢印の先が上の階の出口です。出入りできるのは、段の線がない踊り場だけです。", HelpBoxMessageType.None));
            if (!r.IsVoid)
            {
                Choice("床", FloorNames, (int)r.floor, n => r.floor = (FloorFinish)n);
                MaterialField("床マテリアル", r.floorOverride, m => r.floorOverride = m);
            }
            if (r.Outdoor) { Row(("90°回転", canvas.RotateSelected), ("削除", canvas.DeleteSelected)); return; }
            Choice("壁", WallNames, (int)r.wall, n => r.wall = (WallFinish)n);
            MaterialField("壁マテリアル", r.wallOverride, m => r.wallOverride = m);
            Check("照明をつける", r.light, v => r.light = v);
            if (!special)
            {
                Choice("音", AcousticNames, (int)r.acoustic, n => r.acoustic = (Acoustic)n, true);
                if (r.acoustic != Acoustic.Normal)
                    inspector.Add(new HelpBox(r.acoustic == Acoustic.Soundproof
                        ? "部屋の中と外で、声・アバターの音・動画の音が互いに聞こえなくなります。"
                        : "部屋の中と外で、声・アバターの音・動画の音が互いに小さく、こもって聞こえます。", HelpBoxMessageType.None));
            }
            Row(("90°回転", canvas.RotateSelected), ("削除", canvas.DeleteSelected));
        }

        private void OpeningInspector(int i)
        {
            Opening o = plan.openings[i];
            Header(inspector, "ドア・窓");
            Choice("種類", OpeningPreset.All.Select(p => p.label).ToArray(), Array.FindIndex(OpeningPreset.All, p => p.kind == o.kind),
                n =>
                {
                    bool door = o.IsDoor, hinged = o.kind == OpeningKind.Hinged;
                    o.kind = OpeningPreset.All[n].kind;
                    if (o.IsDoor && (!door || hinged != (o.kind == OpeningKind.Hinged))) DoorLayout.Orient(canvas.Topology, o);
                }, true);
            SizeField("幅（m）", o.length, n =>
            {
                canvas.Edit("幅", () => o.length = n);
                return true;
            }, 1);
            if (o.IsDoor)
            {
                Choice("扉の色", DoorNames, (int)o.style, n => o.style = (DoorStyle)n);
                Check("最初から開けておく", o.startOpen, v => o.startOpen = v);
                inspector.Add(new HelpBox("さわると開き閉めでき、全員に同期します。閉まっている間だけ、人を通しません。", HelpBoxMessageType.None));
                if (canvas.Topology.edges.TryGetValue(new Edge(o.x, o.y, o.vertical), out EdgeInfo e))
                {
                    string Side(int r, string where) => $"{(r < 0 ? "屋外" : plan.NameOf(r))}（{where}）";
                    Choice("鍵のボタン", new[] { "なし", Side(e.pos, o.vertical ? "右側" : "上側"), Side(e.neg, o.vertical ? "左側" : "下側") }, (int)o.lockSide, n => o.lockSide = (LockSide)n, true);
                    if (o.HasLock)
                        inspector.Add(new HelpBox("選んだ部屋の壁にボタンが付きます。鍵がかかっている間は、誰も開けられません。中に誰もいなくなると、4秒ほどで自動的に開きます。", HelpBoxMessageType.None));
                }
            }
            if (!canvas.Topology.validOpenings.Contains(i))
                inspector.Add(new HelpBox("壁からはみ出しているか、ほかのドア・窓と重なっています。動かすか、幅を縮めてください。", HelpBoxMessageType.Warning));
            if (o.IsDoor) Row(("向きを変える（R）", canvas.RotateSelected), ("削除", canvas.DeleteSelected));
            else Row(("削除", canvas.DeleteSelected));
        }

        private void BarrierInspector(int i)
        {
            Barrier b = plan.barriers[i];
            Header(inspector, b.boundary ? "敷地境界" : "見えない壁");
            SizeField("長さ（m）", b.length, n =>
            {
                canvas.Edit("見えない壁の長さ", () => b.length = n);
                return true;
            }, 1);
            Check("敷地境界にする（高さ無限）", b.boundary, v =>
            {
                b.boundary = v;
                // 境界をやめたら、いま見ている階の壁にする
                if (!v) b.level = canvas.Level;
            }, true);
            var full = new Toggle { text = "天井まで", value = b.height <= 0f };
            full.RegisterValueChangedCallback(e =>
            {
                canvas.Edit("見えない壁の高さ", () => b.height = e.newValue ? 0f : 1.5f);
                RebuildInspector();
            });
            if (!b.boundary) inspector.Add(full);
            if (!b.boundary && b.height > 0f) Slide("高さ（m）", b.height, 0.5f, 6f, v => b.height = Mathf.Round(v * 10f) / 10f);
            Choice("止めるもの", BarrierNames, b.stopsItems ? 1 : 0, n => b.stopsItems = n == 1, true);
            inspector.Add(new HelpBox(b.stopsItems
                ? "人と、投げた物を止めます。壁の向こうのボタンにも、レーザーが届かなくなります。"
                : "人は通れませんが、手に持った物とレーザーは通ります。", HelpBoxMessageType.None));
            if (b.boundary) inspector.Add(new HelpBox("どの階でも効き、高く飛んでも越えられません。図では、すべての階にオレンジで出ます。", HelpBoxMessageType.None));
            Row(("90°回転", canvas.RotateSelected), ("削除", canvas.DeleteSelected));
        }

        private void EnclosePlan()
        {
            string message = plan.rooms.Count == 0 ? "先に部屋を置いてください"
                : plan.barriers.Any(b => b.boundary) ? "敷地境界はもうあります。囲み直すときは、いまの線を消してください" : null;
            if (message == null)
            {
                canvas.Edit("敷地境界で囲む", () => plan.Enclose(6));
                canvas.FrameAll();
                message = "建物から3m外側を囲みました。Ctrl+Zで戻せます";
            }
            ShowNotification(new GUIContent(message), 2.5);
        }

        private void FurnitureInspector(int i)
        {
            Furniture f = plan.furniture[i];
            Header(inspector, FurnitureCatalog.Label(f));
            if (f.id == FurnitureCatalog.PrefabId)
            {
                var field = new ObjectField("Prefab") { objectType = typeof(GameObject), allowSceneObjects = false, value = f.prefab };
                field.RegisterValueChangedCallback(e =>
                {
                    canvas.Edit("Prefab", () =>
                    {
                        f.prefab = e.newValue as GameObject;
                        FurnitureCatalog.Snap(plan, f, f.position, false);
                    });
                    RebuildInspector();
                });
                AddField(field);
                inspector.Add(new HelpBox("背面が+Z向きのPrefabだと、図のとおりの向きになります。違うときは回転してください。", HelpBoxMessageType.None));
                Check("机やカウンターの上に置く", f.onTop, v =>
                {
                    f.onTop = v;
                    FurnitureCatalog.Snap(plan, f, f.position, false);
                });
            }
            FurnitureDef def = FurnitureCatalog.Def(f);
            if (def == null && f.id != FurnitureCatalog.PrefabId)
                inspector.Add(new HelpBox("このアセットは、いまのプロジェクトにありません。生成では飛ばします。同じアセットを入れ直すと元に戻ります。", HelpBoxMessageType.Warning));
            List<FurnitureDef> models = FurnitureCatalog.Models(def);
            if (models.Count > 0)
                Choice(def.role == AssetRole.Pen ? "ペンのモデル" : "種類", models.Select(m => m.label).ToArray(), models.FindIndex(m => m.id == f.id), n =>
                {
                    f.id = models[n].id;
                    FurnitureCatalog.Snap(plan, f, f.position, false);
                }, true);
            if (def?.role == AssetRole.Pen)
                inspector.Add(new HelpBox("QvPenのPrefab Variantを作ると、そのモデルもここに出ます。", HelpBoxMessageType.None));
            if (def?.panel == PanelKind.Notice)
            {
                TextBox("見出し", string.IsNullOrEmpty(f.title) ? PanelBuilder.DefaultTitle : f.title, false, v => f.title = v);
                TextBox("本文", string.IsNullOrEmpty(f.text) ? PanelBuilder.DefaultText : f.text, true, v => f.text = v);
            }
            else if (def != null && def.panel != PanelKind.None && def.panel != PanelKind.Members && def.panel != PanelKind.Settings)
                Check("いつも日本時間で表示する", f.japanTime, v => f.japanTime = v);
            if (def?.panel == PanelKind.Settings)
                inspector.Add(new HelpBox("見る人が、離れた部屋の照明・照明の影・ミラー・コーヒーセットを、自分のところだけ切り替えられます。選んだ設定は、次に来たときも残ります。家にない物の行は出ません。", HelpBoxMessageType.None));
            if (def?.panel == PanelKind.Log)
                inspector.Add(new HelpBox("見ている人が入ってからの記録です。人によって内容が違います。", HelpBoxMessageType.None));
            if (def != null && def.elevation > 0f)
                Slide("中心の高さ（m）", FurnitureCatalog.WallCenter(plan, f), 0.3f, plan.ceilingHeight - 0.1f, v => f.wallHeight = Mathf.Round(v * 20f) / 20f);
            if (def?.role == AssetRole.Coffee)
            {
                List<(string id, string label)> colors = CoffeeKit.Variants(def);
                string original = CoffeeKit.DefaultVariant(def);
                if (colors.Count > 0)
                {
                    string now = string.IsNullOrEmpty(f.variant) ? original : f.variant;
                    Choice("色と型", colors.Select(v => v.label).ToArray(), colors.FindIndex(v => v.id == now), n => f.variant = colors[n].id == original ? null : colors[n].id);
                }
                inspector.Add(new HelpBox("線のある側が奥です。使う人は反対側に立ちます。", HelpBoxMessageType.None));
                Check("はじめは隠しておく（軽い）", f.startHidden, v => f.startHidden = v);
                inspector.Add(new HelpBox("セットの横に、自分のところだけ出し入れするボタンが付きます。隠しているあいだは動きも止まるので軽くなります。", HelpBoxMessageType.None));
            }
            if (def != null && def.mirror != Vector2.zero)
            {
                Check("部屋を出たら自動で消す", !f.keepOn, v => f.keepOn = !v);
                inspector.Add(new HelpBox("鏡に付くボタンで、高画質（HQ）・軽量（LQ）・人だけを選べます。もう一度押すと消えます。映り方は自分だけに効き、はじめは消えています。", HelpBoxMessageType.None));
            }
            if (def?.role == AssetRole.Pad || def?.role == AssetRole.Screen) ImagePadInspector(f, def);
            if (FurnitureCatalog.Scalable(f))
                Slide(def?.role == AssetRole.Screen ? "画面の大きさ（倍）" : "大きさ（倍）", f.scale > 0f ? f.scale : 1f, 0.3f, 2.5f, v =>
                {
                    f.scale = v;
                    FurnitureCatalog.Snap(plan, f, f.position, false);
                });
            if (AutoPlacer.IsBed(f) && (InstalledAssets.BedKits.Count > 0 || !string.IsNullOrEmpty(f.kit)))
            {
                var kits = InstalledAssets.BedKits.ToList();
                Choice("ベッドキット", new[] { "なし" }.Concat(kits.Select(k => k.label)).ToArray(), kits.FindIndex(k => k.id == f.kit) + 1,
                    n => f.kit = n == 0 ? null : kits[n - 1].id, true);
                if (!string.IsNullOrEmpty(f.kit))
                {
                    inspector.Add(new HelpBox("枕元の高さとヘッドボードに合わせて、自動で置きます。合わないときだけ下で動かしてください。", HelpBoxMessageType.None));
                    Slide("パネルを上下に（m）", f.kitHeight - Furniture.KitHeight, -0.4f, 0.7f, v => f.kitHeight = Furniture.KitHeight + v);
                    Slide("パネルを手前に（m）", f.kitForward - Furniture.KitForward, -0.3f, 0.5f, v => f.kitForward = Furniture.KitForward + v);
                }
            }
            Row(("90°回転", canvas.RotateSelected), ("削除", canvas.DeleteSelected));
        }

        private void ImagePadInspector(Furniture f, FurnitureDef def)
        {
            List<(string id, string label)> colors = ImagePadKit.Variants(def);
            if (colors.Count > 1)
                Choice("色", colors.Select(v => v.label).ToArray(), colors.FindIndex(v => v.id == f.variant), n => f.variant = n == 0 ? null : colors[n].id);
            if (def.role == AssetRole.Screen)
            {
                Slide("画面の中心の高さ（m）", ImagePadKit.ScreenCenter(plan, f), 0.5f, plan.ceilingHeight - 0.1f, v => f.wallHeight = Mathf.Round(v * 20f) / 20f);
                Check("パッドがないときは画面を隠す", f.hideScreen, v => f.hideScreen = v);
                inspector.Add(new HelpBox("パッドをスタンドに差すと、同じ画像が大画面に映ります。線のある側が奥です。", HelpBoxMessageType.None));
                return;
            }
            Header(inspector, "ボタンで開ける画像（なくてもよい）");
            for (int i = 0; i < ImagePadKit.Presets; i++)
            {
                int n = i;
                TextBox($"名前{n + 1}", ImagePadKit.Get(f.presetTitles, n), false, v => f.presetTitles = ImagePadKit.With(f.presetTitles, n, v));
                var wrong = new HelpBox("http:// か https:// で始まる、画像のURLを入れてください。このままでは使われません。", HelpBoxMessageType.Warning);
                void ShowWrong()
                {
                    string url = ImagePadKit.Get(f.presetUrls, n);
                    wrong.style.display = url != "" && !ImagePadKit.IsUrl(url) ? DisplayStyle.Flex : DisplayStyle.None;
                }
                TextBox($"URL{n + 1}", ImagePadKit.Get(f.presetUrls, n), false, v =>
                {
                    f.presetUrls = ImagePadKit.With(f.presetUrls, n, v);
                    ShowWrong();
                });
                ShowWrong();
                inspector.Add(wrong);
            }
            inspector.Add(new HelpBox("ワールドの中で、パッドにURLを入れて開くこともできます。画像は縦横2048ピクセルまでです。VRChatが許可していないサイトの画像は、見る人が「信頼されていないURLを許可」をオンにしないと出ません。", HelpBoxMessageType.None));
        }

        private void PlanInspector()
        {
            Header(inspector, "家全体の設定");
            Check("デカおねモード（身長3mまで快適に）", plan.tall, v => TallMode.Set(plan, v), true);
            if (plan.tall)
            {
                inspector.Add(new HelpBox("天井・ドア・窓・手すり・スイッチ・鏡を、背の高い体に合わせます。いすは、座る人の背に合わせて高さが変わります。", HelpBoxMessageType.None));
                if (!plan.enlarged)
                    Row(("部屋と家具も1.5倍に広げる", () =>
                    {
                        canvas.Edit("部屋と家具を広げる", () => TallMode.Enlarge(plan));
                        canvas.FrameAll();
                        RebuildInspector();
                        ShowNotification(new GUIContent("部屋と家具を広げました。Ctrl+Zで戻せます"), 2.5);
                    }));
            }
            Choice("時間帯", TimeNames, (int)plan.time, n => plan.time = (TimeOfDay)n);
            Choice("対象", PlatformNames, (int)plan.platform, n => plan.platform = (TargetPlatform)n, true);
            if (plan.platform == TargetPlatform.PC)
                Choice("照明", LightNames, (int)plan.lightMode, n => plan.lightMode = (LightMode)n, true);
            else
                inspector.Add(new HelpBox("Quest対応では、負荷を抑えるため照明を焼き込みます。照明スイッチはつきません。", HelpBoxMessageType.None));
            if (plan.EffectiveLightMode == LightMode.Switchable)
            {
                Slide("消灯時の明るさ", plan.nightLight, 0f, 1f, v => plan.nightLight = v);
                Check("見えない部屋の照明を止める（軽い）", plan.saveLights, v => plan.saveLights = v);
            }
            Slide(plan.LevelCount > 1 ? "各階の天井高（m）" : "天井の高さ（m）", plan.ceilingHeight, plan.tall ? MadoriPlan.MinTallCeiling : MadoriPlan.MinCeiling, plan.tall ? MadoriPlan.MaxTallCeiling : MadoriPlan.MaxCeiling, v => plan.ceilingHeight = Mathf.Round(v * 20f) / 20f);
            Check("まわりに地面を置く", plan.ground, v => plan.ground = v);
            if (plan.openings.Any(o => o.kind == OpeningKind.Door))
                Row(("ドアなしの出入口を、全部ドアにする", () =>
                {
                    int n = canvas.CloseAllDoorways();
                    RebuildInspector();
                    ShowNotification(new GUIContent($"{n}か所を開き戸にしました。Ctrl+Zで戻せます"), 2.5);
                }));
        }

        private void AddField<T>(BaseField<T> f)
        {
            f.labelElement.style.minWidth = 96;
            f.labelElement.style.width = 96;
            f.style.marginLeft = 0;
            inspector.Add(f);
        }

        private void TextBox(string label, string value, bool lines, Action<string> set)
        {
            var f = new TextField(label) { value = value, multiline = lines, isDelayed = true };
            if (lines)
            {
                f.style.flexDirection = FlexDirection.Column;
                f.style.whiteSpace = WhiteSpace.Normal;
                f.style.minHeight = 110;
            }
            f.RegisterValueChangedCallback(e => canvas.Edit(label, () => set(e.newValue)));
            AddField(f);
        }

        private void Choice(string label, string[] names, int current, Action<int> set, bool rebuild = false)
        {
            var f = new PopupField<string>(label, names.ToList(), Mathf.Max(0, current));
            f.RegisterValueChangedCallback(_ =>
            {
                canvas.Edit(label, () => set(f.index));
                if (rebuild) RebuildInspector();
            });
            AddField(f);
        }

        private void SizeField(string label, int cells, Func<int, bool> set, int min = 2)
        {
            var f = new FloatField(label) { value = cells * MadoriPlan.Cell, isDelayed = true };
            f.RegisterValueChangedCallback(e =>
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(e.newValue / MadoriPlan.Cell), min, 60);
                if (n != cells) set(n);
                RebuildInspector();
            });
            AddField(f);
        }

        private void MaterialField(string label, Material value, Action<Material> set)
        {
            var f = new ObjectField(label) { objectType = typeof(Material), allowSceneObjects = false, value = value, tooltip = "空なら上の仕上げを使います" };
            f.RegisterValueChangedCallback(e => canvas.Edit(label, () => set(e.newValue as Material)));
            AddField(f);
        }

        private void Check(string label, bool value, Action<bool> set, bool rebuild = false)
        {
            var f = new Toggle { text = label, value = value };
            f.RegisterValueChangedCallback(e =>
            {
                canvas.Edit(label, () => set(e.newValue));
                if (rebuild) RebuildInspector();
            });
            inspector.Add(f);
        }

        private void Slide(string label, float value, float min, float max, Action<float> set)
        {
            var f = new Slider(label, min, max) { value = value, showInputField = true };
            f.RegisterValueChangedCallback(e => canvas.Edit(label, () => set(e.newValue)));
            AddField(f);
        }

        private void Row(params (string text, Action action)[] buttons)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 8 } };
            foreach ((string text, Action action) in buttons)
                row.Add(new Button(action) { text = text, style = { flexGrow = 1, height = 24 } });
            inspector.Add(row);
        }

        private void RebuildIssues()
        {
            if (issues == null) return;
            issues.Clear();
            if (plan == null || canvas.Topology == null) return;
            foreach (string s in canvas.Topology.Validate()) issues.Add(new HelpBox(s, HelpBoxMessageType.Warning));
        }

        // ---- 生成 ----

        private VisualElement BuildActions()
        {
            var v = new VisualElement { style = { flexShrink = 0, paddingLeft = 8, paddingRight = 8, paddingTop = 8, paddingBottom = 8, borderTopWidth = 1, borderTopColor = new Color(0, 0, 0, 0.3f) } };
            var scroll = new ScrollView { style = { maxHeight = 170 } };
            issues = scroll.contentContainer;
            v.Add(scroll);
            v.Add(new Button(Generate) { text = "このシーンに家を生成", style = { height = 32, unityFontStyleAndWeight = FontStyle.Bold } });
            v.Add(new Button(() => BakeScene(this)) { text = "ライトをベイク", style = { height = 26 } });
            v.Add(doctor = new Button(DoctorWindow.Open) { text = "重さを診断", style = { height = 26 } });
            v.Add(new Button(() => EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel")) { text = "VRChat SDKを開く（アップロード）", style = { height = 26 } });
            return v;
        }

        private void Generate()
        {
            if (plan.rooms.Count == 0)
            {
                ShowNotification(new GUIContent("先に部屋を置いてください"), 1.5);
                return;
            }
            if (FindObjectOfType<MadoriRoot>(true) != null && !EditorUtility.DisplayDialog("家を作り直します",
                    "前回の自動生成分を消して作り直します。「MadoriHome（自動生成）」の中に自分で追加・変更したものは消えます。その外に置いたものは残ります。",
                    "作り直す", "やめる", DialogOptOutDecisionType.ForThisSession, "MadoriBuilder.Regenerate"))
                return;

            Light[] suns = WorldGenerator.OtherSuns();
            if (suns.Length > 0 && EditorUtility.DisplayDialog("太陽が二重になります",
                    $"シーンに別のDirectional Light（{string.Join("、", suns.Select(l => l.name))}）があります。無効にしますか？", "無効にする", "そのまま"))
                foreach (Light l in suns)
                {
                    Undo.RecordObject(l, "ライトを無効化");
                    l.enabled = false;
                }

            try
            {
                GameObject home = WorldGenerator.Generate(plan);
                Transform house = home.transform.Find("建物");
                Bounds b = new Bounds(house.position, Vector3.zero);
                foreach (Renderer r in house.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Frame(b, false);
                ShowNotification(new GUIContent("家を生成しました"), 1.5);
                int heavy = WorldDoctor.Check(home.scene, null, null).Count(f => f.level != WorldDoctor.Level.Good && !f.todo);
                doctor.text = heavy > 0 ? $"重さを診断（気になる所 {heavy}）" : "重さを診断";
                DoctorWindow.RefreshOpen();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("生成できませんでした", e.Message, "OK");
            }
        }

        /// <summary>開いているウィンドウを、いまの間取りに合わせる。</summary>
        public static void RefreshOpen()
        {
            foreach (MadoriWindow w in Resources.FindObjectsOfTypeAll<MadoriWindow>()) w.OnUndo();
        }

        /// <summary>見えない部屋の計算をしてから、ライトを焼く。</summary>
        public static void BakeScene(EditorWindow from)
        {
            void Say(string text, double time) => from.ShowNotification(new GUIContent(text), time);
            if (FindObjectOfType<MadoriRoot>(true) == null)
            {
                Say("先に家を生成してください", 1.5);
                return;
            }
            // ライトマップはシーンの横に保存されるので、先にシーンの保存が必要
            Scene scene = SceneManager.GetActiveScene();
            if (!EditorSceneManager.SaveScene(scene)) return;
            if (!Occlusion.Compute(scene)) Debug.LogWarning("[Madori] 見えない部屋を描かないための計算ができませんでした。家はそのまま使えます。");
            if (Lightmapping.BakeAsync()) Say("ベイク中です。進み具合は右下に出ます", 2.5);
            else Say("ベイクを始められませんでした", 2.5);
        }
    }
}
