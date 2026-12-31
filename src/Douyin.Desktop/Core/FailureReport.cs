using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Yingji
{
    internal static class FailureReport
    {
        private static string Escape(string value) { return WebUtility.HtmlEncode(value ?? ""); }

        public static void Write(string path, Video[] videos, string nick, bool newest)
        {
            var html = new StringBuilder(@"<!doctype html><html lang='zh-CN'><meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'>
<title>映集 · 未保存清单</title>
<style>body{font:16px/1.7 'Microsoft YaHei',sans-serif;background:#f5f6f8;color:#21252c;max-width:780px;margin:36px auto;padding:0 16px}
article{background:white;border:1px solid #dedfe4;padding:18px;margin:12px 0;border-radius:10px}
a{display:block;font-size:17px;color:#145682;margin:6px 0;overflow-wrap:anywhere}
b{color:#a1341a}small{color:#555f70}h1{font-size:26px}</style><body>");
            html.AppendFormat("<small>映集　/　{0}</small><h1>未保存 {1} 条</h1>", Escape(nick), videos.Count(v => v.Failed));
            html.AppendFormat("<p>共 {0} 条 · 已保存 {1} 条 · {2}。清单仅列出失败项，保留列表原序号。</p>",
                videos.Length, videos.Count(v => v.State == Step.Saved), newest ? "最新在前" : "最早在前");
            for (int i = 0; i < videos.Length; ++i)
            {
                var v = videos[i];
                if (!v.Failed) continue;
                html.AppendFormat("<article><b>{0:0000}　{1}</b>　{2}<a target='_blank' rel='noopener' href='{3}'>{4} ↗</a><small>作品编号　{5}</small></article>",
                    i + 1, v.Status, Escape(v.Error), DouyinPage.Detail(v), Escape(v.Title), v.Id);
            }
            string temp = path + ".part";
            File.WriteAllText(temp, html.Append("</body></html>").ToString(), Encoding.UTF8);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}
