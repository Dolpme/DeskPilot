using System.Runtime.InteropServices;
using System.Drawing.Imaging;

namespace DeskPilot.Windows;

public sealed class WindowsShellIcons
{
    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    public byte[]? GetPng(string path)
    {
        var directory = Directory.Exists(path);
        var specific = Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".ico";
        var key = specific ? path : directory ? "<folder>" : Path.GetExtension(path);
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;
            var flags = 0x100u | 0x1u | (specific ? 0u : 0x10u);
            if (SHGetFileInfo(path, directory ? 0x10u : 0x80u, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags) == 0 || info.Icon == 0)
                return null;
            try
            {
                using var icon = Icon.FromHandle(info.Icon);
                using var bitmap = icon.ToBitmap();
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                if (_cache.Count >= 256)
                    _cache.Clear();
                var data = stream.ToArray();
                _cache[key] = data;
                return data;
            }
            finally { DestroyIcon(info.Icon); }
        }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public nint Icon; public int IconIndex; public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern nint SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyIcon(nint icon);
}
