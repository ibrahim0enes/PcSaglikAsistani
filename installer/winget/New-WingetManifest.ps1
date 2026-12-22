<#
.SYNOPSIS
  winget-pkgs deposuna gönderilecek tanım (manifest) dosyalarını üretir.

.DESCRIPTION
  GitHub sürümü yayınlandıktan SONRA çalıştırın: kurulum dosyası sürüm sayfasından indirilir ve SHA-256 özeti ondan alınır.
  (-InstallerPath ile yerel bir dosya verilebilir; yalnızca deneme içindir, özet sürümdekiyle uyuşmaz.)
  Çıktı: publish\winget\manifests\<harf>\<Yayıncı>\PcSaglikAsistani\<sürüm>\ (4 YAML dosyası).
  Ardından bu klasörü https://github.com/microsoft/winget-pkgs deposuna çekme isteğiyle (PR) gönderin
  ya da "wingetcreate submit <klasör>" komutunu kullanın.

.EXAMPLE
  .\installer\winget\New-WingetManifest.ps1 -Owner kullaniciadi
  .\installer\winget\New-WingetManifest.ps1 -Owner kullaniciadi -Publisher "Ad Soyad" -Validate
#>
param(
    [Parameter(Mandatory)] [string]$Owner,          # GitHub kullanıcı adı
    [string]$Repo = 'PcSaglikAsistani',             # GitHub depo adı
    [string]$Publisher,                              # Görünen yayıncı adı (varsayılan: Owner)
    [string]$PublisherId,                            # Paket kimliğinin ilk parçası (varsayılan: Owner)
    [string]$Version,
    [string]$InstallerPath,
    [switch]$Validate                                # winget validate ile denetle
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $Version = $props.Project.PropertyGroup.Version
}
if (-not $Publisher) { $Publisher = $Owner }
if (-not $PublisherId) { $PublisherId = ($Owner -replace '[^A-Za-z0-9]', '') }
$id = "$PublisherId.PcSaglikAsistani"
$gh = "https://github.com/$Owner/$Repo"
$pages = "https://$($Owner.ToLowerInvariant()).github.io/$Repo"
$url = "$gh/releases/download/v$Version/PcSaglikAsistani-Kurulum-$Version.exe"

# Özet, GitHub sürümündeki dosyadan alınır (yerel derleme her seferinde farklı bayt üretebilir).
if (-not $InstallerPath) {
    $InstallerPath = Join-Path ([IO.Path]::GetTempPath()) "PcSaglikAsistani-Kurulum-$Version-release.exe"
    Write-Host "Sürümdeki kurulum dosyası indiriliyor: $url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $url -OutFile $InstallerPath -UseBasicParsing
}
if (-not (Test-Path $InstallerPath)) { throw "Kurulum dosyası bulunamadı: $InstallerPath" }
$sha = (Get-FileHash $InstallerPath -Algorithm SHA256).Hash.ToUpperInvariant()
$schema = '1.28.0'
$out = Join-Path $root "publish\winget\manifests\$($PublisherId.Substring(0,1).ToLowerInvariant())\$PublisherId\PcSaglikAsistani\$Version"
New-Item -ItemType Directory -Force $out | Out-Null

function Write-Yaml([string]$name, [string]$type, [string]$body) {
    $header = "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$type.$schema.schema.json`n"
    $text = $header + $body.Trim() + "`nManifestType: $type`nManifestVersion: $schema`n"
    [IO.File]::WriteAllText((Join-Path $out $name), $text, (New-Object Text.UTF8Encoding($false)))
}

Write-Yaml "$id.yaml" 'version' @"
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
"@

Write-Yaml "$id.installer.yaml" 'installer' @"
PackageIdentifier: $id
PackageVersion: $Version
MinimumOSVersion: 10.0.19041.0
InstallerType: inno
Scope: user
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
ProductCode: '{8E3C5D2A-6B1F-4C7E-9A2D-3F4B5C6D7E8F}_is1'
AppsAndFeaturesEntries:
- DisplayName: PC Sağlık Asistanı
  Publisher: PC Sağlık Asistanı
  ProductCode: '{8E3C5D2A-6B1F-4C7E-9A2D-3F4B5C6D7E8F}_is1'
ReleaseDate: $(Get-Date -Format 'yyyy-MM-dd')
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $sha
"@

Write-Yaml "$id.locale.tr-TR.yaml" 'locale' @"
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: tr-TR
Publisher: $Publisher
PublisherUrl: https://github.com/$Owner
PublisherSupportUrl: $gh/issues
PrivacyUrl: $pages/gizlilik.html
PackageName: PC Sağlık Asistanı
PackageUrl: $pages/
License: MIT
LicenseUrl: $gh/blob/main/LICENSE
ShortDescription: Sistem sağlığını izleyen, mola hatırlatan ve kullanım raporu çıkaran Windows tepsi uygulaması.
Description: |-
  PC Sağlık Asistanı bilgisayarınızın sağlığını (CPU, bellek, disk, GPU, sıcaklık) izler, göz/duruş/hareket molaları hatırlatır,
  uygulama kullanım raporları ve günlük sınırlar sunar, bakım önerileri verir ve gerçekten boşta kalan bilgisayarı uyarıyla
  güvenli biçimde uyutur veya kapatır. "İş bitince uyut" yapay zeka, render veya indirme işini izler ve iş bitince bilgisayarı uyutur.
  Arayüz 11 dildedir. Tüm veriler bilgisayarda kalır; internete hiçbir veri gönderilmez.
Tags:
- saglik
- ergonomi
- mola
- sistem-izleme
- kullanim-raporu
- otomatik-kapatma
"@

Write-Yaml "$id.locale.en-US.yaml" 'defaultLocale' @"
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: $Publisher
PublisherUrl: https://github.com/$Owner
PublisherSupportUrl: $gh/issues
PrivacyUrl: $pages/privacy.html
PackageName: PC Sağlık Asistanı (PC Health Assistant)
PackageUrl: $pages/en.html
License: MIT
LicenseUrl: $gh/blob/main/LICENSE
ShortDescription: Tray app that monitors system health, reminds you to take breaks and puts the PC to sleep when your job is done.
Description: |-
  PC Health Assistant monitors CPU, memory, disk, GPU and temperatures, reminds you to rest your eyes, fix your posture and move,
  shows per-app usage reports with daily limits, gives maintenance tips and safely puts an idle PC to sleep after a warning.
  "Sleep when done" watches an AI, render or download job and puts the computer to sleep when it finishes.
  The interface is available in English, Turkish, Chinese (Simplified), Hindi, Spanish, Arabic, French, Portuguese (Brazil), Russian,
  German and Japanese. All data stays on your computer; nothing is sent to the internet.
Moniker: pcsaglikasistani
Tags:
- health
- ergonomics
- break-reminder
- system-monitor
- screen-time
- auto-shutdown
- sleep-when-done
ReleaseNotesUrl: $gh/releases/tag/v$Version
"@

Write-Host "winget tanımları hazır: $out" -ForegroundColor Green
Get-ChildItem $out | ForEach-Object { "  " + $_.Name }
if ($Validate) {
    winget validate --manifest $out
    if ($LASTEXITCODE -ne 0) { throw "winget validate başarısız." }
}
