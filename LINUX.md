# Texture Foundry on Linux

This fork ports [FFXI Texture Foundry](https://github.com/KraturLabs/Texture-Foundry) to Linux, for FFXI played
through Wine or Proton (Ashita or Windower with XIPivot). Target: an NVIDIA card with the CUDA route.
Development and testing happen on CachyOS.

## Status

| Part | State on Linux |
| --- | --- |
| Python worker (extract, enhance, rebuild DATs, normal maps) | Ported. CUDA PyTorch runs natively. |
| texconv (DXT1/DXT3/BC5 encoding) | Runs the same pinned `texconv.exe` through Wine, in a private prefix |
| .NET Core library (SQLite library, queue, packs, XIPivot, XIris) | Ported. Builds for `net10.0`. |
| Desktop app (WPF) | **Not ported yet.** Windows only. |
| AMD / DirectML | Not available. DirectML is Windows-only (ROCm would be a separate route). |
| NCNN/Vulkan runner | Needs a Linux build of `tools/ncnn/tf-ncnn`. Its source isn't in the repo. |

What changed, and why:

* **Links.** Hard links use `link(2)`. XIPivot overlays and the XIris `materials` folder use symbolic links
  where Windows uses junctions. Wine follows host symlinks, so XIPivot and XIris read the packs as they do on
  Windows.
* **Wine paths.** `root_path` in `pivot.ini`, paths in Windower's `settings.xml`, and `native.material_pack` in
  `xiris.ini` can be Windows paths (`C:\…`, `Z:\…`, or relative paths with backslashes). `WinePaths` maps them
  through the prefix's `dosdevices` and matches file names case-insensitively, as Wine does. Set
  `FFXI_TEXTURE_FOUNDRY_WINEPREFIX` if the game folder isn't inside its prefix and the configs use `C:\` paths.
* **Is the game running?** Wine processes are found by the Windows program in their command line (`pol.exe`,
  `xiloader.exe`, Ashita, Windower). Their paths are mapped back to Linux paths, so Texture Foundry still refuses
  to change XIPivot while that game is open.
* **XIris detection.** The XIris DLL's version resource is read directly, since .NET can't read a native DLL's
  version info off Windows.
* **texconv.** The worker runs `wine tools/texconv.exe` with `Z:\…` paths. Its prefix is
  `~/.cache/ffxi-texture-foundry/wine-texconv`, not your game's. Overrides: `FFXI_TEXTURE_FOUNDRY_WINE` (for
  example `wine64`, or a Proton/GE wine binary) and `FFXI_TEXTURE_FOUNDRY_TEXCONV_PREFIX`.

## Setup (source checkout)

Requirements: Python 3.13, the NVIDIA driver, Wine, and the .NET 10 SDK.

```fish
git clone https://github.com/nyteghost/Texture-Foundry-Linux.git
cd Texture-Foundry-Linux
scripts/setup-linux.sh --models current --texconv
```

`scripts/setup-linux.sh --check` reruns the environment check.

Verify:

```fish
.venv/bin/python -m pytest tests
# Build and test the Core and CLI projects. The solution also contains the WPF app, which only builds on Windows.
dotnet test app/FFXITextureLab.Core.Tests/FFXITextureLab.Core.Tests.csproj -c Release
dotnet build app/FFXITextureLab.Cli -c Release
```

## Next

1. A headless workflow in `FFXITextureLab.Cli`: add a game, select, enhance, packs, attach and detach XIPivot,
   XIris. This is what lets Texture Foundry be used on Linux end to end.
2. A desktop app: either Avalonia views over the same Core, or a small app built on the CLI.
3. Optional: a Linux build of the NCNN/Vulkan runner, for AMD cards.

## XIris on Linux

XIris is a Windows `d3d8.dll` loaded by the game, so it runs inside the Wine prefix. It doesn't need a port:

* Copy XIris's files next to `pol.exe` or your loader, as its README says.
* Set `WINEDLLOVERRIDES="d3d8=n,b"`.
* Install vkd3d-proton in the prefix, for Direct3D 12 and DXR.
* For DLSS, set `PROTON_ENABLE_NVAPI=1` (Proton), or `DXVK_ENABLE_NVAPI=1` with dxvk-nvapi (Wine).

Check `xiris.log` beside `d3d8.dll` if a feature doesn't come up.
