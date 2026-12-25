using UdonSharp;
using UnityEngine;

namespace MadoriBuilder
{
    /// <summary>自分にだけ効くオンオフ。ミラーに使う。どれか1つだけを出したいときは、ほかをothersに入れる。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriLocalToggle : UdonSharpBehaviour
    {
        public GameObject[] targets;
        public GameObject[] others;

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
        }
    }
}
