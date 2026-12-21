<#
.SYNOPSIS
  MSIX paketi için logo PNG'lerini uygulama simgesinden (src\PcSaglik.App\Assets\app.ico) üretir.
  Simge değişirse yeniden çalıştırın; çıktı installer\msix\Assets klasörüne yazılır ve depoda tutulur.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$ico = [IO.File]::ReadAllBytes((Join-Path $root 'src\PcSaglik.App\Assets\app.ico'))
$out = Join-Path $PSScriptRoot 'Assets'
New-Item -ItemType Directory -Force $out | Out-Null

# En büyük kare (256 px, PNG olarak gömülü) simge çerçevesini al.
$count = [BitConverter]::ToUInt16($ico, 4)
$best = $null
for ($i = 0; $i -lt $count; $i++) {
    $o = 6 + 16 * $i
    $w = if ($ico[$o] -eq 0) { 256 } else { $ico[$o] }
    if (-not $best -or $w -gt $best.W) {
        $best = @{ W = $w; Size = [BitConverter]::ToUInt32($ico, $o + 8); Offset = [BitConverter]::ToUInt32($ico, $o + 12) }
    }
}
$ms = New-Object IO.MemoryStream(, $ico[$best.Offset..($best.Offset + $best.Size - 1)])
$src = [Drawing.Image]::FromStream($ms)

function Save-Logo([string]$name, [int]$w, [int]$h, [double]$scale) {
    $bmp = New-Object Drawing.Bitmap($w, $h, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([Drawing.Color]::Transparent)
    $s = [int][Math]::Round([Math]::Min($w, $h) * $scale)
    $g.DrawImage($src, [int](($w - $s) / 2), [int](($h - $s) / 2), $s, $s)
    $g.Dispose()
    $bmp.Save((Join-Path $out $name), [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

# Görev çubuğu / Başlat listesi simgeleri (plakasız sürümler tam boy).
foreach ($t in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    Save-Logo "Square44x44Logo.targetsize-$t.png" $t $t 1.0
    Save-Logo "Square44x44Logo.targetsize-${t}_altform-unplated.png" $t $t 1.0
    Save-Logo "Square44x44Logo.targetsize-${t}_altform-lightunplated.png" $t $t 1.0
}
foreach ($p in @(@(100, 1), @(125, 1.25), @(150, 1.5), @(200, 2), @(400, 4))) {
    $f = $p[1]
    Save-Logo "Square44x44Logo.scale-$($p[0]).png" ([int](44 * $f)) ([int](44 * $f)) 0.84
    Save-Logo "Square150x150Logo.scale-$($p[0]).png" ([int](150 * $f)) ([int](150 * $f)) 0.56
    Save-Logo "Wide310x150Logo.scale-$($p[0]).png" ([int](310 * $f)) ([int](150 * $f)) 0.56
    Save-Logo "StoreLogo.scale-$($p[0]).png" ([int](50 * $f)) ([int](50 * $f)) 1.0
    Save-Logo "SplashScreen.scale-$($p[0]).png" ([int](620 * $f)) ([int](300 * $f)) 0.5
}
$src.Dispose()
Write-Host "Logolar: $out ($((Get-ChildItem $out).Count) dosya)"
