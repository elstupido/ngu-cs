# Build the Steam depot content into steam\content.
#
# Deliberately NOT single-file, which is the opposite of the portable build in
# publish-portable\. SteamPipe patches per ~1MiB chunk, so bundling the runtime
# into one 146MB executable makes a one-line code change shift bytes downstream
# and invalidate chunks far past the actual edit. Left as separate files the
# runtime DLLs are byte-identical between builds forever and a code-only patch
# is a few hundred KB for the player. See STEAM-BUILD.md.
#
#   powershell -ExecutionPolicy Bypass -File steam\ship.ps1

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$content = Join-Path $PSScriptRoot "content"
$redist = Join-Path $PSScriptRoot "redist\steam_api64.dll"
$shimproj = Join-Path $repo "shim\NguSteam.csproj"

Set-Location $repo

# The exe cannot be overwritten while it is running.
Get-Process ngu -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

if (Test-Path $content) { Remove-Item -Recurse -Force $content }

Write-Host "publishing (self-contained, separate files)..."
dotnet publish -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none `
    -o $content -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

# The Steam shim, into the same folder and on purpose. It targets plain net9.0
# where the game targets net9.0-windows, so its runtime is a strict subset of
# the one already sitting there and every framework DLL it publishes is a
# byte-identical overwrite. What it actually adds is its own three files, and
# that is the whole price of moving Steamworks out of the game's process.
#
# Why it exists at all is a licence question rather than an architectural one:
# ngu is GPL-3 and may not be linked with Valve's proprietary DLL. See
# shim\README.md.
Write-Host "publishing the Steam shim..."
dotnet publish $shimproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none `
    -o $content -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "shim publish failed" }

# Refuse to build a Steam depot with no Steamworks DLL rather than quietly
# shipping one where achievements simply never work. A missing file here is only
# visible in steam.log, which nobody reads until something is already wrong.
#
# It lands beside ngu-steam.exe, which is the only thing that ever loads it.
# Sharing a folder with ngu.exe is mere aggregation on a medium rather than a
# combined work; what matters for the licence is that nothing in the game binary
# names it, and that is verified below rather than assumed.
if (-not (Test-Path $redist)) {
    # Write-Host and exit, not throw: PowerShell decorates a thrown here-string
    # with call-stack noise and the message is the whole point.
    Write-Host ""
    Write-Host "STOPPED: steam_api64.dll is missing." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "  Put the 64-bit Windows redistributable at:"
    Write-Host "    steam\redist\steam_api64.dll"
    Write-Host ""
    Write-Host "  It comes from the Steamworks SDK at partner.steamgames.com/downloads,"
    Write-Host "  under redistributable_bin\win64."
    Write-Host ""
    Write-Host "  Written against FileVersion 10.51.08.25, which exports"
    Write-Host "  SteamAPI_SteamUserStats_v013. If a much newer SDK goes in and stats"
    Write-Host "  stop working, that version-stamped accessor in shim\Program.cs is the"
    Write-Host "  first thing to check -- Valve bumps the number when the interface changes."
    Write-Host ""
    Write-Host "  The depot content in steam\content is otherwise complete; it just has"
    Write-Host "  no Steamworks in it, so achievements would be dead."
    exit 1
}
Copy-Item $redist (Join-Path $content "steam_api64.dll") -Force

# The licence check, and it is not ceremony.
#
# ngu links The Powder Toy and is GPL-3-or-later, which does not permit a
# combined work with Valve's proprietary DLL. The whole reason shim\ exists is
# to keep every one of those P/Invokes out of the game binary, and the only thing
# holding that apart is one <Compile Remove="shim\**" /> in Ngu.csproj. Delete
# that line and the game silently starts compiling Program.cs back in, builds
# perfectly, and ships in violation.
#
# So look, every time, at the artifact rather than at the intent. Reading a
# 300 KB assembly as bytes costs nothing next to a 265 MB publish.
$gamedll = Join-Path $content "ngu.dll"
$shimexe = Join-Path $content "ngu-steam.exe"
$text = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($gamedll))

