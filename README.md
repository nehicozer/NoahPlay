# Noah Play

Biblioteca de jogos para Windows que reúne os jogos instalados no PC em uma
interface própria, com capas, sons e suporte a controle.

## Como abrir

- Abra `NoahPlay.exe` ou `Noah Play.bat`.
- Para recompilar, use `compilar.bat`.
- Mantenha a pasta `catalogo` junto do executável.

## Skins

- **F3** abre a escolha de aparência.
- Disponíveis: Noah Verde, Noah Rosa, Noah Neon e Assassin's Creed Mirage.
- A opção aleatória sorteia uma dessas quatro a cada abertura.
- Preferências antigas de skins removidas passam a usar a escolha aleatória.
- A logo (com as capas passando por dentro) é a mesma em todas as skins.

## Telas

- **F7** prepara o PC para a TV, uma vez só: o Sunshine passa a ligar com o Windows e
  "Noah Play" aparece no Moonlight. Trocar o Noah de pasta não quebra o atalho.
- Ao abrir o Noah, o Sunshine liga junto se estiver parado, e o Fire TV mostra um aviso:
  OK no controle remoto vai direto para o Noah Play no Moonlight.
- Para o aviso, ligue antes a **Depuração ADB** no Fire TV (Configurações > Minha Fire TV >
  Opções do desenvolvedor), aperte **F7** e, na TV, marque "Sempre permitir" e OK. O F7
  instala na TV um aplicativo mínimo que só mostra esse aviso.
- Na primeira vez, o OK abre a tela inicial do Moonlight: escolha este PC, digite no Sunshine
  o PIN que ele pedir e abra Noah Play. Daí em diante o OK já começa a transmissão.
- O aviso não aparece com a TV dormindo, durante uma transmissão ou quando o Noah é aberto
  pela própria TV. Fire TV com Vega OS (como o Stick 4K Select) não aceita o aviso.
- Fechar o Noah encerra a transmissão. Abrir de novo com ele aberto só traz a janela.
- **F4** escolhe o monitor, a TV ou o projetor conectado.
- O Noah adapta a interface à tela sem alterar a resolução do Windows ou os
  gráficos dos jogos.

## Continuar jogando

- Os últimos 3 jogos abertos ficam em cima da grade, em todas as abas.
- Aperte para cima na primeira fileira para chegar neles e A (ou Enter) para abrir.

## Sons

- Sons na abertura do app, ao trocar de jogo e de aba, abrir e fechar jogo, confirmar,
  voltar e favoritar. A rolagem rápida tem um som próprio, mais curto.
- Um som por vez: o novo apaga o anterior, sem sobrepor.
- **M** liga/desliga; **+** e **-** ajustam o volume.
- Os sons só tocam com o Noah Play na frente, nunca por cima do jogo.

## Jogos

- O catálogo é usado ao detectar jogos instalados.
- Capas em alta resolução são baixadas da Steam em segundo plano, uma vez por jogo
  (`%APPDATA%\NoahPlay\CapasHD`). Se não houver, fica a capa do catálogo.
- `catalogo/steam-ids.tsv` liga jogos de outras lojas ao número deles na Steam. O app
  confere o nome antes de usar a arte.
- **F6** permite escolher uma capa local para o jogo selecionado.
- As capas Riot incluem VALORANT, League of Legends, Teamfight Tactics e
  Legends of Runeterra. Capas personalizadas continuam tendo prioridade.

## Compilar

`compilar.bat` usa o `csc.exe` que já vem no .NET Framework 4.x do Windows
10/11. Não precisa
instalar SDK, Visual Studio ou pacotes de terceiros.

## Desempenho

- Parado na biblioteca, o app só repinta as estrelas e a logo.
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
| `ferramentas/sons/` | Gerador dos sons (`gerar_sons.py --app` recria `assets/sons`) |
| `ferramentas/tv/` | Fonte do aviso no Fire TV (`gerar_apk.sh` recria `assets/tv/noah-tv.apk`) |
| `compilar.bat` | Script de compilação |

## Fontes Riot

- https://www.riotgames.com/en/press?category=riot-logos
- https://playvalorant.com/en-us/media/

As marcas e artes pertencem aos respectivos titulares.
