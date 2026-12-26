; AppVersion 仅由 Directory.Build.props 注入。固定 AppId 使后续版本升级同一安装。
#ifndef AppVersion
  #error 请使用 scripts/Build-Installer.ps1 构建。
#endif
#define AppName "木偶祈愿分析"
#define AppExe "GenshinGachaAnalyzer.WinUI.exe"
#ifndef InstallerAppId
  #define InstallerAppId "GenshinGachaAnalyzer"
  #define CleanupLegacyShortcuts
  #define LinkName AppName
#else
  #define LinkName InstallerAppId
#endif

[Setup]
AppId={#InstallerAppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=木偶
AppPublisherURL=https://github.com/Answer-SeTsuNa/GenshinGachaAnalyzer
AppSupportURL=https://github.com/Answer-SeTsuNa/GenshinGachaAnalyzer/issues
AppUpdatesURL=https://github.com/Answer-SeTsuNa/GenshinGachaAnalyzer/releases
DefaultDirName={localappdata}\Programs\GenshinGachaAnalyzer
DefaultGroupName={#LinkName}
DisableProgramGroupPage=yes
DisableDirPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#ProjectRoot}\artifacts
OutputBaseFilename=GenshinGachaAnalyzer-Setup-v{#AppVersion}-winui-x64
SetupIconFile=Assets\Setup.ico
UninstallDisplayIcon={app}\{#AppExe}
VersionInfoVersion={#AppVersion}
VersionInfoCompany=木偶
VersionInfoDescription={#AppName} 安装程序
LicenseFile={#ProjectRoot}\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern dark
WizardSizePercent=110
DisableWelcomePage=no
WizardImageFile={#ProjectRoot}\scripts\installer\Assets\WizardPortrait.bmp
WizardImageStretch=yes
WizardSmallImageFile={#ProjectRoot}\GenshinGachaAnalyzer.WinUI\Resources\App.rounded.png
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.db,*.db-wal,*.db-shm,*.log,*.partial,unins*.exe,unins*.dat,unins*.msg"

[Icons]
Name: "{%USERPROFILE}\DeskBox\自制工具\{#LinkName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "启动 {#AppName}"; Flags: nowait postinstall skipifsilent

[LangOptions]
DialogFontName=Microsoft YaHei UI
WelcomeFontName=Microsoft YaHei UI

[Messages]
ButtonNext=下一步(&N)
ButtonBack=返回(&B)
ButtonInstall=开始安装(&I)
ButtonFinish=完成(&F)
WelcomeLabel1={#AppName}
FinishedHeadingLabel=安装完成
FinishedLabel=现在可以打开木偶祈愿分析了。%n%n下次启动时，请在个人文件夹的 DeskBox\自制工具 中找到「木偶祈愿分析」。

[Code]
procedure InitializeWizard;
var
  X, W, H: Integer;
  Edition, Info, Detail: TNewStaticText;
begin
  WizardForm.Caption := '{#AppName} · 安装向导';
  with WizardForm.WizardSmallBitmapImage do begin
    SetBounds(Left - ScaleX(8), Top + Height div 6, Width * 2 div 3, Height * 2 div 3);
  end;
  X := WizardForm.WelcomeLabel1.Left + ScaleX(12);
  W := WizardForm.WelcomePage.Width - X - ScaleX(18);
  H := WizardForm.WelcomePage.Height;

  Edition := TNewStaticText.Create(WizardForm);
  Edition.Parent := WizardForm.WelcomePage;
  Edition.AutoSize := False;
  Edition.StyleElements := [seClient, seBorder];
  Edition.Font.Color := $00A7DAF7;
  Edition.Font.Style := [fsBold];
  Edition.Caption := 'v{#AppVersion}    /    Windows x64';
  Edition.SetBounds(X, H * 18 div 100, W, H div 10);
  with WizardForm.WelcomeLabel1 do begin
    AutoSize := False;
    Font.Size := 22;
    SetBounds(X, H * 26 div 100, W, H * 15 div 100);
  end;
  with WizardForm.WelcomeLabel2 do begin
    AutoSize := False;
    WordWrap := True;
    Caption := '回顾每月抽卡足迹，看看上次用了多少抽。' + #13#10 + '根据当前保底和预算，规划下一次祈愿。';
    Font.Size := 10;
    SetBounds(X, H * 42 div 100, W, H div 5);
  end;
  Info := TNewStaticText.Create(WizardForm);
  Info.Parent := WizardForm.WelcomePage;
  Info.AutoSize := False;
  Info.Font.Style := [fsBold];
  Info.StyleElements := [seClient, seBorder];
  Info.Font.Color := $00A7DAF7;
  Info.Caption := '祈愿档案保存在本机';
  Info.SetBounds(X, H * 67 div 100, W, H div 10);
  Detail := TNewStaticText.Create(WizardForm);
  Detail.Parent := WizardForm.WelcomePage;
  Detail.AutoSize := False;
  Detail.WordWrap := True;
  Detail.Caption := '升级或卸载时，你的祈愿记录和设置都会保留。';
  Detail.SetBounds(X, H * 75 div 100, W, H div 5);
end;

procedure NormalizeEntryIntegrity(EntryPath: String);
var
  ResultCode: Integer;
begin
  if not Exec(ExpandConstant('{sys}\icacls.exe'), '"' + EntryPath + '" /setintegritylevel Medium',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    RaiseException('无法设置程序的普通用户运行标记，请选择当前用户可写的安装目录。');
  if ResultCode <> 0 then
    RaiseException('设置程序运行标记失败（' + IntToStr(ResultCode) + '），请选择当前用户可写的安装目录。');
end;

#ifdef CleanupLegacyShortcuts
{ 只在新入口就绪后清理指向当前安装目录的旧快捷方式。 }
procedure MigrateShortcuts;
var
  Shell: Variant;
  Entry: String;
  I: Integer;
  OldLinks: array[0..4] of String;
begin
  try
    Shell := CreateOleObject('WScript.Shell');
    Entry := ExpandConstant('{%USERPROFILE}\DeskBox\自制工具\{#LinkName}.lnk');
    if not FileExists(Entry) then Exit;
    if CompareText(Shell.CreateShortcut(Entry).TargetPath, ExpandConstant('{app}\{#AppExe}')) <> 0 then Exit;
    OldLinks[0] := ExpandConstant('{group}\{#AppName}.lnk');
    OldLinks[1] := ExpandConstant('{userdesktop}\{#AppName}.lnk');
    OldLinks[2] := ExpandConstant('{group}\木偶原神抽卡分析工具.lnk');
    OldLinks[3] := ExpandConstant('{group}\卸载 木偶原神抽卡分析工具.lnk');
    OldLinks[4] := ExpandConstant('{userdesktop}\木偶原神抽卡分析工具.lnk');
    for I := 0 to 4 do
      if FileExists(OldLinks[I]) then begin
        Entry := Shell.CreateShortcut(OldLinks[I]).TargetPath;
        if (CompareText(Entry, ExpandConstant('{app}\{#AppExe}')) = 0) or
           (CompareText(Entry, ExpandConstant('{app}\GenshinGachaAnalyzer.exe')) = 0) or
           (CompareText(Entry, ExpandConstant('{uninstallexe}')) = 0) then
          DeleteFile(OldLinks[I]);
      end;
  except
    Log('快捷方式迁移检查未完成，保留原入口。');
  end;
end;
#endif

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    { 自定义目录可能继承 Low 标签。只修正安装器维护的入口，保持 asInvoker。 }
    NormalizeEntryIntegrity(ExpandConstant('{app}\{#AppExe}'));
    NormalizeEntryIntegrity(ExpandConstant('{uninstallexe}'));
#ifdef CleanupLegacyShortcuts
    MigrateShortcuts;
#endif
    Log('应用与卸载入口已设置 Medium 完整性；不请求管理员权限。');
  end;
end;
