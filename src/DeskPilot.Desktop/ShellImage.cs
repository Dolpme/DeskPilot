using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace DeskPilot.Desktop;

internal sealed class ShellImage : UserControl
{
    private readonly UiContext _context;
    private readonly string _path;
    private readonly bool _custom;
    private Bitmap? _bitmap;
    private int _generation;
    public ShellImage(UiContext context, string path, bool custom = false)
    {
        _context = context;
        _path = path;
        _custom = custom;
        Width = 28;
        Height = 28;
        Content = new PathIcon { Data = Geometry.Parse("M3,3 L15,3 L22,10 L22,26 L3,26 Z M15,3 L15,10 L22,10 M7,15 L18,15 M7,20 L18,20"), Foreground = new SolidColorBrush(Color.Parse("#DAA27E")), Width = 23, Height = 23 };
    }
    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var generation = ++_generation;
        try
        {
            var bitmap = await Task.Run(() =>
            {
                if (_custom && new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" }.Contains(Path.GetExtension(_path).ToLowerInvariant()) && new FileInfo(_path).Length <= 10 * 1024 * 1024)
                {
                    using var stream = File.OpenRead(_path);
                    return Bitmap.DecodeToWidth(stream, 32);
                }
                var png = _context.Icons.GetPng(_path);
                return png is null ? null : new Bitmap(new MemoryStream(png));
            });
            if (generation != _generation)
            {
                bitmap?.Dispose();
                return;
            }
            _bitmap?.Dispose();
            _bitmap = bitmap;
            if (bitmap is not null)
                Content = new Image { Source = bitmap, Width = 28, Height = 28 };
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { }
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _generation++;
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
}
