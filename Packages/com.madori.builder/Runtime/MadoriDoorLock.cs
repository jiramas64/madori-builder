using UdonSharp;
using UnityEngine;

namespace MadoriBuilder
{
    /// <summary>部屋の中の壁に付ける、ドアの鍵のボタン。鍵の状態はドアが持っていて、全員に同期する。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriDoorLock : UdonSharpBehaviour
    {
        public MadoriDoor door;

        public override void Interact()
        {
            if (door != null) door._ToggleLock();
        }
    }
}
