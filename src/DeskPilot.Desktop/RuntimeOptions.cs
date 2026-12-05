namespace DeskPilot.Desktop;

public sealed record RuntimeOptions(string DataDirectory, bool Background, bool ExitRequested, bool Isolated)
{
    public static RuntimeOptions Parse(string[] args)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPilot");
        var defaultDirectory = directory;
        var explicitDirectory = false;
        for (var i = 0; i < args.Length; i++)
            if (args[i] == "--data-dir")
            {
                if (++i == args.Length) throw new ArgumentException("Missing data directory.");
                directory = Path.GetFullPath(args[i]);
                explicitDirectory = true;
            }
        var isolated = args.Contains("--isolated");
        if (isolated && (!explicitDirectory || string.Equals(Path.TrimEndingDirectorySeparator(directory),
                Path.TrimEndingDirectorySeparator(defaultDirectory), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Isolated runs require a separate explicit --data-dir.");
        return new(directory, args.Contains("--background"), args.Contains("--exit"), isolated);
    }
}
