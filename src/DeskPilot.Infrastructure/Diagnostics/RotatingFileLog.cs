namespace DeskPilot.Infrastructure.Diagnostics;

/// <summary>Bounds application-owned diagnostics without recording user task or note content.</summary>
public sealed class RotatingFileLog(string path)
{
    private readonly object _gate = new();
    public void Write(string message)
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length >= 1024 * 1024)
                {
                    for (var i = 2; i >= 1; i--)
                        if (File.Exists(path + "." + i))
                            File.Move(path + "." + i, path + "." + (i + 1), true);
                    File.Move(path, path + ".1", true);
                }
                if (message.Length > 32768)
                    message = message[..32768] + " [truncated]";
                File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
