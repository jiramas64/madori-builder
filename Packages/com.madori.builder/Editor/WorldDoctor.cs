using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.SDKBase;
using VRC.Udon;
using Object = UnityEngine.Object;

namespace MadoriBuilder.EditorTools
{
    /// <summary>見えない部屋を描かないための計算（オクルージョンカリング）。</summary>
    public static class Occlusion
    {
        // 部屋の壁1枚でも隠す側として数え、ドアや窓のすき間はふさがない大きさ
        private const float Occluder = 1f, Hole = 0.1f;

        /// <summary>シーンに計算の結果があるか。容量のAPIは描くまで0を返すので、保存されたファイルで見る。</summary>
        public static bool Ready(Scene scene) => !string.IsNullOrEmpty(scene.path)
            && AssetDatabase.GetDependencies(scene.path, false).Any(p => Path.GetFileName(p) == "OcclusionCullingData.asset" && File.Exists(p));

        /// <summary>計算して、シーンを保存する。先に保存済みのシーンであること。</summary>
        public static bool Compute(Scene scene)
        {
            // 自分で決めた値があれば、そのまま使う
            if (Mathf.Approximately(StaticOcclusionCulling.smallestOccluder, 5f) && Mathf.Approximately(StaticOcclusionCulling.smallestHole, 0.25f))
            {
                StaticOcclusionCulling.smallestOccluder = Occluder;
                StaticOcclusionCulling.smallestHole = Hole;
            }
            return StaticOcclusionCulling.Compute() && EditorSceneManager.SaveScene(scene);
        }
    }

    /// <summary>シーンの重い原因を調べる。アセットの中身は書き換えない。</summary>
    public static class WorldDoctor
    {
        public enum Level { Good, Care, Heavy }

        public class Finding
        {
            public Level level;
            public string title, detail, fixLabel;
            public Object[] targets = new Object[0];
            public Action fix;
            /// <summary>生成したあとに、これからする作業。重さの数には入れない。</summary>
            public bool todo;
        }

        private const string House = "間取りビルダーの家";

        public static List<Finding> Check(Scene scene, Action bake, Action<MadoriPlan> planChanged)
        {
            var list = new List<Finding>();
            GameObject[] roots = scene.GetRootGameObjects();
            T[] All<T>() where T : Component => roots.SelectMany(g => g.GetComponentsInChildren<T>()).Where(c => c.gameObject.activeInHierarchy && !EditorOnly(c.transform)).ToArray();
            var home = roots.SelectMany(g => g.GetComponentsInChildren<MadoriRoot>(true)).FirstOrDefault();
            var plan = home != null ? home.plan as MadoriPlan : null;
            bool quest = plan != null && plan.platform == TargetPlatform.PCAndQuest;
            Renderer[] renderers = All<Renderer>().Where(r => r.enabled).ToArray();

            if (home != null) Prepared(list, scene, home, bake);
            Lights(list, All<Light>(), home, plan, planChanged);
            Cameras(list, All<VRC_MirrorReflection>(), All<Camera>(), All<ReflectionProbe>());
            Scripts(list, All<UdonBehaviour>());
            Triangles(list, renderers, quest);
            Textures(list, renderers, quest);
            return list.OrderByDescending(f => f.level).ThenByDescending(f => f.todo).ToList();
        }

        private static void Prepared(List<Finding> list, Scene scene, MadoriRoot home, Action bake)
        {
            bool lit = home.GetComponentsInChildren<MeshRenderer>().Any(r => r.lightmapIndex >= 0 && r.lightmapIndex < LightmapSettings.lightmaps.Length);
            list.Add(lit
                ? new Finding { title = "ライトは焼き込み済みです" }
                : new Finding
                {
                    level = Level.Care, todo = true, title = "ライトをまだ焼いていません",
                    detail = "生成し直すと、前の焼き込みは使えなくなります。ベイクすると、見えない部屋の計算も一緒にします。", fixLabel = "ライトをベイク", fix = bake
                });
            if (Occlusion.Ready(scene)) list.Add(new Finding { title = "壁の向こうで見えない部屋は描きません" });
            else
                list.Add(new Finding
                {
                    level = Level.Care, todo = true, title = "壁の向こうの部屋まで描いています",
                    detail = "見えない部屋を描かないための計算が、まだです。見た目は変わりません。計算のあと、シーンを保存します。", fixLabel = "計算する",
                    fix = () =>
                    {
                        if (EditorSceneManager.SaveScene(scene)) Occlusion.Compute(scene);
                    }
                });
        }

