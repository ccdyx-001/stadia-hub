using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;

namespace StadiaHub.Uninstaller;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        string dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string script = Path.Combine(dir, "tools", "uninstall", "uninstall.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show(
                "找不到卸载脚本：\n" + script + "\n\n请把 StadiaHubUninstall.exe 留在 StadiaHub 安装目录（与 StadiaHub.exe 同级），不要单独复制它。",
                "Stadia Hub 卸载程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell)) powershell = "powershell.exe";

        var psi = new ProcessStartInfo
        {
            FileName = powershell,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = dir,
        };
        foreach (string arg in new[] { "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-InstallDir", dir })
            psi.ArgumentList.Add(arg);
        try
        {
            Process.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // UAC cancelled: nothing to do.
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法启动卸载程序：\n" + ex.Message, "Stadia Hub 卸载程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
