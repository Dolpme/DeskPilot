using System.IO.Compression;
using System.Text.Json;

namespace DeskPilot.Installer;

public sealed class Installation
{
    private const string ReceiptName = "deskpilot-install.json";
    private const string ProductId = "DeskPilot.per-user.v1";
    private sealed record Receipt(string Product, string Version, string[] Files);
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeskPilot");
    public static string ResolveEntry(string directory, string relative)
    {
        var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new InvalidDataException("Archive contains an absolute path.");
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive escapes installation directory.");
        return path;
    }
    private static void CheckDirectory(string directory)
    {
        var full = Path.GetFullPath(directory);
        if (string.Equals(Path.GetPathRoot(full)?.TrimEnd('\\'), full.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Cannot install at a drive root.");
        for (var current = new DirectoryInfo(full); current is not null; current = current.Parent)
            if (current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Installation path cannot contain links or junctions.");
    }
    public void Install(Stream payload, string directory, string installerPath, IInstallationIntegration? integration = null)
    {
        directory = Path.GetFullPath(directory);
        CheckDirectory(directory);
        var prior = ReadReceipt(directory);
        if (Directory.Exists(directory) && prior is null && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException("Choose an empty directory or an existing DeskPilot installation.");
        Directory.CreateDirectory(directory);
        var staging = Path.Combine(directory, ".install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var rollback = Path.Combine(directory, ".rollback-" + Guid.NewGuid().ToString("N"));
        var rollbackComplete = true;
        try
        {
            var files = new List<string>();
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read, true))
                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith('/'))
                        continue;
                    var path = ResolveEntry(staging, entry.FullName);
                    if (files.Contains(entry.FullName, StringComparer.OrdinalIgnoreCase))
                        throw new InvalidDataException("Duplicate archive entry.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    entry.ExtractToFile(path);
                    files.Add(entry.FullName);
                }
            if (!File.Exists(Path.Combine(staging, "DeskPilot.exe")))
                throw new InvalidDataException("Payload has no DeskPilot executable.");
            File.Copy(installerPath, Path.Combine(staging, "DeskPilot.Uninstall.exe"));
            files.Add("DeskPilot.Uninstall.exe");
            // Only installation-owned files can be replaced; never overwrite an unrelated file.
            foreach (var file in files)
            {
                var destination = ResolveEntry(directory, file);
                CheckDirectory(Path.GetDirectoryName(destination)!);
                if (File.Exists(destination) && File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Installed files cannot be links.");
                if (File.Exists(destination) && prior?.Files.Contains(file, StringComparer.OrdinalIgnoreCase) != true)
                    throw new IOException("An unrelated file blocks installation: " + file);
            }
            // Preflight exclusive access before replacing any file (running instances block upgrades).
            foreach (var file in prior?.Files ?? [])
            {
                var path = ResolveEntry(directory, file);
                if (File.Exists(path))
                {
                    using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
            }
            Directory.CreateDirectory(rollback);
            var moved = new List<string>();
            var installed = new List<string>();
            var integrationAttempted = false;
            try
            {
                rollbackComplete = false;
                foreach (var file in prior?.Files ?? [])
                {
                    var path = ResolveEntry(directory, file);
                    if (!File.Exists(path))
                        continue;
                    var saved = ResolveEntry(rollback, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Move(path, saved);
                    moved.Add(file);
                }
                foreach (var file in files)
                {
                    var target = ResolveEntry(directory, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(ResolveEntry(staging, file), target);
                    installed.Add(file);
                }
                var receipt = Path.Combine(staging, ReceiptName);
                File.WriteAllText(receipt, JsonSerializer.Serialize(new Receipt(ProductId, typeof(Installation).Assembly.GetName().Version!.ToString(3), files.ToArray())));
                if (integration is not null)
                {
                    integrationAttempted = true;
                    integration.Apply(directory);
                }
                // Publish the receipt last: a shell or receipt failure still has the
                // previous receipt and original payload available for compensation.
                File.Move(receipt, Path.Combine(directory, ReceiptName), true);
                rollbackComplete = true;
            }
            catch (Exception failure)
            {
                var errors = new List<Exception>();
                if (integrationAttempted)
                    try { integration!.Rollback(); } catch (Exception rollbackFailure) { errors.Add(rollbackFailure); }
                var filesRestored = true;
                foreach (var file in installed)
                    try { File.Delete(ResolveEntry(directory, file)); }
                    catch (Exception rollbackFailure) { filesRestored = false; errors.Add(rollbackFailure); }
                foreach (var file in moved)
                    try { File.Move(ResolveEntry(rollback, file), ResolveEntry(directory, file)); }
                    catch (Exception rollbackFailure) { filesRestored = false; errors.Add(rollbackFailure); }
                rollbackComplete = filesRestored;
                if (errors.Count > 0)
                    throw new AggregateException("Installation failed and compensation was incomplete; preserve the error log and rollback directory.", new[] { failure }.Concat(errors));
                throw;
            }
        }
        finally
        {
            RemoveTemporary(directory, staging);
            // A failed rollback retains original files for recovery rather than deleting them.
            if (rollbackComplete)
                RemoveTemporary(directory, rollback);
        }
    }
    private static void RemoveTemporary(string directory, string temporary)
    {
        var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(temporary);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Temporary directory escapes installation root.");
        if (!Directory.Exists(full))
            return;
        CheckDirectory(full);
        Directory.Delete(full, true);
    }
    public void Uninstall(string directory)
    {
        directory = Path.GetFullPath(directory);
        CheckDirectory(directory);
        var receipt = ReadReceipt(directory) ?? throw new IOException("No valid DeskPilot installation receipt.");
        // Validate the complete list before removing anything.
        foreach (var file in receipt.Files)
        {
            var path = ResolveEntry(directory, file);
            CheckDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path))
            {
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Installed files cannot be links.");
                using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
        }
        foreach (var file in receipt.Files)
        {
            var path = ResolveEntry(directory, file);
            // Reject links in the installed tree before touching files.
            CheckDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path))
                File.Delete(path);
        }
        File.Delete(Path.Combine(directory, ReceiptName));
        var ownedDirectories = receipt.Files.Select(f => Path.GetDirectoryName(ResolveEntry(directory, f))!).Where(p => !string.Equals(p, directory, StringComparison.OrdinalIgnoreCase)).Distinct().OrderByDescending(p => p.Length);
        foreach (var sub in ownedDirectories)
            if (Directory.Exists(sub) && !Directory.EnumerateFileSystemEntries(sub).Any())
                Directory.Delete(sub);
        if (!Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }
    public static bool RemoveShortcutIfOwned(string link, string expectedTarget)
    {
        if (!File.Exists(link) || File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint))
            return false;
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(Path.GetFullPath(link));
            string target = ((dynamic)shortcut).TargetPath;
            if (string.IsNullOrWhiteSpace(target) || !string.Equals(Path.GetFullPath(target), Path.GetFullPath(expectedTarget), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or IOException or UnauthorizedAccessException) { return false; }
        finally
        {
            if (shortcut is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
        File.Delete(link);
        return true;
    }
    private static Receipt? ReadReceipt(string directory)
    {
        var path = Path.Combine(directory, ReceiptName);
        if (!File.Exists(path))
            return null;
        var receipt = JsonSerializer.Deserialize<Receipt>(File.ReadAllText(path));
        if (receipt?.Product != ProductId || receipt.Files is null)
            throw new InvalidDataException("Invalid installation receipt.");
        foreach (var file in receipt.Files)
            ResolveEntry(directory, file);
        return receipt;
    }
}
