using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.Udon;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// SamenoLabのコーヒーセット。セットの中の部品はつながっているので、丸ごと1つのPrefabとして置く。
    /// 変えるのはシーンに置いたものだけで、アセットには触れない。
    /// </summary>
    public static class CoffeeKit
    {
        private const string ManagerType = "SamenoLab.Coffee.CoffeeManager";
        private const string ColorPrefix = "Color - ";

        private static readonly (string from, string to)[] Words =
        {
            ("Amber Sunset", "アンバー"), ("Midnight Roast", "ミッドナイト"), ("Silver Steel", "シルバー"),
            ("Flat-Bottom Dripper", "平底型"), ("Cone Dripper", "円すい型"), ("Wedge Dripper", "台形型"),
        };

        public static bool IsManager(Component c) => c != null && c.GetType().FullName == ManagerType;

        /// <summary>そのまま使えるセットなら呼び名を返す。</summary>
        public static bool IsSet(GameObject prefab, out string label)
        {
            label = prefab.name == "PourOverCoffee" ? "ハンドドリップセット" : prefab.name;
            return prefab.GetComponents<Component>().Any(IsManager) && prefab.GetComponentInChildren<Renderer>() != null;
        }

        /// <summary>単体で足せるカップ。</summary>
        public static bool IsCup(string path, out string label)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            label = name == "Mug" ? "マグカップ" : name == "BrewCup" ? "カップ＆ソーサー" : null;
            return label != null && path.Contains("/SamenoLab/");
        }

        /// <summary>色ちがい。Prefabと同じフォルダーの下にある「Color - 」を集める。</summary>
        public static List<(string id, string label)> Variants(FurnitureDef set)
        {
            var list = new List<(string, string)>();
            string path = AssetDatabase.GetAssetPath(set.Source);
            if (string.IsNullOrEmpty(path) || !HasColor(set.Source)) return list;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Path.GetDirectoryName(path).Replace('\\', '/') }))
            {
                string name = Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
                if (!name.StartsWith(ColorPrefix)) continue;
                name = name.Substring(ColorPrefix.Length);
                foreach ((string from, string to) in Words) name = name.Replace(from, to);
                list.Add((InstalledAssets.Prefix + guid, Regex.Replace(name, @"\s*\((.+)\)", "・$1")));
            }
            return list.Distinct().OrderBy(v => v.Item2).ToList();
        }

        private static bool HasColor(GameObject set) => ColorPart(set.transform) != null;

        private static Transform ColorPart(Transform set) => set.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(ColorPrefix));

        /// <summary>元から入っている色。</summary>
        public static string DefaultVariant(FurnitureDef set)
        {
            Transform part = ColorPart(set.Source.transform);
            Object source = part == null ? null : PrefabUtility.GetCorrespondingObjectFromOriginalSource(part.gameObject);
            return source == null ? null : InstalledAssets.Prefix + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
        }

        /// <summary>シーンに置いたセットの、色のまとまりを差し替える。</summary>
        public static void Apply(GameObject instance, string variant)
        {
            if (string.IsNullOrEmpty(variant)) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(variant.Substring(InstalledAssets.Prefix.Length)));
            Transform old = ColorPart(instance.transform);
            if (prefab == null || old == null)
            {
                Debug.LogWarning("[Madori] 選んだ色のコーヒーセットが見つからないため、元の色で置きました。");
                return;
            }
            var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, instance.transform);
            made.transform.localPosition = old.localPosition;
            made.transform.localRotation = old.localRotation;
            made.transform.localScale = old.localScale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(made.transform);
            Object.DestroyImmediate(old.gameObject);
        }

        /// <summary>表示ボタンの位置（セットの向きが基準）。あいている横、なければ台の手前の縁に付ける。</summary>
        public static (Vector3 at, bool flat) ButtonSpot(MadoriPlan plan, Furniture set)
        {
            const float side = 0.0525f, half = 0.0375f, thick = 0.006f;
            Vector3 size = FurnitureCatalog.Def(set).size;
            Furniture table = FurnitureCatalog.Under(plan, set);
            Quaternion toSet = Quaternion.Euler(0, -set.rotation * 90f, 0);
            Vector3 center = table == null ? Vector3.zero : toSet * new Vector3(table.position.x - set.position.x, 0, table.position.y - set.position.y);
            Vector2 room = table == null ? Vector2.one * 100f : FurnitureCatalog.Footprint(table) / 2;
            if ((set.rotation & 1) == 1) room = new Vector2(room.y, room.x);
            float top = table == null ? 0f : FurnitureCatalog.Surface(table);
            foreach (int s in new[] { 1, -1 })
            {
                float x = s * (size.x / 2 + side);
                if (Mathf.Abs(x - center.x) + half > room.x) continue;
                Vector3 world = Quaternion.Inverse(toSet) * new Vector3(x, 0, 0);
                Vector2 at = set.position + new Vector2(world.x, world.z);
                var area = new Rect(at - Vector2.one * 0.06f, Vector2.one * 0.12f);
                if (plan.furniture.Any(o => o != set && o.level == set.level && FurnitureCatalog.OnTop(o) && FurnitureCatalog.Area(o).Overlaps(area))) continue;
                return (new Vector3(x, top + thick, 0), true);
            }
            if (table == null) return (new Vector3(0, thick, -size.z / 2 - 0.08f), true);
            return (new Vector3(center.x + room.x - 0.1f, top - 0.065f, center.z - room.y - thick), false);
        }

        /// <summary>持ち主のある部品。</summary>
        public static GameObject[] OwnedParts(GameObject set) =>
            set.GetComponentsInChildren<UdonBehaviour>(true).Where(u => u.SyncMethod != VRC.SDKBase.Networking.SyncType.None).Select(u => u.gameObject)
                .Concat(set.GetComponentsInChildren<VRCObjectSync>(true).Select(o => o.gameObject)).Distinct().ToArray();

        /// <summary>このツールの外で、シーンに直接置かれたセットの数。</summary>
        public static int PlacedByHand() =>
            Object.FindObjectsOfType<MonoBehaviour>(true).Count(b => IsManager(b) && b.GetComponentInParent<MadoriRoot>(true) == null);
    }
}
