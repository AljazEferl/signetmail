using System.Globalization;
using System.Text;

namespace SignetMail.Agent;

internal interface IAgentLog
{
    void Info(string message);
    void Error(string message, Exception? exception = null);
}

/// <summary>
/// Preprost dnevnik v <c>%LOCALAPPDATA%\SignetMail\agent.log</c>.
/// Ko preseže 1 MB, se prejšnji shrani kot agent.log.1 (ena rezervna kopija).
/// </summary>
internal sealed class FileAgentLog : IAgentLog
{
    private const long MaxBytes = 1024 * 1024;
    private readonly string _path;

    public FileAgentLog(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Rotate();
    }

    public void Info(string message) => Append("INFO ", message);

    public void Error(string message, Exception? exception = null) =>
        Append("ERROR", exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");

    private void Append(string level, string message)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} {level} {message}{Environment.NewLine}");
        try
        {
            File.AppendAllText(_path, line, Encoding.UTF8);
        }
        catch (IOException)
        {
            // Dnevnik ne sme nikoli podreti agenta.
        }
    }

    private void Rotate()
    {
        try
        {
            if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
            {
                File.Move(_path, _path + ".1", overwrite: true);
            }
        }
        catch (IOException)
        {
        }
    }
}
