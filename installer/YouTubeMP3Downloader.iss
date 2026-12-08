; Inno Setup 6 script for YouTube MP3 Downloader (per-user installer).
; Build with installer\build-installer.ps1, which passes /DAppVersion=<x.y.z>.

#ifndef AppVersion
  #define AppVersion "1.0.1"
#endif

#define AppName "YouTube MP3 Downloader"
#define AppExe  "YouTubeMP3Downloader.exe"

[Setup]
; Fixed forever: this GUID is how Windows (and later installers) recognise this app.
AppId={{4BF939D7-5560-4838-ACC7-A298804046E0}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Per-user install: no admin prompt, lands in %LOCALAPPDATA%\Programs\YouTube MP3 Downloader,
; which stays writable so yt-dlp can update itself.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\src\App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
InfoBeforeFile=THIRD-PARTY-NOTICES.txt
OutputDir=output
OutputBaseFilename=YouTubeMP3Downloader-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Close the running app before upgrading (it is not restarted afterwards).
CloseApplications=yes
RestartApplications=no
; Code signing is not set up yet, so SmartScreen shows "unknown publisher". To sign later:
;  1. Define a sign tool in the Inno Setup IDE (Tools > Configure Sign Tools) or pass
;     /Ssigntool="signtool.exe sign /fd SHA256 /tr <timestamp-url> /td SHA256 /a $f" to ISCC
;     (build-installer.ps1 -SignCommand does this), then
;  2. uncomment the next line. Also sign publish\YouTubeMP3Downloader.exe before building.
;SignTool=signtool
;SignedUninstaller=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; build-installer.ps1 deletes publish\ and rebuilds it first, so only a fresh publish is packed.
Source: "..\publish\*"; Excludes: "\yt-dlp.exe"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; yt-dlp updates itself in place. No ignoreversion: Inno compares the file versions (yt-dlp.exe carries
; one, e.g. 2026.12.6.0) and never replaces a newer self-updated copy with the older bundled one.
Source: "..\publish\yt-dlp.exe"; DestDir: "{app}"
Source: "ffmpeg\*"; DestDir: "{app}\ffmpeg"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Inno removes the files it installed. Only remove what the app itself creates: yt-dlp's self-update
; leftovers (yt-dlp.exe.old / .new) and the ffmpeg folder. Never delete {app} wholesale: the user may have
; picked an existing folder with their own files. {app} goes only if it is then empty.
; The user's settings and history live in %APPDATA%\YouTubeMP3Downloader and are never touched.
Type: files; Name: "{app}\yt-dlp.exe.*"
Type: filesandordirs; Name: "{app}\ffmpeg"
Type: dirifempty; Name: "{app}"
