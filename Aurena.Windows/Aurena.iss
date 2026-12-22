; The Windows installer. Inno Setup 6, which is already on GitHub's windows runners.
;
;     iscc /DPayloadDir=<the publish-r2r folder> /DAppVersion=1.2.3 Aurena.iss
;
; The payload is the trimmed publish folder (Aurena.exe, Plugins, Skins, gstreamer, fpcalc and
; LICENSE.txt), installed verbatim. The installer is written beside the publish-r2r folder unless /O is given.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PayloadDir
  #define PayloadDir "bin\Release\net10.0-windows10.0.17763.0\win-x64\publish-r2r"
#endif

[Setup]
; Never change this GUID: it is how a later setup recognises and upgrades this install.
AppId={{C73CEFD4-7FD2-4EFD-BE52-84F6929F035F}
AppName=Aurena
AppVersion={#AppVersion}
AppPublisher=Damien C Green
DefaultDirName={autopf}\Aurena
DefaultGroupName=Aurena
OutputBaseFilename=Aurena-{#AppVersion}-win-x64-Setup
OutputDir={#PayloadDir}\..
SetupIconFile=..\Aurena.App\Assets\aurena.ico
UninstallDisplayIcon={app}\Aurena.exe
LicenseFile={#PayloadDir}\LICENSE.txt
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Per-user by default, so there is no UAC prompt; the dialog lets people choose all users.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
; The name of the single-instance mutex Aurena holds (AurenaHost), so setup and the uninstaller
; ask for a running Aurena to be closed.
AppMutex=Aurena.SingleInstance

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{group}\Aurena"; Filename: "{app}\Aurena.exe"
Name: "{group}\Uninstall Aurena"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Aurena"; Filename: "{app}\Aurena.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Aurena.exe"; Description: "Launch Aurena now"; Flags: nowait postinstall skipifsilent

; Settings, the library database and caches live in %LOCALAPPDATA%\Aurena. There is deliberately
; no [UninstallDelete] for them: removing the program must not remove someone's library.
