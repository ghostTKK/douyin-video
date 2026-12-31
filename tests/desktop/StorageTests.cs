using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Yingji
{
    internal static class StorageTests
    {
        private const string Id = "7420000000000000001";

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("VideoStore: " + message);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("VideoStore: expected " + typeof(T).Name);
        }

        private static byte[] Box(string name, byte[] payload)
        {
            byte[] size = BitConverter.GetBytes(payload.Length + 8);
            if (BitConverter.IsLittleEndian) Array.Reverse(size);
            return size.Concat(Encoding.ASCII.GetBytes(name)).Concat(payload).ToArray();
        }

        internal static byte[] Sample(byte lastByte)
        {
            byte[] media = new byte[70000];
            media[media.Length - 1] = lastByte;
            byte[] handler = Box("hdlr", new byte[8].Concat(Encoding.ASCII.GetBytes("vide")).ToArray());
            return Box("ftyp", Encoding.ASCII.GetBytes("isom0000"))
                .Concat(Box("moov", Box("trak", Box("mdia", handler))))
                .Concat(Box("mdat", media)).ToArray();
        }

        public static void Run(string tempRoot)
        {
            string root = Path.Combine(tempRoot, "store-" + Guid.NewGuid().ToString("N"));
            var store = new VideoStore(root);
            string temp = Path.Combine(root, "download.tmp");
            string output = Path.Combine(root, "视频");
            string record = Path.Combine(root, "records", Id + ".txt");
            string stage = store.StageDirectory;
            string slot = Path.Combine(stage, Id + ".mp4");
            var original = Sample(1);
            var replacement = Sample(2);
            foreach (string bad in new[] { null, "", "../" + Id, "１２３４５６７８９０１２３４５", Id + "\n",
                new string('1', 14), new string('2', 23) })
                Throws<ArgumentException>(() => store.Has(bad));

            File.WriteAllBytes(Path.Combine(stage, "123456789012345.mp4"), original);
            File.WriteAllText(Path.Combine(stage, "bad.mp4.title"), "ignored");
            File.WriteAllBytes(Path.Combine(stage, "bad.mp4"), original);
            Check(!store.StagedIds().Any(), "incomplete and malformed items must stay hidden");

            foreach (byte[] bad in new[] {
                new byte[0], original.Take(original.Length - 1).ToArray(),
                Box("ftyp", Encoding.ASCII.GetBytes("isom0000moovmdat")),
                Box("free", Encoding.ASCII.GetBytes("isom0000")).Concat(original).ToArray(),
                original.Concat(new byte[] { 0, 0, 0, 1 }).ToArray()
            })
            {
                File.WriteAllBytes(temp, bad);
                Throws<InvalidDataException>(() => store.AcceptDownload(Id, "测试", temp));
                Check(File.Exists(temp) && !File.Exists(slot) && !File.Exists(slot + ".title"), "invalid MP4 published");
            }

            File.WriteAllBytes(temp, original);
            Throws<InvalidDataException>(() => store.AcceptDownload(Id, "  ", temp));
            store.AcceptDownload(Id, "  甲:乙?  ", temp);
            Check(!File.Exists(temp) && store.Has(Id) && store.ReadTitle(Id) == "甲:乙?", "manual staging");
            Check(store.StagedIds().Single() == Id, "list staged items");
            File.WriteAllBytes(temp, replacement);
            Throws<IOException>(() => store.AcceptDownload(Id, "替换", temp));
            Throws<IOException>(() => store.Export(Id, stage));
            Throws<IOException>(() => store.Export(Id, Path.Combine(stage, "subfolder")));
            Throws<IOException>(() => store.Export(Id, temp));
            Check(store.Has(Id) && File.Exists(temp), "failed operation removed inputs");

            string first = store.Export(Id, output);
            Check(Path.GetFileName(first) == "甲_乙_.mp4", "invalid characters");
            Check(!store.Has(Id) && !File.Exists(slot) && !File.Exists(slot + ".title"), "successful export cleanup");
            Check(File.ReadAllBytes(first).SequenceEqual(original), "exported bytes");
            Check(store.Previous(Id, output) == first && store.Previous(Id, root) == null, "record directory isolation");

            // Same size but different final byte, beyond the first comparison block.
            store.AcceptDownload(Id, "甲:乙?", temp);
            string second = store.Export(Id, output);
            Check(Path.GetFileName(second) == "甲_乙_ (2).mp4", "stale record hid a different file");
            Check(File.ReadAllBytes(first).SequenceEqual(original), "collision overwrote original");
            Check(File.ReadAllBytes(second).SequenceEqual(replacement), "same-size comparison");

            File.Delete(first);
            File.WriteAllText(record, first);
            Check(store.Previous(Id, output) == null, "missing record target");
            File.WriteAllBytes(temp, replacement);
            store.AcceptDownload(Id, "甲:乙?", temp);
            Check(store.Export(Id, output) == second, "reuse suffix after a numbering gap");
            Check(File.ReadAllLines(record).Length == 2, "append to legacy record without trailing newline");

            string renamed = Path.Combine(output, "已重命名.mp4");
            File.Move(second, renamed);
            File.WriteAllLines(record, new[] { renamed, "bad|path", Path.Combine(output, "ignored.txt") });
            File.WriteAllBytes(temp, replacement);
            store.AcceptDownload(Id, "不同标题", temp);
            Check(store.Export(Id, output) == renamed, "verified record reuse");

            File.WriteAllBytes(temp, original);
            store.AcceptDownload(Id, "CON.视频", temp);
            using (File.Open(record, FileMode.Open, FileAccess.Read, FileShare.Read))
                Throws<IOException>(() => store.Export(Id, output));
            Check(store.Has(Id), "record append failure must be retryable");
            string retry = store.Export(Id, output);
            Check(Path.GetFileName(retry) == "_CON.视频.mp4", "device name or retry");
            Check(Directory.GetFiles(output, "*.mp4").Length == 2, "unexpected duplicate");
            Check(!Directory.EnumerateFiles(root, "*.part*", SearchOption.AllDirectories).Any(), "part cleanup");
        }
    }
}
