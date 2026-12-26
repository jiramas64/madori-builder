using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>
    /// 自分にだけ効くオンオフ。ミラーに使う。どれか1つだけを出したいときは、ほかをothersに入れる。
    /// 部屋の範囲を入れると、部屋を出たときに自動で消す。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriLocalToggle : UdonSharpBehaviour
    {
        private const float WatchInterval = 0.5f;
        /// <summary>戸口で行き来しただけで消えないよう、続けてこの回数だけ外にいたら消す。</summary>
        private const int OutLimit = 2;

        public GameObject[] targets;
        public GameObject[] others;
        /// <summary>部屋の範囲の基準。範囲が空なら、自動では消さない。</summary>
        public Transform house;
        public Vector3[] roomMins;
        public Vector3[] roomMaxs;
        /// <summary>自動で消すのを、設定パネルで切れるようにする。</summary>
        public MadoriSettings settings;

        private bool watching;
        private int outCount;

        public override void Interact()
        {
            // 先にほかを消す。ミラーが2枚同時に映ると重い
            foreach (GameObject o in others)
            {
                if (o != null) o.SetActive(false);
            }
            foreach (GameObject o in targets)
            {
                if (o != null) o.SetActive(!o.activeSelf);
            }
            outCount = 0;
            if (watching || roomMins == null || roomMins.Length == 0 || !IsOn()) return;
            watching = true;
            SendCustomEventDelayedSeconds(nameof(_Watch), WatchInterval);
        }

        /// <summary>映しているあいだだけ動く見張り。</summary>
        public void _Watch()
        {
            if (!IsOn())
            {
                watching = false;
                return;
            }
            outCount = InRoom() || (settings != null && !settings.mirrorOff) ? 0 : outCount + 1;
            if (outCount < OutLimit)
            {
                SendCustomEventDelayedSeconds(nameof(_Watch), WatchInterval);
                return;
            }
            watching = false;
            foreach (GameObject o in targets)
            {
                if (o != null) o.SetActive(false);
            }
        }

        private bool IsOn()
        {
            return targets.Length > 0 && targets[0] != null && targets[0].activeSelf;
        }

        private bool InRoom()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) return true;
            Vector3 p = house.InverseTransformPoint(me.GetPosition());
            for (int i = 0; i < roomMins.Length; i++)
            {
                Vector3 a = roomMins[i], b = roomMaxs[i];
                if (p.x >= a.x && p.x <= b.x && p.y >= a.y && p.y <= b.y && p.z >= a.z && p.z <= b.z) return true;
            }
            return false;
        }
    }
}
