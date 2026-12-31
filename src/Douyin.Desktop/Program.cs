using System;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.CompilerServices;
using System.Reflection;

[assembly: AssemblyTitle("映集 · 主页视频提取")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: InternalsVisibleTo("DesktopTests")]

namespace Yingji
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\Yingji.Douyin.Desktop", out first))
            {
                if (!first)
                {
                    MessageBox.Show("映集已打开，请切换到现有窗口。");
                    return;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var window = new MainWindow(new AppPaths()))
                        Application.Run(window);
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.GetBaseException().Message, "映集启动失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
