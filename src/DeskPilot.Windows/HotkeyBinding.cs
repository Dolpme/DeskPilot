namespace DeskPilot.Windows;

public sealed record HotkeyBinding(uint Modifiers, uint VirtualKey)
{
    public static HotkeyBinding Parse(string value)
    {
        var parts = value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        uint modifiers = 0;
        foreach (var part in parts.SkipLast(1))
            modifiers |= part.ToLowerInvariant() switch
            {
                "ctrl" => 2u,
                "alt" => 1u,
                "shift" => 4u,
                _ => throw new ArgumentException("仅支持 Ctrl、Alt、Shift 修饰键。")
            };
        if (parts.Length < 2 || modifiers == 0 || !Enum.TryParse<Keys>(parts[^1], true, out var key) || key == Keys.None || (uint)key > 255)
            throw new ArgumentException("快捷键格式示例：Ctrl+Alt+Space。");
        return new(modifiers | 0x4000, (uint)key);
    }
}
