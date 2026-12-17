#ifndef Edition
  #define Edition "en"
#endif
#if Edition == "en"
  #define EditionName "English"
  #define SourceDir "..\..\dist\build-windows-local\English"
#else
  #define EditionName "简体中文"
  #define SourceDir "..\..\dist\build-windows-local"
#endif

[Setup]
AppId=io.github.flapflops3.selfcoverflow.local.{#Edition}
AppName=Self Coverflow Local Files
AppVersion=1.0.0-local.3
VersionInfoVersion=1.0.0.3
AppVerName=Self Coverflow Local Files Preview 3 · {#EditionName}
AppPublisher=Flapflops3
AppPublisherURL=https://github.com/Flapflops3/Self-Coverflow
AppSupportURL=https://github.com/Flapflops3/Self-Coverflow/issues
DefaultDirName={localappdata}\Programs\Self Coverflow Local\{#Edition}
DefaultGroupName=Self Coverflow
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
; The shared Windows media session API starts at Windows 10 1809.
MinVersion=10.0.17763
OutputDir=..\..\dist\Self-Coverflow-Beta9\Windows
OutputBaseFilename=Self-Coverflow-Local-Windows-x64-{#Edition}-Setup
SetupIconFile=..\..\app\record.ico
UninstallDisplayIcon={app}\Self Coverflow.exe
UninstallDisplayName=Self Coverflow Local ({#EditionName})
WizardStyle=modern
WizardSizePercent=110
WizardImageFile=sleeves.bmp
DisableWelcomePage=no
DisableProgramGroupPage=yes
DisableDirPage=auto
Compression=lzma2
SolidCompression=yes
ShowLanguageDialog=no
UsePreviousLanguage=no
CloseApplications=yes

[Languages]
#if Edition == "en"
Name: "en"; MessagesFile: "compiler:Default.isl"
#else
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
#endif

[Messages]
#if Edition == "en"
WindowsVersionNotSupported=Self Coverflow requires Windows 10 version 1809 (build 17763) or later on x64.%n%nPress Windows + R and enter winver to check your build
#else
WindowsVersionNotSupported=Self Coverflow 需要 Windows 10 1809（内部版本 17763）或更高版本的 64 位系统%n%n按 Windows + R，输入 winver 可查看当前版本
#endif
#if Edition == "en"
WelcomeLabel1=Self Coverflow
WelcomeLabel2=Your music, on your desktop.%n%nThis guided setup checks the playback components and installs the English edition for your Windows account.
FinishedHeadingLabel=Your shelf is ready
FinishedLabel=Open Add files to import your MP3 and FLAC music.
#else
WelcomeLabel1=Self Coverflow
WelcomeLabel2=把唱片放在桌面上。%n%n向导会检查播放所需的组件，为当前 Windows 用户安装简体中文版。
FinishedHeadingLabel=唱片架已就绪
FinishedLabel=点击「添加文件」导入本地 MP3 和 FLAC。
#endif

[Tasks]
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\Self Coverflow.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\app\*"; DestDir: "{app}\app"; Flags: ignoreversion recursesubdirs
Source: "{#SourceDir}\lib\*.txt"; DestDir: "{app}\lib"; Flags: ignoreversion
Source: "..\..\dist\dependencies\MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy

[Icons]
Name: "{group}\Self Coverflow Local ({#EditionName})"; Filename: "{app}\Self Coverflow.exe"
Name: "{autodesktop}\Self Coverflow Local ({#EditionName})"; Filename: "{app}\Self Coverflow.exe"; Tasks: desktop

[Run]
Filename: "{app}\Self Coverflow.exe"; Description: "{code:LaunchLabel}"; Flags: postinstall nowait skipifsilent

[Code]
function L(En, Zh: String): String;
begin
  if ActiveLanguage='en' then Result:=En else Result:=Zh;
end;

function LaunchLabel(Param: String): String;
begin Result:=L('Open Self Coverflow','打开 Self Coverflow'); end;

function HasRuntime: Boolean;
var version,key: String;
begin
  key:='Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Result:=(RegQueryStringValue(HKLM32,key,'pv',version) and (version<>'') and (version<>'0.0.0.0')) or
          (RegQueryStringValue(HKCU32,key,'pv',version) and (version<>'') and (version<>'0.0.0.0'));
end;

function PrepareToInstall(var NeedsRestart:Boolean):String;
var code:Integer;
begin
  Result:='';
  if HasRuntime then exit;
  ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
  if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'),'/silent /install','',SW_HIDE,ewWaitUntilTerminated,code) or not HasRuntime then
    Result:=L('WebView2 could not be installed. Connect to the internet or install Microsoft Edge WebView2 Evergreen Runtime, then try again.',
    'WebView2 运行时安装失败。请联网或先安装 Microsoft Edge WebView2 Evergreen Runtime，再重试。');
end;
