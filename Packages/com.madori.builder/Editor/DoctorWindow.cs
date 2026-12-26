using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace MadoriBuilder.EditorTools
{
    /// <summary>重さの診断の結果を出すウィンドウ。</summary>
    public class DoctorWindow : EditorWindow
    {
        private ScrollView results;
        private Label summary;

        [MenuItem("Tools/間取りビルダー 重さの診断")]
        public static void Open()
        {
            var w = GetWindow<DoctorWindow>("重さの診断");
            w.minSize = new Vector2(380, 320);
            w.Refresh();
        }

        /// <summary>開いていれば、調べ直す。</summary>
        public static void RefreshOpen()
        {
            foreach (DoctorWindow w in Resources.FindObjectsOfTypeAll<DoctorWindow>()) w.Refresh();
        }

        private void OnEnable()
        {
            Lightmapping.bakeCompleted += Refresh;
            EditorSceneManager.activeSceneChangedInEditMode += OnScene;
        }

        private void OnDisable()
        {
            Lightmapping.bakeCompleted -= Refresh;
            EditorSceneManager.activeSceneChangedInEditMode -= OnScene;
        }

        private void OnScene(Scene a, Scene b) => Refresh();

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            var bar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0, paddingLeft = 8, paddingRight = 8, paddingTop = 6, paddingBottom = 6 } };
            bar.Add(summary = new Label { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal, unityFontStyleAndWeight = FontStyle.Bold } });
            bar.Add(new Button(Refresh) { text = "調べ直す", style = { height = 24, flexShrink = 0 } });
            rootVisualElement.Add(bar);
            rootVisualElement.Add(results = new ScrollView { style = { flexGrow = 1, paddingLeft = 8, paddingRight = 8 } });
            rootVisualElement.Add(new Label("はじめに見えている物だけを数えた目安です。実際の重さは、VRChatで確かめてください。")
                { style = { whiteSpace = WhiteSpace.Normal, flexShrink = 0, paddingLeft = 8, paddingRight = 8, paddingTop = 4, paddingBottom = 6 } });
            Refresh();
        }

        public void Refresh()
        {
            if (results == null) return;
            results.Clear();
            if (EditorApplication.isPlaying)
            {
                summary.text = "再生を止めてから調べてください";
                return;
            }
            List<WorldDoctor.Finding> all = WorldDoctor.Check(SceneManager.GetActiveScene(), () => MadoriWindow.BakeScene(this), _ => MadoriWindow.RefreshOpen());
            int bad = all.Count(f => f.level != WorldDoctor.Level.Good);
            summary.text = bad == 0 ? "気になる所はありません" : $"気になる所が{bad}つあります";
            foreach (WorldDoctor.Finding f in all) results.Add(Row(f));
        }

        private VisualElement Row(WorldDoctor.Finding f)
        {
            bool good = f.level == WorldDoctor.Level.Good;
            Color color = good ? new Color(0.35f, 0.7f, 0.4f) : f.level == WorldDoctor.Level.Heavy ? new Color(0.9f, 0.35f, 0.3f) : new Color(0.95f, 0.7f, 0.2f);
            var box = new VisualElement { style = { borderLeftWidth = 4, borderLeftColor = color, paddingLeft = 8, paddingTop = 3, paddingBottom = 3, marginBottom = good ? 4 : 10 } };
            string mark = good ? "良好" : f.level == WorldDoctor.Level.Heavy ? "重い" : f.todo ? "未実行" : "注意";
            box.Add(new Label($"{mark}　{f.title}") { style = { whiteSpace = WhiteSpace.Normal, unityFontStyleAndWeight = good ? FontStyle.Normal : FontStyle.Bold } });
            if (!string.IsNullOrEmpty(f.detail)) box.Add(new Label(f.detail) { style = { whiteSpace = WhiteSpace.Normal, marginTop = 2 } });
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            if (!good && f.targets.Length > 0)
                buttons.Add(new Button(() =>
                {
                    Selection.objects = f.targets;
                    EditorGUIUtility.PingObject(f.targets[0]);
                }) { text = "場所を見る" });
            if (!good && f.fixLabel != null)
                buttons.Add(new Button(() =>
                {
                    f.fix();
                    Refresh();
                }) { text = f.fixLabel });
            if (buttons.childCount > 0) box.Add(buttons);
            return box;
        }
    }
}
