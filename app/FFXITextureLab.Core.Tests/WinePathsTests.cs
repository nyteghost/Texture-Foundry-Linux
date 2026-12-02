using FFXITextureLab.Core;
using Xunit;

namespace FFXITextureLab.Core.Tests;

public sealed class WinePathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wine-paths-" + Guid.NewGuid().ToString("N"));
    private readonly string _prefix;

    public WinePathsTests()
    {
        _prefix = Path.Combine(_root, "pfx");
        Directory.CreateDirectory(Path.Combine(_prefix, "drive_c", "Program Files (x86)", "PlayOnline", "SquareEnix"));
        Directory.CreateDirectory(Path.Combine(_prefix, "dosdevices"));
        if (!OperatingSystem.IsWindows())
        {
            // (No z: -> / link here: Dispose deletes this tree recursively. Z: falls back to / without one.)
            Directory.CreateSymbolicLink(Path.Combine(_prefix, "dosdevices", "c:"), "../drive_c");
        }
    }

    [Fact]
    public void MapsDriveCThroughThePrefixAndMatchesCase()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var ashita = Path.Combine(_prefix, "drive_c", "Ashita", "config", "pivot");
        Directory.CreateDirectory(ashita);
        Directory.CreateDirectory(Path.Combine(_prefix, "drive_c", "Ashita", "polplugins", "DATs"));

        var resolved = WinePaths.ResolveConfiguredPath(@"C:\ashita\POLPLUGINS\DATs", ashita);

        Assert.Equal(Path.Combine(_prefix, "drive_c", "Ashita", "polplugins", "DATs"), resolved);
    }

    [Fact]
    public void ResolvesBackslashRelativePathsBesideTheConfiguration()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var config = Path.Combine(_prefix, "drive_c", "Ashita", "config", "pivot");
        Directory.CreateDirectory(Path.Combine(_prefix, "drive_c", "Ashita", "polplugins", "DATs"));
        Directory.CreateDirectory(config);

        var resolved = WinePaths.ResolveConfiguredPath(@"..\..\polplugins\dats", config);

        Assert.Equal(Path.Combine(_prefix, "drive_c", "Ashita", "polplugins", "DATs"), resolved);
    }

    [Fact]
    public void DriveZIsTheLinuxRootEvenOutsideAPrefix()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var outside = Path.Combine(_root, "games", "FFXI");
        Directory.CreateDirectory(outside);

        Assert.Equal(outside, WinePaths.ToUnix("Z:" + outside.Replace('/', '\\'), prefix: null));
        Assert.Null(WinePaths.ToUnix(@"Q:\nothing", _prefix));
        Assert.Equal(_prefix, WinePaths.FindPrefix(Path.Combine(_prefix, "drive_c", "Program Files (x86)")));
    }

    [Fact]
    public void WindowsAbsolutePathsAreRecognised()
    {
        Assert.True(WinePaths.IsWindowsAbsolute(@"C:\Ashita"));
        Assert.True(WinePaths.IsWindowsAbsolute("z:/home"));
        Assert.False(WinePaths.IsWindowsAbsolute(@"..\DATs"));
        Assert.False(WinePaths.IsWindowsAbsolute("/home/user"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }
}
