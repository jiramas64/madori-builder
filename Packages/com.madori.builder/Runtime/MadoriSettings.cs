using UdonSharp;
using UnityEngine;
using VRC.SDK3.Persistence;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>
    /// 自分だけに効く、軽さと見た目の設定。見えない部屋の照明を止める動きもここでする。
    /// 選んだ設定は人ごとに保存し、次に来たときに戻す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriSettings : UdonSharpBehaviour
    {
        public const int SaveLights = 0, Shadows = 1, MirrorOff = 2, Props = 3, Everything = 4;
        private const string Key = "madori.settings";
        /// <summary>保存した値の印。ここから下の4つの位が、各項目のオンオフ。</summary>
        private const int Saved = 16;
        private const float Interval = 0.1f;
        /// <summary>見えなくなってから照明を止めるまでの秒数。</summary>
        private const float OffDelay = 3f;
        /// <summary>点けるときと消すときの、明るさが変わりきるまでの秒数。壁からわずかに漏れる光が、急に変わらないようにする。</summary>
        private const float FadeIn = 0.25f, FadeOut = 1.5f;

        public bool saveLights = true;
        public bool shadows = true;
        public bool mirrorOff = true;

        [Header("自動で設定される範囲")]
        public Transform house;
        public Vector3[] mins;
        public Vector3[] maxs;
        public Light[] lights;
        /// <summary>いる部屋ごとに、明かりが見える照明。最後の行は屋外。ドアが全部開いているときと、全部閉まっているとき。</summary>
        public bool[] litOpen;
        public bool[] litClosed;
        /// <summary>ドアが全部閉まっているとき、いる部屋から見える部屋。行も列も、最後は屋外。</summary>
        public bool[] sees;
        public MadoriDoor[] doors;
        /// <summary>ドアの両側の部屋。</summary>
        public int[] doorA;
        public int[] doorB;

        public MadoriPropToggle[] props;
        public MadoriSettingButton[] buttons;

        private float[] seen;
        private bool[] want;
        private bool[] goal;
        private float[] power;
        private float[] level;
        private bool fading;
        private int room = -1;
        private bool watching;
        private bool restored;
        private bool touched;
        private int defaults;

        private void Start()
        {
            seen = new float[lights.Length];
            goal = new bool[lights.Length];
            power = new float[lights.Length];
            level = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                goal[i] = true;
                power[i] = lights[i].intensity;
                level[i] = 1f;
            }
            defaults = Mask();
            Refresh();
            Watch();
        }

        // ---- 設定 ----

        public bool _Get(int item)
        {
            if (item == SaveLights) return saveLights;
            if (item == Shadows) return shadows;
            if (item == MirrorOff) return mirrorOff;
            if (item == Props) return PropsShown();
            return IsLight();
        }

        public void _Press(int item)
        {
            if (item == Everything) Use(IsLight() ? defaults : LightMask());
            else Use(Mask() ^ (1 << item));
            Changed();
        }

        /// <summary>セットの横のボタンで、表示が変わった。</summary>
        public void _PropsChanged()
        {
            Changed();
        }

        private int Mask()
        {
            return (saveLights ? 1 : 0) | (shadows ? 2 : 0) | (mirrorOff ? 4 : 0) | (PropsShown() ? 8 : 0);
        }

        /// <summary>まとめて軽くするときの値。影は、切ると光が壁を抜けるので変えない。</summary>
        private int LightMask()
        {
            return 1 | (shadows ? 2 : 0) | 4;
        }

        private bool IsLight()
        {
            return Mask() == LightMask();
        }

        private bool PropsShown()
        {
            foreach (MadoriPropToggle p in props)
            {
                if (p != null && p._Shown()) return true;
            }
            return false;
        }

        private void Use(int mask)
        {
            saveLights = (mask & 1) != 0;
            mirrorOff = (mask & 4) != 0;
            bool shadow = (mask & 2) != 0;
            if (shadow != shadows)
            {
                shadows = shadow;
                foreach (Light l in lights) l.shadows = shadow ? LightShadows.Soft : LightShadows.None;
            }
            bool shown = (mask & 8) != 0;
            if (shown != PropsShown())
            {
                foreach (MadoriPropToggle p in props)
                {
                    if (p != null) p._Set(shown);
                }
            }
            if (saveLights) Watch();
        }

        private void Changed()
        {
            touched = true;
            Refresh();
            Save();
        }

        private void Refresh()
        {
            foreach (MadoriSettingButton b in buttons)
            {
                if (b != null) b._Show(_Get(b.item));
            }
        }

        // ---- 保存 ----

        private void Save()
        {
            // 前回の値が届く前に書くと、読む前に消してしまう
            if (restored) PlayerData.SetInt(Key, Saved | Mask());
        }

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (!player.isLocal) return;
            restored = true;
            int value;
            // 届く前に自分で変えていれば、そちらを優先する
            if (touched) Save();
            else if (PlayerData.TryGetInt(player, Key, out value) && (value & Saved) != 0)
            {
                // コーヒーセットのない家では、その項目を無視する
                Use(props.Length > 0 ? value : (value & ~8));
                Refresh();
            }
        }

        // ---- 見えない部屋の照明 ----

        private void Watch()
        {
            if (watching || lights.Length == 0) return;
            watching = true;
            _Watch();
        }

        public void _Watch()
        {
            if (!saveLights)
            {
                watching = false;
                room = -1;
                for (int i = 0; i < goal.Length; i++) goal[i] = true;
                Fade();
                return;
            }
            SendCustomEventDelayedSeconds(nameof(_Watch), Interval);
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) return;
            int now = RoomAt(me.GetPosition());
            if (now != room)
            {
                room = now;
                want = _Wanted(room);
            }
            Apply();
        }

        /// <summary>ドアが開き始めたか、閉まり始めた。奥が見える前に点ける。</summary>
        public void _DoorMoved()
        {
            // まだ部屋を調べていなければ、調べるときに今のドアの様子を見る
            if (!watching || room < 0) return;
            want = _Wanted(room);
            Apply();
        }

        /// <summary>その部屋にいる人のために点けておく照明。開いているドアの先をたどる。</summary>
        public bool[] _Wanted(int from)
        {
            int count = mins.Length + 1, n = lights.Length;
            bool[] result = new bool[n];
            bool[] visible = new bool[count];
            bool[] reached = new bool[count];
            int[] queue = new int[count];
            int head = 0, tail = 1;
            queue[0] = from;
            reached[from] = true;
            while (head < tail)
            {
                int r = queue[head++];
                for (int i = 0; i < count; i++)
                {
                    if (sees[r * count + i]) visible[i] = true;
                }
                for (int i = 0; i < n; i++)
                {
                    // 全部開いていても見えない照明は、点けなくてよい
                    if (litClosed[r * n + i] && litOpen[from * n + i]) result[i] = true;
                }
                if (head < tail) continue;
                for (int d = 0; d < doors.Length; d++)
                {
                    if (!doors[d].isOpen) continue;
                    int a = doorA[d], b = doorB[d];
                    if (visible[a] && !reached[b])
                    {
                        reached[b] = true;
                        queue[tail++] = b;
                    }
                    if (visible[b] && !reached[a])
                    {
                        reached[a] = true;
                        queue[tail++] = a;
                    }
                }
            }
            return result;
        }

        private void Apply()
        {
            float now = Time.time;
            for (int i = 0; i < lights.Length; i++)
            {
                if (want[i]) seen[i] = now;
                // ドアの前を行き来してもちらつかないよう、止めるのは遅らせる
                goal[i] = want[i] || now - seen[i] <= OffDelay;
            }
            Fade();
        }

        private void Fade()
        {
            if (fading) return;
            fading = true;
            _Fade();
        }

        public void _Fade()
        {
            bool busy = false;
            for (int i = 0; i < lights.Length; i++)
            {
                float to = goal[i] ? 1f : 0f;
                if (level[i] == to) continue;
                level[i] = Mathf.MoveTowards(level[i], to, Time.deltaTime / (goal[i] ? FadeIn : FadeOut));
                lights[i].intensity = power[i] * level[i];
                lights[i].enabled = level[i] > 0f;
                if (level[i] != to) busy = true;
            }
            fading = busy;
            if (busy) SendCustomEventDelayedFrames(nameof(_Fade), 1);
        }

        private int RoomAt(Vector3 world)
        {
            Vector3 p = house.InverseTransformPoint(world);
            for (int i = 0; i < mins.Length; i++)
            {
                Vector3 a = mins[i], b = maxs[i];
                if (p.x >= a.x && p.x <= b.x && p.y >= a.y && p.y <= b.y && p.z >= a.z && p.z <= b.z) return i;
            }
            return mins.Length;
        }
    }
}
