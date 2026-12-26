using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    public class FurnitureDef
    {
        public string id, label, category;
        public bool againstWall;
        public bool solid = true;
        /// <summary>座って画面を見る家具。動画プレイヤーの置き場所を決めるのに使う。</summary>
        public bool sofa;
        public bool bed;
        /// <summary>ベッドの形。ベッドでなければnull。</summary>
        public BedProfile profile;
        /// <summary>上面が平らで、そのまま物を置ける。</summary>
        public bool table;
        /// <summary>上面がいちばん高い所ではない家具の、物を置ける高さ。</summary>
        public float surface;
        public Vector2 mirror;
        public Action<FurnitureShape> build;

        // ---- Prefabやモデルを置く家具 ----
        public AssetRole role;
        public GameObject prefab;
        /// <summary>同梱モデルのパス。使うときに読み込む。</summary>
        public string model;
        /// <summary>背面を+Zに向けるための回転。</summary>
        public float yaw;
        /// <summary>前後に倒す角度。</summary>
        public float pitch;
        public float scale = 1f;
        /// <summary>壁かけの中心の高さ。0なら床に置く。</summary>
        public float elevation;
        /// <summary>同梱の時計と案内ボード。</summary>
        public PanelKind panel;
        /// <summary>机やカウンターの上に置く物。</summary>
        public bool onTop;
        /// <summary>自動で置く場所。手に取る物は、前をあけた壁にかける。</summary>
        public bool needsReach;
        public bool keepRootRotation = true;
        /// <summary>座面の中央。モデルの中心が原点。</summary>
        public Vector3[] seats = new Vector3[0];

        private Vector3 fixedSize;
        private Bounds? bounds;

        public GameObject Source
        {
            get
            {
                if (prefab == null && model != null) prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(model);
                return prefab;
            }
        }

        public bool IsAsset => model != null || !ReferenceEquals(prefab, null);

        public Quaternion ModelRotation => Quaternion.Euler(pitch, yaw, 0) * (keepRootRotation ? Source.transform.localRotation : Quaternion.identity);

        /// <summary>原点から見た見た目の範囲（倍率をかけたあと）。</summary>
        public Bounds ModelBounds
        {
            get
            {
                if (bounds == null)
                {
                    if (Source == null) return new Bounds(Vector3.up * 0.25f, Vector3.one * 0.5f);
                    SetBounds(InstalledAssets.Measure(Source, ModelRotation));
                }
                return new Bounds(bounds.Value.center * scale, bounds.Value.size * scale);
            }
        }

        public void SetBounds(Bounds b) => bounds = b;

        /// <summary>幅(X)・奥行(Z)・高さ。背面が+Z。</summary>
        public Vector3 size
        {
            get => IsAsset ? Vector3.Max(ModelBounds.size, new Vector3(0.05f, 0.01f, 0.05f)) : fixedSize;
            set => fixedSize = value;
        }
    }

    /// <summary>家具の形。原点は床の中央、背面が+Z、正面が-Z。</summary>
    public class FurnitureShape
    {
        public readonly MeshBuilder mesh = new MeshBuilder();
        /// <summary>座面の中央。</summary>
        public readonly List<Vector3> seats = new List<Vector3>();

        public void Box(string mat, float x, float y, float z, float w, float h, float d, float bevel = 0.008f) =>
            mesh.Box(MaterialLibrary.Get(mat), new Vector3(x, y + h / 2, z), new Vector3(w, h, d), bevel);

        public void Cyl(string mat, float x, float y, float z, float h, float r0, float r1) =>
            mesh.Cylinder(MaterialLibrary.Get(mat), new Vector3(x, y, z), h, r0, r1);

        public void Ball(string mat, float x, float y, float z, float rx, float ry, float rz) =>
            mesh.Ellipsoid(MaterialLibrary.Get(mat), new Vector3(x, y, z), new Vector3(rx, ry, rz));

        public void Legs(string mat, float w, float d, float h, float t)
        {
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Box(mat, sx * (w / 2 - t / 2), 0, sz * (d / 2 - t / 2), t, h, t, 0.004f);
        }

        public void Seat(float x, float y, float z) => seats.Add(new Vector3(x, y, z));
    }

    public static class FurnitureCatalog
    {
        public const string PrefabId = "prefab";

        public static readonly FurnitureDef[] All =
        {
            // リビング
            F("sofa", "ソファ", "リビング", 1.9f, 0.85f, 0.78f, true, s =>
            {
                s.Legs("WoodDark", 1.8f, 0.75f, 0.1f, 0.05f);
                s.Box("FabricGray", 0, 0.1f, 0, 1.9f, 0.18f, 0.85f, 0.03f);
                s.Box("FabricGray", 0, 0.28f, 0.33f, 1.9f, 0.5f, 0.19f, 0.05f);
                foreach (int k in new[] { -1, 1 })
                {
                    s.Box("FabricGray", k * 0.87f, 0.28f, -0.05f, 0.16f, 0.27f, 0.75f, 0.04f);
                    s.Box("FabricGray", k * 0.395f, 0.28f, -0.09f, 0.78f, 0.14f, 0.64f, 0.04f);
                    s.Seat(k * 0.395f, 0.42f, -0.1f);
                }
                s.Box("FabricBlue", 0.6f, 0.44f, 0.15f, 0.36f, 0.32f, 0.13f, 0.06f);
            }),
            F("lowtable", "ローテーブル", "リビング", 1.1f, 0.6f, 0.38f, false, s =>
            {
                s.Legs("WoodLight", 1.04f, 0.54f, 0.34f, 0.05f);
                s.Box("WoodLight", 0, 0.34f, 0, 1.1f, 0.04f, 0.6f, 0.012f);
            }),
            F("tv", "テレビ台", "リビング", 1.7f, 0.42f, 1.25f, true, s =>
            {
                s.Box("WoodDark", 0, 0.06f, 0, 1.7f, 0.36f, 0.42f);
                s.Box("Black", 0, 0f, 0.02f, 1.6f, 0.06f, 0.34f, 0);
                foreach (int k in new[] { -1, 0, 1 }) s.Box("WoodLight", k * 0.56f, 0.09f, -0.212f, 0.54f, 0.3f, 0.012f, 0.003f);
                s.Box("Black", 0, 0.42f, 0.04f, 0.5f, 0.02f, 0.22f, 0.004f);
                s.Box("Black", 0, 0.44f, 0.06f, 0.08f, 0.08f, 0.04f, 0);
                s.Box("Black", 0, 0.5f, 0.05f, 1.3f, 0.75f, 0.04f, 0.006f);
            }),
            F("tvboard", "テレビボード", "リビング", 1.7f, 0.42f, 0.42f, true, s =>
            {
                s.Box("WoodDark", 0, 0.06f, 0, 1.7f, 0.36f, 0.42f);
                s.Box("Black", 0, 0f, 0.02f, 1.6f, 0.06f, 0.34f, 0);
                foreach (int k in new[] { -1, 0, 1 }) s.Box("WoodLight", k * 0.56f, 0.09f, -0.212f, 0.54f, 0.3f, 0.012f, 0.003f);
            }),
            F("rug", "ラグ", "リビング", 2.2f, 1.6f, 0.012f, false, s =>
            {
                s.Box("FabricRug", 0, 0.001f, 0, 2.2f, 0.011f, 1.6f, 0.004f);
            }, solid: false),
            F("shelf", "本棚", "リビング", 0.9f, 0.32f, 1.8f, true, s =>
            {
                foreach (int k in new[] { -1, 1 }) s.Box("WoodLight", k * 0.4375f, 0, 0, 0.025f, 1.8f, 0.32f, 0.003f);
                s.Box("WoodLight", 0, 0, 0.152f, 0.85f, 1.8f, 0.015f, 0);
                string[] books = { "FabricBlue", "White", "WoodDark", "FabricGray", "Leaf" };
                for (int i = 0; i < 6; i++)
                {
                    float y = 0.04f + i * 0.347f;
                    s.Box("WoodLight", 0, y, -0.008f, 0.85f, 0.025f, 0.3f, 0.003f);
                    if (i == 5) break;
                    int count = 5 + i * 3 % 5;
                    float x = i % 2 == 0 ? -0.4f : 0.4f - count * 0.045f;
                    for (int k = 0; k < count; k++)
                        s.Box(books[(i * 2 + k * 3) % 5], x + k * 0.045f + 0.02f, y + 0.025f, 0.03f, 0.038f, 0.21f + (k * 7 + i) % 4 * 0.02f, 0.18f, 0.003f);
                }
            }),
            F("plant", "観葉植物", "リビング", 0.6f, 0.6f, 1.45f, false, s =>
            {
                s.Cyl("Pot", 0, 0, 0, 0.32f, 0.13f, 0.18f);
                s.Cyl("WoodDark", 0, 0.32f, 0, 0.5f, 0.02f, 0.014f);
                for (int i = 0; i < 9; i++)
                {
                    float a = i * 2.4f, r = 0.17f - i * 0.012f;
                    s.Ball("Leaf", Mathf.Cos(a) * r, 0.7f + i * 0.075f, Mathf.Sin(a) * r, 0.13f, 0.08f, 0.13f);
                }
            }, solid: false),

            // ダイニング・キッチン
            F("dining", "ダイニングテーブル", "ダイニング", 1.4f, 0.8f, 0.72f, false, s =>
            {
                s.Legs("WoodLight", 1.32f, 0.72f, 0.68f, 0.06f);
                s.Box("WoodLight", 0, 0.68f, 0, 1.4f, 0.04f, 0.8f, 0.012f);
            }),
            F("counter", "カフェカウンター", "ダイニング", 2.0f, 0.5f, 0.85f, true, s =>
            {
                s.Box("Black", 0, 0, 0.03f, 1.92f, 0.08f, 0.4f, 0);
                s.Box("WoodDark", 0, 0.08f, 0.02f, 1.96f, 0.73f, 0.44f, 0.004f);
                for (int i = 0; i < 4; i++)
                {
                    float x = -0.735f + i * 0.49f;
                    s.Box("WoodLight", x, 0.1f, -0.207f, 0.48f, 0.68f, 0.018f, 0.003f);
                    s.Box("Metal", x + (i % 2 == 0 ? 0.19f : -0.19f), 0.55f, -0.222f, 0.012f, 0.16f, 0.014f, 0.003f);
                }
                s.Box("WoodLight", 0, 0.81f, 0, 2.0f, 0.04f, 0.5f, 0.008f);
            }),
            F("chair", "椅子", "ダイニング", 0.45f, 0.5f, 0.82f, false, s =>
            {
                s.Legs("WoodLight", 0.43f, 0.46f, 0.41f, 0.04f);
                s.Box("FabricGray", 0, 0.41f, -0.01f, 0.45f, 0.05f, 0.46f, 0.015f);
                foreach (int k in new[] { -1, 1 }) s.Box("WoodLight", k * 0.195f, 0.4f, 0.21f, 0.04f, 0.42f, 0.04f, 0.004f);
                s.Box("WoodLight", 0, 0.62f, 0.21f, 0.35f, 0.18f, 0.025f, 0.006f);
                s.Seat(0, 0.46f, 0f);
            }),
            F("kitchen", "システムキッチン", "ダイニング", 2.4f, 0.65f, 2.2f, true, s =>
            {
                s.Box("Black", 0, 0, 0.03f, 2.36f, 0.08f, 0.55f, 0);
                s.Box("White", 0, 0.08f, 0.01f, 2.4f, 0.75f, 0.62f, 0.003f);
                for (int i = 0; i < 4; i++)
                {
                    s.Box("WoodLight", -0.9f + i * 0.6f, 0.1f, -0.308f, 0.59f, 0.7f, 0.018f, 0.003f);
                    s.Box("Metal", -0.9f + i * 0.6f, 0.74f, -0.323f, 0.3f, 0.015f, 0.015f, 0.003f);
                    s.Box("WoodLight", -0.9f + i * 0.6f, 1.55f, -0.036f, 0.59f, 0.64f, 0.018f, 0.003f);
                }
                s.Box("Metal", 0, 0.83f, 0, 2.4f, 0.03f, 0.65f, 0.005f);
                s.Box("Black", -0.6f, 0.8601f, 0.02f, 0.62f, 0.008f, 0.46f, 0.003f);
                foreach (int k in new[] { -1, 1 }) s.Cyl("Metal", -0.6f + k * 0.15f, 0.868f, 0, 0.012f, 0.09f, 0.08f);
                s.Box("Black", 0.65f, 0.8602f, 0f, 0.62f, 0.003f, 0.42f, 0);
                s.Cyl("Metal", 0.65f, 0.86f, 0.25f, 0.24f, 0.015f, 0.015f);
                s.Box("Metal", 0.65f, 1.09f, 0.16f, 0.025f, 0.025f, 0.2f, 0.005f);
                s.Box("White", 0, 1.54f, 0.145f, 2.4f, 0.66f, 0.34f, 0.003f);
                s.Box("Metal", -0.6f, 1.4f, 0.08f, 0.6f, 0.13f, 0.46f, 0.01f);
            }),
            F("fridge", "冷蔵庫", "ダイニング", 0.65f, 0.68f, 1.8f, true, s =>
            {
                s.Box("White", 0, 0.02f, 0.02f, 0.65f, 1.78f, 0.62f, 0.01f);
                s.Box("White", 0, 0.05f, -0.31f, 0.64f, 0.62f, 0.05f, 0.012f);
                s.Box("White", 0, 0.68f, -0.31f, 0.64f, 1.11f, 0.05f, 0.012f);
                s.Box("Metal", -0.27f, 0.95f, -0.342f, 0.02f, 0.45f, 0.02f, 0.004f);
                s.Box("Metal", 0, 0.6f, -0.342f, 0.4f, 0.02f, 0.02f, 0.004f);
            }),

            // 寝室
            F("bed", "シングルベッド", "寝室", 1.0f, 2.05f, 0.85f, true, s => Bed(s, 1.0f, 1)),
            F("doublebed", "ダブルベッド", "寝室", 1.6f, 2.05f, 0.85f, true, s => Bed(s, 1.6f, 2)),
            F("futon", "布団", "寝室", 1.0f, 2.0f, 0.2f, true, s =>
            {
                s.Box("FabricWhite", 0, 0, 0, 1.0f, 0.1f, 2.0f, 0.03f);
                s.Box("FabricBlue", 0, 0.08f, -0.22f, 1.04f, 0.09f, 1.5f, 0.04f);
                s.Box("FabricWhite", 0, 0.1f, 0.77f, 0.5f, 0.1f, 0.32f, 0.045f);
            }),
            F("nightstand", "ナイトテーブル", "寝室", 0.36f, 0.36f, 0.42f, true, s =>
            {
                s.Legs("WoodDark", 0.34f, 0.34f, 0.16f, 0.03f);
                s.Box("WoodDark", 0, 0.16f, 0, 0.35f, 0.23f, 0.35f, 0.005f);
                s.Box("WoodLight", 0, 0.19f, -0.176f, 0.31f, 0.17f, 0.012f, 0.003f);
                s.Box("Metal", 0, 0.27f, -0.188f, 0.08f, 0.012f, 0.014f, 0.003f);
                s.Box("WoodDark", 0, 0.39f, 0, 0.36f, 0.03f, 0.36f, 0.005f);
            }),
            F("desk", "デスク", "寝室", 1.2f, 0.6f, 1.2f, true, s =>
            {
                s.Legs("Black", 1.16f, 0.56f, 0.69f, 0.04f);
                s.Box("WoodLight", 0, 0.69f, 0, 1.2f, 0.03f, 0.6f, 0.008f);
                s.Box("Black", 0, 0.72f, 0.12f, 0.24f, 0.012f, 0.18f, 0.003f);
                s.Box("Black", 0, 0.73f, 0.17f, 0.04f, 0.18f, 0.03f, 0);
                s.Box("Black", 0, 0.83f, 0.14f, 0.62f, 0.36f, 0.03f, 0.005f);
                s.Box("White", 0, 0.72f, -0.12f, 0.42f, 0.018f, 0.13f, 0.004f);
            }),
            F("wardrobe", "ワードローブ", "寝室", 1.2f, 0.6f, 2.0f, true, s =>
            {
                s.Box("WoodDark", 0, 0, 0.01f, 1.2f, 2.0f, 0.58f, 0.005f);
                foreach (int k in new[] { -1, 1 })
                {
                    s.Box("WoodDark", k * 0.297f, 0.06f, -0.288f, 0.585f, 1.9f, 0.02f, 0.004f);
                    s.Box("Metal", k * 0.05f, 0.9f, -0.304f, 0.015f, 0.25f, 0.015f, 0.003f);
                }
            }),

            // 水まわり
            F("bathtub", "浴槽", "水まわり", 1.5f, 0.75f, 0.55f, true, s =>
            {
                s.Box("Ceramic", 0, 0, 0, 1.38f, 0.12f, 0.63f, 0.01f);
                s.Box("Ceramic", 0, 0, 0.335f, 1.5f, 0.55f, 0.08f, 0.02f);
                s.Box("Ceramic", 0, 0, -0.335f, 1.5f, 0.55f, 0.08f, 0.02f);
                foreach (int k in new[] { -1, 1 }) s.Box("Ceramic", k * 0.71f, 0, 0, 0.08f, 0.55f, 0.75f, 0.02f);
                s.Box("Water", 0, 0.12f, 0, 1.35f, 0.3f, 0.6f, 0);
            }),
            F("toilet", "便器", "水まわり", 0.45f, 0.75f, 0.85f, true, s =>
            {
                s.Box("Ceramic", 0, 0, 0.05f, 0.26f, 0.36f, 0.5f, 0.05f);
                s.Ball("Ceramic", 0, 0.36f, -0.1f, 0.2f, 0.1f, 0.27f);
                s.Box("White", 0, 0.4f, -0.08f, 0.36f, 0.04f, 0.46f, 0.018f);
                s.Box("Ceramic", 0, 0.36f, 0.28f, 0.42f, 0.46f, 0.18f, 0.02f);
                s.Seat(0, 0.45f, -0.06f);
            }),
            F("washstand", "洗面台", "水まわり", 0.75f, 0.5f, 1.85f, true, s =>
            {
                s.Box("White", 0, 0, 0.01f, 0.75f, 0.75f, 0.46f, 0.005f);
                foreach (int k in new[] { -1, 1 }) s.Box("WoodLight", k * 0.185f, 0.05f, -0.228f, 0.36f, 0.66f, 0.016f, 0.003f);
                s.Box("Ceramic", 0, 0.75f, 0, 0.75f, 0.08f, 0.5f, 0.02f);
                s.Box("Water", 0, 0.8301f, -0.03f, 0.46f, 0.002f, 0.28f, 0);
                s.Cyl("Metal", 0, 0.83f, 0.17f, 0.12f, 0.014f, 0.014f);
                s.Box("Metal", 0, 0.94f, 0.12f, 0.022f, 0.022f, 0.12f, 0.004f);
                s.Box("White", 0, 1.0f, 0.2f, 0.75f, 0.85f, 0.1f, 0.008f);
                s.Box("MirrorOff", 0, 1.08f, 0.147f, 0.62f, 0.7f, 0.006f, 0);
            }),
            F("washer", "洗濯機", "水まわり", 0.6f, 0.6f, 0.95f, true, s =>
            {
                s.Box("White", 0, 0.02f, 0, 0.6f, 0.9f, 0.58f, 0.03f);
                s.Box("Black", 0, 0.905f, -0.03f, 0.44f, 0.022f, 0.4f, 0.008f);
                s.Box("MirrorOff", 0, 0.92f, 0.22f, 0.4f, 0.02f, 0.08f, 0.004f);
            }),

            // ミラー
            Mirror("mirror_s", "姿見ミラー", 0.9f, 1.9f),
            Mirror("mirror_l", "大型ミラー", 2.8f, 2.0f),
            // デカおねモード用
            Mirror("mirror_t", "姿見ミラー（3m用）", 1.4f, 3.1f),
            Mirror("mirror_xl", "大型ミラー（3m用）", 3.4f, 3.1f),

            // 時計・案内ボード。中身はPanelBuilderが作る
            Panel("clock_wall", "壁かけ時計", Clocks, PanelKind.WallClock, 0.34f, 0.34f, 2.0f),
            Panel("clock_digital", "デジタル時計", Clocks, PanelKind.DigitalClock, 0.7f, 0.28f, 2.0f),
            Panel("clock_table", "置き時計", Clocks, PanelKind.TableClock, 0.24f, 0.13f, 0f),
            Panel("board_notice", "お知らせ（自由に書ける）", Boards, PanelKind.Notice, 1.0f, 0.75f, 1.5f),
            Panel("board_world", "ワールドの状況", Boards, PanelKind.World, 0.8f, 0.55f, 1.5f),
            Panel("board_members", "いまいる人", Boards, PanelKind.Members, 1.0f, 0.75f, 1.5f),
            Panel("board_log", "入退室の記録", Boards, PanelKind.Log, 1.0f, 0.75f, 1.5f),
            Panel("board_calendar", "カレンダー", Boards, PanelKind.Calendar, 0.75f, 0.75f, 1.5f),
            Panel("board_settings", "設定パネル（軽さの調整）", Boards, PanelKind.Settings, 0.8f, 0.6f, 1.4f, true),

            // Poly HavenのCC0モデル（Models/LICENSE.md）
            Model("sofa_02", "チェスターフィールドソファ", "リビング", true, new Vector3(-0.42f, 0.4f, -0.05f), new Vector3(0.42f, 0.4f, -0.05f)),
            Model("mid_century_lounge_chair", "ラウンジチェア", "リビング", false, new Vector3(0, 0.42f, 0)),
            Model("modern_arm_chair_01", "木肘アームチェア", "リビング", false, new Vector3(0, 0.53f, 0)),
            Model("armchair_01", "アンティークチェア", "リビング", false, new Vector3(0, 0.5f, -0.05f)),
            Model("ottoman_01", "オットマン", "リビング", false, new Vector3(0, 0.61f, 0)),
            Model("modern_coffee_table_01", "モダンローテーブル", "リビング", false),
            Model("coffee_table_round_01", "丸ローテーブル", "リビング", false),
            Model("side_table_01", "サイドテーブル", "リビング", false),
            Model("wooden_display_shelves_01", "木の飾り棚", "リビング", true),
            Model("potted_plant_04", "多肉植物の大鉢", "リビング", false),
            Model("hanging_picture_frame_01", "フォトフレーム", "リビング", true),
            Model("wooden_table_02", "木のテーブル", "ダイニング", false),
            Model("round_wooden_table_02", "丸カフェテーブル", "ダイニング", false),
            Model("painted_wooden_chair_01", "白い木の椅子", "ダイニング", false, new Vector3(0, 0.45f, -0.05f)),
            Model("metal_stool_01", "バースツール", "ダイニング", false, new Vector3(0, 0.88f, 0)),
            Model("painted_wooden_cabinet", "ペイント棚", "ダイニング", true),
            Model("vintage_day_bed", "デイベッド", "寝室", true, new Vector3(-0.6f, 0.5f, -0.05f), new Vector3(0f, 0.5f, -0.05f)),
            Model("classicnightstand_01", "クラシックナイトテーブル", "寝室", true),
            Model("painted_wooden_nightstand", "ペイントナイトテーブル", "寝室", true),
            Model("shelf_01", "白い本棚", "寝室", true),
        };

        public const string Clocks = "時計", Boards = "案内ボード";

        private static FurnitureDef Panel(string id, string label, string cat, PanelKind kind, float w, float h, float elevation, bool reach = false) => new FurnitureDef
        {
            id = id, label = label, category = cat, panel = kind, size = new Vector3(w, h, kind == PanelKind.TableClock ? 0.07f : 0.04f),
            elevation = elevation, againstWall = elevation > 0f, onTop = elevation <= 0f, solid = false, needsReach = reach
        };

        private const string ModelRoot = "Packages/com.madori.builder/Models/";

        private static FurnitureDef Model(string name, string label, string cat, bool wall, params Vector3[] seats) => new FurnitureDef
        {
            id = "cc0_" + name, label = label, category = "モデル（" + cat + "）", model = $"{ModelRoot}{name}/{name}.fbx", yaw = 180f, againstWall = wall, seats = seats,
            sofa = name == "sofa_02", scale = name == "potted_plant_04" ? 2.6f : 1f,
            elevation = name == "hanging_picture_frame_01" ? 1.5f : 0f, solid = name != "hanging_picture_frame_01" && name != "potted_plant_04"
        };

        static FurnitureCatalog()
        {
            Get("sofa").sofa = true;
            foreach (string id in new[] { "bed", "doublebed", "futon" })
                (Get(id).bed, Get(id).profile) = (true, id == "futon" ? BedProfile.Futon : BedProfile.Bed);
            foreach (string id in new[] { "lowtable", "tvboard", "dining", "counter", "nightstand", "cc0_modern_coffee_table_01", "cc0_coffee_table_round_01",
                "cc0_side_table_01", "cc0_wooden_table_02", "cc0_round_wooden_table_02", "cc0_painted_wooden_cabinet", "cc0_classicnightstand_01", "cc0_painted_wooden_nightstand" })
                Get(id).table = true;
            Get("desk").surface = 0.72f;
            Get("kitchen").surface = 0.86f;
        }

        // ---- 物の上に置く ----

        /// <summary>机やカウンターの上に置く物か。</summary>
        public static bool OnTop(Furniture f)
        {
            if (f.id == PrefabId) return f.onTop;
            FurnitureDef d = Def(f);
            return d != null && (d.onTop || d.role == AssetRole.Coffee || d.role == AssetRole.Cup);
        }

        /// <summary>上に物を置ける面の高さ。置けない家具なら0。</summary>
        public static float Surface(Furniture f)
        {
            FurnitureDef d = Def(f);
            if (d == null || OnTop(f)) return 0f;
            if (d.surface > 0f) return d.surface * Scale(f);
            if (d.elevation > 0f) return 0f;
            float h = d.size.y * Scale(f);
            // 自分のPrefabは中身がわからないので、机らしい高さなら上面に置けるとみなす
            return d.table || (d.role == AssetRole.Furniture && d.id.StartsWith(InstalledAssets.Prefix) && h > 0.25f && h < 1.2f) ? h : 0f;
        }

        /// <summary>真下にある机やカウンター。</summary>
        public static Furniture Under(MadoriPlan plan, Furniture f) => TableAt(plan, f.position, f.level);

        public static Furniture TableAt(MadoriPlan plan, Vector2 at, int level)
        {
            Furniture best = null;
            foreach (Furniture t in plan.furniture)
            {
                if (t.level != level || Surface(t) <= 0f || !Area(t).Contains(at)) continue;
                if (best == null || Surface(t) > Surface(best)) best = t;
            }
            return best;
        }

        public static Rect Area(Furniture f)
        {
            Vector2 s = Footprint(f);
            return new Rect(f.position - s / 2, s);
        }

        /// <summary>重なったときに、手前に見せる順番。</summary>
        public static float Layer(Furniture f) => OnTop(f) ? 10f : Height(f);

        public static FurnitureDef Get(string id) =>
            id != null && id.StartsWith(InstalledAssets.Prefix) ? InstalledAssets.Get(id) : Array.Find(All, d => d.id == id);

        /// <summary>置いた家具の定義。アセットがなくなっていればnull。</summary>
        public static FurnitureDef Def(Furniture f) =>
            f.id == PrefabId ? (f.prefab != null ? InstalledAssets.Of(f.prefab) : null) : Get(f.id);

        /// <summary>
        /// 大きさを変えられるか。鏡は寸法ちがいを選び、部品のそろったギミックは元の大きさで使う。
        /// </summary>
        public static bool Scalable(Furniture f)
        {
            if (f.id == PrefabId) return true;
            FurnitureDef d = Def(f);
            if (d == null || d.mirror != Vector2.zero) return false;
            return d.role != AssetRole.BedKit && d.role != AssetRole.Coffee && d.role != AssetRole.Cup && d.role != AssetRole.Pen && d.role != AssetRole.Pad;
        }

        /// <summary>大きさを変えられる家具だけに倍率をかける。</summary>
        public static float Scale(Furniture f) => f.scale > 0f && Scalable(f) ? f.scale : 1f;

        /// <summary>身長3mの人に合わせるときの倍率。</summary>
        public static float TallScale(Furniture f)
        {
            FurnitureDef d = Def(f);
            if (f.id == PrefabId || d == null || !Scalable(f) || OnTop(f)) return 1f;
            if (AutoPlacer.IsBed(f)) return 1.5f;
            return d.elevation > 0f ? 1.2f : 1.35f;
        }

        /// <summary>同じ用途で差し替えられる仲間。同梱のものを先に、見つかったアセットを後に並べる。</summary>
        public static List<FurnitureDef> Models(FurnitureDef d)
        {
            if (d == null) return new List<FurnitureDef>();
            if (d.role == AssetRole.Pen) return InstalledAssets.Pens.ToList();
            bool clock = d.role == AssetRole.Clock || d.category == Clocks, board = d.role == AssetRole.Board || d.category == Boards;
            if (!clock && !board) return new List<FurnitureDef>();
            return All.Where(o => o.category == (clock ? Clocks : Boards)).Concat(clock ? InstalledAssets.Clocks : InstalledAssets.Boards).Where(o => o.onTop == d.onTop).ToList();
        }

        /// <summary>壁かけの中心の高さ。天井からはみ出さないようにする。</summary>
        public static float WallCenter(MadoriPlan plan, Furniture f)
        {
            FurnitureDef d = Def(f);
            float half = d.size.y * Scale(f) / 2, at = f.wallHeight > 0f ? f.wallHeight : d.elevation * plan.WallLift;
            return Mathf.Max(half, Mathf.Min(at, plan.ceilingHeight - 0.05f - half));
        }

        public static IEnumerable<string> Categories => All.Select(d => d.category).Distinct();

        private static FurnitureDef F(string id, string label, string cat, float w, float d, float h, bool wall, Action<FurnitureShape> build, bool solid = true) =>
            new FurnitureDef { id = id, label = label, category = cat, size = new Vector3(w, h, d), againstWall = wall, build = build, solid = solid };

        private static FurnitureDef Mirror(string id, string label, float w, float h) => new FurnitureDef
        {
            id = id, label = label, category = "ミラー", size = new Vector3(w + 0.08f, h + 0.2f, 0.05f), againstWall = true,
            mirror = new Vector2(w, h),
            build = s =>
            {
                s.Box("MirrorOff", 0, 0.14f, 0.012f, w, h, 0.02f, 0);
                s.Box("WoodDark", 0, 0.1f, 0, w + 0.08f, 0.04f, 0.05f, 0.005f);
                s.Box("WoodDark", 0, 0.14f + h, 0, w + 0.08f, 0.04f, 0.05f, 0.005f);
                foreach (int k in new[] { -1, 1 }) s.Box("WoodDark", k * (w / 2 + 0.02f), 0.14f, 0, 0.04f, h, 0.05f, 0.005f);
            }
        };

        private static void Bed(FurnitureShape s, float w, int pillows)
        {
            s.Legs("WoodDark", w - 0.04f, 1.95f, 0.12f, 0.06f);
            s.Box("WoodDark", 0, 0.12f, -0.02f, w, 0.12f, 2.0f, 0.01f);
            s.Box("WoodDark", 0, 0.12f, 1.0f, w, 0.72f, 0.05f, 0.01f);
            s.Box("FabricWhite", 0, 0.24f, -0.02f, w - 0.04f, 0.2f, 1.96f, 0.04f);
            s.Box("FabricBlue", 0, 0.38f, -0.3f, w + 0.02f, 0.11f, 1.44f, 0.05f);
            float pw = w / pillows;
            for (int i = 0; i < pillows; i++)
                s.Box("FabricWhite", -w / 2 + pw * (i + 0.5f), 0.43f, 0.72f, pw - 0.2f, 0.12f, 0.36f, 0.05f);
        }

        /// <summary>回転後の上から見た大きさ。</summary>
        public static Vector2 Footprint(Furniture f)
        {
            FurnitureDef d = Def(f);
            Vector2 s = d == null ? Vector2.one * 0.5f : new Vector2(d.size.x, d.size.z) * Scale(f);
            return (f.rotation & 1) == 1 ? new Vector2(s.y, s.x) : s;
        }

        public static string BaseLabel(Furniture f) => Def(f)?.label ?? (f.id == PrefabId ? "Prefab未設定" : "見つからないアセット");

        public static string Label(Furniture f) =>
            string.IsNullOrEmpty(f.kit) ? BaseLabel(f) : BaseLabel(f) + "＋" + (Get(f.kit)?.label ?? "見つからないキット");

        /// <summary>いちばん上の高さ。</summary>
        public static float Height(Furniture f)
        {
            FurnitureDef d = Def(f);
            if (d == null) return 0.5f;
            float h = d.size.y * Scale(f);
            if (d.elevation > 0f) return (f.wallHeight > 0f ? f.wallHeight : d.elevation) + h / 2;
            return d.role == AssetRole.Video ? VideoCenter(h, 3f) + h / 2 : h;
        }

        /// <summary>画面の中心の高さ。座って見やすい高さから、床と天井にぶつからない範囲で選ぶ。</summary>
        public static float VideoCenter(float height, float ceiling, float lift = 1f) =>
            Mathf.Max(0.55f * lift + height / 2, Mathf.Min(1.35f * lift, ceiling - 0.15f - height / 2));

        /// <summary>
        /// 部屋の内側に収め、壁の近くでは壁にぴったり寄せる。autoRotateなら背面を近い壁に向ける。
        /// </summary>
        public static void Snap(MadoriPlan plan, Furniture f, Vector2 target, bool autoRotate)
        {
            const float step = 0.125f, stick = 0.3f, inset = MadoriPlan.WallThickness / 2 + 0.015f;
            f.position = new Vector2(Mathf.Round(target.x / step) * step, Mathf.Round(target.y / step) * step);
            if (OnTop(f))
            {
                Furniture table = TableAt(plan, target, f.level);
                if (table == null) return;
                if (autoRotate) f.rotation = table.rotation;
                // 台の上では細かく動かし、はみ出さないように収める
                Vector2 size = Footprint(f);
                Rect top = Area(table);
                float On(float v, float s, float min, float max) => max - min <= s ? (min + max) / 2 : Mathf.Clamp(Mathf.Round(v / 0.025f) * 0.025f, min + s / 2, max - s / 2);
                f.position = new Vector2(On(target.x, size.x, top.xMin, top.xMax), On(target.y, size.y, top.yMin, top.yMax));
                return;
            }
            int room = plan.RoomAt(target, f.level);
            if (room < 0) return;
            Rect r = MadoriPlan.WorldRect(plan.rooms[room].rect);
            r = new Rect(r.x + inset, r.y + inset, r.width - inset * 2, r.height - inset * 2);
            if (autoRotate)
            {
                // 上・右・下・左の壁までの距離
                float[] dist = { r.yMax - target.y, r.xMax - target.x, target.y - r.yMin, target.x - r.xMin };
                f.rotation = Array.IndexOf(dist, dist.Min());
            }
            Vector2 half = Footprint(f) / 2;
            f.position = new Vector2(Fit(f.position.x, half.x, r.xMin, r.xMax, stick), Fit(f.position.y, half.y, r.yMin, r.yMax, stick));
            if (!autoRotate) return;
            switch (f.rotation)
            {
                case 0: f.position.y = r.yMax - half.y; break;
                case 1: f.position.x = r.xMax - half.x; break;
                case 2: f.position.y = r.yMin + half.y; break;
                default: f.position.x = r.xMin + half.x; break;
            }
        }

        private static float Fit(float v, float half, float min, float max, float stick)
        {
            if (max - min < half * 2) return (min + max) / 2;
            if (v - half < min + stick) return min + half;
            if (v + half > max - stick) return max - half;
            return v;
        }
    }
}
