# Regenerates the animated GIFs of the website (site/img/gifs/*.gif).
# Builds the real settings window and flyout in-process with sample data (no screen recording, nothing from your machine
# is shown), writes the frames with the DocGifCapture test, then assembles the GIFs with Pillow (pip install pillow).
# Usage: powershell -File tools/make-gifs.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) 'ss-gifs'
$frames = Join-Path $work 'frames'
$build = Join-Path $work 'build'
Remove-Item $frames -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $frames | Out-Null
$env:SS_CAPTURE_DIR = $frames
dotnet test (Join-Path $root 'tests/SonicScrewdriver.Tests') -o $build --filter DocGifCapture
if ($LASTEXITCODE -ne 0) { throw 'capture failed' }
python (Join-Path $root 'tools/assemble_gifs.py') $frames (Join-Path $root 'site/img/gifs')