        private static void Lights(List<Finding> list, Light[] all, MadoriRoot home, MadoriPlan plan, Action<MadoriPlan> planChanged)
        {
            Light[] live = all.Where(l => l.enabled && l.lightmapBakeType != LightmapBakeType.Baked && l.shadows != LightShadows.None).ToArray();
            if (live.Length == 0)
            {
                list.Add(new Finding { title = "影をその場で計算する照明はありません" });
                return;
            }
            Light[] own = live.Where(l => home != null && l.transform.IsChildOf(home.transform)).ToArray(), other = live.Except(own).ToArray();
            // 点光源の影は6方向ぶん描くので、数がそのまま重さになる
            int most = Most(home, own.Length);
            if (own.Length > 0)
                list.Add(new Finding
                {
                    level = most >= 8 ? Level.Heavy : most >= 4 ? Level.Care : Level.Good, targets = Objects(own),
                    title = most < own.Length ? $"影つきの照明が、家の中で最大{most}個点きます（全部で{own.Length}個）" : $"影つきの照明が、はじめから{own.Length}個点いています",
                    detail = "スイッチで切り替える照明です。「焼き込みのみ」にすると軽くなりますが、照明のスイッチはなくなります。変えたあとは、もう一度生成とベイクをしてください。",
                    fixLabel = plan != null && plan.EffectiveLightMode == LightMode.Switchable ? "焼き込みのみにする" : null,
                    fix = () =>
                    {
                        Undo.RecordObject(plan, "照明を焼き込みのみにする");
                        plan.lightMode = LightMode.Baked;
                        EditorUtility.SetDirty(plan);
                        planChanged?.Invoke(plan);
                    }
                });
            if (other.Length > 0)
                list.Add(new Finding
                {
                    level = other.Length >= 4 ? Level.Heavy : Level.Care, targets = Objects(other),
                    title = $"自分で足した影つきの照明が{other.Length}個あります",
                    detail = $"{Names(other)}。動かない照明は、LightのModeをBakedにすると軽くなります。影が要らなければ、Shadow TypeをNo Shadowsにしてください。"
                });
        }

        /// <summary>見えない部屋の照明を止めたうえで、家の中で同時に点く数。</summary>
        private static int Most(MadoriRoot home, int all)
        {
            var s = home != null ? home.GetComponentInChildren<MadoriSettings>() : null;
            if (s == null || !s.saveLights || s.lights.Length == 0) return all;
            return Enumerable.Range(0, s.mins.Length).Max(r => s._Wanted(r).Count(on => on));
        }

        private static void Cameras(List<Finding> list, VRC_MirrorReflection[] mirrors, Camera[] cameras, ReflectionProbe[] probes)
        {
            mirrors = mirrors.Where(m => m.enabled).ToArray();
            if (mirrors.Length == 0) list.Add(new Finding { title = "はじめから映っているミラーはありません" });
            else
                list.Add(new Finding
                {
                    level = mirrors.Length > 1 ? Level.Heavy : Level.Care, targets = Objects(mirrors),
                    title = $"はじめから映っているミラーが{mirrors.Length}枚あります",
                    detail = $"{Names(mirrors)}。鏡に写る分を、もう一度描きます。はじめは消しておき、ボタンで出すようにすると軽くなります。"
                });
            cameras = cameras.Where(c => c.enabled && c.targetTexture != null).ToArray();
            if (cameras.Length > 0)
                list.Add(new Finding
                {
                    level = Level.Care, targets = Objects(cameras), title = $"映像を撮り続けるカメラが{cameras.Length}台あります",
                    detail = $"{Names(cameras)}。使わない間は止めておくと軽くなります。止め方は、そのアセットの説明を見てください。"
                });
            probes = probes.Where(p => p.enabled && p.mode == ReflectionProbeMode.Realtime && p.refreshMode == ReflectionProbeRefreshMode.EveryFrame).ToArray();
            if (probes.Length > 0)
                list.Add(new Finding
                {
                    level = Level.Heavy, targets = Objects(probes), title = $"毎フレーム描き直す反射が{probes.Length}個あります",
                    detail = $"{Names(probes)}。Reflection ProbeのTypeをBakedにすると軽くなります。"
                });
        }

        private static void Scripts(List<Finding> list, UdonBehaviour[] all)
        {
            var many = all.Where(u => u.enabled).GroupBy(u => Owner(u.gameObject)).Where(g => g.Count() >= 100).OrderByDescending(g => g.Count()).ToArray();
            if (many.Length == 0) list.Add(new Finding { title = "スクリプトが極端に多いアセットはありません" });
            foreach (var g in many)
            {
                bool coffee = InstalledAssets.Coffees.Any(d => d.Source != null && PrefabUtility.GetCorrespondingObjectFromOriginalSource(g.Key) == PrefabUtility.GetCorrespondingObjectFromOriginalSource(d.Source));
                list.Add(new Finding
                {
                    level = g.Count() >= 200 ? Level.Heavy : Level.Care, targets = new Object[] { g.Key },
                    title = $"{Name(g.Key)}：スクリプトが{g.Count()}個あります",
                    detail = coffee
                        ? "間取り図でセットを選び、「はじめは隠しておく（軽い）」を入れて生成し直すと、使うときだけ動きます。"
                        : "使わないときは丸ごと非表示にできると軽くなります。中身を書き換えると壊れることがあるので、そのアセットの説明を見てください。"
                });
            }
        }

