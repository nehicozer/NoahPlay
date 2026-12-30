# Noah Play

Biblioteca de jogos para Windows que reúne os jogos instalados no PC em uma
interface própria, com capas, sons e suporte a controle.

## Como abrir

- Instalado: pelo ícone **Noah Play** na Área de Trabalho ou no Menu Iniciar.
- Pela pasta do código: `NoahPlay.exe` ou `Noah Play.bat`.
- Para recompilar, use `compilar.bat`.
- Mantenha a pasta `catalogo` junto do executável.

## Instalar

- `NoahPlay-Instalador.exe`, em [Releases](https://github.com/nehicozer/noahplay/releases/latest),
  instala só para o seu usuário, sem pedir senha de administrador, em
  `%LOCALAPPDATA%\Programs\Noah Play`.
- Para remover: Configurações do Windows > Aplicativos > Noah Play. Perfil, favoritos e capas
  ficam em `%APPDATA%\NoahPlay`, para o caso de instalar de novo.
- Cada mudança que entra na `main` vira uma versão publicada: `.github/workflows/noah.yml`
  compila, monta o instalador e o pacote, testa a instalação e a atualização e publica.

## Menu inicial

- Aparece depois da abertura: Continuar (último jogo), Biblioteca, Perfil, Configurações,
  Feedback e Sair. Funciona com controle, teclado e mouse.
- Na biblioteca, B (ou Esc) volta para o menu.
- Configurações reúne som, aparência, tela, TV e o iniciador dos jogos. Cada mudança vale
  na hora. "Abrir no menu inicial" pode ser desligado para ir direto à biblioteca.
- Perfil guarda a foto e o nick só neste PC (`%APPDATA%\NoahPlay\config.json`). O nick
  também pode ser escrito com o controle.
- As fotos do perfil são os arquivos `.jpg` ou `.png` da pasta `catalogo/perfil`. Para trocar
  ou acrescentar, basta mudar os arquivos; a ordem é a do nome.
- Depois de 30 segundos sem uso, as animações do menu param.

## Atualizar

- Ao abrir, o Noah procura uma versão nova no GitHub, baixa por trás e se atualiza sozinho
  quando ninguém está mexendo. Se um jogo abrir antes, troca na próxima abertura.
- Sem internet, abre normalmente. **F8**, ou **LB** na ajuda, procura na hora e pergunta antes.
- Ele baixa o pacote pronto, confere e só então troca os arquivos.
  Favoritos, capas e ajustes ficam em `%APPDATA%\NoahPlay` e não são tocados.
- Se algo falhar ou a versão nova não abrir, a anterior volta sozinha, e aquela
  versão não é tentada de novo sem você pedir.
- Funciona instalado e na pasta baixada pelo GitHub (**Code > Download ZIP**). Em uma pasta com `.git`,
  a atualização fica desligada.

## Skins

- **F3** abre a escolha de aparência, nas Configurações. Ao fechar, volta para onde você estava.
- Noah Verde: aurora boreal sobre a serra e os pinheiros.
- Noah Rosa: seda com ouro rosé.
- Noah Oceano: fundo do mar, com luz do sol, arraia, peixes, algas e corais.
- Noah Neon: duas fitas de luz, rosa e azul, no escuro.
- Noah Deserto: dunas de areia clara no fim da tarde.
- Noah Vitrine: a sala é iluminada pelas cores do jogo selecionado.
- A opção aleatória sorteia uma dessas seis a cada abertura.
- Preferências antigas de skins removidas passam a usar a escolha aleatória.
- A logo (com as capas passando por dentro) é a mesma em todas as skins.

## Telas

- **F7** prepara o PC para a TV, uma vez só: o Sunshine passa a ligar com o Windows e
  "Noah Play" aparece no Moonlight. Se o Noah mudar de pasta, ele avisa para apertar F7 de novo.
- Ao abrir o Noah, o Sunshine liga junto se estiver parado, e o Fire TV mostra um aviso:
  OK no controle remoto vai direto para o Noah Play no Moonlight.
- **Direto pela TV:** o Noah Play aparece nos aplicativos do Fire TV. Abrir por ali já começa a
  transmissão, com o Noah aberto ou fechado no PC. Se o PC estiver suspenso, a TV o acorda e espera
  até um minuto (Wake-on-LAN precisa estar ligado na placa de rede).
- **Pelo controle:** ligar um controle Bluetooth pareado com o Fire TV abre o Noah depois de 5
  segundos, com opção de cancelar. Não faz nada durante uma transmissão. Desliga em Configurações >
  Tela e TV > Abrir ao ligar o controle.
- Para isso, ligue antes a **Depuração ADB** no Fire TV (Configurações > Minha Fire TV >
  Opções do desenvolvedor), aperte **F7** e, na TV, marque "Sempre permitir" e OK. O F7
  instala os aplicativos na TV; depois, o Noah os atualiza sozinho ao abrir.
- Na primeira vez, o OK abre a tela inicial do Moonlight: escolha este PC, digite no Sunshine
  o PIN que ele pedir e abra Noah Play. Daí em diante o OK já começa a transmissão.
- O aviso não aparece com a TV dormindo, durante uma transmissão ou quando o Noah é aberto
  pela própria TV. Fire TV com Vega OS (como o Stick 4K Select) não aceita os aplicativos.
- Fechar o Noah encerra a transmissão. Abrir de novo com ele aberto só traz a janela.
- **Jogo só na TV** (Configurações > Tela): o Sunshine transmite uma tela virtual, o Noah e os jogos vão
  para ela e o monitor do PC fica livre. Precisa do [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver)
  instalado. A tela liga ao começar a transmissão e desliga ao terminar.
- Nesse modo, Riot, CS2 e jogos com antitrapaça abrem no monitor: o Noah não mexe na janela deles.
- O Windows continua com um só teclado, mouse, som e janela ativa. Ao clicar em outro programa no PC,
  há jogos que pausam ou param de aceitar o controle.
- **F4** escolhe o monitor, a TV ou o projetor conectado.
- Com Alt+Tab ou a tecla Windows, o Noah sai da frente para os outros programas.
- O Noah adapta a interface à tela sem alterar a resolução do Windows ou os
  gráficos dos jogos.

## Controle

- Os botões só valem para o Noah quando é ele que está na tela. Com um jogo ou outro programa
  na frente, só **Start + Y** ou **Ctrl+Shift+Y** (menu rápido) funciona.

## Se algo der errado

- `%APPDATA%\NoahPlay\log.txt` diz quando o Noah abriu, quando fechou e por quê: Sair,
  Alt+F4, outro programa, Windows desligando ou queda. Erros também ficam lá.
- O log pode ter nomes de jogos e pastas do PC. Leia antes de enviar para alguém.
- Ajustes e biblioteca são gravados com uma cópia da versão anterior (`.bak`), usada se o
  arquivo de ajustes estragar.

## Continuar jogando

- Os últimos 3 jogos abertos ficam em cima da grade, em todas as abas.
- Aperte para cima na primeira fileira para chegar neles e A (ou Enter) para abrir.

## Sons

- Sons na abertura do app, ao trocar de jogo e de aba, abrir e fechar jogo, confirmar,
  voltar e favoritar. A rolagem rápida tem um som próprio, mais curto.
- Um som por vez: o novo apaga o anterior, sem sobrepor.
- Durante a transmissão para a TV (Sunshine nas portas padrão), os mesmos sons saem com menos grave e
  volume mais alto. No computador ficam como sempre.
- **M** liga/desliga; **+** e **-** ajustam o volume.
- Os sons só tocam com o Noah Play na frente, nunca por cima do jogo.

## Jogos

- Procura na Steam, Xbox e Game Pass (também fora da pasta XboxGames), Epic, GOG, Riot, EA, Ubisoft,
  Rockstar, Battle.net, Amazon Games e nas pastas Jogos/Games dos discos.
- Faltou um jogo: Configurações > Geral > Adicionar um jogo (programa ou atalho).
- Na primeira abertura aparece o manual; depois fica em Configurações > Geral > Como usar o Noah.
- O catálogo é usado ao detectar jogos instalados.
- Capas em alta resolução são baixadas da Steam em segundo plano, uma vez por jogo
  (`%APPDATA%\NoahPlay\CapasHD`). Se não houver, fica a capa do catálogo.
- `catalogo/steam-ids.tsv` liga jogos de outras lojas ao número deles na Steam. O app
  confere o nome antes de usar a arte.
- **F6** permite escolher uma capa local para o jogo selecionado.
- As capas Riot incluem VALORANT, League of Legends, Teamfight Tactics e
  Legends of Runeterra. Capas personalizadas continuam tendo prioridade.

## Feedback

- **F9** (ou RB na ajuda) abre a tela de opinião: tipo, nota, opções prontas e texto livre.
  Com o controle, aparece um teclado na tela.
- A resposta é gravada primeiro no PC (`%APPDATA%\NoahPlay\Feedback`) e enviada ao servidor. Sem
  internet ou com o servidor pausado, o Noah abre normalmente e envia em outra abertura.
- Vai junto só: versão do Noah e do Windows, tamanho da tela, se há controle e um código
  sorteado do PC. Nada de nome, jogos ou pastas.
- O servidor é um projeto do Supabase criado com `servidor/001_feedback.sql`. O app só consegue
  enviar; ler é só pelo painel do dono. A chave em `Feedback.cs` é a pública. **Nunca** coloque no
  código a chave secreta (`sb_secret` ou `service_role`).

## Noah Plus

Grátis: biblioteca, controle, menu, perfil e a aparência Noah Verde. Plus: jogar na TV e as outras aparências, com 7 dias de teste. A aba fica em Configurações > Plus.

- A pessoa ativa com o e-mail da compra (só na primeira vez) ou com a chave; assim a venda funciona mesmo sem o envio por e-mail.
- Uma chave vale em um computador por vez. Mudar de computador: no máximo uma vez a cada 30 dias.
- Sem internet, o Plus continua por até 15 dias.
- Servidor: `servidor/002_licencas.sql` e as funções em `servidor/funcoes` (`licenca` e `kiwify`).
- Na função `kiwify`, os segredos `KIWIFY_TOKEN` (token do webhook) e `GMAIL_SENHA_APP` (senha de app do e-mail que manda a chave) ficam no painel do Supabase, nunca no código. O endereço do webhook é `https://garlvwwrwldncczipamu.supabase.co/functions/v1/kiwify`.
- O link de compra é `PaginaDeCompra`, em `src/Nucleo/Licenca.cs`.

## Compilar

`compilar.bat` usa o `csc.exe` que já vem no .NET Framework 4.x do Windows
10/11. Não precisa
instalar SDK, Visual Studio ou pacotes de terceiros.

## Desempenho

- Parado na biblioteca, o app só repinta as estrelas e a logo.
- Com a tela tranquila, os cartões perto do jogo selecionado são preparados aos poucos; ao
  navegar, eles só são colados na tela.
- Capas que não mudaram não são lidas de novo ao atualizar a biblioteca.
- A logo (capas passando e neon na cor da skin) para quando um jogo está na
  frente ou o app está minimizado.

## Estrutura

| Caminho | Conteúdo |
|---|---|
| `src/Nucleo/` | Início do app, configuração, controle, sons e log |
| `src/Jogos/` | Busca dos jogos instalados em cada loja e capas |
| `src/Tela/` | Interface: biblioteca, detalhes, abertura dos jogos e skins |
| `assets/` | Logo, ícone, manifesto e sons (embutidos no executável) |
| `catalogo/` | Índice e capas dos jogos (`riot/` tem as capas da Riot) |
| `servidor/` | Tabelas e permissões do servidor de feedback |
| `ferramentas/instalador/` | Receita do instalador e teste de instalação e atualização |
| `ferramentas/sons/` | Gerador dos sons (`gerar_sons.py --app` recria `assets/sons`) |
| `ferramentas/tv/` | Fonte do aviso no Fire TV (`gerar_apk.sh` recria `assets/tv/noah-tv.apk`) |
| `compilar.bat` | Script de compilação |

## Fontes Riot

- https://www.riotgames.com/en/press?category=riot-logos
- https://playvalorant.com/en-us/media/

As marcas e artes pertencem aos respectivos titulares.
