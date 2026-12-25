using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;

namespace MadoriBuilder
{
    /// <summary>針の時計とデジタル時計。同期はせず、見る人の時計で動く。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MadoriClock : UdonSharpBehaviour
    {
        [Tooltip("オンなら、どこから見ても日本時間")] public bool japanTime;

        [Header("自動で設定される部品")]
        public Transform hourHand;
        public Transform minuteHand;
        public Transform secondHand;
        public Text timeText;
        public Text secondText;
        public Text dateText;

        private void Start()
        {
            _Tick();
        }

        public void _Tick()
        {
            DateTime now = japanTime ? DateTime.UtcNow.AddHours(9) : DateTime.Now;
            int h = now.Hour;
            int m = now.Minute;
            int s = now.Second;
            // 文字盤は-Z側を向くので、見る人から時計回りにするには負の角度
            if (hourHand != null) hourHand.localRotation = Quaternion.Euler(0f, 0f, -30f * (h % 12) - 0.5f * m);
            if (minuteHand != null) minuteHand.localRotation = Quaternion.Euler(0f, 0f, -6f * m - 0.1f * s);
            if (secondHand != null) secondHand.localRotation = Quaternion.Euler(0f, 0f, -6f * s);
            if (timeText != null) timeText.text = h.ToString("00") + ":" + m.ToString("00");
            if (secondText != null) secondText.text = s.ToString("00");
            if (dateText != null) dateText.text = now.Month + "月" + now.Day + "日（" + "日月火水木金土".Substring(((int)(now.Ticks / 864000000000L) + 1) % 7, 1) + "）";
            // 秒が変わる瞬間に合わせる
            SendCustomEventDelayedSeconds(nameof(_Tick), 1.005f - now.Millisecond / 1000f);
        }
    }
}
