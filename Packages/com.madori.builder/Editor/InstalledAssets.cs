using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Video.Components.Base;

namespace MadoriBuilder.EditorTools
{
    public enum AssetRole { Furniture, Video, BedKit, Bed, Coffee, Cup, Pen, Clock, Board, Pad, Screen }

    /// <summary>
    /// プロジェクトに入っている動画プレイヤー・ベッドキット・ベッドを探す。
    /// 参照して置くだけで、アセットの中身は複製も変更もしない。
    /// </summary>
    public static class InstalledAssets
    {
        public const string Prefix = "asset:";
        private const float VideoWidth = 2.4f, VideoHeight = 1.4f;

        // 先頭ほど自動配置で優先する
        private static readonly (string pattern, string label)[] KnownPlayers =
        {
            (@"VVMW \(On-Screen Controls\)$", "VizVid（画面で操作）"),
            (@"VVMW \(Separated Controls\)$", "VizVid（操作パネル別）"),
            (@"^YamaPlayer$", "YamaPlayer"),
            (@"^iwaSync3$", "iwaSync3"),
            (@"^KineLVideoPlayer", "KineLVideoPlayer"),
            (@"^USharpVideo$", "USharpVideo"),
            (@"ProTV", null),
            (@"TopazChat", null),
            (@"^UdonSyncPlayer \(AVPro\)$", "SDKサンプル（AVPro）"),
            (@"^UdonSyncPlayer \(Unity\)$", "SDKサンプル（Unity）"),
        };
        private const int UnknownRank = 7;

        private static readonly Regex PlayerPath = new Regex("video|player|sync|vvmw|vizvid|yama|protv|topaz|kinel|cinema|movie|動画|プレイヤー", RegexOptions.IgnoreCase);
        // 部品だけのPrefabや、展示用の複数画面構成
        private static readonly Regex PlayerPart = new Regex("module|core$|legacy|exhibition|no controls|audiolink", RegexOptions.IgnoreCase);
        private static readonly Regex KitName = new Regex(@"RBS_SleepKit2$");
        private static readonly Regex BedName = new Regex(@"(^|[^a-z])(bed|futon)([^a-z]|$)|ベッド|布団", RegexOptions.IgnoreCase);

        private static readonly Regex PenPath = new Regex(@"qv_?pen|(^|[^a-z])pens?([^a-z]|$)|[a-z]Pen|ペン");
        // 自動配置で使う順
        private static readonly (string name, string label)[] KnownPens =
        {
            ("QvPen", "QvPen（標準）"), ("QvPen(grad)", "QvPen（グラデーション）"),
            ("QvPenBallPen", "ボールペン"), ("QvPenBallPenCase", "ボールペン（ケース付き）"),
        };
        private static readonly Regex PadPath = new Regex(@"image ?_?pad|イメージパッド", RegexOptions.IgnoreCase);
        private const string PadLabel = "イメージパッド", ScreenLabel = "大画面スタンド";
        private static readonly Regex ClockName = new Regex(@"(^|[^a-z])clock([^a-z]|$)|時計", RegexOptions.IgnoreCase);
        private static readonly Regex TableClockName = new Regex(@"table|desk|置き?時計", RegexOptions.IgnoreCase);
        private static readonly Regex BoardName = new Regex(@"info(rmation)? ?board|player ?counter|quest ?counter|notice ?board|案内板|案内ボード|掲示板|お知らせ", RegexOptions.IgnoreCase);
        private static readonly (string name, string label)[] KnownWallItems =
        {
            ("basic_wall_clock", "壁かけ時計（UdonClock）"), ("basic_table_clock", "置き時計（UdonClock）"),
            ("VisitorsInformationBoard", "来場者ボード（写真つき）"), ("VisitorsInformationBoard_NoPhoto", "来場者ボード（写真なし）"),
            ("White_PcQuestCounter", "PC／Quest人数（白）"), ("Gray_PcQuestCounter", "PC／Quest人数（灰）"), ("Black_PcQuestCounter", "PC／Quest人数（黒）"),
            ("PlayerCounter", "人数カウンター"), ("PlayerCounter_Quest", "人数カウンター（Quest用）"),
        };

        private static readonly Dictionary<GameObject, FurnitureDef> Cache = new Dictionary<GameObject, FurnitureDef>();

