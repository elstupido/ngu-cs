<#
.SYNOPSIS
    Drop the number just below the prestige threshold and launch the widget
    against a throwaway save, for testing the prestige flow without waiting
    five and a half hours for it.

.DESCRIPTION
    Writes a fixture save and points NGU_SAVE at it, so the player's real save
    at %APPDATA%\ngu\save.json is never touched. That protection is the whole
    reason NGU_SAVE exists -- see the remarks on Saves.Path.

    How far below the threshold is given in SECONDS OF PLAY, not in digits,
    because that is the thing actually worth choosing: the pace at a Decillion
    is 2 ticks a second against 900 a decade, so a decade takes 450 seconds on
    Normal and the offset is computed from there and from the difficulty.

.EXAMPLE
    .\tools\prestige-fixture.ps1
    Twenty seconds below the threshold on Normal, and launches.

.EXAMPLE
    .\tools\prestige-fixture.ps1 -Seconds 120 -Difficulty Hard -Prestiges 2

.EXAMPLE
    .\tools\prestige-fixture.ps1 -Ready
    Already past the threshold, for testing the picker rather than the crossing.
#>
[CmdletBinding()]
param(
    # Seconds of play below the threshold. The flare and the menu unlock when
    # this runs out.
    [double] $Seconds = 20,

    # Start already past it, so Prestige is enabled the moment the menu opens.
    [switch] $Ready,

    [ValidateSet('Easy', 'Normal', 'Hard', 'Nightmare')]
    [string] $Difficulty = 'Normal',

    [string] $Skin = 'Ember',

    # Prestiges already done, and unlocks already banked but unspent.
    [int] $Prestiges = 0,
    [int] $Credits = 0,

    # Start in clock mode rather than showing the number.
    [switch] $Clock,

    # Where the fixture save goes. Never the real one.
    [string] $Save = (Join-Path $env:TEMP 'ngu-prestige-fixture.json'),

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    # Write the fixture but do not start the widget.
    [switch] $NoLaunch
)

$ErrorActionPreference = 'Stop'

# Refuse to write over the player's actual save, however it was spelled.
$real = Join-Path $env:APPDATA 'ngu\save.json'
if ([IO.Path]::GetFullPath($Save) -eq [IO.Path]::GetFullPath($real)) {
    throw "That is the real save. Pick another path -- the point of this script is not to touch it."
}

# --- where the number goes ------------------------------------------------
# Threshold is 10^33. Pace at 33 decades is 2.0 ticks/sec (Pacing.Anchors),
# scaled by difficulty, against 900 ticks per decade (Pacing.TicksPerDecade).
$thresholdDecades = 33
$speed = @{ Easy = 2.00; Normal = 1.00; Hard = 0.50; Nightmare = 0.25 }[$Difficulty]
$secondsPerDecade = 900.0 / (2.00 * $speed)

$decades = if ($Ready) { $thresholdDecades } else { $thresholdDecades - ($Seconds / $secondsPerDecade) }

# Split into mantissa and exponent so the value keeps its precision -- a double
# cannot hold 10^33 exactly, but it holds the mantissa fine.
$exponent = [Math]::Floor($decades)
$mantissa = [Math]::Pow(10, $decades - $exponent)
$digits = 17
$value = [System.Numerics.BigInteger]::Parse([Math]::Round($mantissa * [Math]::Pow(10, $digits)).ToString('F0')) *
         [System.Numerics.BigInteger]::Pow(10, [int]$exponent - $digits)

# The save stores the number shifted left 32 bits -- the fraction the growth
# formula carries below the ones column. See MainWindow.Shift.
$scaled = $value * [System.Numerics.BigInteger]::Pow(2, 32)

$unlocked = @('Cactus','Ember','Kitten','Disco','Cosmos','Dark','Light','Basic','Festive')
if ($unlocked -notcontains $Skin) { $unlocked += $Skin }

[ordered]@{
    Version        = 2
    Scaled         = $scaled.ToString()
    Skin           = $Skin
    Difficulty     = $Difficulty
    Prestiges      = $Prestiges
    Credits        = $Credits
    Unlocked       = $unlocked
    HighestDecades = [int]$exponent
    Clock          = [bool]$Clock
    Left           = 300.0
    Top            = 300.0
    Width          = 570.0
    Height         = 180.0
} | ConvertTo-Json | Set-Content -Path $Save -Encoding utf8

$short = "{0:N3}e{1}" -f $mantissa, [int]$exponent
Write-Host "number    $short  ($([Math]::Round($thresholdDecades - $decades, 4)) decades below a Decillion)"
if (-not $Ready) {
    Write-Host "arrives   ~$Seconds s of $Difficulty (a decade takes $secondsPerDecade s)"
} else {
    Write-Host "arrives   already there -- Prestige is enabled now"
}
Write-Host "save      $Save"

if ($NoLaunch) {
    Write-Host ""
    Write-Host "Not launching. To run against it yourself:"
    Write-Host "  `$env:NGU_SAVE = '$Save'; .\bin\$Configuration\net9.0-windows\ngu.exe"
    return
}

$exe = Join-Path $PSScriptRoot "..\bin\$Configuration\net9.0-windows\ngu.exe"
if (-not (Test-Path $exe)) {
    throw "No $Configuration build at $exe -- run: dotnet build -c $Configuration"
}

$env:NGU_SAVE = $Save
Write-Host "launching $Configuration"
Start-Process -FilePath $exe
