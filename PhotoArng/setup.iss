[Setup]
AppName=PhotoArng モニター評価ビューアー
AppVersion=1.0.0
AppPublisher=便利アプリシリーズ
DefaultDirName={autopf}\PhotoArng_Monitor
DefaultGroupName=PhotoArng
OutputDir=installer
OutputBaseFilename=PhotoArng_Monitor_Setup_v1.00
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
Uninstallable=yes
CreateUninstallRegKey=yes

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs; Excludes: "*.pdb"

[Icons]
Name: "{group}\PhotoArng モニター評価ビューアー"; Filename: "{app}\MonitorViewer.exe"
Name: "{commondesktop}\PhotoArng モニター評価ビューアー"; Filename: "{app}\MonitorViewer.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成"; GroupDescription: "追加タスク:"

[Run]
Filename: "{app}\MonitorViewer.exe"; Description: "アプリケーションを起動"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function IsAppInstalled(): Boolean;
var
  UninstallKey: String;
begin
  UninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\PhotoArng モニター評価ビューアー_is1';
  Result := RegKeyExists(HKLM, UninstallKey) or RegKeyExists(HKCU, UninstallKey);
end;

function InitializeSetup(): Boolean;
var
  Choice: Integer;
  UninstallStr: String;
  ResultCode: Integer;
begin
  Result := True;

  if not IsAppInstalled() then
    Exit;

  { 既にインストール済み：2択を提示 }
  Choice := MsgBox(
    'PhotoArng モニター評価ビューアー は既にインストールされています。' + #13#10 + #13#10 +
    '「はい」… 標準インストール（上書き更新）' + #13#10 +
    '「いいえ」… アンインストール（削除）' + #13#10 +
    '「キャンセル」… 何もせず終了',
    mbConfirmation, MB_YESNOCANCEL);

  case Choice of
    IDYES:
      begin
        { 標準インストールを続行 }
        Result := True;
      end;
    IDNO:
      begin
        { アンインストールを実行 }
        if RegQueryStringValue(HKLM,
          'Software\Microsoft\Windows\CurrentVersion\Uninstall\PhotoArng モニター評価ビューアー_is1',
          'UninstallString', UninstallStr) or
           RegQueryStringValue(HKCU,
          'Software\Microsoft\Windows\CurrentVersion\Uninstall\PhotoArng モニター評価ビューアー_is1',
          'UninstallString', UninstallStr) then
        begin
          Exec(RemoveQuotes(UninstallStr), '/SILENT', '', SW_SHOW, ewWaitUntilTerminated, ResultCode);
        end;
        Result := False; { インストーラー自体は終了 }
      end;
  else
    Result := False; { キャンセル }
  end;
end;
