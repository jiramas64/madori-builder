using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>Useすると座れる椅子。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class MadoriSeat : UdonSharpBehaviour
    {
        [Tooltip("座る人の背の高さに合わせて、腰が座面に来るようにする")] public bool fitHeight;
        /// <summary>座る基準点。この椅子の子で、座面からの高さがローカルのY。</summary>
        public Transform enter;
        /// <summary>床から座面までの高さ。</summary>
        public float seatHeight = 0.42f;

        /// <summary>座面から基準点までの高さ。ほかの人からも同じ位置に見えるよう同期する。</summary>
        [UdonSynced] private float offset;

        public override void Interact()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (fitHeight)
            {
                // 座ったときの腰は、足元から目の高さの3割ほど上。足が床に埋まりすぎない範囲で合わせる
                offset = Mathf.Max(-0.32f * me.GetAvatarEyeHeightAsMeters(), -seatHeight - 0.4f);
                Networking.SetOwner(me, gameObject);
                RequestSerialization();
                Fit();
            }
            me.UseAttachedStation();
        }

        public override void OnDeserialization()
        {
            Fit();
        }

        private void Fit()
        {
            if (fitHeight && enter != null && offset < 0f) enter.localPosition = new Vector3(0f, offset, 0f);
        }
    }
}
