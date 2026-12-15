using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Threading;
class Setup
{
    const string Name = "会议助手", Reg = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MeetingDesk";
    static string dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MeetingDesk");
    static string app = Path.Combine(dir, "MeetingDesk.exe");
    static string[] links = {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk")
    };
    static bool Ask(string s) => MessageBox.Show(s, Name, MessageBoxButtons.OKCancel,
                                                 MessageBoxIcon.Information) == DialogResult.OK;
    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = args.Contains("/quiet");
        try
        {
            if (args.Contains("/remove"))
            {
                if (!quiet && !Ask("卸载会议助手？本机知识库、录音和设置会保留。"))
                    return 0;
                var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(Application.ExecutablePath, tmp);
                Process.Start(tmp, "/cleanup " + Process.GetCurrentProcess().Id);
                return 0;
            }
            bool remove = args.Contains("/cleanup");
            if (remove)
            {
                try
                {
                    Process.GetProcessById(int.Parse(args[1])).WaitForExit();
                }
                catch (ArgumentException)
                {
                }
            }
            if (Mutex.TryOpenExisting(@"Local\MeetingDeskStandalone", out var mutex))
            {
                mutex.Dispose();
                throw new Exception("请先关闭正在运行的独立会议助手。");
            }
            if (!remove && !quiet &&
                !Ask("安装到当前用户目录并创建桌面快捷方式？\n\n" + dir +
                     "\n\n需要 Windows 10/11 x64 和 Microsoft Edge WebView2。"))
                return 0;
            Directory.CreateDirectory(dir);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            using (var z =
                       new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip")))
            {
                foreach (var item in z.Entries)
                {
                    string path = Path.GetFullPath(Path.Combine(dir, item.FullName));
                    if (!path.StartsWith(dir + Path.DirectorySeparatorChar,
                                         StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException();
                    if (remove)
                    {
                        File.Delete(path);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var output = File.Create(path)) using (var input = item.Open())
                        input.CopyTo(output);
                }
            }
            foreach (string link in links)
            {
                dynamic shortcut = shell.CreateShortcut(link);
                if (File.Exists(link) &&
                    !string.Equals((string)shortcut.TargetPath, app, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("同名快捷方式已存在，请先重命名 " + link);
                if (remove)
                    File.Delete(link);
                else
                {
                    shortcut.TargetPath = app;
                    shortcut.WorkingDirectory = dir;
                    shortcut.Description = "会议助手 · ima 和 Qwen";
                    shortcut.Save();
                }
            }
            var uninstall = Path.Combine(dir, "Setup.exe");
            if (remove)
            {
                File.Delete(uninstall);
                Registry.CurrentUser.DeleteSubKeyTree(Reg, false);
                MessageBox.Show("会议助手已卸载，个人数据已保留。", Name);
                return 0;
            }
            if (!string.Equals(Application.ExecutablePath, uninstall, StringComparison.OrdinalIgnoreCase))
                File.Copy(Application.ExecutablePath, uninstall, true);
            using (var key = Registry.CurrentUser.CreateSubKey(Reg))
            {
                key.SetValue("DisplayName", Name);
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("DisplayIcon", app);
                key.SetValue("InstallLocation", dir);
                key.SetValue("UninstallString", "\"" + uninstall + "\" /remove");
            }
            if (!quiet && Ask("安装完成。现在打开会议助手？"))
                Process.Start(app);
            return 0;
        }
        catch (Exception e)
        {
            if (!quiet)
                MessageBox.Show(e.Message, Name);
            return 1;
        }
    }
}