        private static void Triangles(List<Finding> list, Renderer[] renderers, bool quest)
        {
            long care = quest ? 100_000 : 1_000_000;
            var by = renderers.GroupBy(r => Owner(r.gameObject)).Select(g => (go: g.Key, n: g.Sum(Count))).Where(x => x.n > 0).OrderByDescending(x => x.n).ToArray();
            long total = by.Sum(x => x.n);
            list.Add(new Finding
            {
                level = total >= care * 3 ? Level.Heavy : total >= care ? Level.Care : Level.Good,
                targets = by.Take(3).Select(x => (Object)x.go).ToArray(), title = $"ポリゴン数の合計：{Short(total)}",
                detail = $"{(quest ? "Quest対応" : "PC")}では{Short(care)}を目安にしています。多い順に、{string.Join("、", by.Take(3).Select(x => $"{Name(x.go)}（{Short(x.n)}）"))}。"
            });
        }

        private static long Count(Renderer r)
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            long n = 0;
            for (int i = 0; m != null && i < m.subMeshCount; i++)
                if (m.GetTopology(i) == MeshTopology.Triangles) n += m.GetIndexCount(i) / 3;
            return n;
        }

        private static void Textures(List<Finding> list, Renderer[] renderers, bool quest)
        {
            var used = new HashSet<Texture>();
            foreach (Material m in renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct())
                foreach (string p in m.GetTexturePropertyNames())
                    if (m.GetTexture(p) is Texture t && AssetDatabase.Contains(t)) used.Add(t);
            foreach (LightmapData d in LightmapSettings.lightmaps)
                if (d.lightmapColor != null) used.Add(d.lightmapColor);
            var by = used.Select(t => (t, n: Bytes(t))).OrderByDescending(x => x.n).ToArray();
            long total = by.Sum(x => x.n), care = (quest ? 128L : 512L) << 20;
            list.Add(new Finding
            {
                level = total >= care * 2 ? Level.Heavy : total >= care ? Level.Care : Level.Good,
                targets = by.Take(3).Select(x => (Object)x.t).ToArray(), title = $"画像の容量（読み込み後）：約{total / 1048576f:0.#}MB",
                detail = $"{care >> 20}MBを目安にしています。" + (by.Length == 0 ? "" : $"大きい順に、{string.Join("、", by.Take(3).Select(x => $"{x.t.name}（{x.n / 1048576f:0.#}MB）"))}。")
                    + (total >= care ? "画像を選び、Max Sizeを下げるか圧縮すると減ります。" : "")
            });
        }

        private static long Bytes(Texture t)
        {
            uint w = GraphicsFormatUtility.GetBlockWidth(t.graphicsFormat), h = GraphicsFormatUtility.GetBlockHeight(t.graphicsFormat);
            if (w == 0 || h == 0) return 0;
            long blocks = (t.width + w - 1) / w * ((t.height + h - 1) / h);
            long n = blocks * GraphicsFormatUtility.GetBlockSize(t.graphicsFormat) * (t.dimension == TextureDimension.Cube ? 6 : 1);
            return t.mipmapCount > 1 ? n * 4 / 3 : n;
        }

        // ---- 名前 ----

        private static bool EditorOnly(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.CompareTag("EditorOnly")) return true;
            return false;
        }

        /// <summary>どのアセットの一部か。家の部品は、家としてまとめる。</summary>
        private static GameObject Owner(GameObject go)
        {
            GameObject prefab = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (prefab != null) return prefab;
            var home = go.GetComponentInParent<MadoriRoot>(true);
            return home != null ? home.gameObject : go.transform.root.gameObject;
        }

        private static string Name(GameObject go) => go.GetComponent<MadoriRoot>() != null ? House : go.name;

        private static string Names(IEnumerable<Component> all)
        {
            string[] names = all.Select(c => Name(Owner(c.gameObject))).Distinct().ToArray();
            return string.Join("、", names.Take(3)) + (names.Length > 3 ? $"など{names.Length}種類" : "");
        }

        private static Object[] Objects(IEnumerable<Component> all) => all.Select(c => (Object)c.gameObject).ToArray();

        private static string Short(long n) => n >= 10000 ? $"{n / 10000f:0.#}万" : n.ToString();
    }
}
