; Instalador do Noah Play (Inno Setup 6).
; ISCC /DVersao=2026.12.29.1730 /DOrigem=<pasta com NoahPlay.exe e catalogo> /DSaida=<pasta> noah.iss
; AppId e a pasta de instalacao nao podem mudar: a atualizacao pelo app (Updater.cs) usa os dois.
[Setup]
AppId=NoahPlay
AppName=Noah Play
AppVersion={#Versao}
AppPublisher=Noah Play
VersionInfoVersion={#Versao}
DefaultDirName={localappdata}\Programs\Noah Play
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
AppMutex=NoahPlay.Aberto
MinVersion=10.0
SetupIconFile=..\..\assets\noah.ico
UninstallDisplayIcon={app}\NoahPlay.exe
UninstallDisplayName=Noah Play
OutputDir={#Saida}
OutputBaseFilename=NoahPlay-Instalador
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalho"; Description: "{cm:CreateDesktopIcon}"

[InstallDelete]
; uma atualizacao antiga baixada pela metade nao pode passar por cima desta
Type: filesandordirs; Name: "{app}\.atualizacao"

[Files]
Source: "{#Origem}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Noah Play"; Filename: "{app}\NoahPlay.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Noah Play"; Filename: "{app}\NoahPlay.exe"; WorkingDir: "{app}"; Tasks: atalho

[Run]
Filename: "{app}\NoahPlay.exe"; Description: "{cm:LaunchProgram,Noah Play}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; desfaz o que o assistente da TV fez (o Windows pede permissao so se houve instalacao)
Filename: "{app}\NoahPlay.exe"; Parameters: "--remover-tv"; Flags: waituntilterminated; RunOnceId: "tv"

[UninstallDelete]
; arquivos que chegaram depois, pelas atualizacoes
Type: filesandordirs; Name: "{app}\.atualizacao"
Type: filesandordirs; Name: "{app}\catalogo"
