using Microsoft.Win32;

namespace Sonora.Services;

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Sonora";

    public static bool SetEnabled(bool enabled, bool startMinimized)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key == null) return false;

            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                {
                    Log.Warn("开机启动失败：找不到当前程序路径");
                    return false;
                }

                var command = startMinimized ? $"\"{exe}\" --minimized" : $"\"{exe}\"";
                key.SetValue(ValueName, command, RegistryValueKind.String);
                RemoveStartupApprovedFlag();
                Log.Info("已写入开机启动: " + command);
                return true;
            }

            key.DeleteValue(ValueName, throwOnMissingValue: false);
            RemoveStartupApprovedFlag();
            Log.Info("已移除开机启动项");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("设置开机启动失败", ex);
            return false;
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    public static string? GetCommand()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) as string;
        }
        catch { return null; }
    }

    /// <summary>
    /// Windows can keep a Run entry disabled in StartupApproved. When the user
    /// explicitly enables Sonora, remove that disabled flag so it actually runs.
    /// </summary>
    private static void RemoveStartupApprovedFlag()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }
}
