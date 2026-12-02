using System.Runtime.InteropServices;

namespace Sonora.Services;

public static class ShortcutService
{
    public static bool CreateDesktopShortcut()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var linkPath = Path.Combine(desktop, "声境 Sonora.lnk");

            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return false;
            dynamic shell = Activator.CreateInstance(type)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(linkPath);
                shortcut.TargetPath = exe;
                shortcut.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
                shortcut.IconLocation = exe + ",0";
                shortcut.Description = "声境 Sonora · 系统级音频调音与自动场景切换";
                shortcut.WindowStyle = 1;
                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
            Log.Info("已创建桌面快捷方式: " + linkPath);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("创建桌面快捷方式失败", ex);
            return false;
        }
    }
}
