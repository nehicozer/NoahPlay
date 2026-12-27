@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Nao encontrei o compilador que ja vem no Windows ^(csc.exe^).
  echo Este projeto precisa do .NET Framework 4.x, presente no Windows 10 e 11.
  pause
  exit /b 1
)
for %%I in ("%CSC%") do set "NETFX=%%~dpI"

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu /win32icon:noah.ico /win32manifest:noah.manifest /out:NoahPlay.exe ^
  /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Core.dll ^
  /reference:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" ^
  /reference:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" ^
  /reference:"%WINDIR%\System32\WinMetadata\Windows.Globalization.winmd" ^
  /reference:"%NETFX%\System.Runtime.WindowsRuntime.dll" /reference:"%NETFX%\System.Runtime.dll" ^
  src\Log.cs src\Json.cs src\Game.cs src\Sounds.cs src\Scanner.cs src\ScannerExtra.cs src\WebArt.cs src\ArtGen.cs src\Pad.cs ^
  src\MainForm.cs src\MainForm.Launch.cs src\MainForm.Draw.cs src\MainForm.DrawGrid.cs src\MainForm.Detail.cs ^
  src\MainForm.Overlays.cs src\MainForm.Help.cs src\MainForm.Marvel.cs src\MainForm.Perf.cs src\MainForm.Noah.cs src\MainForm.Brand.cs ^
  src\OpenCodeClient.cs src\VoiceInput.cs src\MainForm.Chat.cs src\Program.cs

if errorlevel 1 (
  echo.
  echo ERRO ao compilar o Noah Play. Veja as mensagens acima.
  pause
  exit /b 1
)

echo.
echo NoahPlay.exe gerado com sucesso.
exit /b 0
