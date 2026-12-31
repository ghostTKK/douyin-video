using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Retain the unused COM methods in their original vtable positions.
[ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IServiceProvider
{
    void QueryService(ref Guid serviceId, ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IShellBrowser browser);
}

[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellBrowser
{
    void GetWindow();
    void ContextSensitiveHelp();
    void InsertMenusSB();
    void SetMenuSB();
    void RemoveMenusSB();
    void SetStatusTextSB();
    void EnableModelessSB();
    void TranslateAcceleratorSB();
    void BrowseObject();
    void GetViewStateStream();
    void GetControlWindow();
    void SendControlMsg();
    void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
}

[ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFolderView
{
    void GetCurrentViewMode();
    void SetCurrentViewMode();
    void GetFolder();
    void Item(int index, out IntPtr child);
    void ItemCount(int flags, out int count);
}

static class Capture
{
    const int AllItems = 2;
    const uint FileSystemPath = 0x80058000;
    static readonly Regex Video = new Regex(@"\.(mp4|m4v|mov|avi|mkv|webm|flv|wmv|ts|mts|m2ts|3gp|mpg|mpeg)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr pidl, uint flags, IntPtr attrs);

    [DllImport("shell32.dll")]
    static extern IntPtr ILCombine(IntPtr parent, IntPtr item);

    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern int SHGetNameFromIDList(IntPtr id, uint flags,
        [MarshalAs(UnmanagedType.LPWStr)] out string name);

    static List<string> ReadView(object window, string selectedFolder)
    {
        var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        var iid = typeof(IShellBrowser).GUID;
        IShellBrowser browser;
        ((IServiceProvider)window).QueryService(ref service, ref iid, out browser);
        object shellView;
        browser.QueryActiveShellView(out shellView);
        var view = (IFolderView)shellView;
        int count;
        view.ItemCount(AllItems, out count);
        var paths = new List<string>();
        IntPtr parent;
        Marshal.ThrowExceptionForHR(SHParseDisplayName(selectedFolder, IntPtr.Zero, out parent, 0, IntPtr.Zero));
        try
        {
            for (int i = 0; i < count; i++)
            {
                IntPtr child = IntPtr.Zero, full = IntPtr.Zero;
                try
                {
                    view.Item(i, out child);
                    if (child == IntPtr.Zero) throw new IOException("文件夹已变化，请重试。");
                    full = ILCombine(parent, child);
                    if (full == IntPtr.Zero) throw new OutOfMemoryException();
                    string file;
                    if (SHGetNameFromIDList(full, FileSystemPath, out file) == 0 &&
                        File.Exists(file) && Video.IsMatch(file)) paths.Add(file);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(full);
                    Marshal.FreeCoTaskMem(child);
                }
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(parent);
        }
        string currentFolder = ((dynamic)window).Document.Folder.Self.Path;
        if (!String.Equals(currentFolder, selectedFolder, StringComparison.OrdinalIgnoreCase))
            throw new IOException("文件夹已变化，请重试。");
        return paths;
    }

    [STAThread]
    static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            var windows = new List<object>();
            var folders = new List<string>();
            foreach (dynamic window in shell.Windows())
            {
                try
                {
                    string path = window.Document.Folder.Self.Path;
                    if (!Directory.Exists(path)) continue;
                    windows.Add(window);
                    folders.Add(path);
                    Console.Error.WriteLine("{0}  {1}", windows.Count, path);
                }
                catch (COMException) { } // The window may have closed while enumerating.
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { } // Not a folder window.
            }
            if (windows.Count == 0) throw new IOException("请先在资源管理器中打开视频文件夹。");
            Console.Error.Write("输入视频文件夹前的数字，按回车（取消请输入 0） ");
            int choice;
            if (!int.TryParse(Console.ReadLine(), out choice) || choice <= 0 || choice > windows.Count) return 1;
            var paths = ReadView(windows[choice - 1], folders[choice - 1]);
            if (paths.Count == 0) throw new IOException("当前窗口没有可读取的视频。");
            Console.Error.WriteLine("共 {0} 条视频，前 5 条如下", paths.Count);
            for (int i = 0; i < Math.Min(5, paths.Count); i++)
                Console.Error.WriteLine("{0}  {1}", i + 1, Path.GetFileName(paths[i]));
            Console.Error.Write("顺序正确请输入 Y 并回车，其他键取消 ");
            if (!String.Equals(Console.ReadLine(), "Y", StringComparison.OrdinalIgnoreCase)) return 1;
            foreach (string file in paths) Console.WriteLine(file);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
