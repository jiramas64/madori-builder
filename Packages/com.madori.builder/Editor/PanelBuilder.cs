using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace MadoriBuilder.EditorTools
{
    public enum PanelKind { None, WallClock, DigitalClock, TableClock, Notice, World, Members, Log, Calendar, Settings }

    /// <summary>同梱の時計と案内ボードを組み立てる。ほかのアセットがなくても使える。</summary>
    public static class PanelBuilder
    {
        public const string DefaultTitle = "お知らせ", DefaultText = "ようこそ！\nゆっくりしていってください。";
        private const float Unit = 0.001f;
        private static readonly Color Light = new Color(0.93f, 0.92f, 0.88f), Dim = new Color(0.62f, 0.63f, 0.62f), Accent = new Color(1f, 0.78f, 0.45f);

        /// <summary>rootは中心、正面が-Z。</summary>
        public static void Build(Transform root, Furniture f, FurnitureDef def)
        {
            Vector3 s = def.size;
            switch (def.panel)
            {
                case PanelKind.WallClock: Dial(root, f, s); return;
                case PanelKind.DigitalClock:
                case PanelKind.TableClock: Digital(root, f, s, def.panel == PanelKind.TableClock); return;
            }
            // 中身は、家ができてからWorldGeneratorが作る
            if (def.panel == PanelKind.Settings) return;
            RectTransform canvas = Board(root, s, "WoodDark");
            float w = s.x * 1000f - 80f, h = s.y * 1000f - 80f;
            Text title = Label(canvas, "見出し", new Rect(0, h / 2 - 40f, w, 80f), 54, TextAnchor.MiddleLeft, Accent);
            Bar(canvas, new Rect(0, h / 2 - 88f, w, 4f), Dim);
            float body = h - 110f, at = -55f;
            if (def.panel == PanelKind.Notice)
            {
                title.text = string.IsNullOrEmpty(f.title) ? DefaultTitle : f.title;
                Text t = Label(canvas, "本文", new Rect(0, at, w, body), 44, TextAnchor.UpperLeft, Light);
                t.text = string.IsNullOrEmpty(f.text) ? DefaultText : f.text;
                t.lineSpacing = 1.15f;
                // 長い文章は、入りきるまで小さくする
                (t.resizeTextForBestFit, t.resizeTextMinSize, t.resizeTextMaxSize) = (true, 14, 44);
                return;
            }
            var board = root.gameObject.AddUdonSharpComponent<MadoriInfoBoard>();
            board.title = title;
            board.japanTime = f.japanTime;
            board.cells = new Text[0];
            if (def.panel == PanelKind.World)
            {
                board.kind = 2;
                title.text = "ワールドの状況";
                board.left = Label(canvas, "項目", new Rect(0, at, w, body), 46, TextAnchor.UpperLeft, Dim);
                board.left.text = "いまの時刻\nいる人\n開いてから\n来てから";
                board.right = Label(canvas, "値", new Rect(0, at, w, body), 46, TextAnchor.UpperRight, Light);
                board.left.lineSpacing = board.right.lineSpacing = 1.35f;
            }
            else if (def.panel == PanelKind.Members)
            {
                board.kind = 0;
                title.text = "いまいる人";
                board.left = Label(canvas, "名前1", new Rect(-w / 4, at, w / 2 - 15f, body), 34, TextAnchor.UpperLeft, Light);
                board.right = Label(canvas, "名前2", new Rect(w / 4, at, w / 2 - 15f, body), 34, TextAnchor.UpperLeft, Light);
                board.rows = Rows(body, 34);
            }
            else if (def.panel == PanelKind.Log)
            {
                board.kind = 1;
                title.text = "入退室の記録";
                board.left = Label(canvas, "記録", new Rect(0, at, w, body), 34, TextAnchor.UpperLeft, Light);
                board.rows = Rows(body, 34);
            }
            else Calendar(canvas, board, w, body, at);
            if (board.left != null && board.kind < 2)
                foreach (Text t in new[] { board.left, board.right }.Where(t => t != null)) (t.horizontalOverflow, t.verticalOverflow) = (HorizontalWrapMode.Wrap, VerticalWrapMode.Truncate);
            UdonSharpEditorUtility.CopyProxyToUdon(board);
        }

        /// <summary>設定パネルの板と文字。行ごとの中心の高さ（メートル）を返す。</summary>
        public static float[] Settings(Transform root, Vector3 s, string[] labels)
        {
            RectTransform canvas = Board(root, s, "WoodDark");
            float w = s.x * 1000f - 80f, h = s.y * 1000f - 60f, step = Mathf.Min(88f, (h - 130f) / Mathf.Max(1, labels.Length));
            Label(canvas, "見出し", new Rect(0, h / 2 - 32f, w, 64f), 42, TextAnchor.MiddleLeft, Accent).text = "設定（自分だけに効きます）";
            Bar(canvas, new Rect(0, h / 2 - 70f, w, 4f), Dim);
            Label(canvas, "説明", new Rect(0, 18f - h / 2, w, 36f), 24, TextAnchor.MiddleLeft, Dim).text = labels.Length > 0 ? "選んだ設定は、次に来たときも残ります" : "この家に、切り替えられる物はありません";
            var at = new float[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                float y = h / 2 - 84f - step * (i + 0.5f);
                Label(canvas, "項目", new Rect(-70f, y, w - 140f, step), 36, TextAnchor.MiddleLeft, Light).text = labels[i];
                at[i] = y * Unit;
            }
            return at;
        }

        private static int Rows(float height, int font) => Mathf.FloorToInt(height / (font * 1.2f));

        private static void Calendar(RectTransform canvas, MadoriInfoBoard board, float w, float body, float at)
        {
            board.kind = 3;
            float cw = w / 7f, ch = body / 7f, top = at + body / 2 - ch / 2;
            Image today = Bar(canvas, new Rect(0, top - ch, ch * 0.95f, ch * 0.95f), new Color(0.75f, 0.36f, 0.25f));
            today.name = "今日";
            board.today = today.rectTransform;
            Color Day(int d) => d == 0 ? new Color(1f, 0.55f, 0.5f) : d == 6 ? new Color(0.55f, 0.75f, 1f) : Light;
            Rect Cell(int x, int y) => new Rect((x - 3) * cw, top - y * ch, cw, ch);
            for (int d = 0; d < 7; d++) Label(canvas, "曜日", Cell(d, 0), 34, TextAnchor.MiddleCenter, Color.Lerp(Day(d), Dim, 0.4f)).text = "日月火水木金土".Substring(d, 1);
            board.cells = Enumerable.Range(0, 42).Select(i => Label(canvas, "日付", Cell(i % 7, i / 7 + 1), 42, TextAnchor.MiddleCenter, Day(i % 7))).ToArray();
        }

        // ---- 時計 ----

        private static void Dial(Transform root, Furniture f, Vector3 s)
        {
            float r = s.x / 2;
            // 縦の円柱を手前に倒して使う
            Transform face = WorldGenerator.Child(root, "文字盤");
            face.localPosition = new Vector3(0, 0, s.z / 2);
            face.localRotation = Quaternion.Euler(-90f, 0, 0);
            var b = new MeshBuilder();
            b.Cylinder(MaterialLibrary.Get("WoodDark"), Vector3.zero, 0.026f, r, r * 0.98f, 48);
            b.Cylinder(MaterialLibrary.Get("White"), Vector3.up * 0.0262f, 0.002f, r * 0.9f, r * 0.9f, 48);
            Mesh(face.gameObject, "Dial", b);
            var ticks = new MeshBuilder();
            Material black = MaterialLibrary.Get("Black");
            for (int i = 0; i < 12; i++)
            {
                bool major = i % 3 == 0;
                float a = i * Mathf.PI / 6f, len = major ? 0.028f : 0.014f;
                // 斜めの目盛りは、小さな丸で表す
                var p = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0) * (r * 0.78f);
                if (major) ticks.Box(black, p, i % 6 == 0 ? new Vector3(0.007f, len, 0.002f) : new Vector3(len, 0.007f, 0.002f));
                else ticks.Ellipsoid(black, p, new Vector3(0.005f, 0.005f, 0.001f));
            }
            float front = s.z / 2 - 0.0295f;
            Transform marks = WorldGenerator.Child(root, "目盛り");
            marks.localPosition = new Vector3(0, 0, front);
            Mesh(marks.gameObject, "Ticks", ticks);

            Transform Hand(string name, string mat, float length, float width, float z)
            {
                Transform t = WorldGenerator.Child(root, name);
                t.localPosition = new Vector3(0, 0, front - z);
                var m = new MeshBuilder();
                m.Box(MaterialLibrary.Get(mat), new Vector3(0, length / 2 - 0.012f, 0), new Vector3(width, length + 0.024f, 0.0015f));
                Mesh(t.gameObject, name, m);
                return t;
            }
            var clock = root.gameObject.AddUdonSharpComponent<MadoriClock>();
            clock.hourHand = Hand("短針", "Black", r * 0.45f, 0.011f, 0.003f);
            clock.minuteHand = Hand("長針", "Black", r * 0.68f, 0.007f, 0.0055f);
            clock.secondHand = Hand("秒針", "FabricBlue", r * 0.74f, 0.003f, 0.008f);
            clock.japanTime = f.japanTime;
            UdonSharpEditorUtility.CopyProxyToUdon(clock);
        }

        private static void Digital(Transform root, Furniture f, Vector3 s, bool table)
        {
            RectTransform canvas = Board(root, s, table ? "WoodLight" : "Black");
            float w = s.x * 1000f, h = s.y * 1000f;
            var clock = root.gameObject.AddUdonSharpComponent<MadoriClock>();
            int big = Mathf.RoundToInt(h * 0.5f), small = Mathf.RoundToInt(h * 0.17f);
            clock.timeText = Label(canvas, "時刻", new Rect(-w * 0.06f, h * 0.1f, w, h * 0.6f), big, TextAnchor.MiddleCenter, Light);
            clock.secondText = Label(canvas, "秒", new Rect(w * 0.37f, h * 0.01f, w * 0.2f, h * 0.3f), small, TextAnchor.MiddleCenter, Dim);
            clock.dateText = Label(canvas, "日付", new Rect(0, -h * 0.28f, w, h * 0.25f), small, TextAnchor.MiddleCenter, Accent);
            clock.timeText.text = "00:00";
            clock.japanTime = f.japanTime;
            UdonSharpEditorUtility.CopyProxyToUdon(clock);
        }

        // ---- 部品 ----

        private static void Mesh(GameObject go, string name, MeshBuilder b)
        {
            go.AddComponent<MeshFilter>().sharedMesh = b.Build(name, false);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = b.Materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>額縁つきの黒い板と、その上の文字を置く面。文字は明かりを消しても読める。</summary>
        private static RectTransform Board(Transform root, Vector3 s, string frame)
        {
            var b = new MeshBuilder();
            float edge = Mathf.Min(0.025f, s.y * 0.06f);
            b.Box(MaterialLibrary.Get(frame), Vector3.zero, s, 0.004f);
            b.Box(MaterialLibrary.Get("Black"), new Vector3(0, 0, -s.z / 2 - 0.0005f), new Vector3(s.x - edge * 2, s.y - edge * 2, 0.001f));
            Mesh(WorldGenerator.Child(root, "板").gameObject, "Board", b);

            var go = new GameObject("文字", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var t = (RectTransform)go.transform;
            t.SetParent(root, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            t.sizeDelta = new Vector2(s.x, s.y) / Unit;
            t.localScale = Vector3.one * Unit;
            t.localPosition = new Vector3(0, 0, -s.z / 2 - 0.004f);
            t.localRotation = Quaternion.identity;
            return t;
        }

        private static T Add<T>(RectTransform parent, string name, Rect at) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform));
            var t = (RectTransform)go.transform;
            t.SetParent(parent, false);
            t.sizeDelta = at.size;
            t.anchoredPosition = at.position;
            var g = go.AddComponent<T>();
            g.raycastTarget = false;
            return g;
        }

        private static Image Bar(RectTransform parent, Rect at, Color color)
        {
            var i = Add<Image>(parent, "線", at);
            i.color = color;
            return i;
        }

        /// <summary>atのx・yは中心。</summary>
        private static Text Label(RectTransform parent, string name, Rect at, int size, TextAnchor anchor, Color color)
        {
            var t = Add<Text>(parent, name, at);
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            (t.fontSize, t.alignment, t.color, t.supportRichText) = (size, anchor, color, false);
            (t.horizontalOverflow, t.verticalOverflow) = (HorizontalWrapMode.Wrap, VerticalWrapMode.Overflow);
            return t;
        }
    }
}
