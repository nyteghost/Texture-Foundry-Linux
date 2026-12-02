using System.Runtime.InteropServices;

namespace FFXITextureLab.Core;

/// <summary>Hard links and directory links on Windows and Linux.
///
/// Windows: NTFS hard links (CreateHardLinkW) and directory junctions (mklink /J), as Texture Foundry always used.
/// Linux: link(2) and symbolic links. Wine follows host symbolic links, so XIPivot, XIris and the game see a
/// linked overlay or material folder exactly as they see a junction on Windows.</summary>
internal static class PlatformLinks
{
    /// <summary>Another name for <paramref name="source"/> at <paramref name="destination"/>; false when this
    /// file system or platform can't make one, so the caller copies instead.</summary>
    public static bool TryCreateHardLink(string destination, string source)
    {
        if (OperatingSystem.IsWindows())
        {
            return CreateHardLinkW(destination, source, IntPtr.Zero);
        }
        var link = UnixLink.Value;
        return link is not null && link(source, destination) == 0;
    }

    /// <summary>A Linux directory link: a symbolic link to the absolute target.</summary>
    public static void CreateUnixDirectoryLink(string linkPath, string targetPath) =>
        Directory.CreateSymbolicLink(linkPath, targetPath);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int LinkFunction(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string existingPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string newPath);

    // "libc" alone can resolve to glibc's libc.so linker script on development systems, so name the real library
    // first and keep the generic name for other C libraries.
    private static readonly Lazy<LinkFunction?> UnixLink = new(() =>
    {
        foreach (var name in new[] { "libc.so.6", "libc.so", "libc", "libSystem.dylib" })
        {
            if (NativeLibrary.TryLoad(name, out var library) &&
                NativeLibrary.TryGetExport(library, "link", out var function))
            {
                return Marshal.GetDelegateForFunctionPointer<LinkFunction>(function);
            }
        }
        return null;
    });

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(
        string fileName,
        string existingFileName,
        IntPtr securityAttributes);
}
