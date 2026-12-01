using System.Text;

namespace Arcon.Logging;

// Один файл в сутки. Ошибки записи глотаем: журнал не должен ронять приложение.
public sealed class FileLogger : IAppLogger
{
    private readonly object _sync = new();

    public string LogDirectory { get; }

    public FileLogger(string logDirectory)
    {
        LogDirectory = logDirectory;
        try { Directory.CreateDirectory(logDirectory); }
        catch { }
    }

    public void Info(string message) => Write("INFO ", message, null);
    public void Warn(string message) => Write("WARN ", message, null);
    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" [").Append(level).Append("] ").Append(message);
            if (ex != null) sb.AppendLine().Append(ex);

            var file = Path.Combine(LogDirectory, $"netblocker-{DateTime.Now:yyyyMMdd}.log");
            lock (_sync)
                File.AppendAllText(file, sb.AppendLine().ToString(), Encoding.UTF8);
        }
        catch { }
    }
}
