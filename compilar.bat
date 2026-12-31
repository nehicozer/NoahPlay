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
  /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Core.dll /reference:System.Numerics.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Security.dll ^
  /resource:assets\noah_mark.png,noah_mark.png /resource:assets\noah_word.png,noah_word.png ^
  /resource:assets\sons\mover_1.wav,som_mover_1.wav /resource:assets\sons\mover_2.wav,som_mover_2.wav /resource:assets\sons\rapido.wav,som_rapido.wav ^
  /resource:versao.txt,versao.txt src\Nucleo\Updater.cs src\Tela\MainForm.Update.cs ^
  /resource:assets\sons\categoria.wav,som_categoria.wav /resource:assets\sons\abertura.wav,som_abertura.wav /resource:assets\sons\abrir.wav,som_abrir.wav ^
  src\Tela\MainForm.Assist.cs src\Tela\MainForm.Buttons.cs src\Tela\MainForm.Loaders.cs ^
  /resource:assets\sons\fechar.wav,som_fechar.wav /resource:assets\sons\confirmar.wav,som_confirmar.wav /resource:assets\sons\voltar.wav,som_voltar.wav ^
  /resource:assets\sons\favoritar.wav,som_favoritar.wav /resource:assets\sons\aviso.wav,som_aviso.wav /resource:assets\sons\erro.wav,som_erro.wav /resource:assets\tv\noah-tv.apk,noah_tv.apk /resource:assets\tv\noah-controle.apk,noah_controle.apk ^
  src\Nucleo\Program.cs src\Nucleo\AssemblyInfo.cs src\Nucleo\Log.cs src\Nucleo\Session.cs src\Nucleo\Json.cs src\Nucleo\Game.cs src\Nucleo\Pad.cs src\Nucleo\Battery.cs src\Nucleo\Sounds.cs src\Nucleo\Tv.cs src\Nucleo\TvScreen.cs src\Nucleo\TvSetup.cs src\Nucleo\SunshineApi.cs src\Tela\MainForm.TvWizard.cs src\Nucleo\AppAudio.cs src\Tela\MainForm.TvScreen.cs src\Nucleo\FireTv.cs src\Nucleo\Feedback.cs src\Nucleo\Licenca.cs ^
  src\Jogos\Scanner.cs src\Jogos\ScannerExtra.cs src\Jogos\ScannerStores.cs src\Tela\MainForm.Manual.cs src\Jogos\WebArt.cs src\Jogos\HdArt.cs src\Jogos\ArtGen.cs ^
  src\Tela\Frame.cs src\Tela\MainForm.cs src\Tela\MainForm.Launch.cs src\Tela\MainForm.LauncherWindow.cs src\Tela\MainForm.WindowFrame.cs src\Tela\MainForm.Draw.cs src\Tela\MainForm.DrawGrid.cs src\Tela\MainForm.DrawLaunch.cs ^
  src\Tela\MainForm.Detail.cs src\Tela\MainForm.Overlays.cs src\Tela\MainForm.Help.cs src\Tela\MainForm.Splash.cs src\Tela\MainForm.Perf.cs ^
  src\Tela\MainForm.Noah.cs src\Tela\MainForm.Skins.cs src\Tela\MainForm.Scenery.cs src\Tela\MainForm.Scenery2.cs src\Tela\MainForm.Logo.cs src\Tela\MainForm.Recent.cs src\Tela\MainForm.Controls.cs src\Tela\MainForm.Warm.cs ^
  src\Tela\MainForm.Menu.cs src\Tela\MainForm.MenuPanel.cs src\Tela\MainForm.MenuProfile.cs ^
  src\Tela\MainForm.Plus.cs src\Tela\MainForm.Feedback.cs src\Tela\TecladoVirtual.cs
if errorlevel 1 (
  echo.
  echo ERRO ao compilar o Noah Play. Veja as mensagens acima.
  pause
  exit /b 1
)
echo.
echo NoahPlay.exe gerado com sucesso.
exit /b 0
