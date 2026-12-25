using UdonSharp;
using UnityEngine;

namespace MadoriBuilder
{
    /// <summary>自分にだけ効くオンオフ。ミラーに使う。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriLocalToggle : UdonSharpBehaviour
    {
        public GameObject[] targets;

        public override void Interact()
        {
            foreach (GameObject o in targets)
            {
                if (o != null) o.SetActive(!o.activeSelf);
            }
        }
    }
}
