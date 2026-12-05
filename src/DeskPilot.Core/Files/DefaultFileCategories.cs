using System.Security.Cryptography;
using System.Text;

namespace DeskPilot.Core.Files;

public static class DefaultFileCategories
{
    public const int Version = 1;
    private static readonly (string Name, string Extensions)[] Definitions =
    [
        ("文档", "pdf txt md doc docx xls xlsx ppt pptx csv rtf odt ods epub"),
        ("图像", "png jpg jpeg gif webp bmp svg ico tif tiff heic avif"),
        ("压缩包", "zip rar 7z tar gz bz2 xz tgz"),
        ("安装程序", "exe msi msix msixbundle appx appxbundle msp"),
        ("视频音频", "mp4 mkv mov avi webm wmv mp3 wav flac aac m4a ogg"),
        ("工程设计", "dwg dxf step stp iges igs stl blend psd ai fig sketch rvt sldprt sldasm"),
        ("代码资料", "cs csproj sln js ts tsx jsx py go rs java cpp c h hpp html css json yaml yml xml sql sh ps1 toml"),
        ("快捷方式", "lnk url"), ("未分类", ""), ("文件夹", "")
    ];
    public static Guid ZoneId(string name) => Identity("category:" + name);
    private static Guid Identity(string text) => new(SHA256.HashData(Encoding.UTF8.GetBytes("DeskPilot.default.v1:" + text)).AsSpan(0, 16));
    public static DesktopZone[] Zones(DateTimeOffset now) => Definitions.Select((d, i) => new DesktopZone(ZoneId(d.Name), d.Name, i, true, now)).ToArray();
    public static ClassificationRule[] Rules()
    {
        var rules = new List<ClassificationRule>();
        foreach (var d in Definitions)
            foreach (var ext in d.Extensions.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                rules.Add(ClassificationRule.Create(d.Name + " · ." + ext, 100, ZoneId(d.Name),
                    [ClassificationCondition.Create(ClassificationConditionType.ExtensionEquals, ext), ClassificationCondition.Create(ClassificationConditionType.EntryKindEquals, "File")],
                    id: Identity("extension:" + ext), isBuiltIn: true));
        rules.Add(ClassificationRule.Create("文件夹", 1000, ZoneId("文件夹"), [ClassificationCondition.Create(ClassificationConditionType.EntryKindEquals, "Directory")], id: Identity("folder"), isBuiltIn: true));
        rules.Add(ClassificationRule.Create("Shell快捷方式", 1000, ZoneId("快捷方式"), [ClassificationCondition.Create(ClassificationConditionType.EntryKindEquals, "Shortcut")], id: Identity("shortcut"), isBuiltIn: true));
        rules.Add(ClassificationRule.Create("未分类兜底", int.MinValue, ZoneId("未分类"), [ClassificationCondition.Create(ClassificationConditionType.FileNameWildcard, "*")], id: Identity("fallback"), isBuiltIn: true));
        return rules.ToArray();
    }
}