        public static IReadOnlyList<FurnitureDef> Players { get; private set; } = new FurnitureDef[0];
        public static IReadOnlyList<FurnitureDef> BedKits { get; private set; } = new FurnitureDef[0];
        public static IReadOnlyList<FurnitureDef> Beds { get; private set; } = new FurnitureDef[0];

        /// <summary>コーヒーセットと、追加のカップ。</summary>
        public static IReadOnlyList<FurnitureDef> Coffees { get; private set; } = new FurnitureDef[0];

        /// <summary>QvPenのペンセット。見た目を変えたPrefabも、1つのモデルとして数える。</summary>
        public static IReadOnlyList<FurnitureDef> Pens { get; private set; } = new FurnitureDef[0];
        public static IReadOnlyList<FurnitureDef> Clocks { get; private set; } = new FurnitureDef[0];
        public static IReadOnlyList<FurnitureDef> Boards { get; private set; } = new FurnitureDef[0];

        /// <summary>imagePadの、手に持つパッドと、大画面に映すスタンド。</summary>
        public static IReadOnlyList<FurnitureDef> Pads { get; private set; } = new FurnitureDef[0];
        public static IReadOnlyList<FurnitureDef> Screens { get; private set; } = new FurnitureDef[0];

        public static void Scan()
        {
            Cache.Clear();
            var players = new List<FurnitureDef>();
            var kits = new List<FurnitureDef>();
            var beds = new List<FurnitureDef>();
            var coffees = new List<FurnitureDef>();
            var pens = new List<FurnitureDef>();
            var clocks = new List<FurnitureDef>();
            var boards = new List<FurnitureDef>();
            var pads = new List<FurnitureDef>();
            var screens = new List<FurnitureDef>();
            foreach (string path in AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                string name = Path.GetFileNameWithoutExtension(path);
                bool kit = KitName.IsMatch(name), player = PlayerPath.IsMatch(path) && !PlayerPart.IsMatch(name) && !path.Contains("/Legacy/");
                bool bed = !path.Contains("SleepKit") && BedName.IsMatch(name.Replace('_', ' '));
                bool coffee = path.Contains("/SamenoLab/");
                bool pen = PenPath.IsMatch(path), sign = ClockName.IsMatch(name.Replace('_', ' ')) || BoardName.IsMatch(name.Replace('_', ' '));
                bool pad = PadPath.IsMatch(path);
                if (!kit && !player && !bed && !coffee && !pen && !sign && !pad) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                FurnitureDef d = Of(prefab);
                switch (d.role)
                {
                    case AssetRole.BedKit: kits.Add(d); break;
                    case AssetRole.Video when d.size.x > 0.8f && d.size.y > 0.4f: players.Add(d); break;
                    case AssetRole.Bed: beds.Add(d); break;
                    case AssetRole.Coffee:
                    case AssetRole.Cup: coffees.Add(d); break;
                    case AssetRole.Pen: pens.Add(d); break;
                    case AssetRole.Clock: clocks.Add(d); break;
                    case AssetRole.Board: boards.Add(d); break;
                    case AssetRole.Pad: pads.Add(d); break;
                    case AssetRole.Screen: screens.Add(d); break;
                }
            }
            Players = players.OrderBy(d => Rank(d.Source.name)).ThenBy(d => d.label).ToList();
            BedKits = kits;
            Beds = beds.OrderBy(d => d.label).ToList();
            Pens = pens.OrderBy(d => Known(KnownPens, d.Source.name)).ThenBy(d => d.label).ToList();
            Clocks = clocks.OrderBy(d => Known(KnownWallItems, d.Source.name)).ThenBy(d => d.label).ToList();
            Boards = boards.OrderBy(d => Known(KnownWallItems, d.Source.name)).ThenBy(d => d.label).ToList();
            // 配布元のPrefabを先に、自分で作った変種を後に
            Pads = pads.OrderBy(d => d.label == PadLabel ? 0 : 1).ThenBy(d => d.label).ToList();
            Screens = screens.OrderBy(d => d.label == ScreenLabel ? 0 : 1).ThenBy(d => d.label).ToList();
            Coffees = coffees.OrderBy(d => d.role).ThenBy(d => d.label).ToList();
        }

