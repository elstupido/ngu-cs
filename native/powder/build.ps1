# Build ngupowder.dll — the headless Powder Toy library the visualiser draws.
#
# Everything this needs is fetched or generated: it clones The Powder Toy at a
# pinned commit, applies the build patch beside this script, drops in the shim,
# and builds. Nothing here depends on a machine having been prepared, beyond
# the four tools checked for below.
#
# Run it from anywhere:  pwsh -File native\powder\build.ps1
# Add -Clean to throw the checkout away and start over.

[CmdletBinding()]
param(
    [switch]$Clean,
    # Where the upstream checkout lives. Outside the repo by default: it is
    # ~100 MB of somebody else's source and does not belong in this git
    # history. See README.md for why it is fetched rather than vendored.
    [string]$WorkDir = (Join-Path $env:LOCALAPPDATA 'ngu\tpt-build'),
    [string]$OutDir  = (Join-Path $PSScriptRoot '..\..\Assets\Powder')
)

$ErrorActionPreference = 'Stop'

# The exact upstream commit this library is built from. Changing it is a
# deliberate act: re-run the perpetuity tester afterwards, because a new
# release can change how a scenario behaves.
$Upstream = 'https://github.com/The-Powder-Toy/The-Powder-Toy.git'
$Commit   = 'b31f4462bc7d217159b83859a35405db9b640455'   # 2026-08-21, v100.1.400

function Need($name, $hint) {
    if (-not (Get-Command $name -ErrorAction SilentlyContinue)) {
        throw "$name is not on PATH. $hint"
    }
}
Need git    'Install Git for Windows.'
Need meson  'pip install meson'
Need ninja  'pip install ninja'

# meson needs the MSVC environment; it will not find cl.exe on its own.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw 'vswhere.exe not found — install Visual Studio with the C++ workload.' }
$vsPath = & $vswhere -latest -products * `
    -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vsPath) { throw 'No Visual Studio with the C++ x64 toolchain was found.' }
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'

if ($Clean -and (Test-Path $WorkDir)) {
    Write-Host "removing $WorkDir" -ForegroundColor DarkGray
    Remove-Item -Recurse -Force $WorkDir
}

$src = Join-Path $WorkDir 'The-Powder-Toy'
if (-not (Test-Path $src)) {
    Write-Host "cloning The Powder Toy at $($Commit.Substring(0,10))" -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null
    git clone --filter=blob:none $Upstream $src
    if ($LASTEXITCODE) { throw 'clone failed' }
}

Write-Host 'checking out the pinned commit' -ForegroundColor Cyan
git -C $src fetch --depth 1 origin $Commit
git -C $src checkout --force $Commit
if ($LASTEXITCODE) { throw "could not check out $Commit" }

# Start from pristine upstream every time, so a half-applied patch from a
# previous run can never be what gets built.
git -C $src reset --hard $Commit  | Out-Null
git -C $src clean -fd -e subprojects/packagecache | Out-Null

Write-Host 'applying the ngu build patch' -ForegroundColor Cyan
git -C $src apply --verbose (Join-Path $PSScriptRoot 'tpt-build.patch')
if ($LASTEXITCODE) { throw 'tpt-build.patch did not apply — has the pinned commit moved?' }

foreach ($f in 'NguPowder.cpp', 'NguPlatform.cpp') {
    Copy-Item (Join-Path $PSScriptRoot $f) (Join-Path $src "src\$f") -Force
}

# build_powder=false            upstream's SDL frontend is not built
# lua=none / http=false         no scripting engine, no libcurl, no network
# can_install=no                no "install The Powder Toy?" prompt on first run
# static=prebuilt               upstream's own dependency bundle, so no vcpkg
$setup = @(
    'meson setup build --buildtype=release',
    '-Dstatic=prebuilt',
    '-Dbuild_powder=false',
    '-Dbuild_ngupowder=true',
    '-Dcan_install=no',
    '-Dhttp=false',
    '-Dlua=none'
) -join ' '

Write-Host 'configuring' -ForegroundColor Cyan
$build = Join-Path $src 'build'
$cmd = if (Test-Path $build) {
    'meson configure build -Dbuild_ngupowder=true -Dcan_install=no'
} else { $setup }

& cmd.exe /c "call `"$vcvars`" >nul && cd /d `"$src`" && $cmd && ninja -C build ngupowder.dll"
if ($LASTEXITCODE) { throw 'build failed' }

$dll = Join-Path $src 'build\ngupowder.dll'
if (-not (Test-Path $dll)) { throw "build reported success but $dll is missing" }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Copy-Item $dll $OutDir -Force

$size = [math]::Round((Get-Item $dll).Length / 1MB, 2)
Write-Host "`nngupowder.dll ($size MB) -> $OutDir" -ForegroundColor Green
Write-Host "built from $Commit" -ForegroundColor DarkGray
