using System.Globalization;
using System.Text;

namespace PriceMonitor.Services;

public class CollectionFileLogger
{
    private readonly string _logPath;
    private readonly ILogger<CollectionFileLogger> _logger;
    private readonly object _sync = new();

    public CollectionFileLogger(string logPath, ILogger<CollectionFileLogger> logger)
    {
        _logPath = logPath;
        _logger = logger;
    }

    public string LogPath => _logPath;

    public void Info(string message) => Write("INFO", message);

    public void Success(string message) => Write("OK", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var line = $"{timestamp} [{level}] {message}{Environment.NewLine}";
            lock (_sync)
            {
                File.AppendAllText(_logPath, line, new UTF8Encoding(false));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось записать строку в файл журнала {LogPath}", _logPath);
        }
    }
}