        private static int Known((string name, string label)[] list, string name)
        {
            int i = Array.FindIndex(list, k => k.name == name);
            return i < 0 ? list.Length : i;
        }

        private static string KnownLabel((string name, string label)[] list, string name)
        {
            // 描画の負荷を抑えた変種（Pen Optimization Utilityなど）
            const string light = "_Optimized";
            if (name.EndsWith(light)) return KnownLabel(list, name.Substring(0, name.Length - light.Length)) + "・軽量版";
            int i = Known(list, name);
            return i < list.Length ? list[i].label : name;
        }

        /// <summary>QvPenのペンセットか。QvPenが入っていなくてもコンパイルできるよう、型の名前で見分ける。</summary>
        private static bool IsPenSet(GameObject prefab) =>
            prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(b => b != null && b.GetType().FullName == "QvPen.UdonScript.QvPen_Settings");

        private static bool HasScript(GameObject prefab) => prefab.GetComponentInChildren<VRC.Udon.UdonBehaviour>(true) != null;

        /// <summary>このツールの外で、シーンに直接置かれた数。</summary>
        public static int PlacedByHand(IReadOnlyList<FurnitureDef> defs)
        {
            if (defs.Count == 0) return 0;
            var paths = new HashSet<string>(defs.Select(d => AssetDatabase.GetAssetPath(d.Source)));
            return UnityEngine.Object.FindObjectsOfType<Transform>(true).Count(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
                && paths.Contains(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)) && t.GetComponentInParent<MadoriRoot>(true) == null);
        }

        private static int Rank(string name)
        {
            int i = Array.FindIndex(KnownPlayers, k => Regex.IsMatch(name, k.pattern));
            return i < 0 ? UnknownRank : i;
        }

        public static FurnitureDef Get(string id)
        {
            string path = AssetDatabase.GUIDToAssetPath(id.Substring(Prefix.Length));
            var prefab = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return prefab == null ? null : Of(prefab);
        }

