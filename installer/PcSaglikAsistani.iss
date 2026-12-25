; PC Sağlık Asistanı — Inno Setup 6 kurulum betiği
; Derleme: build.ps1 (önce uygulamayı publish\ klasörüne yayımlar, sonra bu betiği ISCC ile derler)
; Kurulum yönetici izni İSTEMEZ: kullanıcının kendi klasörüne (%LOCALAPPDATA%\Programs) kurulur.

#define AppName "PC Sağlık Asistanı"
#define AppExe "PcSaglikAsistani.exe"
#ifndef AppVersion
  #define AppVersion "1.1.0"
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
MinVersion=10.0.19041
; Çalışan uygulama PrepareToInstall içinde --exit ile temiz kapatılır (zorla sonlandırılmaz).
CloseApplications=no

[Languages]
; Windows'un dili listede yoksa ilk sıradaki (İngilizce) kullanılır. Inno Setup'ta Çince ve Hintçe resmî çeviri yoktur;
; uygulamanın kendisi bu dillerde de açılır.
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
english.StillRunning=%1 is still running. Right-click its icon in the system tray, choose Exit, then try again.
turkish.StillRunning=%1 hâlâ çalışıyor. Sistem tepsisindeki simgesine sağ tıklayıp Çıkış'ı seçin, sonra yeniden deneyin.
spanish.StillRunning=%1 todavía se está ejecutando. Haz clic derecho en su icono de la bandeja del sistema, elige Salir y vuelve a intentarlo.
arabic.StillRunning=لا يزال %1 قيد التشغيل. انقر بزر الفأرة الأيمن على أيقونته في علبة النظام واختر الخروج، ثم حاول مرة أخرى.
french.StillRunning=%1 est encore en cours d'exécution. Faites un clic droit sur son icône dans la zone de notification, choisissez Quitter, puis réessayez.
brazilianportuguese.StillRunning=%1 ainda está em execução. Clique com o botão direito no ícone na bandeja do sistema, escolha Sair e tente novamente.
russian.StillRunning=%1 всё ещё работает. Щёлкните правой кнопкой мыши по значку в области уведомлений, выберите «Выход» и повторите попытку.
german.StillRunning=%1 wird noch ausgeführt. Klicken Sie mit der rechten Maustaste auf das Symbol im Infobereich, wählen Sie Beenden und versuchen Sie es erneut.
japanese.StillRunning=%1 はまだ実行中です。システムトレイのアイコンを右クリックして終了を選び、もう一度お試しください。
english.DeleteData=Also delete your settings, measurement history and usage reports?
english.KeepData=If you choose No, the app continues where you left off when you install it again.
turkish.DeleteData=Ayarlarınız, ölçüm geçmişiniz ve kullanım raporlarınız da silinsin mi?
turkish.KeepData=Hayır derseniz uygulamayı yeniden kurduğunuzda kaldığınız yerden devam eder.
spanish.DeleteData=¿Eliminar también tu configuración, el historial de mediciones y los informes de uso?
spanish.KeepData=Si eliges No, la aplicación continuará donde la dejaste cuando la vuelvas a instalar.
arabic.DeleteData=هل تريد أيضًا حذف إعداداتك وسجل القياسات وتقارير الاستخدام؟
arabic.KeepData=إذا اخترت "لا"، سيتابع التطبيق من حيث توقفت عند تثبيته مجددًا.
french.DeleteData=Supprimer aussi vos paramètres, l'historique des mesures et les rapports d'utilisation ?
french.KeepData=Si vous choisissez Non, l'application reprendra où vous en étiez lors d'une nouvelle installation.
brazilianportuguese.DeleteData=Excluir também suas configurações, o histórico de medições e os relatórios de uso?
brazilianportuguese.KeepData=Se escolher Não, o aplicativo continuará de onde parou quando for instalado novamente.
russian.DeleteData=Удалить также настройки, историю измерений и отчёты об использовании?
russian.KeepData=Если выбрать «Нет», после повторной установки приложение продолжит с того же места.
german.DeleteData=Auch Ihre Einstellungen, den Messverlauf und die Nutzungsberichte löschen?
german.KeepData=Bei „Nein“ macht die App nach einer Neuinstallation dort weiter, wo Sie aufgehört haben.
japanese.DeleteData=設定、測定履歴、使用レポートも削除しますか？
japanese.KeepData=「いいえ」を選ぶと、再インストール時に続きから使えます。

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
// Çalışan bir programın dosyası yazmak için açılamaz. Sürümden ve yönetici modundan bağımsız, güvenilir denetim.
function StillRunning(Exe: String): Boolean;
var
  F: TFileStream;
  I: Integer;
begin
  Result := False;
  for I := 1 to 10 do
  begin
    Result := False;
    try
      F := TFileStream.Create(Exe, fmOpenReadWrite or fmShareExclusive);
      F.Free;
    except
      Result := True;
    end;
    if not Result then Exit;
    Sleep(300);
  end;
end;

// Güncelleme/yeniden kurulum: çalışan sürüme kapanmasını söyle (veriler yazılır, temiz çıkış). Gelişmiş sensörler açıksa
// uygulama yönetici modundadır; onu kapatmak için Windows onay ister. Yine de kapanmadıysa hiçbir dosyaya dokunulmaz.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\{#AppExe}');
  if not FileExists(Exe) then Exit;
  Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if StillRunning(Exe) and (not WizardSilent) then
    ShellExec('runas', Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if StillRunning(Exe) then
    Result := FmtMessage(CustomMessage('StillRunning'), ['{#AppName}']);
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
      if MsgBox(CustomMessage('DeleteData') + #13#10#13#10 + DataDir + #13#10#13#10 + CustomMessage('KeepData'),
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
