#ifndef BuildVersion
  #error Supply BuildVersion from the release tag
#endif
#ifndef PublishDir
  #error Supply a directory containing the published launcher
#endif
#ifndef OutputDir
  #error Supply the installer output directory
#endif

[Setup]
AppId={{EFF6FDEA-1393-4447-89A3-C891A85AE628}
AppName=Americas Launcher Local Builds
AppVersion={#BuildVersion}
AppPublisher=Anon0ne
AppPublisherURL=https://github.com/Anon0ne/AmericasLauncher
AppSupportURL=https://github.com/Anon0ne/AmericasLauncher/issues
DefaultDirName={localappdata}\AmericasLauncher-LocalBuilds\app
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=AmericasLauncher-LocalBuilds-v{#BuildVersion}-Setup-win-x64
UninstallDisplayIcon={app}\AmericasLauncher.LocalBuilds.exe
Compression=lzma2
SolidCompression=yes

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Icons]
Name: "{autoprograms}\Americas Launcher Local Builds"; Filename: "{app}\AmericasLauncher.LocalBuilds.exe"
Name: "{autodesktop}\Americas Launcher Local Builds"; Filename: "{app}\AmericasLauncher.LocalBuilds.exe"; Tasks: desktopicon
