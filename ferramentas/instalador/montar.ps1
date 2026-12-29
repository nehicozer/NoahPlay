# Monta NoahPlay-Instalador.exe e NoahPlay.zip (o pacote das atualizacoes) a partir do commit atual.
param([Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path "$PSScriptRoot\..\..").Path
if (Test-Path $Saida) { throw "A pasta $Saida ja existe." }
$fonte = "$Saida\fonte"; $programa = "$Saida\programa"
New-Item -ItemType Directory $fonte, $programa | Out-Null

# o git archive grava o commit e a data em versao.txt
git -C $raiz archive --format=zip -o "$Saida\fonte.zip" HEAD
if ($LASTEXITCODE) { throw 'git archive falhou' }
Expand-Archive "$Saida\fonte.zip" $fonte
$linhas = Get-Content "$fonte\versao.txt"
# a mesma conta de VersionNumber, em Updater.cs
$versao = [DateTimeOffset]::Parse($linhas[1], [cultureinfo]::InvariantCulture).UtcDateTime.ToString('yyyy.M.d.Hmm', [cultureinfo]::InvariantCulture)

cmd /d /c "cd /d `"$fonte`" && .\compilar.bat < nul"
if ($LASTEXITCODE -or -not (Test-Path "$fonte\NoahPlay.exe")) { throw 'o Noah nao compilou' }
Copy-Item "$fonte\NoahPlay.exe" $programa
Copy-Item "$fonte\catalogo" $programa -Recurse
Compress-Archive "$programa\*" "$Saida\NoahPlay.zip"

# Inno Setup em versao fixa e conferida
$inno = "$Saida\inno"
Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile "$Saida\inno.zip"
if ((Get-FileHash "$Saida\inno.zip" -Algorithm SHA256).Hash -ne 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4') { throw 'o Inno Setup baixado nao confere' }
Expand-Archive "$Saida\inno.zip" $inno
& "$inno\tools\ISCC.exe" /Q "/DVersao=$versao" "/DOrigem=$programa" "/DSaida=$Saida" "$PSScriptRoot\noah.iss"
if ($LASTEXITCODE) { throw 'o instalador nao foi montado' }

if ($env:GITHUB_OUTPUT) { "versao=$versao" >> $env:GITHUB_OUTPUT }
Write-Host "Noah Play $versao pronto em $Saida"
