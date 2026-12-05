using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using System.Runtime.InteropServices;
using Avalonia.Media;
using Avalonia.VisualTree;
using DeskPilot.Application.Abstractions;
using DeskPilot.Application.Services;
using DeskPilot.Core.Workspaces;
using DeskPilot.Desktop;
using DeskPilot.Infrastructure.Persistence;
using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Desktop.Tests;

public sealed class FloatingCornerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DeskPilotCorners", Guid.NewGuid().ToString("N"));

    [AvaloniaTheory]
    [InlineData(360, 440)]
    [InlineData(520, 580)]
    [InlineData(760, 720)]
    public async Task FloatingSurface_PreservesAlphaCornersAcrossResizeAndCollapse(int width, int height)
    {
        var database = new SqliteDatabase(Path.Combine(_directory, "corners.db"));
        await database.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        var profile = service.State.ActiveProfile;
        var state = profile.Widgets.First(w => w.Kind == WidgetKind.Calendar);
        var window = new WidgetWindow(new UiContext(service, new WindowsFileCatalog()), profile.Id, state);
        window.Show();
        try
        {
            // Prefer blur for readable content over desktop icons; retain transparent fallback.
            // The independent geometry assertions below continue to verify rounded clipping.
            Assert.Equal(new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent }, window.TransparencyLevelHint);
            Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color);
            foreach (var collapsed in new[] { false, true, false })
            {
                window.Apply(state with { Width = width, Height = height, IsCollapsed = collapsed });
                window.UpdateLayout();
                var frame = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloatingFrame");
                var clip = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloatingSurfaceClip");
                var geometry = Assert.IsType<RectangleGeometry>(clip.Clip);
                Assert.Equal(new CornerRadius(16), frame.CornerRadius);
                Assert.Equal(new Rect(clip.Bounds.Size), geometry.Rect);
                Assert.Equal(16, geometry.RadiusX);
                Assert.Equal(16, geometry.RadiusY);
                Assert.False(geometry.FillContains(default));
                Assert.True(geometry.FillContains(new Point(clip.Bounds.Width / 2, clip.Bounds.Height / 2)));
                Assert.True(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WidgetHideButton").IsEffectivelyVisible);
            }
        }
        finally { await window.FlushAsync(); window.CloseForTransition(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 1)]
    [InlineData(false, 1.25)]
    [InlineData(false, 1.5)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 1.25)]
    [InlineData(true, 1.5)]
    [InlineData(true, 2)]
    public async Task FloatingCorners_RenderTransparentExteriorAndAntialiasedEdges(bool light, double scale)
    {
        var database = new SqliteDatabase(Path.Combine(_directory, "pixels.db"));
        await database.InitializeAsync();
        using var service = new WorkbenchService(new SqliteWorkbenchRepository(database), new SystemClock());
        await service.InitializeAsync();
        var profile = service.State.ActiveProfile;
        var state = profile.Widgets.First(w => w.Kind == WidgetKind.Calendar);
        var window = new WidgetWindow(new UiContext(service, new WindowsFileCatalog()), profile.Id,
            state with { Width = 360, Height = 440 });
        window.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        window.Show();
        try
        {
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var surface = (Control)window.Content!;
            var size = new PixelSize((int)Math.Ceiling(surface.Bounds.Width * scale), (int)Math.Ceiling(surface.Bounds.Height * scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bitmap.Render(surface);
            var stride = size.Width * 4;
            var pixels = new byte[stride * size.Height];
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), pixels.Length, stride); }
            finally { pin.Free(); }
            // Skia's BGRA8888/RGBA8888 output stores alpha in byte 3.
            byte Alpha(int x, int y) => pixels[y * stride + x * 4 + 3];
            Assert.Equal(0, Alpha(0, 0));
            Assert.Equal(0, Alpha(size.Width - 1, 0));
            Assert.Equal(0, Alpha(0, size.Height - 1));
            Assert.Equal(0, Alpha(size.Width - 1, size.Height - 1));
            var radius = (int)(16 * scale);
            foreach (var right in new[] { false, true })
            foreach (var bottom in new[] { false, true })
            {
                var partial = 0;
                for (var y = 0; y < radius; y++)
                for (var x = 0; x < radius; x++)
                {
                    var alpha = Alpha(right ? size.Width - 1 - x : x, bottom ? size.Height - 1 - y : y);
                    if (alpha is > 0 and < 200) partial++;
                }
                Assert.True(partial >= 8, $"Expected alpha coverage at corner right={right}, bottom={bottom}, scale={scale}; partial={partial}");
            }
            Assert.True(Alpha(size.Width / 2, (int)(24 * scale)) >= 230, "Window content must remain visible.");
            var evidence = Environment.GetEnvironmentVariable("DESKPILOT_RENDER_EVIDENCE");
            if (!string.IsNullOrEmpty(evidence))
            {
                Directory.CreateDirectory(evidence);
                bitmap.Save(Path.Combine(evidence, $"floating-{(light ? "light" : "dark")}-{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}x.png"));
            }
        }
        finally { await window.FlushAsync(); window.CloseForTransition(); }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
