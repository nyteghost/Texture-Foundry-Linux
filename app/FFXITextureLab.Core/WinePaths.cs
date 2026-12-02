using System.Text;

namespace FFXITextureLab.Core;

/// <summary>Paths and programs on the Windows side of Wine, as seen from Linux.
///
/// On Linux, FFXI, its launchers, XIPivot and XIris are Windows programs running in a Wine prefix. Their settings
/// hold Windows paths (C:\..., Z:\..., or relative paths with backslashes), Windows file names are not
/// case-sensitive, and the running game shows up as a Wine process rather than as pol.exe. Everything here is a
/// no-op or plain path handling on Windows, so Windows behaviour is unchanged.</summary>
public static class WinePaths
{
    /// <summary>Overrides the Wine prefix used when a C: (or other drive) path can't be placed from the files
    /// themselves, for games installed outside their prefix.</summary>
    public const string PrefixEnvironmentVariable = "FFXI_TEXTURE_FOUNDRY_WINEPREFIX";

    /// <summary>"C:\..." or "C:/...".</summary>
    public static bool IsWindowsAbsolute(string value) =>
        value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/';

    /// <summary>A path read from a launcher or add-on's settings, made usable on this system. Relative paths are
    /// relative to <paramref name="baseDirectory"/>, as the Windows program reads them.</summary>
    public static string ResolveConfiguredPath(string value, string baseDirectory)
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(baseDirectory, value));
        }
        value = value.Trim().Trim('"');
        if (IsWindowsAbsolute(value))
        {
            return ToUnix(value, FindPrefix(baseDirectory)) ?? throw new DirectoryNotFoundException(
                $"'{value}' is a Wine drive path, and the Wine prefix holding drive {value[..2]} could not be found " +
                $"from {baseDirectory}. Set {PrefixEnvironmentVariable} to that prefix.");
        }
        var relative = value.Replace('\\', '/');
        return MatchExistingCase(Path.GetFullPath(Path.IsPathRooted(relative)
            ? relative
            : Path.Combine(baseDirectory, relative)));
    }

    /// <summary>The Linux path of a Windows path in a Wine prefix; null when its drive isn't mapped.</summary>
    public static string? ToUnix(string windowsPath, string? prefix)
    {
        if (!IsWindowsAbsolute(windowsPath))
        {
            return null;
        }
        var drive = char.ToLowerInvariant(windowsPath[0]);
        string? root = null;
        if (prefix is not null)
        {
            var device = Path.Combine(prefix, "dosdevices", $"{drive}:");
            if (Directory.Exists(device))
            {
                root = new DirectoryInfo(device).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? device;
            }
            else if (drive == 'c' && Directory.Exists(Path.Combine(prefix, "drive_c")))
            {
                root = Path.Combine(prefix, "drive_c");
            }
        }
        if (root is null && drive == 'z')
        {
            root = "/";   // every Wine prefix maps Z: to the Linux root unless someone removed it
        }
        if (root is null)
        {
            return null;
        }
        var rest = windowsPath[3..].Replace('\\', '/').TrimStart('/');
        return MatchExistingCase(Path.GetFullPath(Path.Combine(root, rest)));
    }

    /// <summary>The Wine prefix a path is inside (the folder holding dosdevices and drive_c), or else the one the
    /// environment names, or ~/.wine; null when there is none.</summary>
    public static string? FindPrefix(string path)
    {
        for (var current = new DirectoryInfo(Path.GetFullPath(path)); current is not null; current = current.Parent)
        {
            if (IsPrefix(current.FullName))
            {
                return current.FullName;
            }
        }
        foreach (var candidate in new[]
                 {
                     Environment.GetEnvironmentVariable(PrefixEnvironmentVariable),
                     Environment.GetEnvironmentVariable("WINEPREFIX"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wine"),
                 })
        {
            if (!string.IsNullOrWhiteSpace(candidate) && IsPrefix(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }
        return null;
    }

    private static bool IsPrefix(string folder) =>
        Directory.Exists(Path.Combine(folder, "dosdevices")) && Directory.Exists(Path.Combine(folder, "drive_c"));

    /// <summary>The path with each part spelled as it is on disk, matching case-insensitively the way Wine does
    /// for Windows programs. Parts that don't exist yet are kept as given.</summary>
    public static string MatchExistingCase(string fullPath)
    {
        if (OperatingSystem.IsWindows() || Path.Exists(fullPath))
        {
            return fullPath;
        }
        var root = Path.GetPathRoot(fullPath) ?? "/";
        var parts = fullPath[root.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = root;
        for (var index = 0; index < parts.Length; index++)
        {
            var exact = Path.Combine(current, parts[index]);
            if (Path.Exists(exact))
            {
                current = exact;
                continue;
            }
            string? match = null;
            try
            {
                match = Directory.Exists(current)
                    ? Directory.EnumerateFileSystemEntries(current).FirstOrDefault(entry =>
                        Path.GetFileName(entry).Equals(parts[index], StringComparison.OrdinalIgnoreCase))
                    : null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
            if (match is null)
            {
                return Path.Combine(new[] { current }.Concat(parts[index..]).ToArray());
            }
            current = match;
        }
        return current;
    }

    /// <summary>A Windows program running under Wine: its name without ".exe" and its executable's Linux path,
    /// null when that path couldn't be worked out.</summary>
    public sealed record WineProgram(int ProcessId, string Name, string? ExecutablePath);

    /// <summary>Running Wine processes whose program name (without .exe, any case) is one of
    /// <paramref name="names"/>. Linux only; empty elsewhere.</summary>
    public static IReadOnlyList<WineProgram> RunningWindowsPrograms(IReadOnlySet<string> names)
    {
        var found = new List<WineProgram>();
        if (!OperatingSystem.IsLinux() || !Directory.Exists("/proc"))
        {
            return found;
        }
        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(directory), out var processId))
            {
                continue;
            }
            string[] arguments;
            try
            {
                arguments = File.ReadAllText(Path.Combine(directory, "cmdline"), Encoding.UTF8)
                    .Split('\0', StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;   // the process ended, or isn't ours to read
            }
            // Wine shows a program's own Windows path as its first argument; a process caught while starting
            // can still show "wine"/"wine64-preloader" first, so look at the first few.
            foreach (var argument in arguments.Take(3))
            {
                var name = ProgramName(argument);
                if (name is null || !names.Contains(name))
                {
                    continue;
                }
                found.Add(new WineProgram(processId, name, ExecutablePath(argument, directory)));
                break;
            }
        }
        return found;
    }

    private static string? ProgramName(string argument)
    {
        var leaf = argument[(argument.LastIndexOfAny(['\\', '/']) + 1)..];
        return leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? leaf[..^4] : null;
    }

    private static string? ExecutablePath(string argument, string processDirectory)
    {
        if (argument.StartsWith('/'))
        {
            return MatchExistingCase(Path.GetFullPath(argument));
        }
        if (!IsWindowsAbsolute(argument))
        {
            return null;
        }
        string? prefix = null;
        try
        {
            prefix = File.ReadAllText(Path.Combine(processDirectory, "environ"), Encoding.UTF8)
                .Split('\0')
                .Where(entry => entry.StartsWith("WINEPREFIX=", StringComparison.Ordinal))
                .Select(entry => entry["WINEPREFIX=".Length..])
                .FirstOrDefault(value => value.Length > 0);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        prefix ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wine");
        return ToUnix(argument, prefix);
    }
}
