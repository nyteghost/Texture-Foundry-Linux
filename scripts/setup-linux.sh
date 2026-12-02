#!/usr/bin/env bash
# Linux counterpart of scripts/setup.ps1 for a source checkout: the checkout-local .venv with CUDA PyTorch,
# the Python requirements, optional models, and the pinned texconv.exe (run through Wine on Linux).
#
#   scripts/setup-linux.sh [--models none|current|all] [--texconv] [--check] [--force]
#
# Environment: PYTHON (default python3.13, then python3), FFXI_TEXTURE_FOUNDRY_WINE (default wine).
set -euo pipefail

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
venv="$project_root/.venv"
venv_python="$venv/bin/python"
models="none"
texconv=0
check_only=0
force=0

usage() { sed -n '2,7p' "$0" | sed 's/^# \{0,1\}//'; }

while [[ $# -gt 0 ]]; do
    case "$1" in
        --models) models="${2:?--models needs none, current or all}"; shift 2 ;;
        --models=*) models="${1#*=}"; shift ;;
        --texconv) texconv=1; shift ;;
        --check) check_only=1; shift ;;
        --force) force=1; shift ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done
case "$models" in none|current|all) ;; *) echo "--models must be none, current or all" >&2; exit 2 ;; esac

step() { printf '\n==> %s\n' "$*"; }

if [[ $check_only -eq 1 ]]; then
    exec "$venv_python" -m ffxi_texture_lab.environment_check
fi

# --- Python ----------------------------------------------------------------------------------------
base_python="${PYTHON:-}"
if [[ -z "$base_python" ]]; then
    for candidate in python3.13 python3; do
        if command -v "$candidate" >/dev/null 2>&1; then base_python="$candidate"; break; fi
    done
fi
if [[ -z "$base_python" ]]; then
    echo "Python 3.13 was not found. Install it (CachyOS/Arch: sudo pacman -S python) or set PYTHON=/path/to/python3.13." >&2
    exit 1
fi
version="$("$base_python" -c 'import sys; print("%d.%d" % sys.version_info[:2])')"
if [[ "$version" != "3.13" ]]; then
    echo "Texture Foundry pins its packages for Python 3.13; $base_python is $version." >&2
    echo "Install Python 3.13 (for example with pyenv or uv: 'uv python install 3.13') and set PYTHON to it." >&2
    exit 1
fi

if [[ -d "$venv" && $force -eq 1 ]]; then
    step "Removing the existing .venv (--force)"
    rm -rf -- "$venv"
fi
if [[ ! -x "$venv_python" ]]; then
    step "Creating $venv with $base_python"
    "$base_python" -m venv "$venv"
fi

step "Installing CUDA PyTorch (cu130)"
"$venv_python" -m pip install --upgrade pip
"$venv_python" -m pip install --no-deps \
    torch==2.13.0+cu130 torchvision==0.28.0+cu130 \
    --index-url https://download.pytorch.org/whl/cu130

step "Installing the Python requirements (without the Windows-only DirectML runtime)"
linux_requirements="$(mktemp)"
trap 'rm -f -- "$linux_requirements"' EXIT
grep -viE '^[[:space:]]*onnxruntime-directml[[:space:]]*==' "$project_root/requirements.txt" > "$linux_requirements"
"$venv_python" -m pip install --requirement "$linux_requirements"
"$venv_python" -m pip install --editable "$project_root"
"$venv_python" -m pip check
"$venv_python" -m ffxi_texture_lab.environment_check --packages-only

# --- Models ------------------------------------------------------------------------------------------
if [[ "$models" == "current" ]]; then
    step "Downloading the production models"
    "$venv_python" -m ffxi_texture_lab.download_models --only production
elif [[ "$models" == "all" ]]; then
    step "Downloading every model"
    "$venv_python" -m ffxi_texture_lab.download_models
fi

# --- texconv (pinned Windows build, run through Wine) ------------------------------------------------
if [[ $texconv -eq 1 ]]; then
    texconv_url="https://github.com/microsoft/DirectXTex/releases/download/may2026/texconv.exe"
    texconv_sha256="dcfdec10244e02cf5037fba089c55fb7e1326b1c8181742d77d15fa5cb5eef06"
    texconv_path="$project_root/tools/texconv.exe"
    mkdir -p "$project_root/tools"
    existing=""
    [[ -f "$texconv_path" ]] && existing="$(sha256sum "$texconv_path" | cut -d' ' -f1)"
    if [[ "$existing" != "$texconv_sha256" ]]; then
        step "Downloading Microsoft DirectXTex texconv to $texconv_path"
        curl --fail --location --output "$texconv_path.download" "$texconv_url"
        downloaded="$(sha256sum "$texconv_path.download" | cut -d' ' -f1)"
        if [[ "$downloaded" != "$texconv_sha256" ]]; then
            rm -f -- "$texconv_path.download"
            echo "texconv SHA-256 check failed: $downloaded; expected $texconv_sha256" >&2
            exit 1
        fi
        mv -f -- "$texconv_path.download" "$texconv_path"
    fi
    echo "texconv SHA-256: $texconv_sha256"
fi

wine="${FFXI_TEXTURE_FOUNDRY_WINE:-wine}"
wine="${wine%% *}"
if ! command -v "$wine" >/dev/null 2>&1; then
    echo "Warning: $wine was not found. Linux runs the pinned texconv.exe through Wine to rebuild DAT files." >&2
fi
if ! command -v dotnet >/dev/null 2>&1; then
    echo "Warning: the .NET 10 SDK is needed for the Core library and CLI (CachyOS/Arch: sudo pacman -S dotnet-sdk)." >&2
fi

step "Environment check"
"$venv_python" -m ffxi_texture_lab.environment_check || true
