using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Yingji
{
    internal sealed class VideoStore
    {
        private static readonly Regex ValidId = new Regex(@"\A[0-9]{15,22}\z");
        private static readonly Regex Device = new Regex(
            @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private readonly string records;
        public string StageDirectory { get; private set; }

        public VideoStore(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) throw new ArgumentException("未设置数据目录。");
            string directory = Path.GetFullPath(root);
            StageDirectory = Path.Combine(directory, "stage");
            records = Path.Combine(directory, "records");
            Directory.CreateDirectory(StageDirectory);
        }

        private string Slot(string id)
        {
            if (id == null || !ValidId.IsMatch(id)) throw new ArgumentException("作品编号无效。");
            return Path.Combine(StageDirectory, id + ".mp4");
        }

        public bool Has(string id)
        {
            string file = Slot(id);
            return File.Exists(file) && File.Exists(file + ".title");
        }

        public string ReadTitle(string id)
        {
            string title = File.ReadAllText(Slot(id) + ".title", Utf8).Trim();
            if (title.Length == 0) throw new InvalidDataException("暂存视频缺少标题。");
            return title;
        }

        public IEnumerable<string> StagedIds()
        {
            foreach (string file in Directory.EnumerateFiles(StageDirectory, "*.mp4"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (ValidId.IsMatch(id) && Has(id)) yield return id;
            }
        }

        public void AcceptDownload(string id, string title, string tempFile)
        {
            string target = Slot(id);
            if (String.IsNullOrWhiteSpace(title)) throw new InvalidDataException("缺少作品标题。");
            if (File.Exists(target) || File.Exists(target + ".title"))
                throw new IOException("临时区已有同编号文件，请先查看临时区。");

            string part = Path.Combine(StageDirectory, Path.GetRandomFileName() + ".part");
            try
            {
                File.Copy(tempFile, part, false);
                ValidateMp4(part);
                File.WriteAllText(part + ".title", title.Trim(), Utf8);
                File.Move(part, target);
                try { File.Move(part + ".title", target + ".title"); }
                catch
                {
                    File.Delete(target);
                    throw;
                }
            }
            finally
            {
                TryDelete(part);
                TryDelete(part + ".title");
            }
            TryDelete(tempFile);
        }

        // Inspect top-level box boundaries without loading the media payload.
        private static void ValidateMp4(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                bool movie = false, media = false;
                int count = 0;
                var invalid = new InvalidDataException("MP4 结构无效或文件不完整。");
                while (stream.Position < stream.Length)
                {
                    long start = stream.Position;
                    long remaining = stream.Length - start;
                    if (++count > 16384 || remaining < 8) throw invalid;
                    ulong size = ReadSize(reader, 4);
                    string type = Encoding.ASCII.GetString(reader.ReadBytes(4));
                    if (size == 1)
                    {
                        if (remaining < 16) throw invalid;
                        size = ReadSize(reader, 8);
                    }
                    else if (size == 0) size = (ulong)remaining;
                    long header = stream.Position - start;
                    if (size < (ulong)header || size > (ulong)remaining) throw invalid;
                    long payload = (long)size - header;
                    if (start == 0 && (type != "ftyp" || payload < 8)) throw invalid;
                    if (type == "moov" && payload >= 8) movie = true;
                    if (type == "mdat" && payload > 0) media = true;
                    stream.Position = start + (long)size;
                }
                if (!movie || !media) throw invalid;
            }
        }

        private static ulong ReadSize(BinaryReader reader, int length)
        {
            ulong value = 0;
            for (int i = 0; i < length; i++) value = (value << 8) | reader.ReadByte();
            return value;
        }

        private string Destination(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("请选择保存目录。");
            string full = Path.GetFullPath(directory);
            if (full.Length > Path.GetPathRoot(full).Length) full = full.TrimEnd(Path.DirectorySeparatorChar);
            if ((full + Path.DirectorySeparatorChar).StartsWith(StageDirectory + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new IOException("保存目录不能位于临时区内。");
            if (full.Length > 230) throw new PathTooLongException("请使用较短的保存路径。");
            return full;
        }

        private static string SafeStem(string title, string directory)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) title = title.Replace(invalid, '_');
            title = title.Trim().TrimEnd(' ', '.');
            if (title.Length == 0) title = "未命名";
            if (Device.IsMatch(title)) title = "_" + title;
            // Leave space for the extension and a numeric suffix on legacy Windows.
            int limit = 240 - directory.Length;
            if (title.Length > limit)
            {
                if (Char.IsHighSurrogate(title[limit - 1])) limit--;
                title = title.Substring(0, limit).TrimEnd(' ', '.');
            }
            return title;
        }

        private static bool RegularMp4(string path)
        {
            return String.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase)
                && File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }

        private IEnumerable<string> Recorded(string id, string directory)
        {
            string record = Path.Combine(records, id + ".txt");
            if (!File.Exists(record)) yield break;
            string[] lines = File.ReadAllLines(record, Utf8);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string file = lines[i].Trim();
                try
                {
                    if (!Path.IsPathRooted(file)) continue;
                    file = Path.GetFullPath(file);
                    if (!String.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase)
                        || !RegularMp4(file)) continue;
                }
                catch (ArgumentException) { continue; }
                catch (NotSupportedException) { continue; }
                catch (PathTooLongException) { continue; }
                yield return file;
            }
        }

        public string Previous(string id, string destination)
        {
            Slot(id);
            foreach (string file in Recorded(id, Destination(destination))) return file;
            return null;
        }

        private static bool Identical(string source, string candidate)
        {
            using (var left = File.OpenRead(source))
            using (var right = File.OpenRead(candidate))
            {
                if (left.Length != right.Length) return false;
                var a = new byte[65536];
                var b = new byte[a.Length];
                int length;
                while ((length = left.Read(a, 0, a.Length)) > 0)
                {
                    int offset = 0;
                    while (offset < length)
                    {
                        int n = right.Read(b, offset, length - offset);
                        if (n == 0) return false;
                        offset += n;
                    }
                    for (int i = 0; i < length; i++) if (a[i] != b[i]) return false;
                }
                return true;
            }
        }

        private string CopyOrReuse(string id, string source, string directory)
        {
            foreach (string previous in Recorded(id, directory))
                if (Identical(source, previous)) return previous;

            string stem = SafeStem(ReadTitle(id), directory);
            var names = new Regex(@"\A" + Regex.Escape(stem) + @"(?: \([0-9]+\))?\.mp4\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (string file in Directory.EnumerateFiles(directory, "*.mp4"))
                if (names.IsMatch(Path.GetFileName(file)) && RegularMp4(file) && Identical(source, file))
                    return file;

            string target = Path.Combine(directory, stem + ".mp4");
            for (int i = 2; File.Exists(target) || Directory.Exists(target); i++)
                target = Path.Combine(directory, stem + " (" + i + ").mp4");

            // Publish only a complete file. File.Move also rejects a concurrent collision.
            string part = Path.Combine(directory, Path.GetRandomFileName() + ".part");
            try
            {
                File.Copy(source, part, false);
                if (!Identical(source, part)) throw new IOException("保存副本与暂存文件不一致。");
                File.Move(part, target);
                return target;
            }
            finally { TryDelete(part); }
        }

        public string Export(string id, string destination)
        {
            string source = Slot(id);
            if (!Has(id)) throw new FileNotFoundException("临时区中没有该作品或标题。");
            string directory = Destination(destination);
            ValidateMp4(source);
            Directory.CreateDirectory(directory);
            Directory.CreateDirectory(records);
            string result = CopyOrReuse(id, source, directory);
            string record = Path.Combine(records, id + ".txt");
            // Never remove the staged pair until the file and its record are both saved.
            using (var log = new FileStream(record, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
            {
                bool separator = log.Seek(0, SeekOrigin.End) > 0;
                if (separator)
                {
                    log.Seek(-1, SeekOrigin.End);
                    separator = log.ReadByte() != '\n';
                }
                byte[] line = Utf8.GetBytes((separator ? Environment.NewLine : "") + result + Environment.NewLine);
                log.Write(line, 0, line.Length);
                log.Flush(true);
            }

            string cleanup = Path.Combine(StageDirectory, Path.GetRandomFileName() + ".part");
            File.Move(source, cleanup);
            try { File.Move(source + ".title", cleanup + ".title"); }
            catch
            {
                File.Move(cleanup, source);
                throw;
            }
            TryDelete(cleanup);
            TryDelete(cleanup + ".title");
            return result;
        }

        private static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
