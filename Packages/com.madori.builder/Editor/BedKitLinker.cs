using System;
using System.Collections.Generic;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// 置いたSleepKit2を、シーンの共通設定と動画プレイヤーにつなぐ。
    /// SleepKit2にも自動でつなぐ仕組みがあるが、家の作り直しや、YamaPlayerがない環境では働かないため補う。
    /// 変えるのはシーンに置いたものだけで、キットのPrefabやスクリプトには触れない。
    /// </summary>
    public static class BedKitLinker
    {
        public static void Link(GameObject kit)
        {
            MonoBehaviour[] parts = kit.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null).ToArray();
            MonoBehaviour[] scene = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true).Where(b => b != null && b.gameObject.scene == kit.scene).ToArray();

            // 初回はシーンの保存時にキット自身が作るので、既にあるときだけつなぐ
            MonoBehaviour settings = scene.FirstOrDefault(b => b.GetType().Name == "SleepKitSettingsManager");
            if (settings != null)
                foreach (MonoBehaviour b in parts.Where(b => b.GetType().Name == "AlarmManager" || b.GetType().Name == "NightModeManager"))
                    Set(b, "settingsManager", settings);

            MonoBehaviour core = Nearest(scene, "JLChnToZ.VRC.VVMW.Core", kit), handler = Nearest(scene, "JLChnToZ.VRC.VVMW.FrontendHandler", kit);
            MonoBehaviour ui = parts.FirstOrDefault(b => b.GetType().FullName == "JLChnToZ.VRC.VVMW.UIHandler");
            bool vizvid = core != null && ui != null;
            if (vizvid)
            {
                Set(ui, "core", core);
                if (handler != null) Set(ui, "handler", handler);
            }
            foreach (MonoBehaviour d in parts.Where(b => b.GetType().Name == "VVMWCoreDetector"))
            {
                if (ui != null) Set(d, "uiHandler", ui);
                Show(d, vizvid);
            }

            bool yama = scene.Any(b => b.GetType().FullName == "Yamadev.YamaStream.Script.YamaPlayer");
            foreach (MonoBehaviour d in parts.Where(b => b.GetType().Name == "YamaPlayerDetector"))
            {
                Show(d, yama);
                // YamaPlayerがないと保存のたびに例外で止まり、VizVidとの連携まで止めてしまう
                if (!yama) UnityEngine.Object.DestroyImmediate(d);
            }
        }

        private static MonoBehaviour Nearest(IEnumerable<MonoBehaviour> scene, string type, GameObject kit) =>
            scene.Where(b => b.GetType().FullName == type && !b.transform.IsChildOf(kit.transform))
                .OrderBy(b => Vector3.Distance(b.transform.position, kit.transform.position)).FirstOrDefault();

        private static void Set(MonoBehaviour target, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null || p.propertyType != SerializedPropertyType.ObjectReference)
            {
                Debug.LogWarning($"[Madori] {target.GetType().Name}に「{field}」がないため、ベッドキットをつなげませんでした。キットの版が違う可能性があります。");
                return;
            }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (target is UdonSharpBehaviour u) UdonSharpEditorUtility.CopyProxyToUdon(u);
        }

        /// <summary>検出器に登録されたメニューを、表示するか、ビルドから外す。</summary>
        private static void Show(MonoBehaviour detector, bool on)
        {
            var so = new SerializedObject(detector);
            foreach (GameObject g in Targets(so, "activeStateTargets")) g.SetActive(on);
            foreach (GameObject g in Targets(so, "editorOnlyTagTargets")) g.tag = on ? "Untagged" : "EditorOnly";
        }

        private static IEnumerable<GameObject> Targets(SerializedObject so, string list)
        {
            SerializedProperty p = so.FindProperty(list);
            for (int i = 0; p != null && i < p.arraySize; i++)
                if (p.GetArrayElementAtIndex(i).objectReferenceValue is GameObject g) yield return g;
        }
    }
}
