using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace MadoriBuilder
{
    /// <summary>中身が自動で変わる掲示板。参加者・入退室の記録・ワールドの状況・カレンダー。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class MadoriInfoBoard : UdonSharpBehaviour
    {
        /// <summary>0は参加者、1は入退室の記録、2はワールドの状況、3はカレンダー。</summary>
        public int kind;
        [Tooltip("オンなら、どこから見ても日本時間")] public bool japanTime;

        [Header("自動で設定される部品")]
        public Text title;
        public Text left;
        public Text right;
        public Text[] cells;
        public RectTransform today;
        /// <summary>1列に入る行数。</summary>
        public int rows = 12;

        /// <summary>このインスタンスが開いた時刻（UTC）。最初に入った人が決める。</summary>
        [UdonSynced] private long opened;
        private long arrived;
        private int shownDay = -1;
        private string[] log;
        private int logged;

        private void Start()
        {
            log = new string[rows];
            arrived = DateTime.UtcNow.Ticks;
            if (kind == 3) _Calendar();
            if (kind == 2) _World();
        }

        private DateTime Now()
        {
            return japanTime ? DateTime.UtcNow.AddHours(9) : DateTime.Now;
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player)) return;
            if (kind == 0) ShowMembers(-1);
            if (kind == 2 && player.isLocal && opened == 0L && Networking.IsOwner(gameObject))
            {
                opened = Networking.GetNetworkDateTime().Ticks;
                RequestSerialization();
            }
            // 自分が来たときには、先にいた人の分も届く。その人たちは記録しない
            if (kind == 1 && (player.isLocal || player.playerId > Networking.LocalPlayer.playerId)) Write(player.displayName, "が来ました");
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player)) return;
            if (kind == 0) ShowMembers(player.playerId);
            if (kind == 1) Write(player.displayName, "が帰りました");
        }

        // ---- 参加者 ----

        /// <summary>退室の知らせが届いた時点では、まだ一覧に残っているのでgoneを除く。</summary>
        private void ShowMembers(int gone)
        {
            VRCPlayerApi[] all = VRCPlayerApi.GetPlayers(new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()]);
            string a = "";
            string b = "";
            int n = 0;
            foreach (VRCPlayerApi p in all)
            {
                if (!Utilities.IsValid(p) || p.playerId == gone) continue;
                if (n < rows) a += p.displayName + "\n";
                else if (n < rows * 2) b += p.displayName + "\n";
                n++;
            }
            if (n > rows * 2) b += "ほか" + (n - rows * 2) + "人";
            title.text = "いまいる人　" + n + "人";
            left.text = a;
            right.text = b;
        }

        // ---- 入退室の記録 ----

        private void Write(string who, string what)
        {
            // 入った直後は、Startより先に届くことがある
            if (log == null) log = new string[rows];
            DateTime now = Now();
            for (int i = log.Length - 1; i > 0; i--) log[i] = log[i - 1];
            log[0] = now.Hour.ToString("00") + ":" + now.Minute.ToString("00") + "　" + who + " " + what;
            logged = Mathf.Min(logged + 1, log.Length);
            string s = "";
            for (int i = 0; i < logged; i++) s += log[i] + "\n";
            left.text = s;
        }

        // ---- ワールドの状況 ----

        public void _World()
        {
            DateTime now = Now();
            string span = opened == 0L ? "―" : Span(Networking.GetNetworkDateTime().Ticks - opened);
            right.text = now.Hour.ToString("00") + ":" + now.Minute.ToString("00") + "\n" + VRCPlayerApi.GetPlayerCount() + "人\n" + span + "\n" + Span(DateTime.UtcNow.Ticks - arrived);
            SendCustomEventDelayedSeconds(nameof(_World), 1f);
        }

        private string Span(long ticks)
        {
            int minutes = (int)(Math.Max(0L, ticks) / 600000000L);
            return minutes < 60 ? minutes + "分" : minutes / 60 + "時間" + minutes % 60 + "分";
        }

        // ---- カレンダー ----

        public void _Calendar()
        {
            DateTime now = Now();
            if (now.DayOfYear != shownDay)
            {
                shownDay = now.DayOfYear;
                title.text = now.Year + "年 " + now.Month + "月";
                DateTime first = now.Date.AddDays(1 - now.Day);
                int blank = ((int)(first.Ticks / 864000000000L) + 1) % 7;
                int days = DateTime.DaysInMonth(now.Year, now.Month);
                for (int i = 0; i < cells.Length; i++)
                {
                    int d = i - blank + 1;
                    cells[i].text = d >= 1 && d <= days ? d.ToString() : "";
                }
                today.anchoredPosition = cells[blank + now.Day - 1].rectTransform.anchoredPosition;
            }
            SendCustomEventDelayedSeconds(nameof(_Calendar), 20f);
        }
    }
}
