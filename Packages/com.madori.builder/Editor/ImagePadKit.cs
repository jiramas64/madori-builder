using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// bironistのimagePad。手に持つパッドと、パッドを差すと画像を大画面に映すスタンド。
    /// 変えるのはシーンに置いたものだけで、アセットには触れない。
    /// </summary>
    public static class ImagePadKit
    {
        public const int Presets = 3;
        /// <summary>これより近いと、置いた時点でパッドがスタンドに吸いつく。</summary>
        public const float KeepAway = 0.35f;
        private const string PadType = "bironist.imagePad.imagePad", HolderType = "bironist.imagePad.imagePadHolder", ScreenName = "CanvasLargeScreen";
        // 画面の下端とスタンドの底の間
        private const float Gap = 0.26f;

        private static readonly (string name, string label)[] Colors =
        {
            ("imagePad", "黒（標準）"), ("imagePadBlue", "青"), ("imagePadSky", "水色"), ("imagePadGreen", "緑"),
            ("imagePadYellow", "黄"), ("imagePadRed", "赤"), ("imagePadPurple", "紫"),
        };

        // imagePadが入っていなくてもコンパイルできるよう、型の名前で見分ける
        private static UdonSharpBehaviour Find(GameObject g, string type) =>
            g.GetComponentsInChildren<UdonSharpBehaviour>(true).FirstOrDefault(b => b != null && b.GetType().FullName == type);

        public static bool IsPad(GameObject prefab) => Find(prefab, PadType) != null;
        public static bool IsStand(GameObject prefab) => Find(prefab, HolderType) != null && Screen(prefab.transform) != null;

        private static RectTransform Screen(Transform root) => root.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == ScreenName);

        // ---- 色 ----

        private static string ColorFolder(GameObject prefab)
        {
            Material m = prefab.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(x => x != null && x.name.StartsWith("imagePad"));
            return m == null ? null : Path.GetDirectoryName(AssetDatabase.GetAssetPath(m)).Replace('\\', '/');
        }

        /// <summary>同じフォルダーにある色ちがいのマテリアル。先頭が元の色。</summary>
        public static List<(string id, string label)> Variants(FurnitureDef def)
        {
            string folder = ColorFolder(def.Source);
            if (string.IsNullOrEmpty(folder)) return new List<(string, string)>();
            int Order(string name)
            {
                int i = System.Array.FindIndex(Colors, c => c.name == name);
                return i < 0 ? Colors.Length : i;
            }
            return AssetDatabase.FindAssets("t:Material", new[] { folder }).Select(g => (guid: g, name: Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))))
                .Where(m => m.name.StartsWith("imagePad")).OrderBy(m => Order(m.name)).ThenBy(m => m.name)
                .Select(m => (InstalledAssets.Prefix + m.guid, Order(m.name) < Colors.Length ? Colors[Order(m.name)].label : m.name)).ToList();
        }

        // ---- 大画面 ----

        private static float HalfHeight(FurnitureDef def, float scale)
        {
            RectTransform s = Screen(def.Source.transform);
            return s.sizeDelta.y * s.localScale.y * scale / 2;
        }

        /// <summary>大画面の中心の、床からの高さ。</summary>
        public static float ScreenCenter(MadoriPlan plan, Furniture f)
        {
            Furniture table = FurnitureCatalog.Under(plan, f);
            float half = HalfHeight(FurnitureCatalog.Def(f), FurnitureCatalog.Scale(f));
            float at = f.wallHeight > 0f ? f.wallHeight : (table != null ? FurnitureCatalog.Surface(table) : 0f) + Gap + half;
            return Mathf.Max(half, Mathf.Min(at, plan.ceilingHeight - 0.05f - half));
        }

        /// <summary>台の奥の端まで、大画面を下げられる距離。</summary>
        private static float ToBack(MadoriPlan plan, Furniture f)
        {
            Furniture table = FurnitureCatalog.Under(plan, f);
            if (table == null) return 0f;
            Rect top = FurnitureCatalog.Area(table);
            switch (f.rotation & 3)
            {
                case 0: return top.yMax - f.position.y;
                case 1: return top.xMax - f.position.x;
                case 2: return f.position.y - top.yMin;
                default: return f.position.x - top.xMin;
            }
        }

        // ---- 生成 ----

        /// <summary>シーンに置いたパッドかスタンドに、間取りで選んだ設定を入れる。</summary>
        public static void Apply(MadoriPlan plan, Furniture f, FurnitureDef def, GameObject instance)
        {
            Paint(instance, f.variant);
            if (def.role == AssetRole.Pad) SetPresets(f, Find(instance, PadType));
            else
            {
                PlaceScreen(plan, f, instance.transform);
                Set(Find(instance, HolderType), so => so.FindProperty("isHideScreen").boolValue = f.hideScreen);
            }
        }

        private static void Paint(GameObject instance, string variant)
        {
            if (string.IsNullOrEmpty(variant)) return;
            var color = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(variant.Substring(InstalledAssets.Prefix.Length)));
            if (color == null)
            {
                Debug.LogWarning("[Madori] 選んだ色のイメージパッドが見つからないため、元の色で置きました。");
                return;
            }
            foreach (MeshRenderer r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("imagePad")) continue;
                r.sharedMaterial = color;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
        }

        private static void PlaceScreen(MadoriPlan plan, Furniture f, Transform root)
        {
            // 大画面は、位置と「縦横そろえた」倍率だけを変える（配布元の説明どおり）
            RectTransform s = Screen(root);
            Vector3 at = root.InverseTransformPoint(s.position);
            // rootは手前が+Z。台の中心からのずれは、置いたときの位置合わせのぶんだけ戻す
            Vector3 center = root.parent.InverseTransformPoint(root.position);
            Vector3 back = root.localRotation * Vector3.back;
            float shift = Vector3.Dot(center - new Vector3(f.position.x, center.y, f.position.y), back);
            at.z = Mathf.Min(at.z, -(ToBack(plan, f) - shift - 0.02f));
            at.y = ScreenCenter(plan, f) - center.y;
            s.position = root.TransformPoint(at);
            s.localScale *= FurnitureCatalog.Scale(f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(s);
        }

        public static string Get(string[] values, int i) => values != null && i < values.Length && values[i] != null ? values[i] : "";

        public static string[] With(string[] values, int i, string v)
        {
            var made = Enumerable.Range(0, Presets).Select(n => Get(values, n)).ToArray();
            made[i] = v.Trim();
            return made;
        }

        public static bool IsUrl(string url) => Regex.IsMatch(url, @"^https?://\S+\.\S+");

        private static void SetPresets(Furniture f, UdonSharpBehaviour pad)
        {
            bool Used(int i) => IsUrl(Get(f.presetUrls, i));
            if (!Enumerable.Range(0, Presets).Any(Used)) return;
            Set(pad, so =>
            {
                so.FindProperty("isPreset").boolValue = true;
                for (int i = 0; i < Presets; i++)
                {
                    string title = Get(f.presetTitles, i);
                    so.FindProperty($"titlePreset{i + 1}").stringValue = title != "" ? title : $"画像{i + 1}";
                    so.FindProperty($"urlPreset{i + 1}").FindPropertyRelative("url").stringValue = Used(i) ? Get(f.presetUrls, i) : "";
                    // URLのないボタンは出さない
                    if (Used(i) || !(so.FindProperty($"buttonPreset{i + 1}").objectReferenceValue is GameObject button)) continue;
                    button.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(button);
                }
            });
        }

        private static void Set(UdonSharpBehaviour b, System.Action<SerializedObject> change)
        {
            try
            {
                var so = new SerializedObject(b);
                change(so);
                so.ApplyModifiedPropertiesWithoutUndo();
                UdonSharpEditorUtility.CopyProxyToUdon(b);
                var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
                PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                if (udon != null) PrefabUtility.RecordPrefabInstancePropertyModifications(udon);
            }
            catch (System.NullReferenceException)
            {
                // 将来の版で項目の名前が変わったとき
                Debug.LogWarning("[Madori] このイメージパッドには設定を入れられませんでした。シーンに置いたものを選び、Inspectorで設定してください。");
            }
        }
    }
}
