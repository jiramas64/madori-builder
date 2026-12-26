using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>
    /// 閉められるドア。開き閉めは全員に同期する。
    /// 人を押したり挟んだりしないよう、扉が人を止めるのは閉まりきっている間だけ。
    /// 鍵のボタンがあるドアは、鍵がかかっている間は開かない。中に誰もいなくなると、鍵は自動で開く。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class MadoriDoor : UdonSharpBehaviour
    {
        [UdonSynced] public bool isOpen;
        [UdonSynced] public bool isLocked;
        [Tooltip("開き終わるまでの秒数")] public float duration = 0.6f;

        [Header("自動で設定される扉")]
        public Transform[] leaves;
        public Vector3[] closedPositions;
        public Vector3[] openOffsets;
        public float[] openAngles;
        /// <summary>閉まっているときに人を止める当たり判定。</summary>
        public Collider[] solids;
        /// <summary>閉まっているとき・開いているときに触れる範囲。</summary>
        public Collider[] closedAreas;
        public Collider[] openAreas;
        /// <summary>出入口の幅の半分。</summary>
        public float halfWidth = 0.5f;

        [Header("鍵（ボタンがないドアでは空）")]
        public MadoriDoorLock lockButton;
        public GameObject[] lockedMarks;
        public GameObject[] unlockedMarks;
        /// <summary>鍵の「中」とみなす部屋の範囲。houseから見た位置。</summary>
        public Transform house;
        public Vector3[] insideMins;
        public Vector3[] insideMaxs;

        /// <summary>ドアの奥の照明を、開き始めに点けてもらう相手。</summary>
        public MadoriSettings settings;

        /// <summary>中に人がいるかを調べる間隔（秒）と、続けて何回いなければ鍵を開けるか。</summary>
        private const float WatchInterval = 2f;
        private const int EmptyLimit = 2;
        private bool watching;
        private int emptyCount;

        private bool ready;
        private float amount;
        private bool moving;

        private void Start()
        {
            amount = isOpen ? 1f : 0f;
            ready = true;
            Pose();
            Refresh();
        }

        public override void Interact()
        {
            if (isLocked) return;
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            isOpen = !isOpen;
            RequestSerialization();
            Move();
        }

        /// <summary>鍵をかける・開ける。ドアが開いていれば、閉めてから鍵をかける。</summary>
        public void _ToggleLock()
        {
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            isLocked = !isLocked;
            if (isLocked) isOpen = false;
            RequestSerialization();
            Move();
        }

        /// <summary>鍵をかけた人がワールドを出たりリスポーンしたりしても、誰も入れない部屋が残らないようにする。</summary>
        public void _Watch()
        {
            if (!isLocked)
            {
                watching = false;
                return;
            }
            SendCustomEventDelayedSeconds(nameof(_Watch), WatchInterval);
            // 鍵を開けるのは持ち主だけ。持ち主が抜けたら、次の持ち主が引き継ぐ
            if (!Networking.IsOwner(gameObject) || AnyoneInside())
            {
                emptyCount = 0;
                return;
            }
            emptyCount++;
            if (emptyCount < EmptyLimit) return;
            emptyCount = 0;
            isLocked = false;
            RequestSerialization();
            Refresh();
        }

        private bool AnyoneInside()
        {
            VRCPlayerApi[] players = VRCPlayerApi.GetPlayers(new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()]);
            foreach (VRCPlayerApi player in players)
            {
                if (!Utilities.IsValid(player)) continue;
                Vector3 p = house.InverseTransformPoint(player.GetPosition());
                for (int i = 0; i < insideMins.Length; i++)
                {
                    Vector3 a = insideMins[i], b = insideMaxs[i];
                    if (p.x >= a.x && p.x <= b.x && p.y >= a.y && p.y <= b.y && p.z >= a.z && p.z <= b.z) return true;
                }
            }
            return false;
        }

        public override void OnDeserialization()
        {
            Move();
        }

        private void Move()
        {
            // Startより先に同期が届いたときは、Startでまとめて反映する
            if (!ready) return;
            Refresh();
            if (moving) return;
            moving = true;
            _Tick();
        }

        public void _Tick()
        {
            float goal = isOpen ? 1f : 0f;
            amount = Mathf.MoveTowards(amount, goal, Time.deltaTime / Mathf.Max(0.05f, duration));
            Pose();
            if (amount != goal)
            {
                SendCustomEventDelayedFrames(nameof(_Tick), 1);
                return;
            }
            moving = false;
            _Settle();
        }

        /// <summary>閉まりきったら人を止める。出入口に立っている間は待つ。</summary>
        public void _Settle()
        {
            if (moving || isOpen) return;
            VRCPlayerApi me = Networking.LocalPlayer;
            if (Utilities.IsValid(me))
            {
                Vector3 p = transform.InverseTransformPoint(me.GetPosition());
                if (Mathf.Abs(p.x) < halfWidth + 0.2f && Mathf.Abs(p.z) < 0.35f && Mathf.Abs(p.y) < 2f)
                {
                    SendCustomEventDelayedSeconds(nameof(_Settle), 0.3f);
                    return;
                }
            }
            SetAll(solids, true);
        }

        private void Pose()
        {
            float t = Mathf.SmoothStep(0f, 1f, amount);
            for (int i = 0; i < leaves.Length; i++)
            {
                leaves[i].localPosition = closedPositions[i] + openOffsets[i] * t;
                leaves[i].localRotation = Quaternion.Euler(0f, openAngles[i] * t, 0f);
            }
        }

        private void Refresh()
        {
            if (settings != null) settings._DoorMoved();
            SetAll(closedAreas, !isOpen);
            SetAll(openAreas, isOpen);
            if (isOpen || amount > 0f) SetAll(solids, false);
            InteractionText = isLocked ? "鍵がかかっています" : isOpen ? "閉める" : "開ける";
            if (lockButton == null) return;
            lockButton.InteractionText = isLocked ? "鍵を開ける" : isOpen ? "閉めて鍵をかける" : "鍵をかける";
            foreach (GameObject o in lockedMarks)
            {
                if (o != null) o.SetActive(isLocked);
            }
            foreach (GameObject o in unlockedMarks)
            {
                if (o != null) o.SetActive(!isLocked);
            }
            if (!isLocked || watching) return;
            watching = true;
            emptyCount = 0;
            SendCustomEventDelayedSeconds(nameof(_Watch), WatchInterval);
        }

        private void SetAll(Collider[] list, bool on)
        {
            foreach (Collider c in list)
            {
                if (c != null) c.enabled = on;
            }
        }
    }
}
