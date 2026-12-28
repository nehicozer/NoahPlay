@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Nao encontrei o compilador que ja vem no Windows ^(csc.exe^).
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu /win32icon:assets\noah.ico /win32manifest:assets\noah.manifest /out:NoahPlay.exe ^
  /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Core.dll ^
  /resource:assets\noah_mark.png,noah_mark.png /resource:assets\noah_word.png,noah_word.png ^
  src\Nucleo\Program.cs src\Nucleo\Log.cs src\Nucleo\Json.cs src\Nucleo\Game.cs src\Nucleo\Pad.cs src\Nucleo\Sounds.cs ^
  src\Jogos\Scanner.cs src\Jogos\ScannerExtra.cs src\Jogos\WebArt.cs src\Jogos\ArtGen.cs ^
  src\Tela\MainForm.cs src\Tela\MainForm.Launch.cs src\Tela\MainForm.Draw.cs src\Tela\MainForm.DrawGrid.cs src\Tela\MainForm.DrawLaunch.cs ^
  src\Tela\MainForm.Detail.cs src\Tela\MainForm.Overlays.cs src\Tela\MainForm.Help.cs src\Tela\MainForm.Splash.cs src\Tela\MainForm.Perf.cs ^
  src\Tela\MainForm.Noah.cs src\Tela\MainForm.Brand.cs src\Tela\MainForm.Logo.cs
if errorlevel 1 (
  echo.
  echo ERRO ao compilar o Noah Play. Veja as mensagens acima.
  pause
  exit /b 1
)
echo.
echo NoahPlay.exe gerado com sucesso.
exit /b 0
