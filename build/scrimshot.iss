; Scrimshot Windows kurulum betiği (Inno Setup 6).
; Derleme:  pwsh -File build/package-windows.ps1   (veya: ISCC /DAppVersion=0.1.0 build\scrimshot.iss)
;
; - Yönetici izni istemez: varsayılan olarak kullanıcıya özel kurulur (%LOCALAPPDATA%\Programs\Scrimshot).
; - .NET 8 Masaüstü Çalışma Zamanı yoksa Microsoft'tan indirip kurmayı önerir.
; - Çalışan Scrimshot'u kurulum/kaldırma öncesi kapatır.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\artifacts\win-x64-frameworkdependent\Scrimshot.exe"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\release"
#endif
#ifndef AppUrl
  #define AppUrl "https://github.com/soldierdem/scrimshot"
#endif

[Setup]
AppId={{7C1E5B2A-3D4F-4A8B-9E6C-5F2D1A0B8C34}
AppName=Scrimshot
AppVersion={#AppVersion}
AppVerName=Scrimshot {#AppVersion}
AppPublisher=Scrimshot
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
DefaultDirName={autopf}\Scrimshot
DefaultGroupName=Scrimshot
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=Scrimshot-{#AppVersion}-setup
SetupIconFile=..\src\Scrimshot.Windows\Assets\Scrimshot.ico
UninstallDisplayIcon={app}\Scrimshot.exe
UninstallDisplayName=Scrimshot
LicenseFile=..\LICENSE
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
AppMutex=Scrimshot.SingleInstance.6F1C2B7E
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}
VersionInfoProductName=Scrimshot

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
tr.AutoStart=Windows açılışında başlat
en.AutoStart=Start with Windows
tr.DesktopIcon=Masaüstü kısayolu oluştur
en.DesktopIcon=Create a desktop shortcut
tr.Launch=Scrimshot'u başlat
en.Launch=Launch Scrimshot
tr.RuntimeMissing=Scrimshot, .NET 8 Masaüstü Çalışma Zamanı'na ihtiyaç duyar ve bu bilgisayarda bulunamadı.%n%nŞimdi Microsoft'tan indirilip kurulsun mu? (~55 MB, yönetici izni istenebilir)
en.RuntimeMissing=Scrimshot needs the .NET 8 Desktop Runtime, which was not found on this computer.%n%nDownload and install it from Microsoft now? (~55 MB, administrator permission may be requested)
tr.RuntimeDownloading=.NET 8 Masaüstü Çalışma Zamanı indiriliyor…
en.RuntimeDownloading=Downloading .NET 8 Desktop Runtime…
tr.RuntimeFailed=.NET çalışma zamanı kurulamadı. Scrimshot'u çalıştırmadan önce şu adresten kurun:%nhttps://dotnet.microsoft.com/download/dotnet/8.0
en.RuntimeFailed=The .NET runtime could not be installed. Install it before running Scrimshot:%nhttps://dotnet.microsoft.com/download/dotnet/8.0

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "Scrimshot.exe"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Scrimshot"; Filename: "{app}\Scrimshot.exe"
Name: "{autodesktop}\Scrimshot"; Filename: "{app}\Scrimshot.exe"; Tasks: desktopicon

[Registry]
; Uygulamanın kendi "Windows ile başlat" ayarıyla aynı değer (HKCU\...\Run\Scrimshot).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Scrimshot"; ValueData: """{app}\Scrimshot.exe"" --autostart"; Tasks: autostart; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Scrimshot"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\Scrimshot.exe"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent

[Code]
var
  DownloadPage: TDownloadWizardPage;
  NeedsRuntime: Boolean;

function HasDesktopRuntime8(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Pos('8.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
end;

procedure InitializeWizard();
begin
  NeedsRuntime := not HasDesktopRuntime8();
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), CustomMessage('RuntimeDownloading'), nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if (CurPageID <> wpReady) or not NeedsRuntime then
    Exit;

  if WizardSilent() or (MsgBox(CustomMessage('RuntimeMissing'), mbConfirmation, MB_YESNO) <> IDYES) then
    Exit;

  DownloadPage.Clear;
  DownloadPage.Add('https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe', 'windowsdesktop-runtime-8-win-x64.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      if ShellExec('', ExpandConstant('{tmp}\windowsdesktop-runtime-8-win-x64.exe'), '/install /passive /norestart', '',
                   SW_SHOW, ewWaitUntilTerminated, Code) and ((Code = 0) or (Code = 3010) or (Code = 1638)) then
        NeedsRuntime := False
      else
        MsgBox(CustomMessage('RuntimeFailed'), mbError, MB_OK);
    except
      MsgBox(CustomMessage('RuntimeFailed') + #13#10#13#10 + GetExceptionMessage, mbError, MB_OK);
    end;
  finally
    DownloadPage.Hide;
  end;
end;
