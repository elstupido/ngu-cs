<#
.SYNOPSIS
    Install one digit's animation frames into a skin's art set.

.DESCRIPTION
    The widget plays a frame sequence, not video — it never decodes an MP4. So
    frames straight out of the generator are the ideal input; give it a folder
    and it takes them in order.

    An MP4 is accepted too, and is simply unpacked into frames first.

    ALPHA. The widget sits on an acrylic slab, so a rectangle of background
    behind each digit would be glaring. There are three ways in:

      -HasAlpha        frames already carry alpha; copied through untouched.

      (default)        LUMA key. Brightness becomes alpha, so art that glows on
                       near-black keeps its halo instead of stopping at a hard
                       cutout. Right for neon; wrong for anything on a bright
                       background, which it would keep.

      -Chroma <hex>    CHROMA key. One background colour is removed. Right for
                       art shot on a flat magenta or green screen. Spill is
                       pulled toward neutral afterwards, or every flame keeps a
                       magenta rim.

    SPEED is not set here. The widget fits each clip to how fast that digit
    position actually flips — sixty times a second on the units digit, once an
    hour on the leading one — so render at whatever rate looks right and it gets
    re-timed on the fly.

    Frames land in Assets/Digits/<Set>/<digit>/ and are picked up on the next
    launch. No rebuild: the art is copied beside the exe, not baked into it.

    A SET is one skin's worth of digits. Point a skin at it by adding an entry
    to the All array in Palette.cs with Art = "<Set>". A set does not have to be
    finished to be used — digits without art fall back to type, one at a time,
    so a set can be filled in as clips are rendered.

    Each clip is a TRANSITION, not a portrait: folder 3 runs from a 3 to a 4, and
    9 wraps round to a 0. That is what a counting digit does, and it is what the
    widget expects. Ten static images work too; they simply will not animate.

.EXAMPLE
    .\import-digit.ps1 -Mp4 C:\h3\out\three.mp4 -Digit 3 -Set Cactus

.EXAMPLE
    .\import-digit.ps1 -Frames C:\h3\out\three -Digit 3 -Set Neon -HasAlpha
    # frames that already carry alpha; copied through untouched

.EXAMPLE
    # A whole set at once, clips numbered 0-9 in order.
    0..9 | ForEach-Object {
        .\import-digit.ps1 -Mp4 "C:\h3\out\H3_00$(103 + $_)_.mp4" -Digit $_ -Set Cactus
    }
#>
[CmdletBinding(DefaultParameterSetName = 'Frames')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Frames')][string] $Frames,
    [Parameter(Mandatory, ParameterSetName = 'Mp4')][string] $Mp4,

    [Parameter(Mandatory)][ValidateRange(0, 9)][int] $Digit,

    # Which art set this digit belongs to — the folder a skin's `Art` names.
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string] $Set,

    # Frames already have a real alpha channel; copy them through as they are.
    [switch] $HasAlpha,

    # Background colour to key out, e.g. 0xF505F6. Switches from the luma key to
    # a chroma key.
    [string] $Chroma,

    # How close a pixel must be to -Chroma to be removed, and how soft the edge
    # is. Raise similarity if background survives, lower it if the art is being
    # eaten.
    [double] $Similarity = 0.30,
    [double] $Blend = 0.10,

    # Pixel height to store at. The widget scales them, so this only sets
    # resolution — 200 is ample for a 560px widget and keeps memory sane.
    [int] $Height = 200,

    # Brightness below which a pixel becomes fully transparent, 0-255. Raise it
    # if background survives as a haze, lower it if the glow is being clipped.
    [int] $Floor = 44,
    [double] $Gain = 2.4
)

$ErrorActionPreference = 'Stop'

$root = Join-Path (Split-Path $PSScriptRoot -Parent) "Assets\Digits\$Set\$Digit"
if (Test-Path $root) { Remove-Item "$root\*.png" -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force -Path $root | Out-Null

# Brightest channel rather than luminance, so coloured glow keeps its colour
# instead of being flattened toward grey.
$key = "clip((max(max(r(X,Y),g(X,Y)),b(X,Y))-$Floor)*$Gain,0,255)"

if ($HasAlpha) {
    $chain = "scale=-1:$Height"
}
elseif ($Chroma) {
    # colorkey works in RGB, which is what we want here: chromakey ignores luma
    # and would take the grey-purple smoke with the magenta.
    #
    # Then the spill pass. Magenta is high red and blue with low green, so any
    # surviving pixel where both channels tower over green is background bleed
    # on a semi-transparent edge — pull them down toward green and the rim goes
    # neutral instead of pink.
    $despill = "r='if(gt(min(r(X,Y),b(X,Y)),g(X,Y)),g(X,Y)+(r(X,Y)-g(X,Y))*0.35,r(X,Y))'" +
               ":g='g(X,Y)'" +
               ":b='if(gt(min(r(X,Y),b(X,Y)),g(X,Y)),g(X,Y)+(b(X,Y)-g(X,Y))*0.35,b(X,Y))'" +
               ":a='alpha(X,Y)'"
    $chain = "format=rgba,colorkey=$Chroma`:$Similarity`:$Blend,geq=$despill,scale=-1:$Height"
}
else {
    $chain = "format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='$key',scale=-1:$Height"
}

if ($PSCmdlet.ParameterSetName -eq 'Mp4') {
    if (-not (Test-Path $Mp4)) { throw "no such clip: $Mp4" }
    ffmpeg -y -loglevel error -i $Mp4 -vf $chain "$root\%03d.png"
}
else {
    if (-not (Test-Path $Frames)) { throw "no such folder: $Frames" }

    # Sorted by name, which is how generators number frames. Fed to ffmpeg as a
    # list so the numbering does not have to match any particular pattern.
    $files = @(Get-ChildItem -Path $Frames -Include *.png, *.jpg, *.jpeg -File -Recurse |
               Sort-Object Name)
    if ($files.Count -eq 0) { throw "no frames in $Frames" }

    $i = 0
    foreach ($file in $files) {
        $name = '{0:000}.png' -f $i++
        ffmpeg -y -loglevel error -i $file.FullName -vf $chain -frames:v 1 "$root\$name"
    }
}

$made = @(Get-ChildItem "$root\*.png")
if ($made.Count -eq 0) { throw "produced no frames" }

"$Set / ${Digit}: $($made.Count) frames -> $root"
if ($HasAlpha)   { "  (alpha kept as-is)" }
elseif ($Chroma) { "  (chroma-keyed $Chroma, similarity $Similarity, despilled)" }
else             { "  (luma-keyed; pass -Chroma for a coloured background)" }

# What the set still needs, so a half-finished one is obvious at a glance.
$setRoot = Split-Path $root -Parent
$have = @(Get-ChildItem $setRoot -Directory -ErrorAction SilentlyContinue |
          Where-Object { @(Get-ChildItem "$($_.FullName)\*.png").Count -gt 0 } |
          ForEach-Object { $_.Name })
$missing = @(0..9 | Where-Object { "$_" -notin $have })
if ($missing.Count -eq 0) {
    "  set '$Set' is complete (0-9)"
    "  point a skin at it with Art = `"$Set`" in Palette.cs"
}
else {
    "  set '$Set' still missing: $($missing -join ', ')  (those digits fall back to type)"
}
