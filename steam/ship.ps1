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

# Refuse to build a Steam depot with no Steamworks DLL rather than quietly
# shipping one where achievements and the overlay simply never work. A missing
# file here is only visible in steam.log, which nobody reads until something is
# already wrong.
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
    Write-Host "  stop working, that version-stamped accessor in Steam.cs is the first"
    Write-Host "  thing to check -- Valve bumps the number when the interface changes."
    Write-Host ""
    Write-Host "  The depot content in steam\content is otherwise complete; it just has"
    Write-Host "  no Steamworks in it, so achievements and the overlay would be dead."
    exit 1
}
Copy-Item $redist (Join-Path $content "steam_api64.dll") -Force

# Belt and braces. The depot script excludes it too, but it must not be here at
# all: launched by Steam the AppID comes from the client, and a stale file would
# override it.
$stray = Join-Path $content "steam_appid.txt"
if (Test-Path $stray) { Remove-Item -Force $stray }

$all = @(Get-ChildItem $content -Recurse -File)
$art = @($all | Where-Object { $_.FullName -like "*Assets*Digits*" })
$app = @($all | Where-Object { $_.FullName -notlike "*Assets*Digits*" })

Write-Host ""
Write-Host ("depot content: {0}" -f $content)
Write-Host ("  app + runtime  {0,5} files  {1,5:N0} MB" -f $app.Count, (($app | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  digit art      {0,5} files  {1,5:N0} MB" -f $art.Count, (($art | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  TOTAL          {0,5} files  {1,5:N0} MB" -f $all.Count, (($all | Measure-Object Length -Sum).Sum / 1MB))
Write-Host ("  steam_api64.dll present: {0}" -f (Test-Path (Join-Path $content "steam_api64.dll")))
Write-Host ("  pdb files (should be 0): {0}" -f @(Get-ChildItem $content -Recurse -Filter *.pdb).Count)
Write-Host ("  xml docs  (should be 0): {0}" -f @(Get-ChildItem $content -Recurse -Filter *.xml).Count)
Write-Host ""
Write-Host "next: steamcmd +login <account> +run_app_build <abs path>\steam\scripts\app_build_480.vdf +quit"
