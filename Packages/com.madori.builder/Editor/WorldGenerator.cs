using System.Collections.Generic;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;

namespace MadoriBuilder.EditorTools
{
    /// <summary>間取り図から、開いているシーンにワールドを組み立てる。</summary>
    public class WorldGenerator
    {
        private const string RootName = "MadoriHome（自動生成）";
        private const string SpawnName = "MadoriSpawn";
        private const string WorldPrefab = "Packages/com.vrchat.worlds/Samples/UdonExampleScene/Prefabs/VRCWorld.prefab";
        private const string MirrorPrefab = "Packages/com.vrchat.worlds/Samples/UdonExampleScene/Prefabs/VRCMirror.prefab";
        private const StaticEditorFlags Fixed = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

        private readonly MadoriPlan plan;
        private readonly WallTopology[] topos;
        private readonly List<(AudioSource source, int room)> speakers = new List<(AudioSource, int)>();
        private readonly Transform root;
        private readonly List<GameObject> bedKits = new List<GameObject>();
        private readonly List<(Transform at, Vector3 size)> settingPanels = new List<(Transform, Vector3)>();
        private readonly List<(MadoriDoor door, int a, int b)> doors = new List<(MadoriDoor, int, int)>();
        /// <summary>スイッチで切り替える照明と、その明かりが届く部屋。</summary>
        private readonly List<(Light light, int[] rooms)> liveLights = new List<(Light, int[])>();
        private readonly Dictionary<string, (Mesh mesh, Material[] mats, List<Vector3> seats)> shapes =
            new Dictionary<string, (Mesh, Material[], List<Vector3>)>();

        public static GameObject Generate(MadoriPlan plan)
        {
            if (plan.rooms.Count == 0) return null;
            // 古い家を消す前に確かめる（途中で失敗すると家がなくなるため）
            if (!EnsureUdonCompiled())
                throw new System.InvalidOperationException("Udonスクリプトの準備ができていません。Consoleのエラーを直してから、もう一度生成してください。");
            MaterialLibrary.ApplyPlatform(plan.platform);

            Scene scene = SceneManager.GetActiveScene();
            foreach (MadoriRoot old in Object.FindObjectsOfType<MadoriRoot>(true))
                if (old.gameObject.scene == scene) Object.DestroyImmediate(old.gameObject);

            var go = new GameObject(RootName);
            go.AddComponent<MadoriRoot>().plan = plan;
            new WorldGenerator(plan, go.transform).Build();
            // 前の間取りの計算が残っていると、なくなった壁の向こうが消えて見える
            StaticOcclusionCulling.Clear();
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            return go;
        }

        private static readonly System.Type[] UdonTypes = { typeof(MadoriLightSwitch), typeof(MadoriLocalToggle), typeof(MadoriSeat), typeof(MadoriAcoustics), typeof(MadoriDoor),
            typeof(MadoriClock), typeof(MadoriInfoBoard), typeof(MadoriDoorLock), typeof(MadoriPropToggle),
            typeof(MadoriSettings), typeof(MadoriSettingButton) };

        private static bool UdonReady() => UdonTypes.All(t =>
        {
            var p = UdonSharpEditorUtility.GetUdonSharpProgramAsset(t);
            // 導入した直後は、版の印だけがあって、プログラムの中身が空のことがある
            return p != null && p.CompiledVersion >= UdonSharp.UdonSharpProgramVersion.CurrentVersion
                && p.SerializedProgramAsset != null && p.SerializedProgramAsset.RetrieveProgram() != null;
        });

        private static bool EnsureUdonCompiled()
        {
            if (!UdonReady()) UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            return UdonReady();
        }

        private WorldGenerator(MadoriPlan plan, Transform root)
        {
            this.plan = plan;
            this.root = root;
            topos = WallTopology.All(plan);
        }

        private bool Switchable => plan.EffectiveLightMode == LightMode.Switchable;

        private void Build()
        {
            LightingSettings lighting = Lighting();
            MeshBuilder.TexelsPerMeter = lighting.lightmapResolution;
            Lightmapping.lightingSettings = lighting;
            BuildShell();
            BuildBarriers();
            Transform furniture = Child(root, "家具");
            Transform[] floors = topos.Select(t => Level(furniture, t.level)).ToArray();
            foreach (Furniture f in plan.furniture)
                if (f.level < floors.Length) BuildFurniture(f, floors[f.level]);
            BuildAcoustics();
            BuildLights();
            BuildSettings();
            BuildProbes();
            BuildEnvironment();
            SetupWorld();
            foreach (GameObject kit in bedKits) BedKitLinker.Link(kit);
        }

        internal static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>階ごとの入れ物。床の高さに置く。</summary>
        private Transform Level(Transform parent, int level)
        {
            Transform t = Child(parent, $"{level + 1}階");
            t.localPosition = Vector3.up * (level * plan.Storey);
            return t;
        }

