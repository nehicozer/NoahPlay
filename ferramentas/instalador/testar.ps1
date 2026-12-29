# Instala o que o montar.ps1 fez, abre, atualiza por um GitHub simulado e desinstala.
# Mexe no perfil de quem roda: feito para a maquina de testes do GitHub, nao para o PC de uso.
param([Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Este teste instala e remove o Noah: rode so no GitHub Actions.' }
$app = "$env:LOCALAPPDATA\Programs\Noah Play"; $exe = "$app\NoahPlay.exe"
$log = "$env:APPDATA\NoahPlay\log.txt"
$chave = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NoahPlay_is1'
$a = 'a' * 40; $b = 'b' * 40; $c = 'c' * 40

function Conferir($nome, $ok) {
    if ($ok) { Write-Host "ok: $nome"; return }
    $fim = if (Test-Path $log) { (Get-Content $log -Tail 12) -join '%0A' } else { 'sem log' }
    Write-Host "::error::Falhou: $nome%0A$fim"
    throw $nome
}
function Esperar($segundos, $teste) {
    $fim = (Get-Date).AddSeconds($segundos)
    while ((Get-Date) -lt $fim) { if (& $teste) { return $true }; Start-Sleep -Milliseconds 500 }
    return $false
}
function Log { if (Test-Path $log) { Get-Content $log -Raw } else { '' } }
function Fechar { Get-Process NoahPlay -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }

# ---- o instalador de verdade ----
$p = Start-Process "$Saida\NoahPlay-Instalador.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
Conferir 'instalar' ($p.ExitCode -eq 0 -and (Test-Path $exe) -and (Test-Path "$app\catalogo\index.tsv"))
Conferir 'atalho no Menu Iniciar' (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Noah Play.lnk")
Conferir 'atalho na Area de Trabalho' (Test-Path "$([Environment]::GetFolderPath('Desktop'))\Noah Play.lnk")
$commit = (Get-Content "$Saida\fonte\versao.txt")[0]
$p = Start-Process $exe "--conferir-versao $commit" -Wait -PassThru
Conferir 'versao gravada no programa' ($p.ExitCode -eq 0)
Start-Process $exe
Conferir 'abrir' (Esperar 40 { (Log) -match '\[Noah\] abriu: Vers' })
Start-Sleep 8
Conferir 'continuar aberto' ([bool](Get-Process NoahPlay -ErrorAction SilentlyContinue))
Fechar

# ---- a atualizacao, com o endereco do GitHub trocado por um simulado ----
$www = "$Saida\www"; New-Item -ItemType Directory $www | Out-Null
function Versao($commit, $dia, $destino, $defeito) {
    $f = "$Saida\f$dia"; Copy-Item "$Saida\fonte" $f -Recurse
    Set-Content "$f\versao.txt" "$commit`n2030-01-${dia}T10:05:00Z" -NoNewline
    $u = "$f\src\Nucleo\Updater.cs"; $t = [IO.File]::ReadAllText($u)
    [IO.File]::WriteAllText($u, $t.Replace('https://api.github.com/repos/nehicozer/noahplay/', 'http://127.0.0.1:8099/'))
    if ($defeito) {
        $u = "$f\src\Tela\MainForm.Update.cs"; $t = [IO.File]::ReadAllText($u)
        [IO.File]::WriteAllText($u, $t.Replace('if (!UpdateOnScreen) return;', 'throw new Exception("defeito de teste");'))
    }
    cmd /d /c "cd /d `"$f`" && .\compilar.bat < nul" | Out-Null
    if ($LASTEXITCODE) { throw "nao compilou: $dia" }
    Copy-Item "$f\NoahPlay.exe" $destino -Force
}
function Publicar($commit) {
    $h = (Get-FileHash "$www\NoahPlay.zip" -Algorithm SHA256).Hash.ToLower()
    @{ target_commitish = $commit; assets = @(@{ name = 'NoahPlay.zip'; digest = "sha256:$h"; browser_download_url = 'http://127.0.0.1:8099/NoahPlay.zip' }) } |
        ConvertTo-Json -Depth 5 | Set-Content "$www\latest.json"
}
$pacote = "$Saida\pacoteB"; New-Item -ItemType Directory "$pacote\catalogo" | Out-Null
Set-Content "$pacote\catalogo\extra.txt" 'novo'
Versao $a '01' $exe $false
Versao $b '02' "$pacote\NoahPlay.exe" $false
Compress-Archive "$pacote\*" "$www\NoahPlay.zip"; Publicar $b
@'
import http.server, os
W = os.environ["WWW"]
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s):
        if "releases/latest" in s.path: b = open(W + "/latest.json", "rb").read()
        elif "compare" in s.path: b = b'{"status":"ahead","commits":[]}'
        elif "zip" in s.path: b = open(W + "/NoahPlay.zip", "rb").read()
        else: s.send_error(404); return
        s.send_response(200); s.send_header("Content-Length", str(len(b))); s.end_headers(); s.wfile.write(b)
    def log_message(s, *a): pass
http.server.ThreadingHTTPServer(("127.0.0.1", 8099), H).serve_forever()
'@ | Set-Content "$Saida\srv.py"
$env:WWW = $www
$srv = Start-Process python "`"$Saida\srv.py`"" -PassThru -WindowStyle Hidden

Set-Content "$env:APPDATA\NoahPlay\CapasHD-teste.txt" 'do usuario'
Remove-Item $log -ErrorAction SilentlyContinue
Start-Process $exe
Conferir 'atualizar sozinho ao abrir' (Esperar 90 { (Log) -match 'depois de atualizar' })
Conferir 'versao anterior fechou' (Esperar 30 { @(Get-Process NoahPlay -ErrorAction SilentlyContinue).Count -eq 1 })
$p = Start-Process $exe "--conferir-versao $b" -Wait -PassThru
Conferir 'programa trocado' ($p.ExitCode -eq 0)
Conferir 'arquivo novo no lugar' (Test-Path "$app\catalogo\extra.txt")
Conferir 'capas antigas continuam' (Test-Path "$app\catalogo\index.tsv")
Conferir 'dados do usuario intactos' (Test-Path "$env:APPDATA\NoahPlay\CapasHD-teste.txt")
Conferir 'versao na lista de aplicativos' (Esperar 10 { (Get-ItemProperty $chave).DisplayVersion -eq '2030.1.2.1005' })
Fechar

# versao com defeito: a anterior volta e nao tenta de novo na abertura seguinte
Versao $c '03' "$pacote\NoahPlay.exe" $true
Remove-Item "$www\NoahPlay.zip"; Compress-Archive "$pacote\*" "$www\NoahPlay.zip"; Publicar $c
Remove-Item $log
Start-Process $exe
# um antivirus pode segurar o programa novo bem na hora de voltar: aqui, ate 4 s depois do aviso
Conferir 'versao com defeito aberta' (Esperar 90 { (Log) -match 'depois de atualizar' })
$preso = [IO.File]::Open($exe, 'Open', 'Read', 'Read')
Conferir 'defeito percebido' (Esperar 120 { (Log) -match 'voltando a anterior' })
Start-Sleep 4; $preso.Dispose()
Conferir 'versao com defeito anotada' (Esperar 5 { (Test-Path "$app\.atualizacao\recusada.txt") })
Conferir 'arquivos antigos devolvidos' (Esperar 20 { -not (Test-Path "$app\.atualizacao\antiga\NoahPlay.exe") })
$p = Start-Process $exe "--conferir-versao $b" -Wait -PassThru
Conferir 'versao anterior de volta' ($p.ExitCode -eq 0)
Conferir 'anterior continua aberta' ([bool](Get-Process NoahPlay -ErrorAction SilentlyContinue))
Fechar; Remove-Item $log
Start-Process $exe; Start-Sleep 25
Conferir 'nao insiste na versao com defeito' (-not ((Log) -match 'depois de atualizar|voltando a anterior'))
Fechar

# sem internet (servidor parado)
Stop-Process $srv -Force; Remove-Item $log
Start-Process $exe; Start-Sleep 15
Conferir 'abrir sem internet' ([bool](Get-Process NoahPlay -ErrorAction SilentlyContinue))
Fechar

# ---- desinstalar ----
$p = Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
Conferir 'desinstalar' ($p.ExitCode -eq 0 -and (Esperar 20 { -not (Test-Path $app) }))
Conferir 'perfil preservado ao desinstalar' (Test-Path "$env:APPDATA\NoahPlay\CapasHD-teste.txt")
Write-Host "::notice::Instalacao, atualizacao, volta da versao com defeito e remocao testadas no Windows."
