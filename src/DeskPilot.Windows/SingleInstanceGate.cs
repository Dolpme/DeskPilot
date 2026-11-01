using System.Security.Cryptography;
using System.Text;

namespace DeskPilot.Windows;

public sealed class SingleInstanceGate : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activation;
    private readonly EventWaitHandle _shutdown;
    public bool IsPrimary
    {
        get;
    }
    public SingleInstanceGate(string dataDirectory, bool requestExit = false)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataDirectory).ToUpperInvariant())))[..24];
        _mutex = new Mutex(true, "Local\\DeskPilot-" + id, out var primary);
        IsPrimary = primary;
        _activation = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DeskPilot-Activate-" + id);
        _shutdown = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DeskPilot-Shutdown-" + id);
        if (!primary)
        {
            if (requestExit)
                _shutdown.Set();
            else
                _activation.Set();
        }
    }
    public bool HasActivationRequest() => _activation.WaitOne(0);
    public bool HasShutdownRequest() => _shutdown.WaitOne(0);
    public void Dispose()
    {
        if (IsPrimary)
            _mutex.ReleaseMutex();
        _mutex.Dispose();
        _activation.Dispose();
        _shutdown.Dispose();
    }
}