        /// <summary>Prefabの種類と大きさを調べる。</summary>
        public static FurnitureDef Of(GameObject prefab)
        {
            if (Cache.TryGetValue(prefab, out FurnitureDef d)) return d;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));
            d = new FurnitureDef { id = Prefix + guid, label = prefab.name, prefab = prefab };
            if (KitName.IsMatch(prefab.name))
            {
                // 原点が枕元のパネル、寝る場所が-Z側
                d.role = AssetRole.BedKit;
                d.label = "RBS SleepKit2";
                d.keepRootRotation = false;
                d.SetBounds(new Bounds(new Vector3(0, 0, -1f), new Vector3(1.6f, 1f, 2f)));
            }
            else if (CoffeeKit.IsSet(prefab, out string coffee))
            {
                // 使う人が立つのが+Z側
                d.role = AssetRole.Coffee;
                d.label = coffee;
                d.yaw = 180f;
                d.keepRootRotation = false;
            }
            else if (CoffeeKit.IsCup(AssetDatabase.GetAssetPath(prefab), out string cup))
            {
                d.role = AssetRole.Cup;
                d.label = cup;
                d.keepRootRotation = false;
            }
            else if (prefab.GetComponentInChildren<BaseVRCVideoPlayer>(true) != null)
            {
                int rank = Rank(prefab.name);
                d.role = AssetRole.Video;
                if (rank < KnownPlayers.Length && Regex.IsMatch(prefab.name, KnownPlayers[rank].pattern)) d.label = KnownPlayers[rank].label ?? prefab.name;
                d.againstWall = true;
                d.keepRootRotation = false;
                Bounds b = Measure(prefab, Quaternion.identity);
                d.scale = Mathf.Min(VideoWidth / Mathf.Max(0.01f, b.size.x), VideoHeight / Mathf.Max(0.01f, b.size.y));
                d.SetBounds(b);
            }
            else if (IsPenSet(prefab))
            {
                (d.role, d.label, d.elevation, d.needsReach) = (AssetRole.Pen, KnownLabel(KnownPens, prefab.name), 1.05f, true);
                (d.againstWall, d.solid, d.keepRootRotation) = (true, false, false);
            }
            else if (ImagePadKit.IsPad(prefab))
            {
                (d.role, d.label, d.onTop, d.solid) = (AssetRole.Pad, prefab.name == "imagePad" ? PadLabel : prefab.name, true, false);
                // 画面を上に向けて寝かせる。真上を向けると、パッドが縦横を見分けられずに画像が回る
                (d.yaw, d.pitch, d.keepRootRotation) = (180f, -85f, false);
            }
            else if (ImagePadKit.IsStand(prefab))
            {
                (d.role, d.label, d.onTop, d.solid) = (AssetRole.Screen, prefab.name == "imagePadStand" ? ScreenLabel : prefab.name, true, false);
                (d.yaw, d.keepRootRotation) = (180f, false);
            }
            else if (HasScript(prefab) && ClockName.IsMatch(prefab.name.Replace('_', ' ')) && WallSized(prefab))
            {
                // 文字盤が+Z側を向いている
                (d.role, d.label, d.solid) = (AssetRole.Clock, KnownLabel(KnownWallItems, prefab.name), false);
                if (d.label != prefab.name) (d.yaw, d.keepRootRotation) = (180f, false);
                if (TableClockName.IsMatch(prefab.name)) d.onTop = true;
                else (d.againstWall, d.elevation) = (true, 2f);
            }
            else if (HasScript(prefab) && BoardName.IsMatch(prefab.name.Replace('_', ' ')) && WallSized(prefab))
            {
                (d.role, d.label, d.solid) = (AssetRole.Board, KnownLabel(KnownWallItems, prefab.name), false);
                (d.againstWall, d.elevation, d.keepRootRotation) = (true, 1.5f, false);
            }
            else
            {
                Vector3 s = d.size;
                float shorter = Mathf.Min(s.x, s.z), longer = Mathf.Max(s.x, s.z);
                if (BedName.IsMatch(prefab.name.Replace('_', ' ')) && shorter > 0.7f && shorter < 3f && longer > 1.6f && longer < 4f && s.y < 3f)
                {
                    d.role = AssetRole.Bed;
                    d.againstWall = true;
                    // 枕元の向きはアセットごとに違うので、形から見分けて壁側に向ける
                    d.yaw = BedProfile.FindYaw(prefab, d.ModelRotation, d.ModelBounds);
                    d.SetBounds(Measure(prefab, d.ModelRotation));
                    d.profile = BedProfile.Of(prefab, d.ModelRotation, d.ModelBounds);
                }
            }
            Cache[prefab] = d;
            return d;
        }

        private static bool WallSized(GameObject prefab)
        {
            Vector3 s = Measure(prefab, Quaternion.identity).size;
            return Mathf.Max(s.x, s.y) > 0.05f && Mathf.Max(s.x, s.y) < 4f && s.z < 0.6f;
        }

        /// <summary>Prefabを置かずに見た目の範囲を測る。UIのパネルも含める。</summary>
        public static Bounds Measure(GameObject prefab, Quaternion rootRotation)
        {
            Transform root = prefab.transform;
            Matrix4x4 m = Matrix4x4.TRS(Vector3.zero, rootRotation, root.localScale) * root.worldToLocalMatrix;
            var b = new Bounds();
            bool any = false;
            void Add(Vector3 p)
            {
                if (any) b.Encapsulate(p);
                else (b, any) = (new Bounds(p, Vector3.zero), true);
            }
            void AddBox(Bounds box, Matrix4x4 to)
            {
                for (int i = 0; i < 8; i++)
                    Add(to.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
            }
            foreach ((Mesh mesh, Transform at) in VisibleMeshes(prefab)) AddBox(mesh.bounds, m * at.localToWorldMatrix);
            var corners = new Vector3[4];
            foreach (Graphic g in prefab.GetComponentsInChildren<Graphic>(true))
            {
                if (!g.enabled || !Visible(g.transform, root)) continue;
                g.rectTransform.GetLocalCorners(corners);
                foreach (Vector3 c in corners) Add((m * g.transform.localToWorldMatrix).MultiplyPoint3x4(c));
            }
            return any ? b : new Bounds(Vector3.up * 0.25f, Vector3.one * 0.5f);
        }

        public static IEnumerable<(Mesh mesh, Transform at)> VisibleMeshes(GameObject prefab)
        {
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !Visible(r.transform, prefab.transform)) continue;
                Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
                if (mesh != null && mesh.vertexCount > 0) yield return (mesh, r.transform);
            }
        }

        private static bool Visible(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }
    }
}