if ($text -match "steam_api64") {
    Write-Host ""
    Write-Host "STOPPED: ngu.dll names steam_api64.dll." -ForegroundColor Red
    Write-Host ""
    Write-Host "  The game binary is GPL-3 and must not be linked with Valve's"
    Write-Host "  proprietary library. Something has put the Steamworks interop back"
    Write-Host "  into the game -- most likely the shim exclusion in Ngu.csproj was"
    Write-Host "  removed, or a DllImport was added to Steam.cs."
    Write-Host ""
    Write-Host "  See shim\README.md. This depot must not ship."
    exit 1
}

if (-not (Test-Path $shimexe)) {
    Write-Host ""
    Write-Host "STOPPED: ngu-steam.exe is missing from the depot." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "  The game talks to Steam through it and no other way, so a depot"
    Write-Host "  without it has no achievements at all. Check the shim publish above."
    exit 1
}

# Belt and braces. The depot script excludes it too, but it must not be here at
# all: launched by Steam the AppID comes from the client, and a stale file would
# override it.
$stray = Join-Path $content "steam_appid.txt"
if (Test-Path $stray) { Remove-Item -Force $stray }

# Lift each paid pack out of the base depot and into a content root of its own.
#
# The build has no idea packs exist -- the csproj globs sweep Assets\**\*.mp4 and
# a pack's art is under Assets\Packs\<pack>\Digits like everything else, so it
# publishes into steam\content along with the game. Leaving it there would ship
# it to everybody, which is the one thing a paid pack must not do.
#
# Each pack keeps its full relative path inside its own root, so the DLC depot
# maps * to . exactly as the base one does and the installed layout is the same
# either way -- Steam puts every depot of an app in the same install folder.
#
# Inert with no packs: the folder does not exist, nothing moves, and this whole
# block is a Test-Path that fails. See DLC.md.
$packRoot = Join-Path $content "Assets\Packs"
$packs = @()

if (Test-Path $packRoot) {
    $packs = @(Get-ChildItem $packRoot -Directory)

    foreach ($pack in $packs) {
        # steam\packs\<pack>\Assets\Packs\<pack>\...
        $into = Join-Path $PSScriptRoot ("packs\" + $pack.Name + "\Assets\Packs")
        if (Test-Path (Join-Path $into $pack.Name)) {
            Remove-Item -Recurse -Force (Join-Path $into $pack.Name)
        }
        New-Item -ItemType Directory -Force $into | Out-Null
        Move-Item $pack.FullName $into
    }

    # An empty Assets\Packs left behind would be an empty folder in the depot,
    # which is harmless and untidy. SteamPipe does not ship empty directories,
    # but the file count printed below should not count something that is not
    # going anywhere.
    if (@(Get-ChildItem $packRoot -Force).Count -eq 0) {
        Remove-Item -Force $packRoot
    }
}

$all = @(Get-ChildItem $content -Recurse -File)
$art = @($all | Where-Object { $_.FullName -like "*Assets*Digits*" })
$app = @($all | Where-Object { $_.FullName -notlike "*Assets*Digits*" })

Write-Host ""
Write-Host ("depot content: {0}" -f $content)
Write-Host ("  app + runtime  {0,5} files  {1,5:N0} MB" -f $app.Count, (($app | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  digit art      {0,5} files  {1,5:N0} MB" -f $art.Count, (($art | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  TOTAL          {0,5} files  {1,5:N0} MB" -f $all.Count, (($all | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  steam_api64.dll present: {0}" -f (Test-Path (Join-Path $content "steam_api64.dll")))
Write-Host ("  ngu-steam.exe present:   {0}" -f (Test-Path $shimexe))
Write-Host ("  pdb files (should be 0): {0}" -f @(Get-ChildItem $content -Recurse -Filter *.pdb).Count)
Write-Host ("  xml docs  (should be 0): {0}" -f @(Get-ChildItem $content -Recurse -Filter *.xml).Count)
Write-Host "  ngu.dll names steam_api64: no  (GPL separation intact)" -ForegroundColor Green

foreach ($pack in $packs) {
    $where = Join-Path $PSScriptRoot ("packs\" + $pack.Name)
    $files = @(Get-ChildItem $where -Recurse -File)
    Write-Host ""
    Write-Host ("pack '{0}': {1}" -f $pack.Name, $where)
    Write-Host ("  {0,5} files  {1,5:N0} MB  -- its own depot, its own owners" -f $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB))
}
Write-Host ""
Write-Host "next: steamcmd +login <account> +run_app_build <abs path>\steam\scripts\app_build_480.vdf +quit"
