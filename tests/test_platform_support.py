from __future__ import annotations

import os
from pathlib import Path

import pytest

from ffxi_texture_lab import platform_support
from ffxi_texture_lab.texture_encode import texconv_dxt_command

linux_only = pytest.mark.skipif(os.name == "nt", reason="Linux behaviour")


@linux_only
def test_windows_path_maps_linux_root_to_drive_z() -> None:
    assert platform_support.windows_path("/home/mark/tf/work/a b.png") == r"Z:\home\mark\tf\work\a b.png"
    with pytest.raises(ValueError):
        platform_support.windows_path("relative/path.png")


@linux_only
def test_texconv_exe_runs_through_wine_with_drive_z_paths(tmp_path: Path, monkeypatch) -> None:
    monkeypatch.setenv(platform_support.WINE_ENV, "wine64 --quiet")
    texconv = tmp_path / "tools" / "texconv.exe"
    command = texconv_dxt_command(texconv, tmp_path / "in" / "*.png", tmp_path / "out", "DXT1")

    assert command[:3] == ["wine64", "--quiet", str(texconv.resolve())]
    assert command[command.index("-o") + 1] == platform_support.windows_path(tmp_path / "out")
    assert command[-1] == platform_support.windows_path(tmp_path / "in" / "*.png")
    assert command[-1].startswith("Z:\\") and command[-1].endswith("\\*.png")


@linux_only
def test_native_tool_runs_directly(tmp_path: Path) -> None:
    tool = tmp_path / "texconv"
    assert platform_support.tool_launch(tool) == [str(tool.resolve())]
    assert platform_support.tool_argument(tool, tmp_path / "x.png") == str((tmp_path / "x.png").resolve())
    assert platform_support.tool_environment(tool) is None


@linux_only
def test_wine_tools_get_a_private_prefix(tmp_path: Path, monkeypatch) -> None:
    monkeypatch.setenv(platform_support.TEXCONV_PREFIX_ENV, str(tmp_path / "prefix"))
    monkeypatch.setenv("WINEPREFIX", str(tmp_path / "game-prefix"))
    environment = platform_support.tool_environment(tmp_path / "texconv.exe")

    assert environment is not None
    assert environment["WINEPREFIX"] == str(tmp_path / "prefix")
    assert (tmp_path / "prefix").is_dir()


@linux_only
def test_existing_output_finds_either_extension_case(tmp_path: Path) -> None:
    (tmp_path / "Tex01.dds").write_bytes(b"x")
    assert platform_support.existing_output(tmp_path / "Tex01.DDS") == tmp_path / "Tex01.dds"
    (tmp_path / "OTHER.Dds").write_bytes(b"x")
    assert platform_support.existing_output(tmp_path / "other.dds") == tmp_path / "OTHER.Dds"
    missing = tmp_path / "missing.DDS"
    assert platform_support.existing_output(missing) == missing


def test_owner_lock_refuses_a_second_holder(tmp_path: Path) -> None:
    marker = tmp_path / ".owner"
    marker.write_bytes(b"1")
    with marker.open("r+b") as first:
        platform_support.lock_first_byte(first)
        with marker.open("r+b") as second, pytest.raises(OSError):
            platform_support.lock_first_byte(second)


@linux_only
def test_no_dxgi_adapters_off_windows() -> None:
    from ffxi_texture_lab.gpu_adapters import directml_adapter, list_adapters

    assert list_adapters() == []
    assert directml_adapter() is None


@linux_only
def test_ncnn_runner_has_no_exe_suffix_on_linux(tmp_path: Path) -> None:
    assert platform_support.ncnn_runner(tmp_path) == tmp_path / "tools" / "ncnn" / "tf-ncnn"


@linux_only
def test_directml_runtime_is_not_required_on_linux(tmp_path: Path, monkeypatch) -> None:
    from ffxi_texture_lab import environment_check

    (tmp_path / "requirements.txt").write_text(
        "Pillow==12.3.0\nonnxruntime-directml==1.24.4\n", encoding="utf-8")
    required = environment_check._required_packages(tmp_path)

    assert "onnxruntime-directml" not in required
    assert required["Pillow"] == "12.3.0"
