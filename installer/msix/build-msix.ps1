<#
.SYNOPSIS
  Microsoft Store için MSIX paketi üretir: publish\msix\PcSaglikAsistani-<sürüm>.msix

.DESCRIPTION
  1. Uygulamayı self-contained (x64) olarak publish\msix\layout içine yayımlar.
  2. Logoları ve AppxManifest.xml'i (kimlik değerleriyle doldurulmuş) ekler.
  3. resources.pri (ölçek/boyut logoları için) ve .msix paketini Windows SDK araçlarıyla oluşturur.

  Store'a yüklenen paket imzasız olabilir: Microsoft Store paketi kendi sertifikasıyla imzalar.
  Kimlik değerleri Partner Center → uygulamanız → Ürün yönetimi → Ürün kimliği sayfasındadır.
  Gereksinim: Windows 10/11 SDK (makeappx.exe, makepri.exe).

.EXAMPLE
  .\installer\msix\build-msix.ps1 -IdentityName "12345AdSoyad.PCSaglikAsistani" `
      -Publisher "CN=XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" -PublisherDisplayName "Ad Soyad"
#>
param(
    [string]$IdentityName = 'PcSaglikAsistani.Dev',
    [string]$Publisher = 'CN=PcSaglikAsistani-Dev',
    [string]$PublisherDisplayName = 'PC Sağlık Asistanı',
    [switch]$SkipPublish
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
$msixVersion = "$version.0"   # Store: dört parçalı sürüm, son parça 0 olmalı.

$sdkBin = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (-not $sdkBin) { throw "Windows SDK bulunamadı (makeappx.exe). Kurmak için: winget install Microsoft.WindowsSDK.10.0.26100" }
$makeappx = $sdkBin.FullName
$makepri = Join-Path $sdkBin.DirectoryName 'makepri.exe'

$work = Join-Path $root 'publish\msix'
$layout = Join-Path $work 'layout'
if (-not $SkipPublish) {
    if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
    Write-Host "[1/3] Yayımlama ($layout)" -ForegroundColor Cyan
    $publishArgs = @('publish', (Join-Path $root 'src\PcSaglik.App\PcSaglik.App.csproj'), '-c', 'Release', '-r', 'win-x64',
        '--self-contained', 'true', '-p:PublishReadyToRun=true', '-o', $layout)
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "Yayımlama başarısız." }
    Get-ChildItem $layout -Filter *.pdb -Recurse | Remove-Item -Force
}

Write-Host "[2/3] Paket tanımı ve logolar" -ForegroundColor Cyan
$assets = Join-Path $layout 'Assets'
if (Test-Path $assets) { Remove-Item $assets -Recurse -Force }
Copy-Item (Join-Path $PSScriptRoot 'Assets') $assets -Recurse
function Esc([string]$s) { [Security.SecurityElement]::Escape($s) }
$manifest = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AppxManifest.template.xml'))
$manifest = $manifest.Replace('$IdentityName$', (Esc $IdentityName)).Replace('$Publisher$', (Esc $Publisher)).
    Replace('$PublisherDisplayName$', (Esc $PublisherDisplayName)).Replace('$Version$', $msixVersion)
[IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, (New-Object Text.UTF8Encoding($false)))

Write-Host "[3/3] resources.pri ve MSIX" -ForegroundColor Cyan
$priConfig = Join-Path $work 'priconfig.xml'
& $makepri createconfig /cf $priConfig /dq tr-TR /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig başarısız." }
# Tek paket (bundle değil): ölçek/dil kaynakları ayrı resources.*.pri dosyalarına bölünmesin.
[xml]$cfg = Get-Content $priConfig
$pkg = $cfg.SelectSingleNode('//packaging')
if ($pkg) { [void]$pkg.ParentNode.RemoveChild($pkg) }
$cfg.Save($priConfig)
Get-ChildItem $layout -Filter 'resources*.pri' | Remove-Item -Force
& $makepri new /pr $layout /cf $priConfig /mn (Join-Path $layout 'AppxManifest.xml') /of (Join-Path $layout 'resources.pri') /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri new başarısız." }

$msix = Join-Path $work "PcSaglikAsistani-$version.msix"
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "makeappx pack başarısız." }
Write-Host "`nMSIX: $msix ($([Math]::Round((Get-Item $msix).Length / 1MB, 1)) MB)" -ForegroundColor Green
if ($IdentityName -eq 'PcSaglikAsistani.Dev') {
    Write-Warning "Geliştirme kimliğiyle üretildi. Store'a yüklemek için Partner Center'daki kimlik değerleriyle yeniden çalıştırın."
}
