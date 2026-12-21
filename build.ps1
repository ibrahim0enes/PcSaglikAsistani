<#

.SYNOPSIS

  PC Sağlık Asistanı: Release yayımı ve kurulum dosyası.



.DESCRIPTION

  1. Testleri çalıştırır (-SkipTests ile atlanır).

  2. Uygulamayı .NET kurulumu gerektirmeyen (self-contained) klasör olarak publish\app içine yayımlar.

  3. Inno Setup 6 kuruluysa installer\Output\PcSaglikAsistani-Kurulum-<sürüm>.exe dosyasını üretir.

  -Portable: ayrıca tek dosyalık taşınabilir publish\portable\PcSaglikAsistani.exe üretir.



.EXAMPLE

  .\build.ps1

  .\build.ps1 -Portable -SkipTests

#>

param(

    [switch]$Portable,

    [switch]$SkipTests

)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot

$app = Join-Path $root 'src\PcSaglik.App\PcSaglik.App.csproj'

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')

$version = $props.Project.PropertyGroup.Version

Write-Host "PC Sağlık Asistanı $version" -ForegroundColor Cyan



if (-not $SkipTests) {

    Write-Host "`n[1/3] Testler" -ForegroundColor Cyan

    dotnet test --project (Join-Path $root 'tests\PcSaglik.Core.Tests')

    if ($LASTEXITCODE -ne 0) { throw "Testler başarısız." }

}



Write-Host "`n[2/3] Yayımlama (publish\app)" -ForegroundColor Cyan

$out = Join-Path $root 'publish\app'

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

$publishArgs = @('publish', $app, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishReadyToRun=true', '-o', $out)
& dotnet @publishArgs

if ($LASTEXITCODE -ne 0) { throw "Yayımlama başarısız." }



if ($Portable) {

    $pout = Join-Path $root 'publish\portable'

    if (Test-Path $pout) { Remove-Item $pout -Recurse -Force }

    $portableArgs = @('publish', $app, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-o', $pout)
    & dotnet @portableArgs
    if ($LASTEXITCODE -ne 0) { throw "Taşınabilir yayımlama başarısız." }

    Write-Host "Taşınabilir: $pout\PcSaglikAsistani.exe"

}



Write-Host "`n[3/3] Kurulum dosyası" -ForegroundColor Cyan

$iscc = @(

    (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source,

    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",

    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",

    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"

) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $iscc) {

    Write-Warning "Inno Setup 6 bulunamadı; kurulum dosyası atlandı. Kurmak için: winget install JRSoftware.InnoSetup"

    Write-Host "Uygulama klasörü hazır: $out"

    return

}

& $iscc "/DAppVersion=$version" "/DPublishDir=$out" (Join-Path $root 'installer\PcSaglikAsistani.iss')

if ($LASTEXITCODE -ne 0) { throw "Kurulum dosyası derlenemedi." }

Write-Host "`nKurulum dosyası: $(Join-Path $root "installer\Output\PcSaglikAsistani-Kurulum-$version.exe")" -ForegroundColor Green

