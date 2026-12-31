using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Yingji
{
    internal static class WorkerTests
    {
        private const string Owner = "offline-owner_1";
        // Only the fetch boundary is replaced. The actual embedded worker runs over stdin.
        private const string Preload = @"
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const id = process.argv[2];
const media = 'https://video.douyinvod.com/offline-test.mp4';
const item = {
  aweme_id: id, author: { sec_uid: 'offline-owner_1' }, desc: '离线 标题',
  video: { play_addr: { url_list: [media] } }
};
function box(type, payload) {
  const bytes = Buffer.concat([Buffer.alloc(8), payload]);
  bytes.writeUInt32BE(bytes.length);
  bytes.write(type, 4, 'ascii');
  return bytes;
}
const handler = box('hdlr', Buffer.concat([Buffer.alloc(8), Buffer.from('vide')]));
const video = Buffer.concat([
  box('ftyp', Buffer.from('isom0000')),
  box('moov', box('trak', box('mdia', handler))),
  box('mdat', Buffer.from('offline-payload'))
]);
globalThis.fetch = async url => {
  if (url === 'https://www.iesdouyin.com/share/video/' + id + '/') {
    const data = JSON.stringify({ item_list: [item] });
    return new Response('<script>window._ROUTER_DATA = ' + data + ';</script>');
  }
  if (url !== media) throw Error('Unexpected offline request');
  fs.appendFileSync(path.join(__dirname, 'media.log'), id + '\n');
  if (id.endsWith('403')) return new Response(null, { status: 403 });
  if (id.endsWith('429')) return new Response(null, { status: 429 });
  if (id.endsWith('999')) {
    fs.writeFileSync(path.join(__dirname, 'pending'), 'started');
    return new Promise(resolve => setTimeout(() => resolve(new Response(video)), 12000));
  }
  return new Response(video);
};
";

        private static void Check(bool pass, string message)
        {
            if (!pass) throw new Exception("Workers.Fetch: " + message);
        }

        private static Video Item(string suffix)
        {
            return new Video(new Card { id = "7350000000000000" + suffix });
        }

        public static void Run(string tempRoot)
        {
            string name = "node 离线-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string root = Path.Combine(Path.GetFullPath(tempRoot), name);
            var paths = new AppPaths(root);
            var store = new VideoStore(root);
            var workers = new Workers(paths, store);
            string stub = Path.Combine(root, "offline.cjs");
            string log = Path.Combine(root, "media.log");
            string prior = Environment.GetEnvironmentVariable("NODE_OPTIONS", EnvironmentVariableTarget.Process);
            try
            {
                File.WriteAllText(stub, Preload, new UTF8Encoding(false));
                Environment.SetEnvironmentVariable("NODE_OPTIONS",
                    "--require=\"" + stub.Replace('\\', '/') + "\"", EnvironmentVariableTarget.Process);

                Video success = Item("001");
                workers.Fetch(success, Owner, CancellationToken.None).GetAwaiter().GetResult();
                Check(store.Has(success.Id) && store.ReadTitle(success.Id) == "离线 标题", "staged title");
                workers.Fetch(success, Owner, CancellationToken.None).GetAwaiter().GetResult();
                Check(File.ReadAllLines(log).Length == 1, "staged file fetched twice");
                string destination = Path.Combine(root, "导出");
                string saved = store.Export(success.Id, destination);
                Check(Path.GetFileName(saved) == "离线 标题.mp4", "exported file name");
                Check(Encoding.ASCII.GetString(File.ReadAllBytes(saved)).EndsWith("offline-payload"),
                    "synthetic MP4 payload missing");
                Check(!store.Has(success.Id) && store.Previous(success.Id, destination) == saved, "export record");

                foreach (string status in new[] { "403", "429" })
                {
                    Video failed = Item(status);
                    try
                    {
                        workers.Fetch(failed, Owner, CancellationToken.None).GetAwaiter().GetResult();
                        throw new Exception("Expected HTTP " + status);
                    }
                    catch (InvalidOperationException error)
                    {
                        Check(error.Message.Contains("HTTP " + status), error.Message);
                    }
                    Check(!store.Has(failed.Id), "failed download was published");
                }
                Check(File.ReadAllLines(log).Length == 3, "refusal was retried");

                using (var cancel = new CancellationTokenSource())
                {
                    var running = workers.Fetch(Item("999"), Owner, cancel.Token);
                    string marker = Path.Combine(root, "pending");
                    SpinWait.SpinUntil(() => File.Exists(marker) || running.IsCompleted, TimeSpan.FromSeconds(8));
                    cancel.Cancel();
                    try
                    {
                        running.GetAwaiter().GetResult();
                        throw new Exception("Worker did not cancel.");
                    }
                    catch (OperationCanceledException)
                    {
                        Check(File.Exists(marker), "worker never reached the pending media request");
                    }
                }
                Check(Directory.GetFileSystemEntries(store.StageDirectory).Length == 0, "leftover staged data");
                Check(Directory.GetDirectories(root, "job-*").Length == 0, "leftover worker job");
            }
            finally
            {
                Environment.SetEnvironmentVariable("NODE_OPTIONS", prior, EnvironmentVariableTarget.Process);
                if (Path.GetFullPath(root) == Path.Combine(Path.GetFullPath(tempRoot), name) &&
                    (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }
    }
}
