using UdonSharp;
using UnityEngine;

namespace MadoriBuilder
{
    /// <summary>設定パネルの1行。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriSettingButton : UdonSharpBehaviour
    {
        public MadoriSettings settings;
        public int item;
        public string label;
        public GameObject onMark;
        public GameObject offMark;

        public override void Interact()
        {
            settings._Press(item);
        }

        public void _Show(bool on)
        {
            onMark.SetActive(on);
            offMark.SetActive(!on);
            InteractionText = label + (on ? "：オン（押すとオフ）" : "：オフ（押すとオン）");
        }
    }
}
