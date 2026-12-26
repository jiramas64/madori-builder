using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace MadoriBuilder
{
    /// <summary>
    /// 重いギミックを、自分のところだけ丸ごと止めて隠すボタン。
    /// 部品の持ち主が隠すと、ほかの人のところでも動かなくなるため、出している人が持ち主を引き継ぐ。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class MadoriPropToggle : UdonSharpBehaviour
    {
        private const int PerFrame = 10;

        public GameObject target;
        public GameObject shownMark;
        public GameObject hiddenMark;
        public string label;
        /// <summary>持ち主のある部品。</summary>
        public GameObject[] parts;
        public MadoriSettings settings;

        private int from;
        private int next;
        private bool taking;
        private bool again;

        private void Start()
        {
            Show(target.activeSelf);
            if (target.activeSelf) Ask();
        }

        public override void Interact()
        {
            _Set(!target.activeSelf);
            if (settings != null) settings._PropsChanged();
        }

        public bool _Shown()
        {
            return target.activeSelf;
        }

        public void _Set(bool on)
        {
            if (on == target.activeSelf) return;
            Show(on);
            if (on) Ask();
            else _Offer();
        }

        private void Show(bool on)
        {
            target.SetActive(on);
            shownMark.SetActive(on);
            hiddenMark.SetActive(!on);
            InteractionText = label + (on ? "を隠す（自分だけ）" : "を出す（自分だけ）");
        }

        private void Ask()
        {
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(WhoHides));
        }

        /// <summary>だれかがセットを出した。隠している人は、持っている部品をゆずる。</summary>
        [NetworkCallable]
        public void WhoHides()
        {
            _Offer();
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            // 抜けた人の部品が、隠している自分に回ってくることがある
            if (!target.activeSelf) SendCustomEventDelayedSeconds(nameof(_Offer), 2f);
        }

        public void _Offer()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (target.activeSelf || me == null) return;
            foreach (GameObject part in parts)
            {
                if (part == null || !Networking.IsOwner(me, part)) continue;
                SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(Take), me.playerId);
                return;
            }
        }

        /// <summary>隠した人の部品を引き継ぐ。数が多いので、何フレームかに分ける。</summary>
        [NetworkCallable]
        public void Take(int playerId)
        {
            if (!target.activeSelf) return;
            if (taking)
            {
                again |= playerId != from;
                return;
            }
            from = playerId;
            next = 0;
            taking = true;
            _TakeSome();
        }

        public void _TakeSome()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            int left = PerFrame;
            while (target.activeSelf && next < parts.Length && left > 0)
            {
                GameObject part = parts[next++];
                if (part == null) continue;
                VRCPlayerApi owner = Networking.GetOwner(part);
                if (owner == null || owner.playerId != from) continue;
                Networking.SetOwner(me, part);
                left--;
            }
            if (target.activeSelf && next < parts.Length)
            {
                SendCustomEventDelayedFrames(nameof(_TakeSome), 1);
                return;
            }
            taking = false;
            // 途中で自分も隠したなら、引き継いだ分をほかの人へ回す
            if (!target.activeSelf) _Offer();
            else if (again) Ask();
            again = false;
        }
    }
}
