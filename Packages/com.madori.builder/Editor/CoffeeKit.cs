using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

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

        /// <summary>このツールの外で、シーンに直接置かれたセットの数。</summary>
        public static int PlacedByHand() =>
            Object.FindObjectsOfType<MonoBehaviour>(true).Count(b => IsManager(b) && b.GetComponentInParent<MadoriRoot>(true) == null);
    }
}
