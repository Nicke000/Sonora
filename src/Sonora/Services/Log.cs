using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Sonora.Services;

public static class Log
{
    private static readonly object Sync = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sonora", "logs");
    private static readonly string FilePath = Path.Combine(Dir, "sonora.log");

    public static string LogDirectory => Dir;
    public static string LogFile => FilePath;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : message + Environment.NewLine + ex);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Dir);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 2 * 1024 * 1024)
                {
                    var backup = Path.Combine(Dir, "sonora.old.log");
                    try { File.Copy(FilePath, backup, true); } catch { }
                    File.WriteAllText(FilePath, "");
                }
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // logging must never crash the app
        }
    }
}
