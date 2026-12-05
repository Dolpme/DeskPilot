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
                var rotating=path+".rotating";
                if (File.Exists(rotating) && !File.Exists(path)) File.Move(rotating,path);
                if (File.Exists(path) && new FileInfo(path).Length >= 1024 * 1024)
                {
                    // Acquire the live file first. A reader denying delete sharing must not
                    // shift history on every retry and silently discard earlier archives.
                    File.Move(path,rotating);
                    try
                    {
                        for (var i = 2; i >= 1; i--)
                            if (File.Exists(path + "." + i))
                                File.Move(path + "." + i, path + "." + (i + 1), true);
                        File.Move(rotating,path + ".1",true);
                    }
                    catch
                    {
                        if (File.Exists(rotating) && !File.Exists(path)) File.Move(rotating,path);
                        throw;
                    }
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
