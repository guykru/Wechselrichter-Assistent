; Installer für Windows, pro Benutzer und ohne Administratorrechte. Gebaut wird er mit installer/baue.ps1.

#define Quelle AddBackslash(SourcePath) + "..\publish"
#define Exe "WrAssistent.App.exe"
; Die Version steht nur in WrAssistent.App.csproj. Im Programm hat sie vier Stellen, hier genügen drei.
#define Dateiversion GetVersionNumbersString(Quelle + "\" + Exe)
#define Version Copy(Dateiversion, 1, RPos(".", Dateiversion) - 1)

[Setup]
; Nie ändern: Daran erkennt der Installer, dass die App schon da ist.
AppId={{2A6E7C54-93D1-4C0B-8E3F-5B7D1F90C2A8}
AppName=Wechselrichter-Assistent
AppVersion={#Version}
AppVerName=Wechselrichter-Assistent {#Version}
VersionInfoVersion={#Dateiversion}
PrivilegesRequired=lowest
; Die Daten liegen anderswo, unter %LOCALAPPDATA%\Wechselrichter-Assistent.
DefaultDirName={localappdata}\Programs\Wechselrichter-Assistent
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Eine offene App wird vor dem Update geschlossen. Alles Bestätigte ist dann schon gespeichert.
CloseApplications=force
RestartApplications=no
SetupIconFile=..\src\WrAssistent.App\Symbol\symbol.ico
UninstallDisplayIcon={app}\{#Exe}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=Output
OutputBaseFilename=Wechselrichter-Assistent-Setup-{#Version}

[Languages]
; Die deutsche Sprachdatei von Inno Setup mit «ss» statt «ß», baue.ps1 legt sie an.
Name: "de"; MessagesFile: "Output\Deutsch.isl"

[Messages]
ConfirmUninstall=%1 entfernen?%n%nDeine Anlagen, Fotos und Backups bleiben erhalten. Die Daten liegen hier:%n%LOCALAPPDATA%\Wechselrichter-Assistent%n%nBackups bleiben im Ordner, den du dafür gewählt hast.
UninstalledAll=%1 ist entfernt.%n%nDeine Anlagen, Fotos und Backups sind noch da. Die Daten liegen hier:%n%LOCALAPPDATA%\Wechselrichter-Assistent%n%nInstallierst du die App wieder, sind die Anlagen wieder da.

[Tasks]
Name: "desktopsymbol"; Description: "Symbol auf dem Desktop anlegen"; Flags: unchecked

[Files]
Source: "{#Quelle}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Wechselrichter-Assistent"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\Wechselrichter-Assistent"; Filename: "{app}\{#Exe}"; Tasks: desktopsymbol

[Run]
Filename: "{app}\{#Exe}"; Description: "Wechselrichter-Assistent starten"; Flags: postinstall nowait skipifsilent

[Code]
// Beim Deinstallieren schliesst Inno Setup nichts selbst. Der Name ist der aus Program.cs.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('Local\Wechselrichter-Assistent') do
    Result := SuppressibleMsgBox('Der Wechselrichter-Assistent ist noch offen. Schliesse ihn und klicke auf OK.',
      mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;
