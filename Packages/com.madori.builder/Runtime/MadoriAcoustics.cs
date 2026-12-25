using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>
    /// 防音室と音がこもる部屋。自分と相手が別の区画にいるとき、相手の声とアバターの音、動画プレイヤーの音を遮る。
    /// 聞こえ方は人ごとに違うので、同期はしない。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriAcoustics : UdonSharpBehaviour
    {
        [Header("ふつうの聞こえ方（VRChatの初期値）")]
        public float voiceGain = 15f;
        public float voiceDistance = 25f;
        public float avatarGain = 10f;
        public float avatarDistance = 40f;

        [Header("壁ごしにこもった聞こえ方")]
        public float muffledVoiceGain = 5f;
        public float muffledVoiceDistance = 7f;
        public float muffledAvatarGain = 2f;
        public float muffledAvatarDistance = 7f;
        [Range(0f, 1f)] public float muffledVolume = 0.3f;

        [Header("自動で設定される区画")]
        public Vector3[] mins;
        public Vector3[] maxs;
        /// <summary>1はこもる、2は防音。</summary>
        public int[] kinds;
        public AudioSource[] sources;
        public AudioLowPassFilter[] filters;
        /// <summary>音源のある区画。-1は区画の外。</summary>
        public int[] sourceZones;

        private const string StateTag = "madoriSound";
        private VRCPlayerApi[] players;
        private bool playersChanged = true;
        private float next;
        private float[] userVolume;
        private float[] applied;
        private int[] sourceStates;

        private void Start()
        {
            userVolume = new float[sources.Length];
            applied = new float[sources.Length];
            sourceStates = new int[sources.Length];
        }

        public override void OnPlayerJoined(VRCPlayerApi player) { playersChanged = true; }
        public override void OnPlayerLeft(VRCPlayerApi player) { playersChanged = true; }

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.2f;
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) return;
            if (playersChanged)
            {
                playersChanged = false;
                players = VRCPlayerApi.GetPlayers(new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()]);
            }
            int here = ZoneAt(me.GetPosition());
            foreach (VRCPlayerApi p in players)
            {
                if (!Utilities.IsValid(p) || p.isLocal) continue;
                int state = Between(here, ZoneAt(p.GetPosition()));
                string tag = state.ToString();
                string before = p.GetPlayerTag(StateTag);
                // 区画に関わらない人には触れず、ほかのギミックの音量設定を残す
                if (before == tag || (state == 0 && string.IsNullOrEmpty(before))) continue;
                p.SetPlayerTag(StateTag, tag);
                SetPlayer(p, state);
            }
            for (int i = 0; i < sources.Length; i++) SetSource(i, Between(here, sourceZones[i]));
        }

        private int ZoneAt(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world);
            for (int i = 0; i < kinds.Length; i++)
            {
                Vector3 a = mins[i], b = maxs[i];
                if (p.x >= a.x && p.x < b.x && p.y >= a.y && p.y < b.y && p.z >= a.z && p.z < b.z) return i;
            }
            return -1;
        }

        /// <summary>2つの区画の間の聞こえ方。0はふつう、1はこもる、2は聞こえない。</summary>
        private int Between(int a, int b)
        {
            if (a == b) return 0;
            int ka = a < 0 ? 0 : kinds[a];
            int kb = b < 0 ? 0 : kinds[b];
            return Mathf.Max(ka, kb);
        }

        private void SetPlayer(VRCPlayerApi p, int state)
        {
            p.SetVoiceGain(state == 0 ? voiceGain : state == 1 ? muffledVoiceGain : 0f);
            p.SetVoiceDistanceFar(state == 0 ? voiceDistance : state == 1 ? muffledVoiceDistance : 0f);
            p.SetVoiceLowpass(true);
            p.SetAvatarAudioGain(state == 0 ? avatarGain : state == 1 ? muffledAvatarGain : 0f);
            p.SetAvatarAudioFarRadius(state == 0 ? avatarDistance : state == 1 ? muffledAvatarDistance : 0f);
        }

        private void SetSource(int i, int state)
        {
            AudioSource s = sources[i];
            if (!Utilities.IsValid(s)) return;
            int before = sourceStates[i];
            // 遮っている間にプレイヤー側で音量が変えられたら、その値を覚え直す
            if (before == 0 || !Mathf.Approximately(s.volume, applied[i])) userVolume[i] = s.volume;
            if (state == 0)
            {
                if (before != 0) s.volume = userVolume[i];
            }
            else
            {
                // 0にすると、利用者が音量を0にしたのと見分けられない
                s.volume = userVolume[i] * (state == 1 ? muffledVolume : 0.0001f);
                applied[i] = s.volume;
            }
            sourceStates[i] = state;
            if (Utilities.IsValid(filters[i])) filters[i].enabled = state == 1;
        }
    }
}
