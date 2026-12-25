using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>
    /// 既定マテリアルを Assets/MadoriBuilder/Materials に一度だけ作る。
    /// 以後は上書きしないので、ここの色やテクスチャを変えれば家全体に反映される。
    /// </summary>
    public static class MaterialLibrary
    {
        public const string Root = "Assets/MadoriBuilder";
        private const string PcShader = "Standard";
        private const string QuestShader = "VRChat/Mobile/Standard Lite";

        private class Def
        {
            public string texture;
            public float meters = 1f;
            public Color color = Color.white;
            public float smooth = 0.1f;
            public float metallic;
            public float emission;
            public bool transparent;
        }

        private static readonly Dictionary<string, Def> Defs = new Dictionary<string, Def>
        {
            ["Floor_WoodLight"] = D("Planks", 2f, "C99E6B", 0.4f),
            ["Floor_WoodDark"] = D("Planks", 2f, "7A5236", 0.4f),
            ["Floor_Tatami"] = D("Tatami", 1.8f, "FFFFFF", 0.05f),
            ["Floor_Tile"] = D("Tiles", 1f, "DCE3E4", 0.6f),
            ["Floor_Carpet"] = D("Fabric", 0.5f, "A79C93", 0f),
            ["Floor_Concrete"] = D("Plaster", 2f, "9A9895", 0.25f),
            ["Floor_Deck"] = D("Planks", 2f, "9B7E63", 0.1f),
            ["Wall_White"] = D("Plaster", 2f, "F1EEE8", 0.02f),
            ["Wall_Beige"] = D("Plaster", 2f, "E0D2BC", 0.02f),
            ["Wall_Gray"] = D("Plaster", 2f, "AEB0B2", 0.02f),
            ["Wall_Navy"] = D("Plaster", 2f, "3C4A63", 0.02f),
            ["Wall_Green"] = D("Plaster", 2f, "8A9B84", 0.02f),
            ["Wall_Wood"] = D("Planks", 2f, "B98F62", 0.2f),
            ["Wall_Tile"] = D("Tiles", 1f, "EEF3F4", 0.6f),
            ["Wall_Foam"] = D("Foam", 1f, "5A5D66", 0f),
            ["Exterior"] = D("Plaster", 2f, "DAD5CC", 0.02f),
            ["Ceiling"] = D("Plaster", 2f, "F5F3EF", 0f),
            ["Trim"] = D(null, 1f, "F4F1EC", 0.25f),
            ["WoodLight"] = D("Grain", 1f, "C79A67", 0.3f),
            ["WoodDark"] = D("Grain", 1f, "6B4830", 0.35f),
            ["White"] = D(null, 1f, "EFEFEC", 0.45f),
            ["Ceramic"] = D(null, 1f, "F6F7F7", 0.8f),
            ["Black"] = D(null, 1f, "1D1E20", 0.6f),
            ["Metal"] = D(null, 1f, "B9BCBF", 0.65f, 0.85f),
            ["FabricGray"] = D("Fabric", 0.4f, "8C9096", 0f),
            ["FabricBlue"] = D("Fabric", 0.4f, "5F7695", 0f),
            ["FabricWhite"] = D("Fabric", 0.4f, "ECE9E3", 0f),
            ["FabricRug"] = D("Fabric", 0.4f, "C9B79E", 0f),
            ["Leaf"] = D("Fabric", 0.6f, "5C8450", 0.1f),
            ["Pot"] = D("Plaster", 1f, "C9C2B8", 0.1f),
            ["Water"] = D(null, 1f, "8FC6D2", 0.9f),
            ["MirrorOff"] = D(null, 1f, "55606A", 0.85f, 0.4f),
            ["Grass"] = D("Fabric", 3f, "7C9560", 0f),
            ["LampOff"] = D(null, 1f, "E8E6E0", 0.2f),
            ["LampOn"] = new Def { color = Hex("FFF6E3"), emission = 1.3f },
            ["LockOn"] = new Def { color = Hex("D8483C"), smooth = 0.3f, emission = 0.35f },
            ["LockOff"] = new Def { color = Hex("3FA66A"), smooth = 0.3f, emission = 0.35f },
            ["Glass"] = new Def { color = new Color(0.8f, 0.92f, 0.96f, 0.16f), smooth = 0.9f, transparent = true },
        };

        private static Def D(string tex, float meters, string hex, float smooth, float metallic = 0f) =>
            new Def { texture = tex, meters = meters, color = Hex(hex), smooth = smooth, metallic = metallic };

        private static Color Hex(string s)
        {
            ColorUtility.TryParseHtmlString("#" + s, out Color c);
            return c;
        }

        public static Color ColorOf(string key) => Defs[key].color;
        public static Material Floor(Room r) => r.floorOverride != null ? r.floorOverride : Get("Floor_" + r.floor);
        public static Material Wall(Room r) => r.wallOverride != null ? r.wallOverride : Get("Wall_" + r.wall);

        public static Material Get(string key)
        {
            string path = $"{Root}/Materials/{key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;

            Def d = Defs[key];
            EnsureFolder($"{Root}/Materials");
            m = new Material(Shader.Find(PcShader)) { name = key, color = d.color };
            m.SetFloat("_Glossiness", d.smooth);
            m.SetFloat("_Metallic", d.metallic);
            if (d.texture != null)
            {
                m.mainTexture = Texture(d.texture);
                m.mainTextureScale = Vector2.one / d.meters;
            }
            if (d.emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", d.color * d.emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (d.transparent)
            {
                m.SetFloat("_Mode", 3f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = 3000;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>同梱モデルのマテリアルを Assets 側に写して使う。色などを変えても、再生成やツールの更新で消えない。</summary>
        public static Material Local(Material source, TargetPlatform platform)
        {
            if (source == null || !source.name.StartsWith("CC0_")) return source;
            string path = $"{Root}/Materials/{source.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                EnsureFolder($"{Root}/Materials");
                m = new Material(source);
                AssetDatabase.CreateAsset(m, path);
            }
            Shader pc = Shader.Find(PcShader), quest = Shader.Find(QuestShader);
            if (quest == null || m.renderQueue >= 3000) return m;
            Shader from = platform == TargetPlatform.PC ? quest : pc;
            if (m.shader != from) return m;
            m.shader = platform == TargetPlatform.PC ? pc : quest;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>既定シェーダーのままのマテリアルだけを、対象プラットフォーム用に切り替える。</summary>
        public static void ApplyPlatform(TargetPlatform platform)
        {
            Shader pc = Shader.Find(PcShader), quest = Shader.Find(QuestShader);
            if (quest == null)
            {
                if (platform == TargetPlatform.PCAndQuest)
                    Debug.LogWarning($"[Madori] シェーダー「{QuestShader}」が見つからないため、Standardのまま生成します。");
                return;
            }
            Shader from = platform == TargetPlatform.PC ? quest : pc;
            Shader to = platform == TargetPlatform.PC ? pc : quest;
            foreach (KeyValuePair<string, Def> kv in Defs)
            {
                if (kv.Value.transparent) continue;
                Material m = Get(kv.Key);
                if (m.shader != from) continue;
                m.shader = to;
                EditorUtility.SetDirty(m);
            }
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static Texture2D Texture(string name)
        {
            string path = $"{Root}/Textures/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int n = 512;
            Func<float, float, Color> f = Pattern(name);
            var pixels = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                pixels[y * n + x] = f((x + 0.5f) / n, (y + 0.5f) / n);
            var t = new Texture2D(n, n, TextureFormat.RGB24, false);
            t.SetPixels(pixels);
            EnsureFolder($"{Root}/Textures");
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.maxTextureSize = n;
            importer.anisoLevel = 8;
            importer.streamingMipmaps = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Func<float, float, Color> Pattern(string name)
        {
            switch (name)
            {
                case "Planks": return Planks;
                case "Tatami": return Tatami;
                case "Tiles":
                    return (u, v) =>
                    {
                        float cu = Mathf.Repeat(u * 4f, 1f), cv = Mathf.Repeat(v * 4f, 1f);
                        float edge = Mathf.Min(Mathf.Min(cu, 1f - cu), Mathf.Min(cv, 1f - cv));
                        float tone = 0.94f + 0.06f * Hash((int)(u * 4f), (int)(v * 4f));
                        return Gray(edge < 0.018f ? 0.68f : tone);
                    };
                case "Foam":
                    return (u, v) =>
                    {
                        // 縦横の山を市松に並べた吸音材
                        float cu = Mathf.Repeat(u * 4f, 1f), cv = Mathf.Repeat(v * 4f, 1f);
                        float along = ((int)(u * 4f) + (int)(v * 4f)) % 2 == 0 ? cu : cv;
                        float edge = Mathf.Min(Mathf.Min(cu, 1f - cu), Mathf.Min(cv, 1f - cv));
                        return Gray(edge < 0.012f ? 0.45f : 0.62f + 0.38f * Mathf.Abs(Mathf.Repeat(along * 4f, 1f) * 2f - 1f));
                    };
                case "Grain": return (u, v) => Gray(0.86f + 0.14f * Noise(u, v, 4, 64) - 0.06f * Noise(u, v, 2, 128));
                case "Fabric":
                    return (u, v) => Gray(0.80f + 0.10f * Mathf.Sin(u * 128f * Mathf.PI) * Mathf.Sin(v * 128f * Mathf.PI)
                                          + 0.14f * (Noise(u, v, 64, 64) - 0.5f) + 0.06f);
                default: return (u, v) => Gray(0.95f + 0.05f * Noise(u, v, 8, 8) - 0.04f * Noise(u, v, 96, 96));
            }
        }

        private static Color Planks(float u, float v)
        {
            const int rows = 16;
            int row = Mathf.Min((int)(v * rows), rows - 1);
            float along = Mathf.Repeat(u * 2f + Hash(row, 7) * 2f, 2f);
            int plank = (int)along;
            float fv = Mathf.Repeat(v * rows, 1f), fu = Mathf.Repeat(along, 1f);
            float tone = 0.80f + 0.20f * Hash(row * 3 + 1, plank);
            float grain = 0.12f * (Noise(u, v, 6, 128) - 0.5f) + 0.06f * (Noise(u, v, 16, 256) - 0.5f);
            bool gap = fv < 0.035f || fu < 0.003f;
            return Gray(gap ? tone * 0.55f : tone + grain);
        }

        private static Color Tatami(float u, float v)
        {
            float cu = Mathf.Repeat(u * 2f, 1f);
            if (Mathf.Min(cu, 1f - cu) < 0.032f) return new Color(0.22f, 0.29f, 0.20f);
            if (v < 0.004f) return new Color(0.45f, 0.46f, 0.30f);
            float weave = 0.05f * Mathf.Sin(v * 256f * Mathf.PI) + 0.08f * (Noise(u, v, 128, 24) - 0.5f);
            return new Color(0.72f + weave, 0.73f + weave, 0.48f + weave);
        }

        private static Color Gray(float g) => new Color(g, g, g);

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        /// <summary>継ぎ目なく並ぶ値ノイズ。</summary>
        private static float Noise(float u, float v, int px, int py)
        {
            float x = u * px, y = v * py;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0, 1, x - x0), fy = Mathf.SmoothStep(0, 1, y - y0);
            float H(int a, int b) => Hash((a % px + px) % px + px * 31, (b % py + py) % py);
            return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx), fy);
        }
    }
}
