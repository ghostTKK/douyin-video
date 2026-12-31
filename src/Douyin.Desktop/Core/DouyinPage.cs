using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Yingji
{
    internal static class DouyinPage
    {
        private static readonly string Scan = Resource("scan.js");
        public static readonly string Fetch = Resource("public-video.cjs");

        private static string Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException("构建缺少脚本 " + name);
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            }
        }

        public static Uri FromClipboard(string text)
        {
            var match = Regex.Match(text ?? "",
                @"https://(?:(?:www\.|m\.)?douyin\.com/user/[a-zA-Z0-9_-]+|v\.douyin\.com/[a-zA-Z0-9_-]+)/?(?=$|[?#\s，。、！）】])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) throw new ArgumentException("请粘贴抖音账号的 HTTPS 主页链接或分享短链。");
            return new Uri(match.Value);
        }

        public static string Owner(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != "https" || !uri.IsDefaultPort ||
                uri.UserInfo != "" || !(uri.Host == "douyin.com" || uri.Host == "www.douyin.com" ||
                uri.Host == "m.douyin.com") || Regex.IsMatch(uri.Query, @"[?&]modal_id(?:=|&|$)"))
                return "";
            return Regex.Match(uri.AbsolutePath, @"^/user/([a-zA-Z0-9_-]+)/?$").Groups[1].Value;
        }

        public static Uri Detail(Video video)
        {
            return new Uri("https://www.douyin.com/video/" + video.Id);
        }

        public static string Script(string owner, string nick, Video video = null)
        {
            var options = new {
                mode = video == null ? "scroll" : "caption", owner, nick,
                id = video == null ? "" : video.Id,
                trusted = video != null && video.Card.trusted,
                card = video == null ? "" : video.Card.raw
            };
            return "(" + Scan + "\n)(" + new JavaScriptSerializer().Serialize(options) + ")";
        }
    }
}
