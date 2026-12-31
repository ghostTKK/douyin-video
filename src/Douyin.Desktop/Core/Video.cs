using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Yingji
{
    // Keep the WebView2 wire format separate from local progress and file paths.
    internal sealed class ProfilePage
    {
        public string name { get; set; }
        public string reason { get; set; }
        public Card[] rows { get; set; }
    }

    internal sealed class Card
    {
        public string id { get; set; }
        public string title { get; set; }
        public string raw { get; set; }
        public string date { get; set; }
        public bool trusted { get; set; }
    }

    internal sealed class Caption
    {
        public string title { get; set; }
        public string reason { get; set; }
    }

    internal enum Step { Waiting, Extracting, Staged, Saved, FetchFailed, SaveFailed }

    internal sealed class Video
    {
        public readonly Card Card;
        public string Id { get { return Card.id; } }
        public string Title;
        public Step State;
        public string Error;
        public bool Selected = true;
        public bool Failed { get { return State == Step.FetchFailed || State == Step.SaveFailed; } }
        public bool Ready { get { return State == Step.Staged || State == Step.SaveFailed; } }
        public bool CanFetch { get { return State == Step.Waiting || State == Step.FetchFailed; } }
        public readonly DateTime Published;
        public readonly bool Estimated;

        public Video(Card card)
        {
            if (card == null || !Regex.IsMatch(card.id ?? "", @"\A[0-9]{15,22}\z"))
                throw new ArgumentException("无效作品编号");
            Card = card;
            Title = String.IsNullOrWhiteSpace(card.title) ? "未获取标题_" + Id : card.title;
            DateTime day;
            if (DateTime.TryParse(card.date, out day))
                Published = day.Date;
            else
            {
                ulong value;
                if (!UInt64.TryParse(Id, out value)) return;
                day = new DateTime(1970, 1, 1).AddSeconds(value >> 32).AddHours(8);
                if (day.Year < 2016 || day.Year > DateTime.Today.Year + 1) return;
                Published = day.Date;
                Estimated = true;
            }
        }

        public string Status
        {
            get
            {
                switch (State)
                {
                    case Step.Extracting: return "正在提取";
                    case Step.Staged: return "已提取";
                    case Step.Saved: return "已保存";
                    case Step.FetchFailed: return "提取失败";
                    case Step.SaveFailed: return "保存失败";
                    default: return "待提取";
                }
            }
        }

        public void Set(Step step, string error = null)
        {
            State = step;
            Error = error;
            if (step == Step.Saved) Selected = false;
        }

        public static Video[] Sort(IEnumerable<Video> rows, bool newest)
        {
            var sorted = rows.OrderBy(v => v.Published).ThenBy(v => v.Id.Length)
                .ThenBy(v => v.Id, StringComparer.Ordinal);
            return newest ? sorted.Reverse().ToArray() : sorted.ToArray();
        }
    }
}
