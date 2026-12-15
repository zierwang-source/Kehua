[Setup]
AppId=KehuaDesktop
AppName=可划
AppVersion=1.2.1
VersionInfoVersion=1.2.1.0
VersionInfoDescription=可划桌面日历安装程序
DefaultDirName={localappdata}\Programs\Kehua
DefaultGroupName=可划
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
DisableDirPage=no
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
SetupIconFile={#GetEnv("TEMP")}\kehua-build.ico
UninstallDisplayIcon={app}\可划.exe
OutputDir=.
OutputBaseFilename=可划安装包
RestartApplications=no

[Languages]
Name: "zh"; MessagesFile: "ChineseSimplified.isl"

[LangOptions]
DialogFontName=Microsoft YaHei
WelcomeFontName=Microsoft YaHei

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"

[Files]
Source: "{#GetEnv("TEMP")}\KehuaRelease\可划.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Lucide-LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "可划MCP.py"; DestDir: "{app}"; Flags: ignoreversion

Source: "{#GetEnv("TEMP")}\KehuaRelease\MeetingDesk\*"; DestDir: "{app}\MeetingDesk"; Flags: ignoreversion recursesubdirs
Source: "{#GetEnv("TEMP")}\KehuaRelease\*.dll"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\可划"; Filename: "{app}\可划.exe"; Parameters: "--calendar"
Name: "{autodesktop}\可划"; Filename: "{app}\可划.exe"; Parameters: "--calendar"; Tasks: desktopicon

[Run]
Filename: "{app}\可划.exe"; Parameters: "--calendar"; Description: "启动可划"; Flags: nowait postinstall skipifsilent
