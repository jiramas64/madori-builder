using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>部屋の照明スイッチ。状態は全員に同期する。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class MadoriLightSwitch : UdonSharpBehaviour
    {
        public GameObject[] onObjects;
        public GameObject[] offObjects;
        [UdonSynced] public bool isOn = true;

        private void Start()
        {
            Apply();
        }

        public override void Interact()
        {
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            isOn = !isOn;
            Apply();
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            Apply();
        }

        private void Apply()
        {
            foreach (GameObject o in onObjects)
            {
                if (o != null) o.SetActive(isOn);
            }
            foreach (GameObject o in offObjects)
            {
                if (o != null) o.SetActive(!isOn);
            }
        }
    }
}
