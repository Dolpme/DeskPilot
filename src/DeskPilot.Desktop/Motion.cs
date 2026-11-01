using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;

namespace DeskPilot.Desktop;

internal static class Motion
{
    public static async Task RevealAsync(Control content, bool reducedMotion)
    {
        if (reducedMotion)
            return;
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(160),
            Easing = new CubicEaseOut(),
            Children =
        {
            new KeyFrame{Cue=new Cue(0),Setters={new Setter(Visual.OpacityProperty,0.78)}},
            new KeyFrame{Cue=new Cue(1),Setters={new Setter(Visual.OpacityProperty,1d)}}
        }
        };
        await animation.RunAsync(content);
    }
}