        private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material[] mats, bool collide)
        {
            GameObject go = Child(parent, name).gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.scaleInLightmap = LightmapUv.FitScale(mesh);
            if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        // ---- 建物 ----

        private void BuildShell()
        {
            Transform house = Child(root, "建物");
            for (int l = 0; l < topos.Length; l++)
                BuildLevel(Level(house, l), new ShellBuilder(topos[l], l > 0 ? topos[l - 1] : null, l + 1 < topos.Length ? topos[l + 1] : null));
            foreach (Room r in plan.rooms.Where(r => r.IsStairs)) BuildStairs(house, r);
        }

        // ---- 見えない壁 ----

        public const string BarrierRoot = "見えない壁";
        // 人とはぶつかり、手に持った物とレーザーは通すレイヤー
        private const int PeopleOnly = 18, Everything = 11;

        /// <summary>敷地境界の深さと高さ。飛んでも落ちても越えられない大きさ。</summary>
        private const float BoundaryDepth = 100f, BoundaryHeight = 900f;

        private void BuildBarriers()
        {
            Barrier[] all = plan.barriers.Where(b => b.boundary || b.level < topos.Length).ToArray();
            if (all.Length == 0) return;
            const float thick = 0.1f, sink = 0.1f;
            Transform parent = Child(root, BarrierRoot);
            foreach (Barrier b in all)
            {
                GameObject go = Child(parent, b.boundary ? "敷地境界" : $"{b.level + 1}階 見えない壁").gameObject;
                go.layer = b.stopsItems ? Everything : PeopleOnly;
                float h = b.boundary ? BoundaryDepth + BoundaryHeight : (b.height > 0f ? b.height : plan.ceilingHeight) + sink;
                float bottom = b.boundary ? -BoundaryDepth : b.level * plan.Storey - sink;
                go.transform.localPosition = new Vector3(b.Center.x, bottom + h / 2, b.Center.y);
                go.transform.localRotation = Quaternion.Euler(0, b.vertical ? 90f : 0f, 0);
                // 角でつないだときに、すき間ができないよう少し伸ばす
                go.AddComponent<BoxCollider>().size = new Vector3(b.length * MadoriPlan.Cell + thick, h, thick);
            }
        }

        // ---- ドア ----

        /// <summary>入れ物のXが壁沿い、Zが壁の表裏。</summary>
        private void BuildDoor(Transform house, ShellBuilder.Door d)
        {
            DoorLayout layout = d.layout;
            Opening o = layout.opening;
            bool hinged = o.kind == OpeningKind.Hinged;
            float side = layout.Side * (o.vertical ? -1f : 1f), height = d.y1 - d.y0, face = MadoriPlan.WallThickness / 2;
            const float t = DoorLayout.Thickness, reach = 0.1f;
            Transform root = Child(house, hinged ? "開き戸" : "引き戸");
            root.localPosition = new Vector3(o.Center.x, d.y0, o.Center.y);
            root.localRotation = Quaternion.Euler(0, o.vertical ? -90f : 0f, 0);

            BoxCollider Area(Vector3 center, Vector3 size, bool on)
            {
                var c = root.gameObject.AddComponent<BoxCollider>();
                (c.isTrigger, c.center, c.size, c.enabled) = (true, center, size, on);
                return c;
            }
            var leaves = new List<Transform>();
            var closed = new List<Vector3>();
            var offsets = new List<Vector3>();
            var angles = new List<float>();
            var solids = new List<Collider>();
            var closedAreas = new List<Collider>();
            var openAreas = new List<Collider>();
            float grip = plan.HandleHeight, tallGrip = plan.tall ? 2f : 1f;
            string wood = o.style == DoorStyle.White ? "White" : o.style.ToString();
            foreach (DoorLayout.Leaf l in layout.leaves)
            {
                // 開き戸は、開く側の面にある吊元を軸に回す
                float z = hinged ? side * (face - t / 2) : 0f, pivot = hinged ? side * t / 2 : 0f, w = l.Width;
                int to = l.Toward;
                var b = new MeshBuilder();
                Vector3 At(float along, float y, float depth) => new Vector3(to * along, y, depth - pivot);
                b.Box(MaterialLibrary.Get(wood), At(w / 2, height / 2, 0), new Vector3(w, height, t), 0.003f);
                foreach (int k in new[] { -1, 1 })
                {
                    if (hinged)
                    {
                        b.Box(MaterialLibrary.Get("Metal"), At(w - 0.06f, grip - 0.02f, k * (t / 2 + 0.004f)), new Vector3(0.035f, 0.16f, 0.008f), 0.002f);
                        b.Box(MaterialLibrary.Get("Metal"), At(w - 0.06f, grip, k * (t / 2 + 0.022f)), new Vector3(0.018f, 0.018f, 0.036f), 0.003f);
                        b.Box(MaterialLibrary.Get("Metal"), At(w - 0.105f, grip, k * (t / 2 + 0.043f)), new Vector3(0.11f, 0.02f, 0.012f), 0.004f);
                    }
                    else b.Box(MaterialLibrary.Get("Black"), At(w - 0.04f, grip, k * (t / 2 + 0.0005f)), new Vector3(0.03f, 0.2f * tallGrip, 0.002f), 0f);
                }
                GameObject leaf = MeshObject(root, "扉", b.Build("Door", false), b.Materials, false);
                var solid = leaf.AddComponent<BoxCollider>();
                (solid.center, solid.size, solid.enabled) = (At(w / 2, height / 2, 0), new Vector3(w, height, t), !o.startOpen);

                var at = new Vector3(l.hinge, 0, z + pivot);
                var offset = new Vector3(hinged ? 0f : l.slide, 0, 0);
                float angle = hinged ? -88f * side * to : 0f;
                leaf.transform.localPosition = at + (o.startOpen ? offset : Vector3.zero);
                leaf.transform.localRotation = Quaternion.Euler(0, o.startOpen ? angle : 0f, 0);
                leaves.Add(leaf.transform);
                closed.Add(at);
                offsets.Add(offset);
                angles.Add(angle);
                solids.Add(solid);
                closedAreas.Add(Area(new Vector3((l.hinge + l.tip) / 2, height / 2, z), new Vector3(w, height, t + reach), !o.startOpen));
                openAreas.Add(hinged
                    ? Area(new Vector3(l.hinge + to * t / 2, height / 2, side * (face + w / 2)), new Vector3(t + reach, height, w), o.startOpen)
                    // 引き込んだ扉は端しか見えないので、出入口の端を広めに触れるようにする
                    : Area(new Vector3(l.tip + l.slide, height / 2, 0), new Vector3(0.3f, height, MadoriPlan.WallThickness + 0.06f), o.startOpen));
            }
            var door = root.gameObject.AddUdonSharpComponent<MadoriDoor>();
            door.isOpen = o.startOpen;
            door.leaves = leaves.ToArray();
            door.closedPositions = closed.ToArray();
            door.openOffsets = offsets.ToArray();
            door.openAngles = angles.ToArray();
            door.solids = solids.ToArray();
            door.closedAreas = closedAreas.ToArray();
            door.openAreas = openAreas.ToArray();
            door.halfWidth = layout.width / 2;
            doors.Add((door, d.info.neg, d.info.pos));
            if (o.HasLock) BuildLock(house, o, door, layout.leaves[0], hinged ? side * t / 2 : 0f, grip - 0.1f * tallGrip - 0.05f);
            UdonSharpEditorUtility.CopyProxyToUdon(door);
            SetInteract(door, o.startOpen ? "閉める" : "開ける", 2f);

            // 扉は動くのでベイクに写らない。閉めた玄関から日が差さないよう、ベイクの間だけ影を落とす板を置く（ビルドには含まれない）
            if (o.startOpen || topos[o.level].Outdoorish(d.info.neg) == topos[o.level].Outdoorish(d.info.pos)) return;
            var shade = new MeshBuilder();
            shade.Box(MaterialLibrary.Get(wood), new Vector3(0, height / 2, hinged ? side * (face - t / 2) : 0f), new Vector3(layout.width + 0.02f, height + 0.02f, t));
            GameObject s = MeshObject(root, "ベイク用の影", shade.Build("DoorShade"), shade.Materials, false);
            s.tag = "EditorOnly";
            var r = s.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            r.receiveGI = ReceiveGI.LightProbes;
            GameObjectUtility.SetStaticEditorFlags(s, StaticEditorFlags.ContributeGI);
        }

        // ---- ドアの鍵 ----

        /// <summary>中の壁に鍵のボタンを、扉の両面に鍵の表示を付ける。</summary>
        private void BuildLock(Transform house, Opening o, MadoriDoor door, DoorLayout.Leaf leaf, float pivot, float markHeight)
        {
            if (!DoorLock.FindSpot(topos[o.level], o, out Vector2 at, out Vector2 normal)) return;
            Vector2 q = at + normal * 0.006f;
            GameObject button = Button(house, "鍵のボタン", new Vector3(q.x, DoorLock.Height(plan), q.y), Quaternion.LookRotation(new Vector3(-normal.x, 0, -normal.y)));
            var on = new List<GameObject>();
            var off = new List<GameObject>();
            void Marks(Transform parent, Vector3 pos, Quaternion rot, float scale)
            {
                on.Add(LockMark(parent, true, pos, rot, scale));
                off.Add(LockMark(parent, false, pos, rot, scale));
            }
            Marks(button.transform, new Vector3(0, 0, -0.013f), Quaternion.identity, 1.1f);
            foreach (int k in new[] { -1, 1 })
                Marks(door.leaves[0], new Vector3(leaf.Toward * (leaf.Width - 0.06f), markHeight, k * DoorLayout.Thickness / 2 - pivot), Quaternion.Euler(0, k < 0 ? 0f : 180f, 0), 0.9f);
            door.lockedMarks = on.ToArray();
            door.unlockedMarks = off.ToArray();
            door.house = root;
            List<Room> inside = DoorLock.Inside(topos, o).Select(i => plan.rooms[i]).ToList();
            door.insideMins = inside.Select(r => Corner(r, false)).ToArray();
            door.insideMaxs = inside.Select(r => Corner(r, true)).ToArray();
            var b = button.AddUdonSharpComponent<MadoriDoorLock>();
            (b.door, door.lockButton) = (door, b);
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            SetInteract(b, o.startOpen ? "閉めて鍵をかける" : "鍵をかける", 2f);
        }

        private Vector3 Corner(Room r, bool max)
        {
            Rect w = MadoriPlan.WorldRect(r.rect);
            return max ? new Vector3(w.xMax, (r.Top + 1) * plan.Storey - 0.2f, w.yMax) : new Vector3(w.xMin, r.level * plan.Storey - 0.2f, w.yMin);
        }

        /// <summary>錠前の絵が付いた札。かかっていれば赤、開いていれば緑。</summary>
        private GameObject LockMark(Transform parent, bool locked, Vector3 pos, Quaternion rot, float scale)
        {
            string id = locked ? "施錠中" : "解錠中";
            if (!lockMeshes.TryGetValue(locked, out var made))
            {
                var b = new MeshBuilder();
                Material white = MaterialLibrary.Get("Ceramic");
                b.Box(MaterialLibrary.Get(locked ? "LockOn" : "LockOff"), new Vector3(0, 0, -0.0015f), new Vector3(0.045f, 0.06f, 0.003f), 0.001f);
                void Part(float x, float y, float w, float h) => b.Box(white, new Vector3(x, y, -0.0035f), new Vector3(w, h, 0.001f));
                Part(0, -0.009f, 0.026f, 0.02f);
                // 開いているときは、つるを持ち上げて片側を外す
                float up = locked ? 0f : 0.005f;
                Part(-0.008f, 0.007f + up / 2, 0.004f, 0.012f + up);
                Part(0.008f, locked ? 0.007f : 0.0145f, 0.004f, locked ? 0.012f : 0.007f);
                Part(0, 0.015f + up, 0.02f, 0.004f);
                lockMeshes[locked] = made = (b.Build("Lock", false), b.Materials);
            }
            GameObject go = MeshObject(parent, id, made.mesh, made.mats, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one * scale;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(!locked);
            return go;
        }

        private readonly Dictionary<bool, (Mesh mesh, Material[] mats)> lockMeshes = new Dictionary<bool, (Mesh, Material[])>();

        private void BuildStairs(Transform house, Room r)
        {
            var stairs = new StairBuilder(plan, r);
            GameObject go = MeshObject(house, r.name, stairs.steps.Build(r.name), stairs.steps.Materials, false);
            go.transform.localPosition = Vector3.up * (r.level * plan.Storey);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
            GameObjectUtility.SetStaticEditorFlags(go, Fixed & ~StaticEditorFlags.OccluderStatic);
            go.AddComponent<MeshCollider>().sharedMesh = stairs.ramp.Build(r.name + "の当たり判定", false);
        }

        private void BuildLevel(Transform house, ShellBuilder shell)
        {
            foreach (KeyValuePair<int, MeshBuilder> kv in shell.shells)
            {
                string name = kv.Key < 0 ? "外装" : plan.rooms[kv.Key].name;
                ShellObject(house, name, kv.Value);
            }
            if (!shell.fittings.Empty) ShellObject(house, "建具", shell.fittings);
            foreach (ShellBuilder.Door d in shell.doors) BuildDoor(house, d);

            Material glass = MaterialLibrary.Get("Glass");
            foreach (ShellBuilder.Glass g in shell.glasses)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = g.name;
                go.transform.SetParent(house, false);
                go.transform.localPosition = g.center;
                go.transform.localScale = g.size;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = glass;
                r.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }
        }

        private static void ShellObject(Transform parent, string name, MeshBuilder b)
        {
            GameObject go = MeshObject(parent, name, b.Build(name), b.Materials, true);
            // 面が片側しかないので、影は両面で落とす
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
            GameObjectUtility.SetStaticEditorFlags(go, Fixed);
        }

        // ---- 家具 ----

        private void BuildFurniture(Furniture f, Transform parent)
        {
            Quaternion rot = Quaternion.Euler(0, f.rotation * 90f, 0);
            var pos = new Vector3(f.position.x, 0, f.position.y);
            FurnitureDef def = FurnitureCatalog.Def(f);
            if (def == null)
            {
                if (f.id != FurnitureCatalog.PrefabId) Debug.LogWarning("[Madori] プロジェクトから消えたアセットは置けないため、飛ばしました。");
                return;
            }
            if (!string.IsNullOrEmpty(f.kit)) BuildBedKit(f, parent, pos, rot);
            if (def.panel != PanelKind.None)
            {
                Transform p = Child(parent, def.label);
                p.localPosition = pos + Vector3.up * (def.onTop ? TopOf(f) + def.size.y * FurnitureCatalog.Scale(f) / 2 : FurnitureCatalog.WallCenter(plan, f));
                p.localRotation = rot;
                p.localScale = Vector3.one * FurnitureCatalog.Scale(f);
                PanelBuilder.Build(p, f, def);
                if (def.panel == PanelKind.Settings) settingPanels.Add((p, def.size));
                return;
            }
            if (def.IsAsset)
            {
                BuildAsset(f, def, parent, pos, rot);
                return;
            }
            BuildShape(def, parent, pos, rot, FurnitureCatalog.Scale(f), f);
        }

        /// <summary>下にある台の上面の高さ。台がなければ床。</summary>
        private float TopOf(Furniture f)
        {
            Furniture under = FurnitureCatalog.Under(plan, f);
            return (under != null ? FurnitureCatalog.Surface(under) : 0f) + 0.002f;
        }

        /// <summary>Prefabやモデルを、見た目の中心が間取り図の位置に来るように置く。</summary>
        private void BuildAsset(Furniture f, FurnitureDef def, Transform parent, Vector3 pos, Quaternion rot)
        {
            // スタンドは手で持つパッドに合う大きさのまま、大画面だけを変える
            float k = def.role == AssetRole.Screen ? 1f : FurnitureCatalog.Scale(f);
            Bounds b = def.ModelBounds;
            float lift = def.elevation > 0f ? FurnitureCatalog.WallCenter(plan, f) - b.center.y * k : 0f;
            if (def.role == AssetRole.Video) lift = FurnitureCatalog.VideoCenter(b.size.y * k, plan.ceilingHeight, plan.tall ? 1.2f : 1f) - b.center.y * k;
            if (FurnitureCatalog.OnTop(f)) lift = TopOf(f) - b.min.y * k;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(def.Source, parent);
            Transform t = inst.transform;
            t.localPosition = pos + rot * new Vector3(-b.center.x * k, lift, -b.center.z * k);
            t.localRotation = rot * def.ModelRotation;
            t.localScale = def.Source.transform.localScale * (def.scale * k);
            if (def.model != null)
            {
                inst.name = def.label;
                foreach (MeshRenderer r in inst.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterials = r.sharedMaterials.Select(m => MaterialLibrary.Local(m, plan.platform)).ToArray();
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, Fixed & ~StaticEditorFlags.OccluderStatic);
                    // 引き出しや額の中など、細く奥まった面はライトマップだと黒くつぶれる
                    r.receiveGI = ReceiveGI.LightProbes;
                    if (def.solid) r.gameObject.AddComponent<MeshCollider>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                }
                if (def.seats.Length > 0)
                {
                    // 座席はモデルの倍率と回転の影響を受けないよう、別の入れ物に置く
                    Transform seats = Child(parent, def.label + "の座席");
                    seats.localPosition = pos;
                    seats.localRotation = rot;
                    foreach (Vector3 s in def.seats) BuildSeat(seats, s * k);
                }
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            if (def.role == AssetRole.Coffee)
            {
                CoffeeKit.Apply(inst, f.variant);
                BuildPropButton(f, def, parent, pos, rot, inst);
            }
            if (def.role == AssetRole.Pad || def.role == AssetRole.Screen) ImagePadKit.Apply(plan, f, def, inst);
            if (def.role == AssetRole.Video || f.id == FurnitureCatalog.PrefabId)
                foreach (AudioSource s in inst.GetComponentsInChildren<AudioSource>(true)) speakers.Add((s, plan.RoomAt(f.position, f.level)));
        }

        private void BuildBedKit(Furniture bed, Transform parent, Vector3 pos, Quaternion rot)
        {
            FurnitureDef kit = FurnitureCatalog.Get(bed.kit);
            if (kit == null)
            {
                Debug.LogWarning("[Madori] ベッドキットが見つからないため、ベッドだけを置きました。");
                return;
            }
            int side = AutoPlacer.TableSide(plan, bed);
            bool room = side != 0;
            if (!room) side = -1;
            Vector2 table = AutoPlacer.TableLocal(bed, side), at = AutoPlacer.TablePosition(bed, side);
            float back = table.y + AutoPlacer.TableFromBack, k = FurnitureCatalog.Scale(bed);
            BedProfile profile = FurnitureCatalog.Def(bed).profile ?? BedProfile.Bed;
            float depth = profile.PanelDepth(k), up = bed.kitHeight - Furniture.KitHeight, front = bed.kitForward - Furniture.KitForward;
            var origin = new Vector3(0, profile.PanelHeight(k) + up, back - depth - front);
            Furniture stand = plan.furniture.FirstOrDefault(f => f.id == "nightstand" && f.level == bed.level && Vector2.Distance(f.position, at) < 0.36f);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(kit.Source, parent);
            bedKits.Add(inst);
            Transform t = inst.transform;
            t.localPosition = pos + rot * origin;
            t.localRotation = rot;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            FitBedObjects(t, FurnitureCatalog.Def(bed).size.x * k / 2, back * 2 - depth - front, profile.rest * k - origin.y);
            // 小物は、パネルの高さに関わらずナイトテーブルの上面にのせる
            FurnitureDef standDef = FurnitureCatalog.Get("nightstand");
            float lift = Furniture.KitHeight - origin.y + (stand != null ? FurnitureCatalog.Surface(stand) - standDef.size.y : 0f);
            // 操作パネルとタブレットを、ベッドの幅とあいている側に合わせてナイトテーブルの上へ
            foreach (string name in new[] { "[_]MirrorController", "[_]MenuTablet" })
            {
                Transform c = t.Find(name);
                if (c == null) continue;
                Vector3 p = c.localPosition;
                c.localPosition = new Vector3(table.x + (name == "[_]MenuTablet" ? 0f : -side * 0.02f), p.y + lift, p.z + back - Furniture.KitForward - origin.z);
                PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
            if (!room) return;
            if (stand == null) BuildShape(standDef, parent, new Vector3(at.x, 0, at.y), rot);
        }

        /// <summary>寝るための当たり判定と鏡を、ベッドの幅・長さ・寝る面の高さに合わせる。</summary>
        private static void FitBedObjects(Transform kit, float halfWidth, float length, float restY)
        {
            // キットの部品は、幅1.6m、パネルから足元まで1.97mのベッド用に並んでいる
            var fit = new Vector3(halfWidth * 2 / 1.6f, 1f, length / 1.97f);
            Transform objects = kit.Find("[_]BedObjects"), solid = objects == null ? null : objects.Find("[_]BedCollider");
            if (solid == null || !solid.TryGetComponent(out BoxCollider box)) return;
            objects.localScale = Vector3.Scale(objects.localScale, fit);
            float top = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = box.center + Vector3.Scale(box.size / 2, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                top = Mathf.Max(top, kit.InverseTransformPoint(solid.TransformPoint(corner)).y);
            }
            objects.localPosition += Vector3.up * (restY - top);
            PrefabUtility.RecordPrefabInstancePropertyModifications(objects);
        }

        private void BuildShape(FurnitureDef def, Transform parent, Vector3 pos, Quaternion rot, float k = 1f, Furniture placed = null)
        {
            if (!shapes.TryGetValue(def.id, out var shape))
            {
                var s = new FurnitureShape();
                def.build(s);
                shapes[def.id] = shape = (s.mesh.Build(def.label), s.mesh.Materials, s.seats);
            }
            GameObject go = MeshObject(parent, def.label, shape.mesh, shape.mats, def.solid);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one * k;
            GameObjectUtility.SetStaticEditorFlags(go, Fixed & ~StaticEditorFlags.OccluderStatic);
            Transform holder = go.transform;
            if (k != 1f && shape.seats.Count > 0)
            {
                // 座席は家具の倍率の影響を受けないよう、別の入れ物に置く
                holder = Child(parent, def.label + "の座席");
                (holder.localPosition, holder.localRotation) = (pos, rot);
            }
            foreach (Vector3 seat in shape.seats) BuildSeat(holder, seat * k);
            if (def.mirror != Vector2.zero) BuildMirror(go.transform, def.mirror, placed);
        }

        private void BuildSeat(Transform parent, Vector3 position)
        {
            Transform seat = Child(parent, "座席");
            seat.localPosition = position;
            seat.localRotation = Quaternion.Euler(0, 180f, 0);
            Transform exit = Child(seat, "Exit");
            exit.localPosition = new Vector3(0, -position.y, 0.7f);
            // SDK付属の椅子と同じく、座る基準点は床の高さに置く。座面が高い椅子では、そのぶん持ち上げる
            Transform enter = Child(seat, "Enter");
            enter.localPosition = new Vector3(0, -Mathf.Min(position.y, 0.48f), 0);

            var box = seat.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0, 0.12f, 0);
            box.size = new Vector3(0.44f, 0.3f, 0.44f);
            var station = seat.gameObject.AddComponent<VRCStation>();
            station.PlayerMobility = VRC.SDKBase.VRCStation.Mobility.Immobilize;
            station.seated = true;
            station.stationEnterPlayerLocation = enter;
            station.stationExitPlayerLocation = exit;
            var chair = seat.gameObject.AddUdonSharpComponent<MadoriSeat>();
            (chair.fitHeight, chair.enter, chair.seatHeight) = (plan.tall, enter, position.y);
            UdonSharpEditorUtility.CopyProxyToUdon(chair);
            SetInteract(chair, "座る", 2f);
        }

        /// <summary>ミラー。画質ちがいを3枚重ね、ボタンで1枚だけ映す。はじめは全部消えている。</summary>
        private void BuildMirror(Transform parent, Vector2 size, Furniture placed)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MirrorPrefab);
            if (prefab == null)
            {
                Debug.LogWarning("[Madori] VRCMirrorプレハブが見つからないため、ミラーは枠だけになります。");
                return;
            }
            int people = LayerMask.GetMask("Player", "MirrorReflection");
            int room = ~LayerMask.GetMask("Water", "UI", "UiMenu", "Pickup", "PickupNoEnvironment", "InternalUI");
            var kinds = new (string name, string glyph, string text)[]
            {
                ("高画質", "HQ", "ミラー：高画質"),
                ("軽量", "LQ", "ミラー：軽量（画質を下げる）"),
                ("人だけ", "人", "ミラー：人だけ映す（いちばん軽い）"),
            };
            var shown = new List<GameObject[]>();
            var toggles = new List<MadoriLocalToggle>();
            for (int i = 0; i < kinds.Length; i++)
            {
                var mirror = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                mirror.name = $"ミラー（{kinds[i].name}）";
                mirror.transform.localPosition = new Vector3(0, 0.14f + size.y / 2, -0.004f);
                mirror.transform.localRotation = Quaternion.identity;
                mirror.transform.localScale = new Vector3(size.x, size.y, 1f);
                mirror.GetComponent<Collider>().enabled = false;
                if (i > 0)
                {
                    var so = new SerializedObject(mirror.GetComponent<VRCMirrorReflection>());
                    so.FindProperty("m_ReflectLayers").intValue = i == 1 ? room : people;
                    so.FindProperty("maximumAntialiasing").intValue = 2;
                    if (i == 1) so.FindProperty("mirrorResolution").intValue = 512;
                    else
                    {
                        so.FindProperty("cameraClearFlags").intValue = (int)MirrorClearFlags.SolidColor;
                        so.FindProperty("customClearColor").colorValue = new Color(0.22f, 0.23f, 0.25f, 1f);
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                mirror.SetActive(false);

                GameObject button = Button(parent, $"ミラースイッチ（{kinds[i].name}）", new Vector3(size.x / 2 - 0.1f, plan.SwitchHeight + 0.105f - 0.155f * i, -0.02f), Quaternion.identity);
                Badge(button.transform, kinds[i].glyph, false).SetActive(true);
                GameObject lit = Badge(button.transform, kinds[i].glyph, true);
                lit.SetActive(false);
                shown.Add(new[] { mirror, lit });
                toggles.Add(button.AddUdonSharpComponent<MadoriLocalToggle>());
            }
            int inRoom = placed == null || placed.keepOn ? -1 : plan.RoomAt(placed.position, placed.level);
            List<Room> rooms = inRoom < 0 ? new List<Room>() : topos[placed.level].Joined(inRoom).Select(r => plan.rooms[r]).ToList();
            for (int i = 0; i < kinds.Length; i++)
            {
                toggles[i].house = root;
                toggles[i].roomMins = rooms.Select(r => Corner(r, false)).ToArray();
                toggles[i].roomMaxs = rooms.Select(r => Corner(r, true)).ToArray();
                toggles[i].targets = shown[i];
                toggles[i].others = shown.Where((_, n) => n != i).SelectMany(s => s).ToArray();
                UdonSharpEditorUtility.CopyProxyToUdon(toggles[i]);
                SetInteract(toggles[i], kinds[i].text, 3f);
            }
        }

        // ---- 隠せるギミック ----

        /// <summary>コーヒーセットの横に、自分のところだけ隠すボタンを置く。</summary>
        private void BuildPropButton(Furniture f, FurnitureDef def, Transform parent, Vector3 pos, Quaternion rot, GameObject set)
        {
            (Vector3 at, bool flat) = CoffeeKit.ButtonSpot(plan, f);
            GameObject button = Button(parent, def.label + "の表示ボタン", pos + rot * at, rot * Quaternion.Euler(flat ? 90f : 0f, 0, 0));
            button.GetComponent<BoxCollider>().size = new Vector3(0.08f, 0.13f, 0.05f);
            var b = button.AddUdonSharpComponent<MadoriPropToggle>();
            b.target = set;
            b.label = def.label;
            b.shownMark = Badge(button.transform, "カップ", true);
            b.hiddenMark = Badge(button.transform, "カップ", false);
            b.shownMark.SetActive(!f.startHidden);
            b.hiddenMark.SetActive(f.startHidden);
            b.parts = CoffeeKit.OwnedParts(set);
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            SetInteract(b, def.label + (f.startHidden ? "を出す（自分だけ）" : "を隠す（自分だけ）"), 2f);
            if (!f.startHidden) return;
            set.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(set);
        }

        private static readonly Dictionary<string, string[]> Glyphs = new Dictionary<string, string[]>
        {
            ["HQ"] = new[] { "#..#..##..", "#..#.#..#.", "####.#..#.", "#..#.#.##.", "#..#..####" },
            ["LQ"] = new[] { "#.....##..", "#....#..#.", "#....#..#.", "#....#.##.", "####..####" },
            ["人"] = new[] { "..##..", "..##..", ".####.", "#.##.#", "..##..", ".#..#." },
            ["オン"] = new[] { "###.#..#", "#.#.##.#", "#.#.#.##", "#.#.#..#", "###.#..#" },
            ["オフ"] = new[] { "###.###.###", "#.#.#...#..", "#.#.##..##.", "#.#.#...#..", "###.#...#.." },
            ["カップ"] = new[] { "#####..", "#######", "#####.#", "#######", ".###..." },
        };

        private readonly Dictionary<(string, bool), (Mesh mesh, Material[] mats)> badges = new Dictionary<(string, bool), (Mesh, Material[])>();

        /// <summary>ボタンの面に付ける絵。効いているときは緑の札を、灰色の札より手前に出す。</summary>
        private GameObject Badge(Transform parent, string glyph, bool on)
        {
            if (!badges.TryGetValue((glyph, on), out var made))
            {
                const float dot = 0.0048f;
                var b = new MeshBuilder();
                float depth = on ? 0.004f : 0.002f;
                b.Box(MaterialLibrary.Get(on ? "LockOff" : "MirrorOff"), new Vector3(0, 0, -depth / 2), new Vector3(0.062f, 0.046f, depth), 0.0005f);
                string[] rows = Glyphs[glyph];
                for (int y = 0; y < rows.Length; y++)
                    for (int x = 0; x < rows[y].Length; x++)
                    {
                        int from = x;
                        while (x < rows[y].Length && rows[y][x] == '#') x++;
                        if (x == from) continue;
                        b.Box(MaterialLibrary.Get("Ceramic"), new Vector3(((from + x) / 2f - rows[y].Length / 2f) * dot, ((rows.Length - 1) / 2f - y) * dot, -depth - 0.0004f), new Vector3((x - from) * dot, dot, 0.0008f));
                    }
                badges[(glyph, on)] = made = (b.Build("Badge", false), b.Materials);
            }
            GameObject go = MeshObject(parent, on ? "札（オン）" : "札（オフ）", made.mesh, made.mats, false);
            go.transform.localPosition = new Vector3(0, 0, -0.013f);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>壁つきスイッチ。正面が-Z。</summary>
        private static GameObject Button(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var b = new MeshBuilder();
            b.Box(MaterialLibrary.Get("White"), Vector3.zero, new Vector3(0.075f, 0.12f, 0.012f), 0.003f);
            b.Box(MaterialLibrary.Get("Ceramic"), new Vector3(0, 0, -0.008f), new Vector3(0.045f, 0.075f, 0.01f), 0.003f);
            GameObject go = MeshObject(parent, name, b.Build("Switch"), b.Materials, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<BoxCollider>().size = new Vector3(0.1f, 0.15f, 0.05f);
            return go;
        }

        private static void SetInteract(UdonSharp.UdonSharpBehaviour b, string text, float proximity)
        {
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
            udon.interactText = text;
            udon.proximity = proximity;
            EditorUtility.SetDirty(udon);
        }

        // ---- 設定 ----

        /// <summary>見えない部屋の照明を止める仕組みと、自分だけに効く設定パネル。</summary>
        private void BuildSettings()
        {
            if (settingPanels.Count == 0 && (liveLights.Count == 0 || !plan.saveLights)) return;
            var mirrors = root.GetComponentsInChildren<MadoriLocalToggle>(true).Where(t => t.roomMins != null && t.roomMins.Length > 0).ToArray();
            var props = root.GetComponentsInChildren<MadoriPropToggle>(true);
            var s = Child(root, "設定").gameObject.AddUdonSharpComponent<MadoriSettings>();
            s.saveLights = plan.saveLights;
            s.house = root;
            s.mins = plan.rooms.Select(r => Corner(r, false)).ToArray();
            s.maxs = plan.rooms.Select(r => Corner(r, true)).ToArray();
            s.lights = liveLights.Select(l => l.light).ToArray();
            (s.litOpen, s.litClosed, s.sees) = (new bool[0], new bool[0], new bool[0]);
            if (liveLights.Count > 0)
            {
                int[] all = Enumerable.Range(0, plan.rooms.Count + 1).ToArray();
                Sight open = new Sight(plan, topos, true), closed = new Sight(plan, topos, false);
                bool[] Table(Sight sight) => all.SelectMany(from => liveLights.Select(l => l.rooms.Any(r => sight.Lit(from, r)))).ToArray();
                (s.litOpen, s.litClosed) = (Table(open), Table(closed));
                s.sees = all.SelectMany(from => all.Select(r => closed.Sees(from, r))).ToArray();
            }
            s.doors = doors.Select(d => d.door).ToArray();
            s.doorA = doors.Select(d => d.a < 0 ? plan.rooms.Count : d.a).ToArray();
            s.doorB = doors.Select(d => d.b < 0 ? plan.rooms.Count : d.b).ToArray();
            s.props = props;

            var rows = new List<(int item, string label)>();
            if (liveLights.Count > 0)
            {
                rows.Add((MadoriSettings.SaveLights, "見えない部屋の照明を止める"));
                rows.Add((MadoriSettings.Shadows, "照明の影"));
            }
            if (mirrors.Length > 0) rows.Add((MadoriSettings.MirrorOff, "部屋を出たらミラーを消す"));
            if (props.Length > 0) rows.Add((MadoriSettings.Props, "コーヒーセットを表示する"));
            // はじめから一番軽い家では、押しても変わらないので出さない
            if (props.Length > 0 || (liveLights.Count > 0 && !plan.saveLights)) rows.Insert(0, (MadoriSettings.Everything, "まとめて軽くする"));
            s.buttons = settingPanels.SelectMany(p => SettingRows(p.at, p.size, rows, s)).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(s);
            if (liveLights.Count > 0)
                foreach (MadoriDoor d in s.doors)
                {
                    d.settings = s;
                    UdonSharpEditorUtility.CopyProxyToUdon(d);
                }
            foreach (MadoriLocalToggle t in mirrors)
            {
                t.settings = s;
                UdonSharpEditorUtility.CopyProxyToUdon(t);
            }
            foreach (MadoriPropToggle t in props)
            {
                t.settings = s;
                UdonSharpEditorUtility.CopyProxyToUdon(t);
            }
        }

        private List<MadoriSettingButton> SettingRows(Transform panel, Vector3 size, List<(int item, string label)> rows, MadoriSettings s)
        {
            float[] at = PanelBuilder.Settings(panel, size, rows.Select(r => r.label).ToArray());
            var plate = new MeshBuilder();
            plate.Box(MaterialLibrary.Get("White"), Vector3.zero, new Vector3(0.09f, 0.06f, 0.012f), 0.003f);
            Mesh mesh = plate.Build("SettingButton", false);
            var made = new List<MadoriSettingButton>();
            for (int i = 0; i < rows.Count; i++)
            {
                GameObject go = MeshObject(panel, "設定：" + rows[i].label, mesh, plate.Materials, false);
                var pos = new Vector3(size.x / 2 - 0.1f, at[i], -size.z / 2 - 0.008f);
                go.transform.localPosition = pos;
                // 文字の上でも押せるよう、行の幅いっぱいを当たり判定にする
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(-pos.x, 0, 0);
                box.size = new Vector3(size.x - 0.06f, rows.Count > 1 ? at[0] - at[1] - 0.006f : 0.08f, 0.03f);
                var b = go.AddUdonSharpComponent<MadoriSettingButton>();
                (b.settings, b.item, b.label) = (s, rows[i].item, rows[i].label);
                (b.onMark, b.offMark) = (Badge(go.transform, "オン", true), Badge(go.transform, "オフ", false));
                foreach (GameObject mark in new[] { b.onMark, b.offMark }) mark.transform.localPosition = new Vector3(0, 0, -0.006f);
                b.onMark.SetActive(false);
                UdonSharpEditorUtility.CopyProxyToUdon(b);
                SetInteract(b, rows[i].label, 3f);
                made.Add(b);
            }
            return made;
        }

        // ---- 音 ----

        private void BuildAcoustics()
        {
            var zones = Enumerable.Range(0, plan.rooms.Count).Where(i => plan.rooms[i].acoustic != Acoustic.Normal && !plan.rooms[i].Outdoor).ToList();
            if (zones.Count == 0) return;
            var a = Child(root, "音の区画").gameObject.AddUdonSharpComponent<MadoriAcoustics>();
            var mins = new List<Vector3>();
            var maxs = new List<Vector3>();
            foreach (Room r in zones.Select(i => plan.rooms[i]))
            {
                Rect w = MadoriPlan.WorldRect(r.rect);
                float y = r.level * plan.Storey;
                mins.Add(new Vector3(w.xMin, y - 0.1f, w.yMin));
                maxs.Add(new Vector3(w.xMax, y + plan.Storey - 0.1f, w.yMax));
            }
            a.mins = mins.ToArray();
            a.maxs = maxs.ToArray();
            a.kinds = zones.Select(i => (int)plan.rooms[i].acoustic).ToArray();
            a.sources = speakers.Select(s => s.source).ToArray();
            a.sourceZones = speakers.Select(s => zones.IndexOf(s.room)).ToArray();
            a.filters = speakers.Select(s =>
            {
                if (!s.source.TryGetComponent(out AudioLowPassFilter f)) f = s.source.gameObject.AddComponent<AudioLowPassFilter>();
                f.cutoffFrequency = 700f;
                f.enabled = false;
                return f;
            }).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(a);
        }

        // ---- 照明 ----

        private void BuildLights()
        {
            Transform parent = Child(root, "照明");
            for (int i = 0; i < plan.rooms.Count; i++)
            {
                Room r = plan.rooms[i];
                // 吹き抜けの照明は、下の部屋の照明と一緒につく
                if (r.Outdoor || (r.IsVoid && BaseRoom(r) >= 0)) continue;
                var lamps = new List<(Vector3 at, Vector2 cell, float height)>();
                var from = new List<int>();
                void Collect(Room at)
                {
                    AddLamps(at, r, lamps);
                    while (from.Count < lamps.Count) from.Add(plan.rooms.IndexOf(at));
                }
                if (r.light) Collect(r);
                foreach (Room v in plan.rooms)
                    if (v.IsVoid && v.light && v != r && BaseRoom(v) == i) Collect(v);
                if (lamps.Count == 0) continue;

                Transform group = Child(parent, r.name);
                group.localPosition = Vector3.up * (r.level * plan.Storey);
                Transform on = Child(group, "点灯");
                Transform off = Child(group, "消灯");
                off.gameObject.SetActive(false);
                for (int n = 0; n < lamps.Count; n++)
                {
                    (Vector3 at, Vector2 cell, float height) = lamps[n];
                    float radius = Mathf.Clamp(Mathf.Min(cell.x, cell.y) * 0.09f, 0.1f, 0.24f);
                    Lamp(on, "LampOn", at, radius);
                    Lamp(off, "LampOff", at, radius);
                    Light light = AddLight(on, at, cell, height);
                    if (Switchable) liveLights.Add((light, new[] { i, from[n] }.Distinct().ToArray()));
                }
                if (!Switchable || r.IsVoid) continue;
                if (!FindSwitchSpot(i, out Vector3 pos, out Quaternion rot))
                {
                    Debug.LogWarning($"[Madori] 「{plan.NameOf(i)}」には照明スイッチを置ける壁がありません。照明はつけたままになります。");
                    continue;
                }
                GameObject button = Button(group, "照明スイッチ", pos, rot);
                var sw = button.AddUdonSharpComponent<MadoriLightSwitch>();
                sw.onObjects = new[] { on.gameObject };
                sw.offObjects = new[] { off.gameObject };
                UdonSharpEditorUtility.CopyProxyToUdon(sw);
                SetInteract(sw, $"{r.name}の照明", 2f);
            }
        }

        /// <summary>吹き抜けの真下にある、床のある部屋。</summary>
        private int BaseRoom(Room v)
        {
            Vector2 c = MadoriPlan.WorldRect(v.rect).center;
            for (int l = v.level - 1; l >= 0; l--)
            {
                int i = plan.RoomAt(c, l);
                if (i < 0 || !plan.rooms[i].IsVoid) return i;
            }
            return -1;
        }

        /// <summary>天井のある場所に照明を並べる。位置は、つける部屋の床からの高さで返す。</summary>
        private void AddLamps(Room r, Room owner, List<(Vector3, Vector2, float)> lamps)
        {
            float Ceiling(int level) => (level - owner.level) * plan.Storey + plan.ceilingHeight;
            Rect w = MadoriPlan.WorldRect(r.rect);
            if (r.IsStairs)
            {
                // 折り返し階段の踊り場は、階ごとに天井がある
                Vector2 f = StairBuilder.Forward(r.dir);
                float landing = Room.Landing * MadoriPlan.Cell;
                Vector2 front = w.center - f * (r.Depth * MadoriPlan.Cell - landing) / 2;
                if (r.type == RoomType.Stairs)
                    for (int l = r.level; l < r.Top; l++) lamps.Add((new Vector3(front.x, Ceiling(l), front.y), Vector2.one * landing, plan.ceilingHeight));
                lamps.Add((new Vector3(w.center.x, Ceiling(r.Top), w.center.y), w.size, plan.Storey + plan.ceilingHeight));
                return;
            }
            int nx = Mathf.Max(1, Mathf.CeilToInt(w.width / 5.5f)), ny = Mathf.Max(1, Mathf.CeilToInt(w.height / 5.5f));
            var cell = new Vector2(w.width / nx, w.height / ny);
            for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
            {
                var p = new Vector2(w.x + cell.x * (x + 0.5f), w.y + cell.y * (y + 0.5f));
                if (HoleAt(p, r.level + 1)) continue;
                lamps.Add((new Vector3(p.x, Ceiling(r.level), p.y), cell, Ceiling(r.level)));
            }
        }

        private bool HoleAt(Vector2 p, int level) => level < topos.Length
            && topos[level].HoleAt(Mathf.FloorToInt(p.x / MadoriPlan.Cell), Mathf.FloorToInt(p.y / MadoriPlan.Cell));

        private static void Lamp(Transform parent, string mat, Vector3 ceiling, float radius)
        {
            var b = new MeshBuilder();
            b.Cylinder(MaterialLibrary.Get(mat), Vector3.down * 0.07f, 0.07f, radius * 0.92f, radius, 28);
            GameObject go = MeshObject(parent, "器具", b.Build("Lamp"), b.Materials, false);
            go.transform.localPosition = ceiling;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private Light AddLight(Transform on, Vector3 ceiling, Vector2 cell, float height)
        {
            float reach = new Vector2(cell.magnitude / 2, height).magnitude;
            Light main = PointLight(on, "ライト", ceiling + Vector3.down * 0.35f, reach * 1.7f);
            if (Switchable)
            {
                main.lightmapBakeType = LightmapBakeType.Realtime;
                main.renderMode = LightRenderMode.ForcePixel;
                main.shadows = LightShadows.Soft;
                main.shadowStrength = 0.85f;
                main.shadowBias = 0.03f;
                main.intensity = 0.95f;
                if (plan.nightLight <= 0f) return main;
                // 消灯しても残る、焼き込みのほのかな明かり
                Light fill = PointLight(on.parent, "常夜灯（焼き込み）", ceiling + Vector3.down * 0.5f, reach * 2f);
                fill.lightmapBakeType = LightmapBakeType.Baked;
                fill.shadows = LightShadows.Soft;
                fill.intensity = plan.nightLight;
            }
            else
            {
                main.lightmapBakeType = LightmapBakeType.Baked;
                main.shadows = LightShadows.Soft;
                main.shadowRadius = 0.2f;
                main.intensity = 1.1f;
            }
            return main;
        }

        private static Light PointLight(Transform parent, string name, Vector3 pos, float range)
        {
            Transform t = Child(parent, name);
            t.localPosition = pos;
            var l = t.gameObject.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = new Color(1f, 0.93f, 0.82f);
            return l;
        }

        /// <summary>出入口のすぐ横で、家具に隠れない壁を探す。なければ空いている壁のどこか。</summary>
        private bool FindSwitchSpot(int room, out Vector3 pos, out Quaternion rot)
        {
            const float c = MadoriPlan.Cell, margin = 0.14f;
            int level = plan.rooms[room].level;
            WallTopology topo = topos[level];
            var doors = new List<Vector2>();
            foreach (int i in topo.validOpenings)
            {
                Opening o = plan.openings[i];
                if (!OpeningPreset.Get(o.kind).Passable) continue;
                var start = new Edge(o.x, o.y, o.vertical);
                EdgeInfo e = topo.edges[start];
                if (e.neg != room && e.pos != room) continue;
                // 開いた扉の裏には隠さない
                var door = o.kind == OpeningKind.Hinged ? new DoorLayout(topo, o) : null;
                bool behind = door != null && door.leaves.Count == 1 && (door.Side > 0 ? e.pos : e.neg) == room;
                if (!behind || (o.flip & 1) == 1) doors.Add((Vector2)start.Start * c);
                if (!behind || (o.flip & 1) == 0) doors.Add((Vector2)start.Along(o.length - 1).End * c);
            }
            float best = float.MaxValue;
            pos = default;
            rot = Quaternion.identity;
            foreach (WallSegment s in topo.segments)
            {
                if (!topo.IsPlainWall(s.info) || (s.info.neg != room && s.info.pos != room)) continue;
                if ((s.info.pos == room ? s.info.posFoot : s.info.negFoot) != Footing.Floor) continue;
                Vector2 dir = s.start.vertical ? Vector2.up : Vector2.right;
                Vector2 normal = (s.start.vertical ? Vector2.right : Vector2.up) * (s.info.pos == room ? 1 : -1);
                float a = (s.pillarAtStart ? MadoriPlan.WallThickness / 2 : 0f) + margin;
                float b = s.length * c - (s.pillarAtEnd ? MadoriPlan.WallThickness / 2 : 0f) - margin;
                for (float t = a; t <= b + 0.001f; t += 0.1f)
                {
                    Vector2 p = (Vector2)s.start.Start * c + dir * t + normal * (MadoriPlan.WallThickness / 2);
                    float score = doors.Count == 0 ? 0f : doors.Min(d => (d - p).magnitude);
                    if (score >= best || DoorLock.Blocked(plan, p, level)) continue;
                    best = score;
                    Vector2 q = p + normal * 0.006f;
                    pos = new Vector3(q.x, plan.SwitchHeight, q.y);
                    rot = Quaternion.LookRotation(new Vector3(-normal.x, 0, -normal.y));
                }
            }
            return best < float.MaxValue;
        }


        // ---- プローブ・環境 ----

        private void BuildProbes()
        {
            Transform parent = Child(root, "プローブ");
            var points = new List<Vector3>();
            foreach (Room r in plan.rooms)
            {
                Rect w = MadoriPlan.WorldRect(r.rect);
                const float inset = 0.25f;
                int nx = Mathf.Max(1, Mathf.RoundToInt((w.width - inset * 2) / 1.5f)), ny = Mathf.Max(1, Mathf.RoundToInt((w.height - inset * 2) / 1.5f));
                for (int l = r.level; l <= r.Top; l++)
                for (int x = 0; x <= nx; x++)
                for (int y = 0; y <= ny; y++)
                {
                    float px = Mathf.Lerp(w.xMin + inset, w.xMax - inset, x / (float)nx), py = Mathf.Lerp(w.yMin + inset, w.yMax - inset, y / (float)ny);
                    // 段の中に埋まる点は真っ黒になり、登る人まで暗くなる
                    float step = r.IsStairs && l == r.level ? StairBuilder.HeightAt(plan, r, new Vector2(px, py)) : 0f;
                    foreach (float h in plan.tall ? new[] { 0.15f, 1.2f, 2.2f, plan.ceilingHeight - 0.25f } : new[] { 0.15f, 1.2f, plan.ceilingHeight - 0.25f })
                        if (h > step) points.Add(new Vector3(px, l * plan.Storey + h, py));
                    if (step > 0f) points.Add(new Vector3(px, l * plan.Storey + step + 0.3f, py));
                }
                if (r.Outdoor) continue;

                // 吹き抜けは、下の部屋の床まで写り込ませる
                int from = r.level;
                if (r.IsVoid) from = BaseRoom(r) >= 0 ? plan.rooms[BaseRoom(r)].level : r.level;
                float height = (r.Top - from) * plan.Storey + plan.ceilingHeight;
                Transform t = Child(parent, "反射 " + r.name);
                t.localPosition = new Vector3(w.center.x, from * plan.Storey + height / 2, w.center.y);
                var probe = t.gameObject.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Baked;
                probe.boxProjection = true;
                probe.resolution = plan.platform == TargetPlatform.PC ? 128 : 64;
                probe.size = new Vector3(w.width, height + 0.1f, w.height);
                // 階段の真ん中は壁の中なので、上の階の空いた所から写す
                if (r.IsStairs)
                {
                    float eye = r.Top * plan.Storey + 1.6f - t.localPosition.y;
                    Vector2 side = r.type == RoomType.Stairs ? new Vector2(StairBuilder.Forward(r.dir).y, -StairBuilder.Forward(r.dir).x) * 0.4f : Vector2.zero;
                    t.localPosition += new Vector3(side.x, eye, side.y);
                    probe.center = new Vector3(-side.x, -eye, -side.y);
                }
                probe.nearClipPlane = 0.05f;
            }
            if (plan.ground)
            {
                // 家のまわりを歩くアバター用
                Rect b = Bounds();
                foreach (Vector2 k in new[] { new Vector2(-1, -1), new Vector2(0, -1), new Vector2(1, -1), new Vector2(-1, 0), new Vector2(1, 0), new Vector2(-1, 1), new Vector2(0, 1), new Vector2(1, 1) })
                foreach (float dist in new[] { 1.5f, 15f })
                foreach (float h in new[] { 0.15f, topos.Length * plan.Storey + 0.7f })
                    points.Add(new Vector3(b.center.x + k.x * (b.width / 2 + dist), h, b.center.y + k.y * (b.height / 2 + dist)));
            }
            Child(parent, "Light Probe Group").gameObject.AddComponent<LightProbeGroup>().probePositions = points.ToArray();
        }

        private Rect Bounds()
        {
            Rect b = MadoriPlan.WorldRect(plan.rooms[0].rect);
            foreach (Room r in plan.rooms)
            {
                Rect w = MadoriPlan.WorldRect(r.rect);
                b = Rect.MinMaxRect(Mathf.Min(b.xMin, w.xMin), Mathf.Min(b.yMin, w.yMin), Mathf.Max(b.xMax, w.xMax), Mathf.Max(b.yMax, w.yMax));
            }
            return b;
        }

        private void BuildEnvironment()
        {
            Transform parent = Child(root, "環境");
            if (plan.ground)
            {
                Rect b = Bounds();
                var mb = new MeshBuilder();
                float e = Mathf.Max(b.width, b.height) / 2 + 25f;
                mb.Quad(MaterialLibrary.Get("Grass"), new Vector3(-e, 0, -e), new Vector3(-e, 0, e), new Vector3(e, 0, e), new Vector3(e, 0, -e), Vector3.up);
                GameObject g = MeshObject(parent, "地面", mb.Build("Ground"), mb.Materials, true);
                g.transform.localPosition = new Vector3(b.center.x, -0.08f, b.center.y);
                GameObjectUtility.SetStaticEditorFlags(g, Fixed);
                var so = new SerializedObject(g.GetComponent<MeshRenderer>());
                so.FindProperty("m_ScaleInLightmap").floatValue = 0.1f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Color sun, tint, ground;
            float power, exposure, pitch;
            switch (plan.time)
            {
                case TimeOfDay.Evening:
                    (sun, power, pitch) = (new Color(1f, 0.62f, 0.36f), 1.1f, 9f);
                    (tint, ground, exposure) = (new Color(0.62f, 0.45f, 0.42f), new Color(0.42f, 0.34f, 0.32f), 0.95f);
                    break;
                case TimeOfDay.Night:
                    (sun, power, pitch) = (new Color(0.55f, 0.66f, 1f), 0.12f, 40f);
                    (tint, ground, exposure) = (new Color(0.32f, 0.4f, 0.62f), new Color(0.12f, 0.13f, 0.18f), 0.09f);
                    break;
                default:
                    (sun, power, pitch) = (new Color(1f, 0.95f, 0.86f), 1.3f, 38f);
                    (tint, ground, exposure) = (new Color(0.5f, 0.5f, 0.5f), new Color(0.48f, 0.47f, 0.45f), 1.25f);
                    break;
            }
            Transform t = Child(parent, "太陽");
            t.localRotation = Quaternion.Euler(pitch, 152f, 0);
            var light = t.gameObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = sun;
            light.intensity = power;
            light.shadows = LightShadows.Soft;
            light.lightmapBakeType = LightmapBakeType.Baked;

            string path = $"{MaterialLibrary.Root}/Materials/Sky_{plan.time}.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                sky.SetColor("_SkyTint", tint);
                sky.SetColor("_GroundColor", ground);
                sky.SetFloat("_Exposure", exposure);
                MaterialLibrary.EnsureFolder($"{MaterialLibrary.Root}/Materials");
                AssetDatabase.CreateAsset(sky, path);
            }
            RenderSettings.skybox = sky;
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            DynamicGI.UpdateEnvironment();
        }

        // ---- VRChat ----

        private void SetupWorld()
        {
            // ワールドIDを持つので、VRCWorldは作り直さず使い回す
            VRCSceneDescriptor desc = Object.FindObjectOfType<VRCSceneDescriptor>(true);
            if (desc == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldPrefab);
                desc = prefab != null
                    ? ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<VRCSceneDescriptor>()
                    : new GameObject("VRCWorld").AddComponent<VRCSceneDescriptor>();
                desc.transform.position = Vector3.zero;
            }
            Transform spawn = desc.transform.Find(SpawnName);
            if (spawn == null)
            {
                spawn = new GameObject(SpawnName).transform;
                spawn.SetParent(desc.transform, false);
            }
            plan.TrySpawn(out Vector2 p, out int level);
            spawn.SetPositionAndRotation(new Vector3(p.x, level * plan.Storey + 0.02f, p.y), Quaternion.Euler(0, plan.spawnRotation * 90f, 0));
            desc.spawns = new[] { spawn };

            Camera cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
                cam.gameObject.AddComponent<AudioListener>();
            }
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 300f;
            cam.transform.SetPositionAndRotation(spawn.position + Vector3.up * 1.4f, spawn.rotation);
            desc.ReferenceCamera = cam.gameObject;
            EditorUtility.SetDirty(desc);
            PrefabUtility.RecordPrefabInstancePropertyModifications(desc);
        }

        private LightingSettings Lighting()
        {
            bool pc = plan.platform == TargetPlatform.PC;
            string path = $"{MaterialLibrary.Root}/Lighting_{(pc ? "PC" : "Quest")}.lighting";
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (ls == null)
            {
                ls = new LightingSettings
                {
                    bakedGI = true,
                    realtimeGI = false,
                    mixedBakeMode = MixedLightingMode.IndirectOnly,
                    lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                    directionalityMode = LightmapsMode.NonDirectional,
                    lightmapResolution = pc ? 24f : 12f,
                    lightmapMaxSize = pc ? 2048 : 1024,
                    lightmapPadding = 4,
                    lightmapCompression = LightmapCompression.HighQuality,
                    directSampleCount = 32,
                    indirectSampleCount = 256,
                    environmentSampleCount = 256,
                    maxBounces = 3,
                    ao = true,
                    aoMaxDistance = 0.6f,
                    autoGenerate = false
                };
                MaterialLibrary.EnsureFolder(MaterialLibrary.Root);
                AssetDatabase.CreateAsset(ls, path);
            }
            return ls;
        }

        /// <summary>生成物以外の平行光源。太陽が二重になるので知らせる。</summary>
        public static Light[] OtherSuns() =>
            Object.FindObjectsOfType<Light>().Where(l => l.enabled && l.type == LightType.Directional && l.GetComponentInParent<MadoriRoot>() == null).ToArray();
    }
}
