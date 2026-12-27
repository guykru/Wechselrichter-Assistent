; Installer für Windows, pro Benutzer und ohne Administratorrechte. Gebaut wird er mit installer/baue.ps1.

; Mit ISCC /DSchreibtest entsteht die Testversion, die auf ein Gerät schreiben kann. Sie steht neben der normalen App,
; mit eigenem Namen, eigenem Ordner und eigenen Daten.
#ifdef Schreibtest
  #define Name "Wechselrichter-Assistent Schreibtest"
  #define Datei "Wechselrichter-Assistent-Schreibtest-Setup"
  #define Kennung "{{7F1B0C3E-6A52-4D19-9C84-1E0D5A7B36F4}"
#else
  #define Name "Wechselrichter-Assistent"
  #define Datei "Wechselrichter-Assistent-Setup"
  #define Kennung "{{2A6E7C54-93D1-4C0B-8E3F-5B7D1F90C2A8}"
#endif

#define Quelle AddBackslash(SourcePath) + "..\publish"
#define Exe "WrAssistent.App.exe"
; Die Version steht nur in WrAssistent.App.csproj. Im Programm hat sie vier Stellen, hier genügen drei.
#define Dateiversion GetVersionNumbersString(Quelle + "\" + Exe)
#define Version Copy(Dateiversion, 1, RPos(".", Dateiversion) - 1)

[Setup]
; Die Kennungen oben nie ändern: Daran erkennt der Installer, dass die App schon da ist.
AppId={#Kennung}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
VersionInfoVersion={#Dateiversion}
PrivilegesRequired=lowest
; Die Daten liegen anderswo, unter %LOCALAPPDATA% im Ordner mit demselben Namen.
DefaultDirName={localappdata}\Programs\{#Name}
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
OutputBaseFilename={#Datei}-{#Version}

[Languages]
; Die deutsche Sprachdatei von Inno Setup mit «ss» statt «ß», baue.ps1 legt sie an.
Name: "de"; MessagesFile: "Output\Deutsch.isl"

[Messages]
ConfirmUninstall=%1 entfernen?%n%nDeine Anlagen, Fotos und Backups bleiben erhalten. Die Daten liegen hier:%n%LOCALAPPDATA%\{#Name}%n%nBackups bleiben im Ordner, den du dafür gewählt hast.
UninstalledAll=%1 ist entfernt.%n%nDeine Anlagen, Fotos und Backups sind noch da. Die Daten liegen hier:%n%LOCALAPPDATA%\{#Name}%n%nInstallierst du die App wieder, sind die Anlagen wieder da.

[Tasks]
Name: "desktopsymbol"; Description: "Symbol auf dem Desktop anlegen"; Flags: unchecked

[Files]
Source: "{#Quelle}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"; Tasks: desktopsymbol

[Run]
Filename: "{app}\{#Exe}"; Description: "{#Name} starten"; Flags: postinstall nowait skipifsilent
; Hat die App das Setup selbst gestartet, öffnet es sie danach wieder.
Filename: "{app}\{#Exe}"; Flags: nowait; Check: SollNeuStarten

[Code]
// Den Schalter setzt nur die App (GithubUpdates.cs). Ohne ihn bleibt ein stilles Setup still.
function SollNeuStarten(): Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:NEUSTART|nein}') = 'ja');
end;

// Beim Deinstallieren schliesst Inno Setup nichts selbst. Der Name ist der aus Program.cs.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('Local\{#Name}') do
    Result := SuppressibleMsgBox('Der {#Name} ist noch offen. Schliesse ihn und klicke auf OK.',
      mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;
