; PC Sağlık Asistanı — Inno Setup 6 kurulum betiği
; Derleme: build.ps1 (önce uygulamayı publish\ klasörüne yayımlar, sonra bu betiği ISCC ile derler)
; Kurulum yönetici izni İSTEMEZ: kullanıcının kendi klasörüne (%LOCALAPPDATA%\Programs) kurulur.

#define AppName "PC Sağlık Asistanı"
#define AppExe "PcSaglikAsistani.exe"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish\app"
#endif

[Setup]
AppId={{8E3C5D2A-6B1F-4C7E-9A2D-3F4B5C6D7E8F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=PC Sağlık Asistanı
DefaultDirName={localappdata}\Programs\PcSaglikAsistani
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=PcSaglikAsistani-Kurulum-{#AppVersion}
SetupIconFile=..\src\PcSaglik.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; Çalışan uygulama PrepareToInstall içinde --exit ile temiz kapatılır (zorla sonlandırılmaz).
CloseApplications=no

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Windows ile başlama kaydını, bildirim kaydını ve (gelişmiş sensörler açıldıysa) yönetici görevini siler.
Filename: "{app}\{#AppExe}"; Parameters: "--uninstall"; Flags: waituntilterminated runhidden; RunOnceId: "PcSaglikCleanup"

[Code]
// Güncelleme/yeniden kurulum: çalışan sürüme kapanmasını söyle (veriler yazılır, temiz çıkış).
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\{#AppExe}');
  if FileExists(Exe) then
    Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

// Kaldırma sonunda kullanıcı verilerini (ayarlar, geçmiş, raporlar, günlükler) silmeyi SOR; varsayılan "Hayır".
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\PcSaglikAsistani');
    if DirExists(DataDir) and (not UninstallSilent) then
      if MsgBox('Ayarlarınız, ölçüm geçmişiniz ve kullanım raporlarınız da silinsin mi?' + #13#10#13#10 + DataDir + #13#10#13#10 +
                'Hayır derseniz uygulamayı yeniden kurduğunuzda kaldığınız yerden devam eder.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
