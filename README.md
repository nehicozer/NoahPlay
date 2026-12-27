# Noah Play

Biblioteca de jogos para Windows que reúne os jogos instalados no PC em uma
interface própria, com capas, assistente de IA e suporte a controle.

## Como abrir

- Abra `NoahPlay.exe` ou `Noah Play.bat`.
- Para recompilar, use `compilar.bat`.
- Mantenha as pastas `artes`, `catalogo` e `src` junto do executável.

## Skins

- **F3** abre a escolha de aparência.
- Disponíveis: Noah Verde, Noah Rosa, Noah Neon e Assassin's Creed Mirage.
- A opção aleatória sorteia uma dessas quatro a cada abertura.
- Preferências antigas de skins removidas passam a usar a escolha aleatória.
- Passe o mouse sobre a marca no cabeçalho para ver o brilho do contorno.

## Telas

- **F4** escolhe o monitor, a TV ou o projetor conectado.
- O Noah adapta a interface à tela sem alterar a resolução do Windows ou os
  gráficos dos jogos.

## Assistente (IA)

- Abra pelo botão acima dos detalhes, pela tecla `/` ou, no controle, por
  **Start + X** na biblioteca.
- No seletor do controle (**Start + Y** ou **F2**), aperte **Y** para abrir o
  assistente.
- Digite e envie por **Enter** ou pelo botão de enviar; clique no microfone
  para falar (voz em português do Brasil, precisa de microfone e da permissão
  em Configurações do Windows > Privacidade e segurança > Microfone).
- As respostas usam o OpenCode configurado neste PC. Se o OpenCode estiver
  fechado, sem internet ou com o limite gratuito esgotado, o chat mostra um
  aviso amigável sem fechar o app.
- No controle, dentro do chat: **X** liga/desliga o microfone, **Y** volta ao
  campo de texto, setas/**LB**/**RB** rolam as mensagens e **Esc**, **B** ou
  **Start + X** fecham.
- O histórico fica em `%APPDATA%\NoahPlay\chat.json`.

## Jogos

- O catálogo é usado ao detectar jogos instalados.
- **F6** permite escolher uma capa local para o jogo selecionado.
- As capas Riot incluem VALORANT, League of Legends, Teamfight Tactics e
  Legends of Runeterra. Capas personalizadas continuam tendo prioridade.

## Compilar

`compilar.bat` usa o `csc.exe` que já vem no .NET Framework 4.x do Windows
10/11, incluindo os metadados de voz do Windows (WinMetadata). Não precisa
instalar SDK, Visual Studio ou pacotes de terceiros.

## Desempenho

- Parado na biblioteca, o app só repinta as estrelas enquanto a janela está em
  uso.
- Com o chat aberto e sem atividade, ele não redesenha a cena inteira.

## Estrutura

| Caminho | Conteúdo |
|---|---|
| `src/` | Código-fonte em C# |
| `artes/` | Capas das marcas Riot |
| `catalogo/` | Índice e capas oficiais dos jogos |
| `compilar.bat` | Script de compilação |

## Fontes Riot

- https://www.riotgames.com/en/press?category=riot-logos
- https://playvalorant.com/en-us/media/

As marcas e artes pertencem aos respectivos titulares.
