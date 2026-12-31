using System;
using System.IO;

namespace Yingji
{
    internal static class FolderTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Folder: " + message);
        }

        private static void Reject(AppPaths paths, string input)
        {
            try { paths.NormalizeFolder(input); }
            catch (ArgumentException) { return; }
            catch (IOException) { return; }
            throw new Exception("Folder: invalid path accepted: " + input);
        }

        public static void Run(string tempRoot)
        {
            string root = Path.Combine(tempRoot, "folder-settings");
            var paths = new AppPaths(root);
            string preference = Path.Combine(root, "output.txt");
            string first = Path.Combine(root, "带 空格", "视频");
            string pasted = "  \"" + first.Replace('\\', '/') + "/\"  ";
            Check(paths.NormalizeFolder(pasted) == first, "quoted clipboard path");
            Check(!Directory.Exists(first) && !File.Exists(preference), "validation modified disk");
            paths.SetFolder(pasted);
            Check(Directory.Exists(first) && paths.Folder == first, "new folder not created");
            Check(new AppPaths(root).Folder == first, "selection did not persist");

            foreach (string input in new[] {
                null, "  ", "\"\"", @"\rooted", @"..\relative", @"C:relative", @"\\only-host",
                @"\\.\pipe\test", @"\\?\C:\test", @"\\host\share\bad?", preference,
                Path.Combine(root, "STAGE"), Path.Combine(root, "stage", "child"),
                Path.Combine(root, "safe", "..", "stage", "child"),
                Path.Combine(root, "aux.txt"), root + @"\bad*path", root + @"\bad:stream",
                root + @"\name.\child", Path.Combine(root, new string('a', 231 - root.Length))
            }) Reject(paths, input);
            Check(paths.NormalizeFolder(Path.GetPathRoot(root)) == Path.GetPathRoot(root), "drive root");

            string next = Path.Combine(root, "stage-backup");
            using (File.Open(preference, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool failed = false;
                try { paths.SetFolder(next); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                Check(failed, "preference lock ignored");
            }
            Check(paths.Folder == first && new AppPaths(root).Folder == first, "failed save lost the previous choice");
            Check(Directory.GetFiles(root, "*.tmp").Length == 0, "temporary settings not cleaned up");
            paths.SetFolder(next);
            Check(new AppPaths(root).Folder == next, "change did not persist");
            Directory.Delete(next);
            var reloaded = new AppPaths(root);
            Check(reloaded.Folder == next && !Directory.Exists(next), "unavailable destination silently changed");
            reloaded.SetFolder(next);
            Check(Directory.Exists(next), "missing destination not recreated");
        }
    }
}
